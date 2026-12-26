using System.Net;
using System.Text;
using Xunit;

namespace SchwabApiCS.Tests;

/// <summary>
/// Requests must not hold up the thread that asks for them, and must be safe to make several at a time.
/// </summary>
public sealed class AsyncRequestTests : IDisposable
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(10);

    private readonly string _tokenFile = Path.GetTempFileName();
    private readonly FakeSchwab _schwab = new();
    private readonly Func<HttpClient> _realFactory = SchwabApi.HttpClientFactory;

    public AsyncRequestTests() => SchwabApi.HttpClientFactory = () => new HttpClient(_schwab, disposeHandler: false);

    public void Dispose()
    {
        SchwabApi.HttpClientFactory = _realFactory;
        File.Delete(_tokenFile);
    }

    [Theory]
    [InlineData("GET")]
    [InlineData("POST")]
    [InlineData("PUT")]
    [InlineData("DELETE")]
    public async Task Request_WhileSchwabHasNotAnswered_ReturnsToTheCaller(string method)
    {
        var api = Connect();
        var answer = _schwab.HoldAnswers();

        // On a thread of its own: were the call to block, only that thread would hang, not the test.
        var call = await Task.Factory.StartNew(() => Send(api, method), TaskCreationOptions.LongRunning).WaitAsync(Limit);

        Assert.False(call.IsCompleted);
        answer.SetResult();
        await call.WaitAsync(Limit);
    }

    [Fact]
    public async Task Request_WithAnExpiredToken_ReturnsToTheCallerWhileItIsRenewed()
    {
        var api = Connect();
        SchwabApi.schwabTokens.tokens.AccessTokenExpires = DateTime.Now.AddMinutes(-1);
        var answer = _schwab.HoldAnswers();

        var call = await Task.Factory.StartNew(() => Send(api, "GET"), TaskCreationOptions.LongRunning).WaitAsync(Limit);

        Assert.False(call.IsCompleted);
        answer.SetResult();
        await call.WaitAsync(Limit);
        Assert.Equal("Bearer renewed-1", _schwab.LastAuthorization);
    }

    [Fact]
    public async Task SynchronousCall_OnASingleThreadedContext_DoesNotDeadlock()
    {
        var api = Connect(expired: true);
        _schwab.Delay = TimeSpan.FromMilliseconds(50);

        // A UI thread: what is posted to it only runs once the blocking call has returned, which is never
        // if any step of the request waits to come back to it.
        var done = Task.Factory.StartNew(() =>
        {
            SynchronizationContext.SetSynchronizationContext(new NeverRunsPostedWork());
            return api.GetAccountNumbers().Count;
        }, TaskCreationOptions.LongRunning);

        Assert.Equal(1, await done.WaitAsync(Limit));
    }

    [Fact]
    public async Task ParallelRequests_WithAnExpiredToken_RenewItOnceAndAllCarryTheNewOne()
    {
        var api = Connect();
        SchwabApi.schwabTokens.tokens.AccessTokenExpires = DateTime.Now.AddMinutes(-1);
        _schwab.Delay = TimeSpan.FromMilliseconds(50);
        _schwab.Authorizations.Clear();
        _schwab.Renewals = 0;

        await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => Task.Run(() => Send(api, "GET")))).WaitAsync(Limit);

        Assert.Equal(1, _schwab.Renewals);
        Assert.Equal(20, _schwab.Authorizations.Count);
        Assert.All(_schwab.Authorizations, a => Assert.Equal("Bearer renewed-1", a));
    }

    [Fact]
    public async Task ParallelRequests_WhenTheRenewalIsRefused_ShareTheOneRefusalAndTheNextCallTriesAgain()
    {
        var api = Connect();
        SchwabApi.schwabTokens.tokens.AccessTokenExpires = DateTime.Now.AddMinutes(-1);
        _schwab.RefuseRenewal = true;
        _schwab.Renewals = 0;
        var answer = _schwab.HoldAnswers();

        var calls = Enumerable.Range(0, 10).Select(_ => api.GetAccountNumbersAsync()).ToList();
        answer.SetResult();
        var results = await Task.WhenAll(calls).WaitAsync(Limit);

        Assert.All(results, r => Assert.True(r.HasError));
        Assert.Equal(1, _schwab.Renewals);

        _schwab.RefuseRenewal = false;
        Assert.False((await api.GetAccountNumbersAsync().WaitAsync(Limit)).HasError);
        Assert.Equal(2, _schwab.Renewals);
    }

    private SchwabApi Connect(bool expired = false)
    {
        File.WriteAllText(_tokenFile, Newtonsoft.Json.JsonConvert.SerializeObject(new SchwabTokens.SchwabTokensData
        {
            AccessToken = "first",
            AccessTokenExpires = DateTime.Now.AddMinutes(expired ? -1 : 30),
            RefreshToken = "refresh",
            RefreshTokenExpires = DateTime.Now.AddDays(5),
            AppKey = "key",
            Secret = "secret",
            Redirect_uri = "https://127.0.0.1",
        }));
        return new SchwabApi(new SchwabTokens(_tokenFile));
    }

    private static Task Send(SchwabApi api, string method) => method switch
    {
        "GET" => api.Get<string>("https://example.test/get")!,
        "POST" => api.Post<string>("https://example.test/post", "{}"),
        "PUT" => api.Put<string>("https://example.test/put", "{}"),
        _ => api.Delete("https://example.test/delete"),
    };

    private sealed class NeverRunsPostedWork : SynchronizationContext
    {
        public override void Post(SendOrPostCallback d, object? state) { }
    }

    /// <summary>Answers as Schwab would, once <see cref="HoldAnswers"/>'s hold is let go.</summary>
    private sealed class FakeSchwab : HttpMessageHandler
    {
        private volatile Task _hold = Task.CompletedTask;
        private int _renewals;

        public System.Collections.Concurrent.ConcurrentBag<string> Authorizations { get; } = [];
        public string? LastAuthorization { get; private set; }
        public TimeSpan Delay { get; set; }
        public bool RefuseRenewal { get; set; }
        public int Renewals { get => _renewals; set => _renewals = value; }

        public TaskCompletionSource HoldAnswers()
        {
            var hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            _hold = hold.Task;
            return hold;
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var url = request.RequestUri!.AbsoluteUri;
            var renewal = url.EndsWith("/oauth/token");
            var count = renewal ? Interlocked.Increment(ref _renewals) : 0;
            if (!renewal)
            {
                LastAuthorization = request.Headers.GetValues("Authorization").Single();
                Authorizations.Add(LastAuthorization);
            }

            await _hold.WaitAsync(ct).ConfigureAwait(false);
            if (Delay > TimeSpan.Zero) await Task.Delay(Delay, ct).ConfigureAwait(false);

            // Schwab does not answer a refused renewal with JSON.
            if (renewal && RefuseRenewal)
                return new HttpResponseMessage(HttpStatusCode.Unauthorized) { RequestMessage = request, Content = new StringContent("<html>") };

            var body = renewal
                ? $$"""{"expires_in":1800,"token_type":"Bearer","scope":"api","refresh_token":"refresh","access_token":"renewed-{{count}}","id_token":"x"}"""
                : url.EndsWith("/accountNumbers") ? """[{"accountNumber":"1","hashValue":"H1"}]"""
                : "{}";
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                RequestMessage = request,
                Content = new StringContent(body, Encoding.UTF8, "application/json"),
            };
        }
    }
}

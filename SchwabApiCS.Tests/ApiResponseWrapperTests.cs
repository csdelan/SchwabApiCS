using System.Net;
using Xunit;
using static SchwabApiCS.SchwabApi;

namespace SchwabApiCS.Tests;

public class ApiResponseWrapperTests
{
    [Fact]
    public void Constructor_SchwabExceptionWithoutResponse_PreservesOriginalFailure()
    {
        var cause = new SchwabApiException("GetAccessToken: reauthorization required");
        var original = new AggregateException(cause);
        var result = new ApiResponseWrapper<string>(null!, true, null, original);

        Assert.True(result.HasError);
        Assert.Equal(0, result.ResponseCode);
        Assert.Contains("reauthorization required", result.ResponseText);
        Assert.Same(original, result.apiException);
        var thrown = Assert.Throws<SchwabApiException<string>>(() => result.Data);
        Assert.Same(original, thrown.InnerException);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Constructor_TransportException_PreservesFailureWithOrWithoutAggregate(bool aggregate)
    {
        Exception cause = new HttpRequestException("Connection failed");
        Exception original = aggregate ? new AggregateException(cause) : cause;
        var result = new ApiResponseWrapper<string>(null!, true, null, original);

        Assert.True(result.HasError);
        Assert.Equal(0, result.ResponseCode);
        Assert.Equal("Connection failed", result.ResponseText);
        Assert.Same(original, result.apiException);
    }

    [Fact]
    public void Constructor_NestedAggregate_UnwrapsForDiagnostics()
    {
        var original = new AggregateException(new AggregateException(new InvalidOperationException("Original error")));
        var result = new ApiResponseWrapper<string>(null!, true, null, original);

        Assert.Equal("Original error", result.ResponseText);
        Assert.Same(original, result.apiException);
    }

    [Fact]
    public void Constructor_SchwabExceptionWithResponse_PreservesHttpDetails()
    {
        using var response = new HttpResponseMessage(HttpStatusCode.Unauthorized)
        {
            RequestMessage = new HttpRequestMessage(HttpMethod.Get, "https://example.test/accounts")
        };
        var cause = new SchwabApiException("Access denied") { Response = response };
        var result = new ApiResponseWrapper<string>(null!, true, null, new AggregateException(cause));

        Assert.True(result.HasError);
        Assert.Equal(401, result.ResponseCode);
        Assert.Contains("Access denied", result.ResponseText);
        Assert.Same(response, result.ResponseMessage);
    }

    [Fact]
    public void Constructor_ExplicitHttpResponse_PreservesStatusAndReason()
    {
        using var response = new HttpResponseMessage(HttpStatusCode.ServiceUnavailable) { ReasonPhrase = "Unavailable" };
        var result = new ApiResponseWrapper<string>(null!, false, response);

        Assert.True(result.HasError);
        Assert.Equal(503, result.ResponseCode);
        Assert.Equal("Unavailable", result.ResponseText);
    }

    [Fact]
    public void Constructor_SuccessfulResponse_ReturnsData()
    {
        using var response = new HttpResponseMessage(HttpStatusCode.OK);
        var result = new ApiResponseWrapper<string>("payload", false, response);

        Assert.False(result.HasError);
        Assert.Equal(200, result.ResponseCode);
        Assert.Equal("payload", result.Data);
    }

    [Fact]
    public void Constructor_NoResponseOrException_PreservesErrorFlag()
    {
        var result = new ApiResponseWrapper<string>(null!, true, null);
        Assert.True(result.HasError);
        Assert.Equal(0, result.ResponseCode);
        Assert.Equal(string.Empty, result.ResponseText);
    }
}

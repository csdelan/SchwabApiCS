# NuGet Packages

Packages published from this repository to the local NuGet feed.

<!-- Managed by the nuget-publish skill. The publish script parses and updates the
     tables below - keep their column layout intact. -->

## Packages

| Package ID | Project | Current Version |
| --- | --- | --- |
| SchwabApiCS | SchwabApiCS/SchwabApiCS.csproj | 7.8.0 |

## Version History

| Date | Package | Version | Notes |
| --- | --- | --- | --- |
| 2026-12-26 | SchwabApiCS | 7.8.0 | Get, Post, Delete and the token renewal await the HTTP call instead of holding up the calling thread; parallel calls share one token renewal; every await is ConfigureAwait(false), so the synchronous methods are safe on a UI thread |
| 2026-10-14 | SchwabApiCS | 7.7.0 | ApiResponseWrapper reports a failure with no HTTP response (token refresh refused, transport fault, timeout) as HasError with code 0 and the original message, instead of throwing NullReferenceException or InvalidCastException; SchwabApiException<T> carries the original exception (BlueSkies.Platform#69) |
| 2026-10-02 | SchwabApiCS | 7.6.0 | Model transaction description/settlementDate/activityType and instrument uniformSymbol/quoteSymbol/rootSymbol/cusip plus spec futures fields, so futures fills are no longer dropped by the lenient fallback |
| 2026-09-03 | SchwabApiCS | 7.5.0 | Sanitize replace-order definitions so requested leg quantities are applied; republished: Preserve order-level and leg quantities in sanitized replace payloads and surface HTTP failures; republished: Normalize read-side fund and ETF asset types to EQUITY in replace-order payloads |

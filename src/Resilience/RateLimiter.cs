using System.Threading.RateLimiting;

namespace Wingman.Resilience;

public class RateLimiterHandler : DelegatingHandler
{
    private static readonly TokenBucketRateLimiter _limiter = new(new TokenBucketRateLimiterOptions
    {
        TokenLimit = 10,
        TokensPerPeriod = 10,
        ReplenishmentPeriod = TimeSpan.FromMinutes(1),
        AutoReplenishment = true
    });

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        using var lease = await _limiter.AcquireAsync(1, cancellationToken);
        if (!lease.IsAcquired)
        {
            return new HttpResponseMessage(System.Net.HttpStatusCode.TooManyRequests);
        }
        return await base.SendAsync(request, cancellationToken);
    }
}

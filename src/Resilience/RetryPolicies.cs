using Microsoft.Extensions.DependencyInjection;
using Polly;

namespace Wingman.Resilience;

public static class RetryPolicies
{
    public static void AddWingmanResilience(this IHttpClientBuilder builder)
    {
        builder.AddResilienceHandler("openai", b =>
        {
            b.AddRetry(new Polly.Retry.RetryStrategyOptions<HttpResponseMessage>
            {
                MaxRetryAttempts = 4,
                Delay = TimeSpan.FromSeconds(1),
                BackoffType = DelayBackoffType.Exponential
            });

            b.AddCircuitBreaker(new Polly.CircuitBreaker.CircuitBreakerStrategyOptions<HttpResponseMessage>
            {
                FailureRatio = 1.0,
                MinimumThroughput = 5,
                BreakDuration = TimeSpan.FromSeconds(60)
            });
        });
    }
}

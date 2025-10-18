using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Options;
using RateLimitNet.WebAPI.Models;
using RateLimitNet.WebAPI.Services;
using System.Threading.RateLimiting;

namespace RateLimitNet.WebAPI.Extensions;

public static class RateLimitingExtensions
{
    public const string FixedPolicy = "fixed";
    public const string SlidingPolicy = "sliding";
    public const string TokenPolicy = "token-per-plan";
    public const string ConcurrencyPolicy = "concurrency";

    public static IServiceCollection AddForwardingAndRateLimits(this IServiceCollection services, IConfiguration config)
    {
        services.Configure<ForwardedHeadersOptions>(opts =>
        {
            opts.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        });

        services.Configure<RateLimitPlansOptions>(config.GetSection("RateLimitPlans"));

        services.AddSingleton<IApiKeyPlanStore, ApiKeyPlanStore>();

        // RateLimiter
        services.AddRateLimiter(options =>
        {
            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(ctx =>
            {
                var key = GetPartitionKey(ctx);
                return RateLimitPartition.GetFixedWindowLimiter(
                    partitionKey: $"global:{key}",
                    factory: _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = 100,
                        Window = TimeSpan.FromMinutes(1),
                        QueueLimit = 0,
                        QueueProcessingOrder = QueueProcessingOrder.OldestFirst
                    });
            });

            options.OnRejected = async (context, token) =>
            {
                context.HttpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;

                if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
                {
                    context.HttpContext.Response.Headers.RetryAfter = ((int)retryAfter.TotalSeconds).ToString();
                }

                var problem = new
                {
                    type = "https://httpstatuses.com/429",
                    title = "Too Many Requests",
                    status = 429,
                    detail = "Rate limit exceeded. Please retry later.",
                    traceId = context.HttpContext.TraceIdentifier
                };
                await context.HttpContext.Response.WriteAsJsonAsync(problem, token);
            };

            options.AddPolicy(FixedPolicy, ctx =>
                RateLimitPartition.GetFixedWindowLimiter(
                    partitionKey: $"login:{GetPartitionKey(ctx)}",
                    factory: _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = 5,
                        Window = TimeSpan.FromMinutes(1),
                        QueueLimit = 0,
                        QueueProcessingOrder = QueueProcessingOrder.OldestFirst
                    }));

            options.AddPolicy(SlidingPolicy, ctx =>
                RateLimitPartition.GetSlidingWindowLimiter(
                    partitionKey: $"sliding:{GetPartitionKey(ctx)}",
                    factory: _ => new SlidingWindowRateLimiterOptions
                    {
                        PermitLimit = 60,
                        Window = TimeSpan.FromMinutes(1),
                        SegmentsPerWindow = 6,
                        QueueLimit = 0,
                        QueueProcessingOrder = QueueProcessingOrder.OldestFirst
                    }));

            options.AddPolicy(TokenPolicy, ctx =>
            {
                var (planName, plan) = ResolvePlan(ctx);
                var key = GetPartitionKey(ctx);
                return RateLimitPartition.GetTokenBucketLimiter(
                    partitionKey: $"token:{planName}:{key}",
                    factory: _ => new TokenBucketRateLimiterOptions
                    {
                        TokenLimit = plan.TokenLimit,
                        TokensPerPeriod = plan.TokensPerPeriod,
                        ReplenishmentPeriod = TimeSpan.FromSeconds(plan.ReplenishmentSeconds),
                        AutoReplenishment = true,
                        QueueLimit = 0,
                        QueueProcessingOrder = QueueProcessingOrder.OldestFirst
                    });
            });

            options.AddPolicy(ConcurrencyPolicy, ctx =>
                RateLimitPartition.GetConcurrencyLimiter(
                    partitionKey: $"concurrency:{GetPartitionKey(ctx)}",
                    factory: _ => new ConcurrencyLimiterOptions
                    {
                        PermitLimit = 10,
                        QueueLimit = 50,
                        QueueProcessingOrder = QueueProcessingOrder.OldestFirst
                    }));
        });

        return services;
    }

    // Helpers

    private static string GetPartitionKey(HttpContext ctx)
    {
        if (ctx.Request.Headers.TryGetValue("X-Api-Key", out var apiKey) && !string.IsNullOrWhiteSpace(apiKey))
            return $"api:{apiKey.ToString()}";

        var ip = ctx.Connection.RemoteIpAddress;
        if (ip is null) return "ip:unknown";
        var ip4 = ip.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6 ? ip.MapToIPv4() : ip;
        return $"ip:{ip4}";
    }

    private static (string planName, RateLimitPlan plan) ResolvePlan(HttpContext ctx)
    {
        var store = ctx.RequestServices.GetRequiredService<IApiKeyPlanStore>();
        var opts = ctx.RequestServices.GetRequiredService<IOptions<RateLimitPlansOptions>>();
        var key = ctx.Request.Headers.TryGetValue("X-Api-Key", out var apiKey) ? apiKey.ToString() : null;
        var planName = store.ResolvePlanByApiKey(key) ?? "Bronze";

        if (!opts.Value.Plans.TryGetValue(planName, out var plan))
            plan = new RateLimitPlan { TokenLimit = 20, TokensPerPeriod = 20, ReplenishmentSeconds = 60 };

        return (planName, plan);
    }
}

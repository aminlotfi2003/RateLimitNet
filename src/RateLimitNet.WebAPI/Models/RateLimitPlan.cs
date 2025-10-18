namespace RateLimitNet.WebAPI.Models;

public sealed class RateLimitPlan
{
    // For Token Bucket
    public int TokenLimit { get; set; }
    public int TokensPerPeriod { get; set; }
    public int ReplenishmentSeconds { get; set; }
}

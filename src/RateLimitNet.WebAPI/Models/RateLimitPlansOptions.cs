namespace RateLimitNet.WebAPI.Models;

public sealed class RateLimitPlansOptions
{
    public Dictionary<string, RateLimitPlan> Plans { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

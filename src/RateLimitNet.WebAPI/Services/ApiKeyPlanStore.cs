namespace RateLimitNet.WebAPI.Services;

public sealed class ApiKeyPlanStore : IApiKeyPlanStore
{
    private readonly Dictionary<string, string> _map = new(StringComparer.Ordinal)
    {
        ["demo-bronze"] = "Bronze",
        ["demo-silver"] = "Silver",
        ["demo-gold"] = "Gold"
    };

    public string? ResolvePlanByApiKey(string? apiKey)
        => string.IsNullOrWhiteSpace(apiKey) ? null :
           _map.TryGetValue(apiKey, out var plan) ? plan : null;
}

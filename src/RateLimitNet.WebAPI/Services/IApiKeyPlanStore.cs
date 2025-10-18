namespace RateLimitNet.WebAPI.Services;

public interface IApiKeyPlanStore
{
    string? ResolvePlanByApiKey(string? apiKey);
}

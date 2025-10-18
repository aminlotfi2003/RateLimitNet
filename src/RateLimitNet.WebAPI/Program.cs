using RateLimitNet.WebAPI.Extensions;
using RateLimitNet.WebAPI.Models;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.

builder.Services.AddControllers();
// Learn more about configuring Swagger/OpenAPI at https://aka.ms/aspnetcore/swashbuckle
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
builder.Services.AddForwardingAndRateLimits(builder.Configuration);
var app = builder.Build();
app.UseForwardedHeaders();
// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}
app.MapGet("/", () => Results.Ok(new { service = "RateLimitNet.Sample", ok = true }));

app.MapGet("/weather", () =>
{
    var data = Enumerable.Range(1, 5).Select(i => new
    {
        Day = i,
        TempC = Random.Shared.Next(-10, 40)
    });
    return Results.Ok(data);
})
.RequireRateLimiting(RateLimitingExtensions.SlidingPolicy);

app.MapGet("/search", (string? q) =>
{
    var results = new[] { "alpha", "bravo", "charlie" }
        .Where(x => string.IsNullOrWhiteSpace(q) || x.Contains(q!, StringComparison.OrdinalIgnoreCase))
        .ToArray();
    return Results.Ok(new { q, count = results.Length, results });
})
.RequireRateLimiting(RateLimitingExtensions.TokenPolicy);

app.MapPost("/auth/login", (LoginDto dto) =>
{
    var ok = !string.IsNullOrWhiteSpace(dto.Username) && !string.IsNullOrWhiteSpace(dto.Password);
    return ok ? Results.Ok(new { token = "fake-jwt", user = dto.Username }) : Results.Unauthorized();
})
.RequireRateLimiting(RateLimitingExtensions.FixedPolicy);

app.MapGet("/admin/report", () =>
{
    Thread.Sleep(250);
    return Results.Ok(new { generatedAt = DateTimeOffset.UtcNow });
})
.RequireRateLimiting(RateLimitingExtensions.ConcurrencyPolicy);

app.UseHttpsRedirection();

app.UseAuthorization();

app.MapControllers();

app.Run();

using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace NorthwindProy.Services;

public enum TurnstileValidationResult
{
    Invalid,
    Valid,
    Unavailable
}

public sealed class TurnstileService(HttpClient httpClient, IConfiguration configuration)
{
    private const string SiteverifyUrl = "https://challenges.cloudflare.com/turnstile/v0/siteverify";
    private readonly string _secretKey = configuration["Turnstile:SecretKey"]?.Trim() ?? "";
    private readonly HashSet<string> _allowedHostnames = (configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [])
        .Select(origin => Uri.TryCreate(origin, UriKind.Absolute, out var uri) ? uri.Host : "")
        .Where(host => !string.IsNullOrWhiteSpace(host))
        .ToHashSet(StringComparer.OrdinalIgnoreCase);

    public async Task<TurnstileValidationResult> ValidateAsync(string token, string? remoteIp, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(_secretKey))
            return TurnstileValidationResult.Unavailable;
        if (string.IsNullOrWhiteSpace(token) || token.Length > 2048)
            return TurnstileValidationResult.Invalid;

        var fields = new Dictionary<string, string>
        {
            ["secret"] = _secretKey,
            ["response"] = token,
            ["idempotency_key"] = Guid.NewGuid().ToString("D")
        };
        if (!string.IsNullOrWhiteSpace(remoteIp))
            fields["remoteip"] = remoteIp;

        try
        {
            using var response = await httpClient.PostAsync(
                SiteverifyUrl,
                new FormUrlEncodedContent(fields),
                cancellationToken);
            if (!response.IsSuccessStatusCode)
                return TurnstileValidationResult.Unavailable;

            var result = await response.Content.ReadFromJsonAsync<SiteverifyResponse>(cancellationToken: cancellationToken);
            if (result is null)
                return TurnstileValidationResult.Unavailable;
            if (!result.Success)
                return TurnstileValidationResult.Invalid;

            var hostnameAllowed = _allowedHostnames.Count == 0 || _allowedHostnames.Contains(result.Hostname ?? "");
            return result.Action == "login" && hostnameAllowed
                ? TurnstileValidationResult.Valid
                : TurnstileValidationResult.Invalid;
        }
        catch (JsonException)
        {
            return TurnstileValidationResult.Unavailable;
        }
        catch (HttpRequestException)
        {
            return TurnstileValidationResult.Unavailable;
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return TurnstileValidationResult.Unavailable;
        }
    }

    private sealed class SiteverifyResponse
    {
        [JsonPropertyName("success")]
        public bool Success { get; init; }

        [JsonPropertyName("action")]
        public string? Action { get; init; }

        [JsonPropertyName("hostname")]
        public string? Hostname { get; init; }
    }
}
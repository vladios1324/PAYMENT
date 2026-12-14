using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using PaymentModule.Client.Models;

namespace PaymentModule.Client.Contexts;

public static class ApiContext
{
    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public static string BaseUrl { get; private set; } = "https://localhost:7215";
    public static AuthModel? CurrentUser { get; set; }
    public static HttpClient Client { get; private set; } = CreateClient(BaseUrl);

    private static HttpClient CreateClient(string url)
    {
        var handler = new HttpClientHandler
        {
            ServerCertificateCustomValidationCallback = HttpClientHandler.DangerousAcceptAnyServerCertificateValidator
        };
        return new HttpClient(handler)
        {
            BaseAddress = new Uri(url.TrimEnd('/') + "/")
        };
    }

    public static void SetBaseUrl(string url)
    {
        BaseUrl = url.Trim().TrimEnd('/');
        Client = CreateClient(BaseUrl);
        if (CurrentUser != null && !string.IsNullOrWhiteSpace(CurrentUser.Token))
            Client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", CurrentUser.Token);
    }

    public static void SetToken(string? token)
    {
        Client.DefaultRequestHeaders.Authorization = string.IsNullOrWhiteSpace(token)
            ? null
            : new AuthenticationHeaderValue("Bearer", token);
    }

    public static async Task<string> ReadErrorAsync(HttpResponseMessage response)
    {
        var text = await response.Content.ReadAsStringAsync();
        return string.IsNullOrWhiteSpace(text) ? $"Ошибка HTTP {(int)response.StatusCode}" : text.Trim('"');
    }
}

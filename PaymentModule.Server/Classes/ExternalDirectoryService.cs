using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace PaymentModule.Server.Classes;

public class ExternalDirectoryService
{
    private readonly IConfiguration _config;
    private readonly IHttpClientFactory _httpFactory;
    private readonly SemaphoreSlim _lock = new(1, 1);

    private Dictionary<string, string> _cache = new(StringComparer.OrdinalIgnoreCase);
    private DateTime _cacheExpiresAt = DateTime.MinValue;

    public ExternalDirectoryService(IConfiguration config, IHttpClientFactory httpFactory)
    {
        _config = config;
        _httpFactory = httpFactory;
    }

    public async Task<Dictionary<string, string>> GetEmployeeNamesAsync(bool forceRefresh = false)
    {
        if (!forceRefresh && DateTime.UtcNow < _cacheExpiresAt && _cache.Count > 0)
            return _cache;

        await _lock.WaitAsync();
        try
        {
            if (!forceRefresh && DateTime.UtcNow < _cacheExpiresAt && _cache.Count > 0)
                return _cache;

            var fresh = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            if (_config.GetValue<bool>("ExternalAuth:UseMockMode"))
            {
                fresh["empl_1"] = "Иванов Иван Иванович";
                fresh["empl_10"] = "Петрова Мария Сергеевна";
            }
            else
            {
                var client = _httpFactory.CreateClient("ExternalAuth");
                var token = await GetExternalTokenAsync(client);
                if (!string.IsNullOrWhiteSpace(token))
                {
                    var endpoint = _config["ExternalAuth:EmployeesByPositionEndpoint"]
                                   ?? "/api/integration/employees/by-position";

                    foreach (var position in new[] { "Администратор", "Бухгалтер" })
                    {
                        try
                        {
                            var url = $"{endpoint}?position={Uri.EscapeDataString(position)}";
                            using var req = new HttpRequestMessage(HttpMethod.Get, url);
                            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

                            var resp = await client.SendAsync(req);
                            if (!resp.IsSuccessStatusCode) continue;

                            using var doc = await JsonDocument.ParseAsync(await resp.Content.ReadAsStreamAsync());
                            if (doc.RootElement.ValueKind != JsonValueKind.Array) continue;

                            foreach (var el in doc.RootElement.EnumerateArray())
                            {
                                var rawId = ReadField(el, "employeeId", "employee_id", "userId", "id");
                                var fullName = ReadField(el, "fullName", "full_name");
                                if (string.IsNullOrWhiteSpace(rawId) || string.IsNullOrWhiteSpace(fullName))
                                    continue;

                                var idUser = rawId.StartsWith("empl_", StringComparison.OrdinalIgnoreCase)
                                    ? rawId
                                    : $"empl_{rawId}";

                                fresh[idUser] = fullName;
                            }
                        }
                        catch (HttpRequestException)
                        {
                        }
                    }
                }
            }

            if (fresh.Count > 0)
            {
                _cache = fresh;
                _cacheExpiresAt = DateTime.UtcNow.AddMinutes(5);
            }

            return _cache;
        }
        finally
        {
            _lock.Release();
        }
    }

    private async Task<string?> GetExternalTokenAsync(HttpClient client)
    {
        var tokenEndpoint = _config["ExternalAuth:TokenEndpoint"] ?? "/api/auth/organization/login";
        var login = _config["ExternalAuth:ServiceLogin"];
        var password = _config["ExternalAuth:ServicePassword"];

        try
        {
            var response = await client.PostAsJsonAsync(tokenEndpoint, new { login, password });
            if (!response.IsSuccessStatusCode) return null;

            using var doc = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
            return ReadField(doc.RootElement, "token", "accessToken", "access_token", "jwt");
        }
        catch (HttpRequestException)
        {
            return null;
        }
    }

    private static string? ReadField(JsonElement element, params string[] names)
    {
        foreach (var name in names)
        {
            if (element.TryGetProperty(name, out var prop) && prop.ValueKind != JsonValueKind.Null)
                return prop.ValueKind == JsonValueKind.String ? prop.GetString() : prop.ToString();
        }
        return null;
    }
}
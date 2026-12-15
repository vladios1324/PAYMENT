using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace PaymentModule.Server.Classes;

public record ExternalPersonInfo(string IdUser, string RoleCode, string? FullName, string? GroupName = null);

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

    public async Task<Dictionary<string, string>> GetAllNamesAsync(bool forceRefresh = false)
    {
        if (!forceRefresh && DateTime.UtcNow < _cacheExpiresAt && _cache.Count > 0)
            return _cache;

        await _lock.WaitAsync();
        try
        {
            if (!forceRefresh && DateTime.UtcNow < _cacheExpiresAt && _cache.Count > 0)
                return _cache;

            var fresh = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            var employees = await FetchEmployeesAsync();
            foreach (var emp in employees)
            {
                if (!string.IsNullOrWhiteSpace(emp.FullName))
                    fresh[emp.IdUser] = emp.FullName;
            }

            var students = await FetchDormitoryStudentsAsync();
            foreach (var st in students)
            {
                if (!string.IsNullOrWhiteSpace(st.FullName))
                    fresh[st.IdUser] = st.FullName;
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

    public async Task<List<ExternalPersonInfo>> FetchEmployeesAsync()
    {
        var list = new List<ExternalPersonInfo>();

        if (_config.GetValue<bool>("ExternalAuth:UseMockMode"))
        {
            list.Add(new ExternalPersonInfo("empl_1", "admin", "Иванов Иван Иванович"));
            list.Add(new ExternalPersonInfo("empl_10", "accountant", "Петрова Мария Сергеевна"));
            return list;
        }

        var client = _httpFactory.CreateClient("ExternalAuth");
        var token = await GetEmployeeApiTokenAsync(client);
        if (string.IsNullOrWhiteSpace(token))
            return list;

        var endpoint = _config["ExternalAuth:EmployeesByPositionEndpoint"]
                       ?? "/api/integration/employees/by-position";

        var positionToRole = new Dictionary<string, string>
        {
            ["Администратор"] = "admin",
            ["Бухгалтер"] = "accountant"
        };

        foreach (var (position, roleCode) in positionToRole)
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
                    if (string.IsNullOrWhiteSpace(rawId)) continue;

                    var idUser = rawId.StartsWith("empl_", StringComparison.OrdinalIgnoreCase)
                        ? rawId
                        : $"empl_{rawId}";

                    var fullName = ReadField(el, "fullName", "full_name");
                    list.Add(new ExternalPersonInfo(idUser, roleCode, fullName));
                }
            }
            catch (HttpRequestException)
            {
            }
        }

        return list;
    }

    public async Task<List<ExternalPersonInfo>> FetchDormitoryStudentsAsync()
    {
        var list = new List<ExternalPersonInfo>();

        if (_config.GetValue<bool>("StudentsApi:UseMockMode"))
        {
            list.Add(new ExternalPersonInfo("stud_101", "student", "Смирнов Алексей Дмитриевич", "ИС-23-1"));
            list.Add(new ExternalPersonInfo("stud_102", "student", "Кузнецова Дарья Андреевна", "ИС-23-2"));
            return list;
        }

        var client = _httpFactory.CreateClient("StudentsApi");
        var token = await GetStudentsApiTokenAsync(client);
        if (string.IsNullOrWhiteSpace(token))
            return list;

        var endpoint = _config["StudentsApi:DormitoryStudentsEndpoint"] ?? "/api/Students/dormitory";

        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, endpoint);
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

            var resp = await client.SendAsync(req);
            if (!resp.IsSuccessStatusCode)
                return list;

            using var doc = await JsonDocument.ParseAsync(await resp.Content.ReadAsStreamAsync());
            if (doc.RootElement.ValueKind != JsonValueKind.Array)
                return list;

            foreach (var el in doc.RootElement.EnumerateArray())
            {
                var rawId = ReadField(el, "id", "studentId", "userId");
                if (string.IsNullOrWhiteSpace(rawId)) continue;

                var idUser = rawId.StartsWith("stud_", StringComparison.OrdinalIgnoreCase)
                    ? rawId
                    : $"stud_{rawId}";

                var fullName = ReadField(el, "fullName", "full_name");
                var groupName = ReadField(el, "groupName", "group_name");
                list.Add(new ExternalPersonInfo(idUser, "student", fullName, groupName));
            }
        }
        catch (HttpRequestException)
        {
        }

        return list;
    }

    private async Task<string?> GetEmployeeApiTokenAsync(HttpClient client)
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

    private async Task<string?> GetStudentsApiTokenAsync(HttpClient client)
    {
        var tokenEndpoint = _config["StudentsApi:TokenEndpoint"] ?? "/api/Auth/token";
        var email = _config["StudentsApi:ServiceEmail"];
        var password = _config["StudentsApi:ServicePassword"];

        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
            return null;

        try
        {
            var response = await client.PostAsJsonAsync(tokenEndpoint, new { email, password });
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
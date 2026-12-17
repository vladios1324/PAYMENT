using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace PaymentModule.Server.Classes;

public record ExternalPersonInfo(
    string IdUser,
    string RoleCode,
    string? FullName,
    string? GroupName = null,
    string? Email = null,
    string? Phone = null);

public class ExternalDirectoryService
{
    private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(20);
    private static readonly TimeSpan FailureCooldown = TimeSpan.FromMinutes(1);

    private readonly IConfiguration _config;
    private readonly IHttpClientFactory _httpFactory;
    private readonly SemaphoreSlim _employeesLock = new(1, 1);
    private readonly SemaphoreSlim _studentsLock = new(1, 1);

    private Dictionary<string, string> _employeeNamesCache = new(StringComparer.OrdinalIgnoreCase);
    private Dictionary<string, ExternalPersonInfo> _studentsCache = new(StringComparer.OrdinalIgnoreCase);

    private DateTime _employeesExpiresAt = DateTime.MinValue;
    private DateTime _studentsExpiresAt = DateTime.MinValue;

    public ExternalDirectoryService(IConfiguration config, IHttpClientFactory httpFactory)
    {
        _config = config;
        _httpFactory = httpFactory;
    }

    public async Task WarmUpAsync()
    {
        try
        {
            await Task.WhenAll(
                EnsureEmployeesLoadedAsync(forceRefresh: false),
                EnsureStudentsLoadedAsync(forceRefresh: false));
        }
        catch
        {
            // Фоновый прогрев не должен ронять сервер
        }
    }

    public async Task<Dictionary<string, string>> GetAllNamesAsync(bool forceRefresh = false)
    {
        await Task.WhenAll(
            EnsureEmployeesLoadedAsync(forceRefresh),
            EnsureStudentsLoadedAsync(forceRefresh));

        var combined = new Dictionary<string, string>(_employeeNamesCache, StringComparer.OrdinalIgnoreCase);
        foreach (var (id, st) in _studentsCache)
        {
            if (!string.IsNullOrWhiteSpace(st.FullName))
                combined[id] = st.FullName;
        }
        return combined;
    }

    public async Task<Dictionary<string, ExternalPersonInfo>> GetDormitoryStudentsMapAsync(bool forceRefresh = false)
    {
        await EnsureStudentsLoadedAsync(forceRefresh);
        return _studentsCache;
    }

    private async Task EnsureEmployeesLoadedAsync(bool forceRefresh)
    {
        if (!forceRefresh && DateTime.UtcNow < _employeesExpiresAt)
            return;

        await _employeesLock.WaitAsync();
        try
        {
            if (!forceRefresh && DateTime.UtcNow < _employeesExpiresAt)
                return;

            var employees = await FetchEmployeesAsync();
            if (employees.Count > 0)
            {
                var fresh = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var emp in employees)
                {
                    if (!string.IsNullOrWhiteSpace(emp.FullName))
                        fresh[emp.IdUser] = emp.FullName;
                }
                _employeeNamesCache = fresh;
                _employeesExpiresAt = DateTime.UtcNow.Add(CacheDuration);
            }
            else
            {
                _employeesExpiresAt = DateTime.UtcNow.Add(FailureCooldown);
            }
        }
        finally
        {
            _employeesLock.Release();
        }
    }

    private async Task EnsureStudentsLoadedAsync(bool forceRefresh)
    {
        if (!forceRefresh && DateTime.UtcNow < _studentsExpiresAt)
            return;

        await _studentsLock.WaitAsync();
        try
        {
            if (!forceRefresh && DateTime.UtcNow < _studentsExpiresAt)
                return;

            var students = await FetchDormitoryStudentsAsync();
            if (students.Count > 0)
            {
                var fresh = new Dictionary<string, ExternalPersonInfo>(StringComparer.OrdinalIgnoreCase);
                foreach (var st in students)
                    fresh[st.IdUser] = st;

                _studentsCache = fresh;
                _studentsExpiresAt = DateTime.UtcNow.Add(CacheDuration);
            }
            else
            {
                _studentsExpiresAt = DateTime.UtcNow.Add(FailureCooldown);
            }
        }
        finally
        {
            _studentsLock.Release();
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

        var tasks = positionToRole.Select(kv => FetchEmployeesByPositionAsync(client, endpoint, token, kv.Key, kv.Value));
        var results = await Task.WhenAll(tasks);

        foreach (var batch in results)
            list.AddRange(batch);

        return list;
    }

    private static async Task<List<ExternalPersonInfo>> FetchEmployeesByPositionAsync(
        HttpClient client,
        string endpoint,
        string token,
        string position,
        string roleCode)
    {
        var result = new List<ExternalPersonInfo>();
        try
        {
            var url = $"{endpoint}?position={Uri.EscapeDataString(position)}";
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

            var resp = await client.SendAsync(req);
            if (!resp.IsSuccessStatusCode) return result;

            using var doc = await JsonDocument.ParseAsync(await resp.Content.ReadAsStreamAsync());
            if (doc.RootElement.ValueKind != JsonValueKind.Array) return result;

            foreach (var el in doc.RootElement.EnumerateArray())
            {
                var rawId = ReadField(el, "employeeId", "employee_id", "userId", "id");
                if (string.IsNullOrWhiteSpace(rawId)) continue;

                var idUser = rawId.StartsWith("empl_", StringComparison.OrdinalIgnoreCase)
                    ? rawId
                    : $"empl_{rawId}";

                var fullName = ReadField(el, "fullName", "full_name");
                result.Add(new ExternalPersonInfo(idUser, roleCode, fullName));
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
        }
        return result;
    }

    public async Task<List<ExternalPersonInfo>> FetchDormitoryStudentsAsync()
    {
        var list = new List<ExternalPersonInfo>();

        if (_config.GetValue<bool>("StudentsApi:UseMockMode"))
        {
            list.Add(new ExternalPersonInfo("stud_101", "student", "Смирнов Алексей Дмитриевич", "ИС-23-1", "smirnov@mail.ru", "+7 900 111-22-33"));
            list.Add(new ExternalPersonInfo("stud_102", "student", "Кузнецова Дарья Андреевна", "ИС-23-2", "kuznetsova@mail.ru", "+7 900 444-55-66"));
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
                var email = ReadField(el, "email");
                var phone = ReadField(el, "phone");
                list.Add(new ExternalPersonInfo(idUser, "student", fullName, groupName, email, phone));
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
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
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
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
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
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
using System.Diagnostics;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PaymentModule.Server.Classes;
using PaymentModule.Server.Models;

namespace PaymentModule.Server.Controllers;

[ApiController]
[Route("api/[controller]")]
public class AuthController : ControllerBase
{
    private readonly DatabaseManager _db;
    private readonly JwtToken _jwt;
    private readonly IConfiguration _config;
    private readonly IHttpClientFactory _httpFactory;
    private readonly ExternalDirectoryService _directory;

    public AuthController(
        DatabaseManager db,
        JwtToken jwt,
        IConfiguration config,
        IHttpClientFactory httpFactory,
        ExternalDirectoryService directory)
    {
        _db = db;
        _jwt = jwt;
        _config = config;
        _httpFactory = httpFactory;
        _directory = directory;
    }

    /// <summary>
    /// Метод для аутентификации сотрудников и студентов, проживающих в общежитии
    /// </summary>
    /// <param name="dto">Почта (логин) и пароль пользователя</param>
    /// <returns>JWT токен или код ошибки</returns>
    [HttpPost("login")]
    [AllowAnonymous]
    public async Task<IActionResult> Login(LoginDto dto)
    {
        string? externalUserId = null;
        string? fullName = null;
        string? position = null;
        string? detectedRoleCode = null;

        if (_config.GetValue<bool>("ExternalAuth:UseMockMode"))
        {
            externalUserId = dto.Login;
            var names = await _directory.GetAllNamesAsync();
            names.TryGetValue(externalUserId, out fullName);
        }
        else
        {
            var empResult = await TryLoginEmployeeAsync(dto.Login, dto.Password);
            if (empResult.Success)
            {
                externalUserId = empResult.IdUser;
                fullName = empResult.FullName;
                position = empResult.Position;
                detectedRoleCode = position?.Trim().ToLower() switch
                {
                    "администратор" => "admin",
                    "бухгалтер" => "accountant",
                    _ => null
                };

                if (detectedRoleCode is null)
                {
                    Trace.WriteLine($"[{DateTime.Now:dd.MM.yyyy HH:mm:ss}] Отказ во входе ({dto.Login}): нет доступа для должности «{position}»");
                    return StatusCode(StatusCodes.Status403Forbidden, $"Нет доступа для должности «{position}».");
                }
            }
            else
            {
                var studResult = await TryLoginStudentAsync(dto.Login, dto.Password);
                if (studResult.ForbiddenMessage != null)
                {
                    Trace.WriteLine($"[{DateTime.Now:dd.MM.yyyy HH:mm:ss}] Отказ во входе ({dto.Login}): {studResult.ForbiddenMessage}");
                    return StatusCode(StatusCodes.Status403Forbidden, studResult.ForbiddenMessage);
                }

                if (studResult.Success)
                {
                    externalUserId = studResult.IdUser;
                    fullName = studResult.FullName;
                    position = "Студент";
                    detectedRoleCode = "student";
                }
                else if (empResult.ServiceUnavailable && studResult.ServiceUnavailable)
                {
                    Trace.WriteLine($"[{DateTime.Now:dd.MM.yyyy HH:mm:ss}] Ошибка входа ({dto.Login}): внешние сервисы недоступны");
                    return StatusCode(StatusCodes.Status503ServiceUnavailable, "Внешние сервисы авторизации недоступны.");
                }
                else
                {
                    Trace.WriteLine($"[{DateTime.Now:dd.MM.yyyy HH:mm:ss}] Неудачный вход ({dto.Login}): неверный логин или пароль");
                    return Unauthorized("Неверный логин или пароль.");
                }
            }
        }

        var user = await _db.Users.Include(u => u.Role).FirstOrDefaultAsync(u => u.IdUser == externalUserId);

        if (user is null)
        {
            if (detectedRoleCode is null)
                return Unauthorized("Пользователь не найден в системе.");

            var role = await _db.Roles.FirstOrDefaultAsync(r => r.Code.ToLower() == detectedRoleCode);
            if (role is null)
                return StatusCode(StatusCodes.Status500InternalServerError, $"Роль '{detectedRoleCode}' не найдена в БД.");

            uint? residentId = null;
            if (detectedRoleCode == "student")
            {
                var defaultTariffId = _config.GetValue<uint>("StudentsApi:DefaultTariffId", 1);
                var resident = new Resident
                {
                    TariffId = defaultTariffId,
                    SyncedAt = DateTime.Now
                };
                _db.Residents.Add(resident);
                await _db.SaveChangesAsync();
                residentId = resident.Id;
            }

            user = new User
            {
                IdUser = externalUserId!,
                RoleId = role.Id,
                Role = role,
                ResidentId = residentId,
                IsActive = true
            };

            _db.Users.Add(user);
            await _db.SaveChangesAsync();
            Trace.WriteLine($"[{DateTime.Now:dd.MM.yyyy HH:mm:ss}] Автосоздание пользователя: {user.IdUser} (роль: {role.Code}, жилец: {residentId?.ToString() ?? "нет"})");
        }
        else if (user.IsActive != true)
        {
            Trace.WriteLine($"[{DateTime.Now:dd.MM.yyyy HH:mm:ss}] Отказ во входе ({user.IdUser}): пользователь отключен");
            return StatusCode(StatusCodes.Status403Forbidden, "Пользователь отключен.");
        }

        var (token, expiresAt) = _jwt.Generate(user, fullName, position);
        Trace.WriteLine($"[{DateTime.Now:dd.MM.yyyy HH:mm:ss}] Успешный вход: {user.IdUser} ({fullName ?? "без ФИО"}, {user.Role.Code})");
        return Ok(new AuthResponseDto(token, expiresAt, user.IdUser, user.Role.Code, user.ResidentId, fullName, position));
    }

    /// <summary>
    /// Метод для получения данных текущего авторизованного пользователя
    /// </summary>
    /// <returns>Информация о пользователе из JWT токена</returns>
    [HttpGet("me")]
    [Authorize]
    public IActionResult Me()
    {
        return Ok(new
        {
            IdUser = User.FindFirstValue(ClaimTypes.NameIdentifier),
            Role = User.FindFirstValue(ClaimTypes.Role),
            ResidentId = User.FindFirstValue("resident_id"),
            FullName = User.FindFirstValue("full_name"),
            Position = User.FindFirstValue("position")
        });
    }

    private async Task<(bool Success, bool ServiceUnavailable, string? IdUser, string? FullName, string? Position)> TryLoginEmployeeAsync(string login, string password)
    {
        var client = _httpFactory.CreateClient("ExternalAuth");
        var endpoint = _config["ExternalAuth:LoginEndpoint"] ?? "/api/integration/employee";
        try
        {
            var response = await client.PostAsJsonAsync(endpoint, new { login, password });
            if (!response.IsSuccessStatusCode)
                return (false, false, null, null, null);

            using var doc = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
            var rawId = ReadField(doc.RootElement, "employeeId", "employee_id", "userId", "id");
            if (string.IsNullOrWhiteSpace(rawId))
                return (false, false, null, null, null);

            var idUser = rawId.StartsWith("empl_", StringComparison.OrdinalIgnoreCase) ? rawId : $"empl_{rawId}";
            var fullName = ReadField(doc.RootElement, "fullName", "full_name");
            var position = ReadField(doc.RootElement, "position");
            return (true, false, idUser, fullName, position);
        }
        catch (HttpRequestException)
        {
            return (false, true, null, null, null);
        }
    }

    private async Task<(bool Success, bool ServiceUnavailable, string? ForbiddenMessage, string? IdUser, string? FullName)> TryLoginStudentAsync(string email, string password)
    {
        var client = _httpFactory.CreateClient("StudentsApi");
        var endpoint = _config["StudentsApi:VerifyDormitoryEndpoint"] ?? "/api/Students/verify-dormitory";
        try
        {
            var response = await client.PostAsJsonAsync(endpoint, new { email, password });
            if (!response.IsSuccessStatusCode)
                return (false, false, null, null, null);

            using var doc = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
            var rawId = ReadField(doc.RootElement, "id", "studentId");
            if (string.IsNullOrWhiteSpace(rawId))
                return (false, false, null, null, null);

            var livesInDorm = doc.RootElement.TryGetProperty("livesInDormitory", out var prop) &&
                              prop.ValueKind == JsonValueKind.True;

            if (!livesInDorm)
                return (false, false, "Студент не проживает в общежитии.", null, null);

            var idUser = rawId.StartsWith("stud_", StringComparison.OrdinalIgnoreCase) ? rawId : $"stud_{rawId}";
            var fullName = ReadField(doc.RootElement, "fullName", "full_name");
            return (true, false, null, idUser, fullName);
        }
        catch (HttpRequestException)
        {
            return (false, true, null, null, null);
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
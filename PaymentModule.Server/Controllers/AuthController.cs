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
    /// Метод для аутентификации пользователя
    /// </summary>
    /// <param name="dto">Логин и пароль пользователя</param>
    /// <returns>JWT токен или код ошибки</returns>
    [HttpPost("login")]
    [AllowAnonymous]
    public async Task<IActionResult> Login(LoginDto dto)
    {
        string? externalUserId;
        string? fullName = null;
        string? position = null;

        if (_config.GetValue<bool>("ExternalAuth:UseMockMode"))
        {
            externalUserId = dto.Login;
            var names = await _directory.GetEmployeeNamesAsync();
            names.TryGetValue(externalUserId, out fullName);
        }
        else
        {
            var client = _httpFactory.CreateClient("ExternalAuth");
            var endpoint = _config["ExternalAuth:LoginEndpoint"] ?? "/api/integration/employee";
            HttpResponseMessage response;
            try
            {
                response = await client.PostAsJsonAsync(endpoint, new { login = dto.Login, password = dto.Password });
            }
            catch (HttpRequestException)
            {
                return StatusCode(StatusCodes.Status503ServiceUnavailable, "Внешний сервис авторизации недоступен.");
            }

            if (!response.IsSuccessStatusCode)
                return Unauthorized("Неверный логин или пароль.");

            using var doc = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
            var rawId = ReadField(doc.RootElement, "employeeId", "employee_id", "userId", "id");
            if (string.IsNullOrWhiteSpace(rawId))
                return StatusCode(StatusCodes.Status502BadGateway, "Внешний API не вернул идентификатор.");

            externalUserId = rawId.StartsWith("empl_", StringComparison.OrdinalIgnoreCase) ? rawId : $"empl_{rawId}";
            fullName = ReadField(doc.RootElement, "fullName", "full_name");
            position = ReadField(doc.RootElement, "position");
        }

        var user = await _db.Users.Include(u => u.Role).FirstOrDefaultAsync(u => u.IdUser == externalUserId);

        if (user is null)
        {
            var roleCode = position?.Trim().ToLower() switch
            {
                "администратор" => "admin",
                "бухгалтер" => "accountant",
                _ => null
            };

            if (roleCode is null)
                return StatusCode(StatusCodes.Status403Forbidden, $"Нет доступа для должности «{position}».");

            var role = await _db.Roles.FirstOrDefaultAsync(r => r.Code.ToLower() == roleCode);
            if (role is null)
                return StatusCode(StatusCodes.Status500InternalServerError, $"Роль '{roleCode}' не найдена в БД.");

            user = new User
            {
                IdUser = externalUserId!,
                RoleId = role.Id,
                Role = role,
                ResidentId = null,
                IsActive = true
            };

            _db.Users.Add(user);
            await _db.SaveChangesAsync();
        }
        else if (user.IsActive != true)
        {
            return StatusCode(StatusCodes.Status403Forbidden, "Пользователь отключен.");
        }

        var (token, expiresAt) = _jwt.Generate(user, fullName, position);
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
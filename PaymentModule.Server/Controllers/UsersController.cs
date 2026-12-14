using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PaymentModule.Server.Classes;
using PaymentModule.Server.Models;

namespace PaymentModule.Server.Controllers;

[ApiController]
[Authorize(Roles = "admin")]
[Route("api/[controller]")]
public class UsersController : ControllerBase
{
    private readonly DatabaseManager _db;
    private readonly IConfiguration _config;
    private readonly IHttpClientFactory _httpFactory;

    public UsersController(DatabaseManager db, IConfiguration config, IHttpClientFactory httpFactory)
    {
        _db = db;
        _config = config;
        _httpFactory = httpFactory;
    }

    /// <summary>
    /// Метод для получения списка всех пользователей
    /// </summary>
    /// <returns>Список пользователей с их ролями и ФИО</returns>
    [HttpGet]
    public async Task<IActionResult> GetAll()
    {
        var items = await _db.Users
            .Include(u => u.Role)
            .Select(u => new
            {
                u.IdUser,
                u.FullName,
                u.RoleId,
                RoleCode = u.Role.Code,
                RoleName = u.Role.Name,
                u.ResidentId,
                u.IsActive,
                u.CreatedAt
            })
            .ToListAsync();
        return Ok(items);
    }

    /// <summary>
    /// Метод для получения пользователя по идентификатору
    /// </summary>
    /// <param name="idUser">Идентификатор пользователя</param>
    /// <returns>Данные пользователя или код ошибки</returns>
    [HttpGet("{idUser}")]
    public async Task<IActionResult> GetById(string idUser)
    {
        var item = await _db.Users
            .Include(u => u.Role)
            .Where(u => u.IdUser == idUser)
            .Select(u => new
            {
                u.IdUser,
                u.FullName,
                u.RoleId,
                RoleCode = u.Role.Code,
                RoleName = u.Role.Name,
                u.ResidentId,
                u.IsActive,
                u.CreatedAt
            })
            .FirstOrDefaultAsync();
        return item is null ? NotFound("Пользователь не найден.") : Ok(item);
    }

    /// <summary>
    /// Метод для создания нового пользователя
    /// </summary>
    /// <param name="dto">Данные пользователя</param>
    /// <returns>Созданный пользователь или код ошибки</returns>
    [HttpPost]
    public async Task<IActionResult> Create(UserDto dto)
    {
        if (await _db.Users.AnyAsync(u => u.IdUser == dto.IdUser))
            return Conflict("Пользователь уже существует.");

        var entity = new User
        {
            IdUser = dto.IdUser,
            RoleId = dto.RoleId,
            ResidentId = dto.ResidentId,
            IsActive = dto.IsActive
        };

        _db.Users.Add(entity);
        await _db.SaveChangesAsync();
        return CreatedAtAction(nameof(GetById), new { idUser = entity.IdUser }, entity);
    }

    /// <summary>
    /// Метод для обновления данных пользователя
    /// </summary>
    /// <param name="idUser">Идентификатор пользователя</param>
    /// <param name="dto">Обновленные данные пользователя</param>
    /// <returns>Статус выполнения операции</returns>
    [HttpPut("{idUser}")]
    public async Task<IActionResult> Update(string idUser, UserDto dto)
    {
        var entity = await _db.Users.FindAsync(idUser);
        if (entity is null)
            return NotFound("Пользователь не найден.");

        entity.RoleId = dto.RoleId;
        entity.ResidentId = dto.ResidentId;
        entity.IsActive = dto.IsActive;
        await _db.SaveChangesAsync();
        return NoContent();
    }

    /// <summary>
    /// Метод для удаления пользователя
    /// </summary>
    /// <param name="idUser">Идентификатор пользователя</param>
    /// <returns>Статус выполнения операции</returns>
    [HttpDelete("{idUser}")]
    public async Task<IActionResult> Delete(string idUser)
    {
        var entity = await _db.Users.FindAsync(idUser);
        if (entity is null)
            return NotFound("Пользователь не найден.");

        _db.Users.Remove(entity);
        await _db.SaveChangesAsync();
        return NoContent();
    }

    /// <summary>
    /// Метод для синхронизации администраторов и бухгалтеров с внешним API
    /// </summary>
    /// <returns>Результат синхронизации со списком добавленных пользователей</returns>
    [HttpPost("sync")]
    public async Task<IActionResult> Sync()
    {
        var externalUsers = new List<(string IdUser, string RoleCode, string? FullName)>();

        if (_config.GetValue<bool>("ExternalAuth:UseMockMode"))
        {
            externalUsers.Add(("empl_1", "admin", "Иванов Иван Иванович"));
            externalUsers.Add(("empl_10", "accountant", "Петрова Мария Сергеевна"));
        }
        else
        {
            var client = _httpFactory.CreateClient("ExternalAuth");
            var token = await GetExternalTokenAsync(client);
            if (string.IsNullOrWhiteSpace(token))
                return StatusCode(StatusCodes.Status502BadGateway, "Не удалось получить токен от внешнего API.");

            var positionToRole = new Dictionary<string, string>
            {
                ["Администратор"] = "admin",
                ["Бухгалтер"] = "accountant"
            };

            var endpoint = _config["ExternalAuth:EmployeesByPositionEndpoint"] ?? "/api/integration/employees/by-position";

            foreach (var (position, roleCode) in positionToRole)
            {
                var url = $"{endpoint}?position={Uri.EscapeDataString(position)}";
                using var request = new HttpRequestMessage(HttpMethod.Get, url);
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

                HttpResponseMessage response;
                try
                {
                    response = await client.SendAsync(request);
                }
                catch (HttpRequestException)
                {
                    return StatusCode(StatusCodes.Status503ServiceUnavailable, "Внешний API недоступен.");
                }

                if (!response.IsSuccessStatusCode)
                    return StatusCode((int)response.StatusCode, $"Ошибка внешнего API для должности «{position}».");

                using var doc = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
                if (doc.RootElement.ValueKind != JsonValueKind.Array)
                    return StatusCode(StatusCodes.Status502BadGateway, "Некорректный ответ внешнего API.");

                foreach (var el in doc.RootElement.EnumerateArray())
                {
                    var rawId = ReadField(el, "employeeId", "employee_id", "userId", "id");
                    if (string.IsNullOrWhiteSpace(rawId))
                        continue;

                    var idUser = rawId.StartsWith("empl_", StringComparison.OrdinalIgnoreCase)
                        ? rawId
                        : $"empl_{rawId}";

                    var fullName = ReadField(el, "fullName", "full_name");
                    externalUsers.Add((idUser, roleCode, fullName));
                }
            }
        }

        var rolesByCode = await _db.Roles.ToDictionaryAsync(r => r.Code.ToLower(), r => r.Id);
        var defaultRoleId = rolesByCode.GetValueOrDefault("accountant", 2u);
        var existingUsers = (await _db.Users.ToListAsync())
            .ToDictionary(u => u.IdUser, StringComparer.OrdinalIgnoreCase);

        var addedIds = new List<string>();
        var hasChanges = false;

        foreach (var ext in externalUsers)
        {
            if (existingUsers.TryGetValue(ext.IdUser, out var existing))
            {
                if (!string.IsNullOrWhiteSpace(ext.FullName) && existing.FullName != ext.FullName)
                {
                    existing.FullName = ext.FullName;
                    hasChanges = true;
                }
                continue;
            }

            var newUser = new User
            {
                IdUser = ext.IdUser,
                FullName = ext.FullName,
                RoleId = rolesByCode.GetValueOrDefault(ext.RoleCode, defaultRoleId),
                ResidentId = null,
                IsActive = true
            };

            _db.Users.Add(newUser);
            existingUsers[ext.IdUser] = newUser;
            addedIds.Add(ext.IdUser);
            hasChanges = true;
        }

        if (hasChanges)
            await _db.SaveChangesAsync();

        return Ok(new UsersSyncResultDto(externalUsers.Count, addedIds.Count, externalUsers.Count - addedIds.Count, addedIds));
    }

    private async Task<string?> GetExternalTokenAsync(HttpClient client)
    {
        var tokenEndpoint = _config["ExternalAuth:TokenEndpoint"] ?? "/api/auth/employee/login";
        var login = _config["ExternalAuth:ServiceLogin"];
        var password = _config["ExternalAuth:ServicePassword"];

        HttpResponseMessage response;
        try
        {
            response = await client.PostAsJsonAsync(tokenEndpoint, new { login, password });
        }
        catch (HttpRequestException)
        {
            return null;
        }

        if (!response.IsSuccessStatusCode)
            return null;

        using var doc = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
        return ReadField(doc.RootElement, "token", "accessToken", "access_token", "jwt");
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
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
    /// <returns>Список пользователей с их ролями</returns>
    [HttpGet]
    public async Task<IActionResult> GetAll()
    {
        var items = await _db.Users
            .Include(u => u.Role)
            .Select(u => new
            {
                u.IdUser,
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
    /// Метод для синхронизации пользователей с внешним сервисом
    /// </summary>
    /// <returns>Результат синхронизации со списком добавленных пользователей</returns>
    [HttpPost("sync")]
    public async Task<IActionResult> Sync()
    {
        var externalUsers = new List<(string IdUser, string? RoleCode)>();

        if (_config.GetValue<bool>("ExternalAuth:UseMockMode"))
        {
            externalUsers.Add(("stud_101", "student"));
            externalUsers.Add(("stud_102", "student"));
            externalUsers.Add(("empl_10", "accountant"));
        }
        else
        {
            var client = _httpFactory.CreateClient("ExternalAuth");
            var endpoint = _config["ExternalAuth:UsersEndpoint"] ?? "/api/users";
            HttpResponseMessage response;
            try
            {
                response = await client.GetAsync(endpoint);
            }
            catch (HttpRequestException)
            {
                return StatusCode(StatusCodes.Status503ServiceUnavailable, "Внешний API недоступен.");
            }

            if (!response.IsSuccessStatusCode)
                return StatusCode((int)response.StatusCode, "Ошибка внешнего API.");

            using var doc = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
            if (doc.RootElement.ValueKind != JsonValueKind.Array)
                return StatusCode(StatusCodes.Status502BadGateway, "Некорректный ответ внешнего API.");

            foreach (var el in doc.RootElement.EnumerateArray())
            {
                var idUser = ReadField(el, "id_user", "idUser", "id");
                if (string.IsNullOrWhiteSpace(idUser))
                    continue;
                externalUsers.Add((idUser, ReadField(el, "role", "role_code", "type")));
            }
        }

        var rolesByCode = await _db.Roles.ToDictionaryAsync(r => r.Code.ToLower(), r => r.Id);
        var defaultRoleId = rolesByCode.GetValueOrDefault("student", 5u);
        var existingIds = (await _db.Users.Select(u => u.IdUser).ToListAsync())
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var addedIds = new List<string>();
        foreach (var ext in externalUsers)
        {
            if (existingIds.Contains(ext.IdUser))
                continue;

            var roleKey = ext.RoleCode?.Trim().ToLower() ?? "student";
            _db.Users.Add(new User
            {
                IdUser = ext.IdUser,
                RoleId = rolesByCode.GetValueOrDefault(roleKey, defaultRoleId),
                ResidentId = null,
                IsActive = true
            });
            existingIds.Add(ext.IdUser);
            addedIds.Add(ext.IdUser);
        }

        if (addedIds.Count > 0)
            await _db.SaveChangesAsync();

        return Ok(new UsersSyncResultDto(externalUsers.Count, addedIds.Count, externalUsers.Count - addedIds.Count, addedIds));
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
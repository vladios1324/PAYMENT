using System.Diagnostics;
using System.Security.Claims;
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
    private readonly ExternalDirectoryService _directory;

    public UsersController(
        DatabaseManager db,
        IConfiguration config,
        ExternalDirectoryService directory)
    {
        _db = db;
        _config = config;
        _directory = directory;
    }

    /// <summary>
    /// Метод для получения списка всех пользователей
    /// </summary>
    /// <returns>Список пользователей с ролями и ФИО из внешних API</returns>
    [HttpGet]
    public async Task<IActionResult> GetAll()
    {
        var names = await _directory.GetAllNamesAsync();
        var users = await _db.Users.Include(u => u.Role).ToListAsync();

        var items = users.Select(u => new
        {
            u.IdUser,
            FullName = names.GetValueOrDefault(u.IdUser),
            u.RoleId,
            RoleCode = u.Role.Code,
            RoleName = u.Role.Name,
            u.ResidentId,
            u.IsActive,
            u.CreatedAt
        });
        Trace.WriteLine($"[{DateTime.Now:dd.MM.yyyy HH:mm:ss}] [{CurrentUser()}] Просмотр списка пользователей (всего: {users.Count})");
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
        var user = await _db.Users
            .Include(u => u.Role)
            .FirstOrDefaultAsync(u => u.IdUser == idUser);

        if (user is null)
            return NotFound("Пользователь не найден.");

        var names = await _directory.GetAllNamesAsync();
        Trace.WriteLine($"[{DateTime.Now:dd.MM.yyyy HH:mm:ss}] [{CurrentUser()}] Просмотр пользователя {idUser}");
        return Ok(new
        {
            user.IdUser,
            FullName = names.GetValueOrDefault(user.IdUser),
            user.RoleId,
            RoleCode = user.Role.Code,
            RoleName = user.Role.Name,
            user.ResidentId,
            user.IsActive,
            user.CreatedAt
        });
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
        Trace.WriteLine($"[{DateTime.Now:dd.MM.yyyy HH:mm:ss}] [{CurrentUser()}] Создан пользователь {entity.IdUser} (роль #{entity.RoleId})");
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
        Trace.WriteLine($"[{DateTime.Now:dd.MM.yyyy HH:mm:ss}] [{CurrentUser()}] Обновлен пользователь {idUser} (роль #{dto.RoleId}, активен: {dto.IsActive})");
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
        Trace.WriteLine($"[{DateTime.Now:dd.MM.yyyy HH:mm:ss}] [{CurrentUser()}] Удален пользователь {idUser}");
        return NoContent();
    }

    /// <summary>
    /// Метод для синхронизации сотрудников и студентов общежития с внешними API
    /// </summary>
    /// <returns>Результат синхронизации со списком добавленных пользователей</returns>
    [HttpPost("sync")]
    public async Task<IActionResult> Sync()
    {
        var employees = await _directory.FetchEmployeesAsync();
        var students = await _directory.FetchDormitoryStudentsAsync();
        var allExternal = employees.Concat(students).ToList();

        var rolesByCode = await _db.Roles.ToDictionaryAsync(r => r.Code.ToLower(), r => r.Id);
        var defaultTariffId = _config.GetValue<uint>("StudentsApi:DefaultTariffId", 1);

        var existingIds = (await _db.Users.Select(u => u.IdUser).ToListAsync())
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var addedIds = new List<string>();

        foreach (var ext in allExternal)
        {
            if (existingIds.Contains(ext.IdUser))
                continue;

            uint? residentId = null;
            if (ext.RoleCode == "student")
            {
                var resident = new Resident
                {
                    TariffId = defaultTariffId,
                    SyncedAt = DateTime.Now
                };
                _db.Residents.Add(resident);
                await _db.SaveChangesAsync();
                residentId = resident.Id;
            }

            var newUser = new User
            {
                IdUser = ext.IdUser,
                RoleId = rolesByCode.GetValueOrDefault(ext.RoleCode, 3u),
                ResidentId = residentId,
                IsActive = true
            };

            _db.Users.Add(newUser);
            existingIds.Add(ext.IdUser);
            addedIds.Add(ext.IdUser);
        }

        if (addedIds.Count > 0)
            await _db.SaveChangesAsync();

        await _directory.GetAllNamesAsync(forceRefresh: true);

        Trace.WriteLine($"[{DateTime.Now:dd.MM.yyyy HH:mm:ss}] [{CurrentUser()}] Синхронизация пользователей: получено {allExternal.Count}, добавлено {addedIds.Count}, пропущено {allExternal.Count - addedIds.Count}");
        return Ok(new UsersSyncResultDto(allExternal.Count, addedIds.Count, allExternal.Count - addedIds.Count, addedIds));
    }

    private string CurrentUser() => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "Гость";
}
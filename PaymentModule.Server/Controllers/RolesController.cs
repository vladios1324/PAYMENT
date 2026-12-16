using System.Diagnostics;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PaymentModule.Server.Classes;

namespace PaymentModule.Server.Controllers;

[ApiController]
[Authorize(Roles = "admin,accountant")]
[Route("api/[controller]")]
public class RolesController : ControllerBase
{
    private readonly DatabaseManager _db;

    public RolesController(DatabaseManager db) => _db = db;

    /// <summary>
    /// Метод для получения списка всех ролей
    /// </summary>
    /// <returns>Список ролей</returns>
    [HttpGet]
    public async Task<IActionResult> GetAll()
    {
        var items = await _db.Roles
            .Select(r => new { r.Id, r.Code, r.Name, r.Description })
            .ToListAsync();
        Trace.WriteLine($"[{DateTime.Now:dd.MM.yyyy HH:mm:ss}] [{User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "Гость"}] Просмотр списка ролей (всего: {items.Count})");
        return Ok(items);
    }

    /// <summary>
    /// Метод для получения роли по идентификатору
    /// </summary>
    /// <param name="id">Идентификатор роли</param>
    /// <returns>Данные роли или код ошибки</returns>
    [HttpGet("{id:int}")]
    public async Task<IActionResult> GetById(uint id)
    {
        var item = await _db.Roles
            .Where(r => r.Id == id)
            .Select(r => new { r.Id, r.Code, r.Name, r.Description })
            .FirstOrDefaultAsync();
        Trace.WriteLine($"[{DateTime.Now:dd.MM.yyyy HH:mm:ss}] [{User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "Гость"}] Просмотр роли #{id}");
        return item is null ? NotFound("Роль не найдена.") : Ok(item);
    }
}
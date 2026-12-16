using System.Diagnostics;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PaymentModule.Server.Classes;
using PaymentModule.Server.Models;

namespace PaymentModule.Server.Controllers;

[ApiController]
[Authorize]
[Route("api/[controller]")]
public class TariffsController : ControllerBase
{
    private readonly DatabaseManager _db;

    public TariffsController(DatabaseManager db) => _db = db;

    /// <summary>
    /// Метод для получения списка всех тарифов
    /// </summary>
    /// <returns>Список тарифов</returns>
    [HttpGet]
    public async Task<IActionResult> GetAll()
    {
        var items = await _db.Tariffs
            .Select(t => new
            {
                t.Id,
                t.ResidentType,
                t.CategoryName,
                t.BillingUnit,
                t.RentAmount,
                t.UtilitiesAmount,
                TotalAmount = t.RentAmount + t.UtilitiesAmount,
                IsFree = (t.RentAmount + t.UtilitiesAmount) == 0,
                t.ValidFrom,
                t.ValidTo,
                t.Note
            })
            .ToListAsync();
        Trace.WriteLine($"[{DateTime.Now:dd.MM.yyyy HH:mm:ss}] [{CurrentUser()}] Просмотр списка тарифов (всего: {items.Count})");
        return Ok(items);
    }

    /// <summary>
    /// Метод для получения тарифа по идентификатору
    /// </summary>
    /// <param name="id">Идентификатор тарифа</param>
    /// <returns>Данные тарифа или код ошибки</returns>
    [HttpGet("{id:int}")]
    public async Task<IActionResult> GetById(uint id)
    {
        var t = await _db.Tariffs.FindAsync(id);
        if (t is null)
            return NotFound("Тариф не найден.");

        Trace.WriteLine($"[{DateTime.Now:dd.MM.yyyy HH:mm:ss}] [{CurrentUser()}] Просмотр тарифа #{id}");
        return Ok(new
        {
            t.Id,
            t.ResidentType,
            t.CategoryName,
            t.BillingUnit,
            t.RentAmount,
            t.UtilitiesAmount,
            TotalAmount = t.RentAmount + t.UtilitiesAmount,
            IsFree = (t.RentAmount + t.UtilitiesAmount) == 0,
            t.ValidFrom,
            t.ValidTo,
            t.Note
        });
    }

    /// <summary>
    /// Метод для создания нового тарифа
    /// </summary>
    /// <param name="dto">Данные тарифа</param>
    /// <returns>Созданный тариф</returns>
    [HttpPost]
    [Authorize(Roles = "admin,accountant")]
    public async Task<IActionResult> Create(TariffDto dto)
    {
        var entity = new Tariff
        {
            ResidentType = dto.ResidentType,
            CategoryName = dto.CategoryName,
            BillingUnit = dto.BillingUnit,
            RentAmount = dto.RentAmount,
            UtilitiesAmount = dto.UtilitiesAmount,
            ValidFrom = dto.ValidFrom,
            ValidTo = dto.ValidTo,
            Note = dto.Note
        };

        _db.Tariffs.Add(entity);
        await _db.SaveChangesAsync();
        Trace.WriteLine($"[{DateTime.Now:dd.MM.yyyy HH:mm:ss}] [{CurrentUser()}] Создан тариф #{entity.Id} «{entity.CategoryName}» ({entity.RentAmount + entity.UtilitiesAmount:F2} руб.)");
        return CreatedAtAction(nameof(GetById), new { id = entity.Id }, entity);
    }

    /// <summary>
    /// Метод для обновления существующего тарифа
    /// </summary>
    /// <param name="id">Идентификатор тарифа</param>
    /// <param name="dto">Обновленные данные тарифа</param>
    /// <returns>Статус выполнения операции</returns>
    [HttpPut("{id:int}")]
    [Authorize(Roles = "admin,accountant")]
    public async Task<IActionResult> Update(uint id, TariffDto dto)
    {
        var entity = await _db.Tariffs.FindAsync(id);
        if (entity is null)
            return NotFound("Тариф не найден.");

        entity.ResidentType = dto.ResidentType;
        entity.CategoryName = dto.CategoryName;
        entity.BillingUnit = dto.BillingUnit;
        entity.RentAmount = dto.RentAmount;
        entity.UtilitiesAmount = dto.UtilitiesAmount;
        entity.ValidFrom = dto.ValidFrom;
        entity.ValidTo = dto.ValidTo;
        entity.Note = dto.Note;

        await _db.SaveChangesAsync();
        Trace.WriteLine($"[{DateTime.Now:dd.MM.yyyy HH:mm:ss}] [{CurrentUser()}] Обновлен тариф #{id} «{entity.CategoryName}» ({entity.RentAmount + entity.UtilitiesAmount:F2} руб.)");
        return NoContent();
    }

    /// <summary>
    /// Метод для удаления тарифа
    /// </summary>
    /// <param name="id">Идентификатор тарифа</param>
    /// <returns>Статус выполнения операции</returns>
    [HttpDelete("{id:int}")]
    [Authorize(Roles = "admin,accountant")]
    public async Task<IActionResult> Delete(uint id)
    {
        var entity = await _db.Tariffs.FindAsync(id);
        if (entity is null)
            return NotFound("Тариф не найден.");

        _db.Tariffs.Remove(entity);
        try
        {
            await _db.SaveChangesAsync();
            Trace.WriteLine($"[{DateTime.Now:dd.MM.yyyy HH:mm:ss}] [{CurrentUser()}] Удален тариф #{id} «{entity.CategoryName}»");
            return NoContent();
        }
        catch (DbUpdateException)
        {
            Trace.WriteLine($"[{DateTime.Now:dd.MM.yyyy HH:mm:ss}] [{CurrentUser()}] Ошибка удаления тарифа #{id}: используется");
            return Conflict("Тариф используется и не может быть удален.");
        }
    }

    private string CurrentUser() => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "Гость";
}
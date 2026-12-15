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
public class ResidentsController : ControllerBase
{
    private readonly DatabaseManager _db;
    private readonly ExternalDirectoryService _directory;

    public ResidentsController(DatabaseManager db, ExternalDirectoryService directory)
    {
        _db = db;
        _directory = directory;
    }

    /// <summary>
    /// Метод для получения списка всех жильцов
    /// </summary>
    /// <returns>Список жильцов с тарифом и ФИО из внешнего API</returns>
    [HttpGet]
    [Authorize(Roles = "admin,accountant")]
    public async Task<IActionResult> GetAll()
    {
        var names = await _directory.GetAllNamesAsync();
        var residents = await _db.Residents
            .Include(r => r.Tariff)
            .Include(r => r.User)
            .ToListAsync();

        var items = residents.Select(r => new
        {
            r.Id,
            IdUser = r.User?.IdUser,
            FullName = r.User?.IdUser != null ? names.GetValueOrDefault(r.User.IdUser) : null,
            r.TariffId,
            TariffName = r.Tariff.CategoryName,
            TariffTotal = r.Tariff.RentAmount + r.Tariff.UtilitiesAmount,
            r.BenefitDoc,
            r.SyncedAt,
            r.CreatedAt
        });
        return Ok(items);
    }

    /// <summary>
    /// Метод для получения данных жильца по идентификатору
    /// </summary>
    /// <param name="id">Идентификатор жильца</param>
    /// <returns>Данные жильца или код ошибки</returns>
    [HttpGet("{id:int}")]
    [Authorize(Roles = "admin,accountant,student")]
    public async Task<IActionResult> GetById(uint id)
    {
        if (IsForbiddenForStudent(id))
            return Forbid();

        var resident = await _db.Residents
            .Include(r => r.Tariff)
            .Include(r => r.User)
            .FirstOrDefaultAsync(r => r.Id == id);

        if (resident is null)
            return NotFound("Жилец не найден.");

        var names = await _directory.GetAllNamesAsync();
        return Ok(new
        {
            resident.Id,
            IdUser = resident.User?.IdUser,
            FullName = resident.User?.IdUser != null ? names.GetValueOrDefault(resident.User.IdUser) : null,
            resident.TariffId,
            TariffName = resident.Tariff.CategoryName,
            TariffTotal = resident.Tariff.RentAmount + resident.Tariff.UtilitiesAmount,
            resident.BenefitDoc,
            resident.SyncedAt,
            resident.CreatedAt
        });
    }

    /// <summary>
    /// Метод для получения баланса жильца
    /// </summary>
    /// <param name="id">Идентификатор жильца</param>
    /// <returns>Баланс жильца или код ошибки</returns>
    [HttpGet("{id:int}/balance")]
    [Authorize(Roles = "admin,accountant,student")]
    public async Task<IActionResult> GetBalance(uint id)
    {
        if (IsForbiddenForStudent(id))
            return Forbid();

        var balance = await _db.ResidentBalances.FirstOrDefaultAsync(b => b.ResidentId == id);
        if (balance is null)
            return NotFound("Баланс не найден.");

        var names = await _directory.GetAllNamesAsync();
        return Ok(new
        {
            balance.ResidentId,
            balance.IdUser,
            FullName = balance.IdUser != null ? names.GetValueOrDefault(balance.IdUser) : null,
            balance.TariffId,
            balance.CategoryName,
            balance.TotalCharged,
            balance.TotalPaidVerified,
            balance.Balance
        });
    }

    /// <summary>
    /// Метод для получения списка должников
    /// </summary>
    /// <returns>Список жильцов с положительной задолженностью</returns>
    [HttpGet("debtors")]
    [Authorize(Roles = "admin,accountant")]
    public async Task<IActionResult> GetDebtors()
    {
        var names = await _directory.GetAllNamesAsync();
        var debtors = await _db.ResidentBalances
            .Where(b => b.Balance > 0)
            .OrderByDescending(b => b.Balance)
            .ToListAsync();

        var items = debtors.Select(b => new
        {
            b.ResidentId,
            b.IdUser,
            FullName = b.IdUser != null ? names.GetValueOrDefault(b.IdUser) : null,
            b.TariffId,
            b.CategoryName,
            b.TotalCharged,
            b.TotalPaidVerified,
            b.Balance
        });
        return Ok(items);
    }

    /// <summary>
    /// Метод для добавления нового жильца
    /// </summary>
    /// <param name="dto">Данные жильца</param>
    /// <returns>Созданный жилец</returns>
    [HttpPost]
    [Authorize(Roles = "admin,accountant")]
    public async Task<IActionResult> Create(ResidentDto dto)
    {
        var entity = new Resident
        {
            TariffId = dto.TariffId,
            BenefitDoc = dto.BenefitDoc,
            SyncedAt = dto.SyncedAt ?? DateTime.Now
        };
        _db.Residents.Add(entity);
        await _db.SaveChangesAsync();
        return CreatedAtAction(nameof(GetById), new { id = entity.Id }, entity);
    }

    /// <summary>
    /// Метод для обновления данных жильца
    /// </summary>
    /// <param name="id">Идентификатор жильца</param>
    /// <param name="dto">Обновленные данные жильца</param>
    /// <returns>Статус выполнения операции</returns>
    [HttpPut("{id:int}")]
    [Authorize(Roles = "admin,accountant")]
    public async Task<IActionResult> Update(uint id, ResidentDto dto)
    {
        var entity = await _db.Residents.FindAsync(id);
        if (entity is null)
            return NotFound("Жилец не найден.");

        entity.TariffId = dto.TariffId;
        entity.BenefitDoc = dto.BenefitDoc;
        entity.SyncedAt = dto.SyncedAt ?? DateTime.Now;
        await _db.SaveChangesAsync();
        return NoContent();
    }

    /// <summary>
    /// Метод для удаления жильца
    /// </summary>
    /// <param name="id">Идентификатор жильца</param>
    /// <returns>Статус выполнения операции</returns>
    [HttpDelete("{id:int}")]
    [Authorize(Roles = "admin,accountant")]
    public async Task<IActionResult> Delete(uint id)
    {
        var entity = await _db.Residents.FindAsync(id);
        if (entity is null)
            return NotFound("Жилец не найден.");

        _db.Residents.Remove(entity);
        try
        {
            await _db.SaveChangesAsync();
            return NoContent();
        }
        catch (DbUpdateException)
        {
            return Conflict("Нельзя удалить жильца с историей операций.");
        }
    }

    private bool IsForbiddenForStudent(uint targetResidentId)
    {
        if (!User.IsInRole("student"))
            return false;
        var claimVal = User.FindFirstValue("resident_id");
        return !uint.TryParse(claimVal, out var myResidentId) || myResidentId != targetResidentId;
    }
}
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

    public ResidentsController(DatabaseManager db) => _db = db;

    [HttpGet]
    [Authorize(Roles = "admin,accountant")]
    public async Task<IActionResult> GetAll()
    {
        var items = await _db.Residents
            .Include(r => r.Tariff)
            .Select(r => new
            {
                r.Id,
                r.TariffId,
                TariffName = r.Tariff.CategoryName,
                TariffTotal = r.Tariff.RentAmount + r.Tariff.UtilitiesAmount,
                r.BenefitDoc,
                r.SyncedAt,
                r.CreatedAt
            })
            .ToListAsync();
        return Ok(items);
    }

    [HttpGet("{id:int}")]
    [Authorize(Roles = "admin,accountant,student")]
    public async Task<IActionResult> GetById(uint id)
    {
        if (IsForbiddenForStudent(id))
            return Forbid();

        var item = await _db.Residents
            .Include(r => r.Tariff)
            .Where(r => r.Id == id)
            .Select(r => new
            {
                r.Id,
                r.TariffId,
                TariffName = r.Tariff.CategoryName,
                TariffTotal = r.Tariff.RentAmount + r.Tariff.UtilitiesAmount,
                r.BenefitDoc,
                r.SyncedAt,
                r.CreatedAt
            })
            .FirstOrDefaultAsync();

        return item is null ? NotFound("Жилец не найден.") : Ok(item);
    }

    [HttpGet("{id:int}/balance")]
    [Authorize(Roles = "admin,accountant,student")]
    public async Task<IActionResult> GetBalance(uint id)
    {
        if (IsForbiddenForStudent(id))
            return Forbid();

        var balance = await _db.ResidentBalances.FirstOrDefaultAsync(b => b.ResidentId == id);
        return balance is null ? NotFound("Баланс не найден.") : Ok(balance);
    }

    [HttpGet("debtors")]
    [Authorize(Roles = "admin,accountant")]
    public async Task<IActionResult> GetDebtors()
    {
        var items = await _db.ResidentBalances
            .Where(b => b.Balance > 0)
            .OrderByDescending(b => b.Balance)
            .ToListAsync();
        return Ok(items);
    }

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

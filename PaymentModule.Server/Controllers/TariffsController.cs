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
        return Ok(items);
    }

    [HttpGet("{id:int}")]
    public async Task<IActionResult> GetById(uint id)
    {
        var t = await _db.Tariffs.FindAsync(id);
        if (t is null)
            return NotFound("Тариф не найден.");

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
        return CreatedAtAction(nameof(GetById), new { id = entity.Id }, entity);
    }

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
        return NoContent();
    }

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
            return NoContent();
        }
        catch (DbUpdateException)
        {
            return Conflict("Тариф используется и не может быть удален.");
        }
    }
}

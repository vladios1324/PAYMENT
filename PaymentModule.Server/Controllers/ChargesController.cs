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
public class ChargesController : ControllerBase
{
    private readonly DatabaseManager _db;

    public ChargesController(DatabaseManager db) => _db = db;

    /// <summary>
    /// Метод для получения списка всех начислений
    /// </summary>
    /// <returns>Список начислений</returns>
    [HttpGet]
    [Authorize(Roles = "admin,accountant")]
    public async Task<IActionResult> GetAll()
    {
        var items = await _db.Charges
            .OrderByDescending(c => c.PeriodStart)
            .Select(c => new
            {
                c.Id,
                c.ResidentId,
                c.TariffId,
                c.PeriodStart,
                c.PeriodEnd,
                c.DaysCount,
                c.RentAmount,
                c.UtilitiesAmount,
                TotalAmount = c.RentAmount + c.UtilitiesAmount,
                c.DueDate,
                c.CreatedByUserId,
                c.CreatedAt
            })
            .ToListAsync();
        return Ok(items);
    }

    /// <summary>
    /// Метод для получения начислений конкретного жильца
    /// </summary>
    /// <param name="residentId">Идентификатор жильца</param>
    /// <returns>Список начислений жильца или код ошибки</returns>
    [HttpGet("resident/{residentId:int}")]
    [Authorize(Roles = "admin,accountant,student")]
    public async Task<IActionResult> GetByResident(uint residentId)
    {
        if (IsForbiddenForStudent(residentId))
            return Forbid();

        var items = await _db.Charges
            .Where(c => c.ResidentId == residentId)
            .OrderByDescending(c => c.PeriodStart)
            .Select(c => new
            {
                c.Id,
                c.ResidentId,
                c.TariffId,
                c.PeriodStart,
                c.PeriodEnd,
                c.DaysCount,
                c.RentAmount,
                c.UtilitiesAmount,
                TotalAmount = c.RentAmount + c.UtilitiesAmount,
                c.DueDate,
                c.CreatedByUserId,
                c.CreatedAt
            })
            .ToListAsync();
        return Ok(items);
    }

    /// <summary>
    /// Метод для создания нового начисления
    /// </summary>
    /// <param name="dto">Данные для расчета и создания начисления</param>
    /// <returns>Созданное начисление или код ошибки</returns>
    [HttpPost]
    [Authorize(Roles = "admin,accountant")]
    public async Task<IActionResult> Create(ChargeDto dto)
    {
        if (dto.PeriodEnd < dto.PeriodStart)
            return BadRequest("Дата окончания меньше даты начала.");

        var overlap = await _db.Charges.AnyAsync(c =>
            c.ResidentId == dto.ResidentId &&
            c.PeriodStart <= dto.PeriodEnd &&
            c.PeriodEnd >= dto.PeriodStart);

        if (overlap)
            return Conflict("На указанный период начисление уже существует.");

        var tariff = await _db.Tariffs.FindAsync(dto.TariffId);
        if (tariff is null)
            return NotFound("Тариф не найден.");

        var days = dto.PeriodEnd.DayNumber - dto.PeriodStart.DayNumber + 1;
        decimal rent;
        decimal utilities;

        if (tariff.BillingUnit == "day")
        {
            rent = Math.Round(tariff.RentAmount * days, 2, MidpointRounding.AwayFromZero);
            utilities = Math.Round(tariff.UtilitiesAmount * days, 2, MidpointRounding.AwayFromZero);
        }
        else
        {
            var daysInMonth = DateTime.DaysInMonth(dto.PeriodStart.Year, dto.PeriodStart.Month);
            var ratio = (decimal)days / daysInMonth;
            rent = Math.Round(tariff.RentAmount * ratio, 2, MidpointRounding.AwayFromZero);
            utilities = Math.Round(tariff.UtilitiesAmount * ratio, 2, MidpointRounding.AwayFromZero);
        }

        var entity = new Charge
        {
            ResidentId = dto.ResidentId,
            TariffId = dto.TariffId,
            PeriodStart = dto.PeriodStart,
            PeriodEnd = dto.PeriodEnd,
            DaysCount = (ushort)days,
            RentAmount = rent,
            UtilitiesAmount = utilities,
            DueDate = dto.DueDate,
            CreatedByUserId = dto.CreatedByUserId
        };

        _db.Charges.Add(entity);
        await _db.SaveChangesAsync();

        return CreatedAtAction(nameof(GetByResident), new { residentId = entity.ResidentId }, new
        {
            entity.Id,
            entity.ResidentId,
            entity.TariffId,
            entity.PeriodStart,
            entity.PeriodEnd,
            entity.DaysCount,
            entity.RentAmount,
            entity.UtilitiesAmount,
            TotalAmount = entity.RentAmount + entity.UtilitiesAmount,
            entity.DueDate
        });
    }

    /// <summary>
    /// Метод для удаления начисления
    /// </summary>
    /// <param name="id">Идентификатор начисления</param>
    /// <returns>Статус выполнения операции</returns>
    [HttpDelete("{id:long}")]
    [Authorize(Roles = "admin,accountant")]
    public async Task<IActionResult> Delete(ulong id)
    {
        var entity = await _db.Charges.FindAsync(id);
        if (entity is null)
            return NotFound("Начисление не найдено.");

        _db.Charges.Remove(entity);
        await _db.SaveChangesAsync();
        return NoContent();
    }

    private bool IsForbiddenForStudent(uint targetResidentId)
    {
        if (!User.IsInRole("student"))
            return false;
        var claimVal = User.FindFirstValue("resident_id");
        return !uint.TryParse(claimVal, out var myResidentId) || myResidentId != targetResidentId;
    }
}
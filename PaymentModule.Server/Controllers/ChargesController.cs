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
public class ChargesController : ControllerBase
{
    private readonly DatabaseManager _db;
    private readonly ExternalDirectoryService _directory;
    private readonly ReceiptPdfService _pdfService;

    public ChargesController(
        DatabaseManager db,
        ExternalDirectoryService directory,
        ReceiptPdfService pdfService)
    {
        _db = db;
        _directory = directory;
        _pdfService = pdfService;
    }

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
        Trace.WriteLine($"[{DateTime.Now:dd.MM.yyyy HH:mm:ss}] [{CurrentUser()}] Просмотр всех начислений (всего: {items.Count})");
        return Ok(items);
    }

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
        Trace.WriteLine($"[{DateTime.Now:dd.MM.yyyy HH:mm:ss}] [{CurrentUser()}] Просмотр начислений жильца #{residentId} (всего: {items.Count})");
        return Ok(items);
    }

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
        Trace.WriteLine($"[{DateTime.Now:dd.MM.yyyy HH:mm:ss}] [{CurrentUser()}] Создано начисление #{entity.Id} для жильца #{entity.ResidentId} за {entity.PeriodStart:dd.MM.yyyy}-{entity.PeriodEnd:dd.MM.yyyy} на сумму {entity.RentAmount + entity.UtilitiesAmount:F2} руб.");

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

    [HttpPost("bulk")]
    [Authorize(Roles = "admin,accountant")]
    public async Task<IActionResult> CreateBulk(BulkChargeDto dto)
    {
        if (dto.Year < 2000 || dto.Year > 2100 || dto.Month < 1 || dto.Month > 12)
            return BadRequest("Укажите корректные год и месяц.");

        var daysInMonth = DateTime.DaysInMonth(dto.Year, dto.Month);
        var periodStart = new DateOnly(dto.Year, dto.Month, 1);
        var periodEnd = new DateOnly(dto.Year, dto.Month, daysInMonth);

        var activeResidents = await _db.Residents
            .Include(r => r.Tariff)
            .Include(r => r.User)
            .Where(r => r.User == null || r.User.IsActive == true)
            .ToListAsync();

        var alreadyChargedResidentIds = (await _db.Charges
            .Where(c => c.PeriodStart <= periodEnd && c.PeriodEnd >= periodStart)
            .Select(c => c.ResidentId)
            .Distinct()
            .ToListAsync())
            .ToHashSet();

        var createdBy = dto.CreatedByUserId ?? User.FindFirstValue(ClaimTypes.NameIdentifier);
        int created = 0;
        int skipped = 0;
        decimal totalAmount = 0m;

        foreach (var resident in activeResidents)
        {
            if (alreadyChargedResidentIds.Contains(resident.Id))
            {
                skipped++;
                continue;
            }

            var tariff = resident.Tariff;
            if (tariff is null)
            {
                skipped++;
                continue;
            }

            decimal rent;
            decimal utilities;

            if (tariff.BillingUnit == "day")
            {
                rent = Math.Round(tariff.RentAmount * daysInMonth, 2, MidpointRounding.AwayFromZero);
                utilities = Math.Round(tariff.UtilitiesAmount * daysInMonth, 2, MidpointRounding.AwayFromZero);
            }
            else
            {
                rent = tariff.RentAmount;
                utilities = tariff.UtilitiesAmount;
            }

            _db.Charges.Add(new Charge
            {
                ResidentId = resident.Id,
                TariffId = resident.TariffId,
                PeriodStart = periodStart,
                PeriodEnd = periodEnd,
                DaysCount = (ushort)daysInMonth,
                RentAmount = rent,
                UtilitiesAmount = utilities,
                DueDate = dto.DueDate,
                CreatedByUserId = createdBy
            });

            created++;
            totalAmount += rent + utilities;
        }

        if (created > 0)
            await _db.SaveChangesAsync();

        Trace.WriteLine($"[{DateTime.Now:dd.MM.yyyy HH:mm:ss}] [{CurrentUser()}] Массовое начисление за {dto.Month:D2}.{dto.Year}: создано {created}, пропущено {skipped}, итого {totalAmount:F2} руб.");
        return Ok(new BulkChargeResultDto(created, skipped, totalAmount, periodStart, periodEnd));
    }

    [HttpGet("{id:long}/receipt-pdf")]
    [Authorize(Roles = "admin,accountant,student")]
    public async Task<IActionResult> DownloadReceiptPdf(ulong id)
    {
        var charge = await _db.Charges
            .Include(c => c.Tariff)
            .Include(c => c.Resident)
                .ThenInclude(r => r.User)
            .FirstOrDefaultAsync(c => c.Id == id);

        if (charge is null)
            return NotFound("Начисление не найдено.");

        if (IsForbiddenForStudent(charge.ResidentId))
            return Forbid();

        var studentsMap = await _directory.GetDormitoryStudentsMapAsync();
        ExternalPersonInfo? ext = null;
        if (charge.Resident?.User?.IdUser != null)
            studentsMap.TryGetValue(charge.Resident.User.IdUser, out ext);

        var fullName = !string.IsNullOrWhiteSpace(ext?.FullName)
            ? ext.FullName
            : (charge.Resident?.User?.IdUser ?? $"Жилец #{charge.ResidentId}");

        var tariffName = charge.Tariff?.CategoryName ?? $"Тариф #{charge.TariffId}";
        var pdfBytes = _pdfService.GenerateReceiptPdf(charge, fullName, ext?.GroupName, tariffName);

        var fileName = $"kvitanciya_{charge.Id}_{charge.PeriodStart:yyyy_MM}.pdf";
        Trace.WriteLine($"[{DateTime.Now:dd.MM.yyyy HH:mm:ss}] [{CurrentUser()}] Скачивание PDF-квитанции по начислению #{charge.Id} (жилец #{charge.ResidentId})");
        return File(pdfBytes, "application/pdf", fileName);
    }

    [HttpDelete("{id:long}")]
    [Authorize(Roles = "admin,accountant")]
    public async Task<IActionResult> Delete(ulong id)
    {
        var entity = await _db.Charges.FindAsync(id);
        if (entity is null)
            return NotFound("Начисление не найдено.");

        _db.Charges.Remove(entity);
        await _db.SaveChangesAsync();
        Trace.WriteLine($"[{DateTime.Now:dd.MM.yyyy HH:mm:ss}] [{CurrentUser()}] Удалено начисление #{id} (жилец #{entity.ResidentId})");
        return NoContent();
    }

    private string CurrentUser() => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "Гость";

    private bool IsForbiddenForStudent(uint targetResidentId)
    {
        if (!User.IsInRole("student"))
            return false;
        var claimVal = User.FindFirstValue("resident_id");
        return !uint.TryParse(claimVal, out var myResidentId) || myResidentId != targetResidentId;
    }
}
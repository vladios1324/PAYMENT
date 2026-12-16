using System.Diagnostics;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PaymentModule.Server.Classes;
using PaymentModule.Server.Models;

namespace PaymentModule.Server.Controllers;

[ApiController]
[Authorize(Roles = "admin,accountant")]
[Route("api/[controller]")]
public class ReportsController : ControllerBase
{
    private readonly DatabaseManager _db;
    private readonly ExternalDirectoryService _directory;
    private readonly ExcelReportService _excelService;

    public ReportsController(
        DatabaseManager db,
        ExternalDirectoryService directory,
        ExcelReportService excelService)
    {
        _db = db;
        _directory = directory;
        _excelService = excelService;
    }

    [HttpGet("dashboard")]
    public async Task<IActionResult> GetDashboard()
    {
        var now = DateTime.Now;
        var monthStart = new DateOnly(now.Year, now.Month, 1);
        var monthEnd = new DateOnly(now.Year, now.Month, DateTime.DaysInMonth(now.Year, now.Month));
        var monthStartDt = new DateTime(now.Year, now.Month, 1);
        var nextMonthDt = monthStartDt.AddMonths(1);

        var monthCharged = await _db.Charges
            .Where(c => c.PeriodStart >= monthStart && c.PeriodStart <= monthEnd)
            .SumAsync(c => (decimal?)(c.RentAmount + c.UtilitiesAmount)) ?? 0m;

        var monthPaid = await _db.Payments
            .Where(p => p.IsVerified && p.CreatedAt >= monthStartDt && p.CreatedAt < nextMonthDt)
            .SumAsync(p => (decimal?)p.Amount) ?? 0m;

        var debtors = await _db.ResidentBalances
            .Where(b => b.Balance > 0)
            .ToListAsync();

        var totalDebt = debtors.Sum(b => b.Balance);
        var unverifiedCount = await _db.Payments.CountAsync(p => !p.IsVerified);
        var activeResidentsCount = await _db.Residents
            .Include(r => r.User)
            .CountAsync(r => r.User == null || r.User.IsActive == true);

        Trace.WriteLine($"[{DateTime.Now:dd.MM.yyyy HH:mm:ss}] [{CurrentUser()}] Просмотр сводки дашборда (долг: {totalDebt:F2} руб., должников: {debtors.Count}, неподтвержденных чеков: {unverifiedCount})");
        return Ok(new DashboardSummaryDto(
            monthCharged,
            monthPaid,
            totalDebt,
            unverifiedCount,
            activeResidentsCount,
            debtors.Count));
    }

    [HttpGet("debtors")]
    public async Task<IActionResult> ExportDebtors([FromQuery] string format = "xlsx")
    {
        var studentsMap = await _directory.GetDormitoryStudentsMapAsync();
        var debtors = await _db.ResidentBalances
            .Where(b => b.Balance > 0)
            .OrderByDescending(b => b.Balance)
            .ToListAsync();

        var rows = debtors.Select(b =>
        {
            ExternalPersonInfo? ext = null;
            if (b.IdUser != null)
                studentsMap.TryGetValue(b.IdUser, out ext);

            var fullName = !string.IsNullOrWhiteSpace(ext?.FullName)
                ? ext.FullName
                : (b.IdUser ?? $"Жилец #{b.ResidentId}");

            return new DebtorReportRow(
                b.ResidentId,
                fullName,
                ext?.GroupName ?? "",
                b.CategoryName,
                b.TotalCharged,
                b.TotalPaidVerified,
                b.Balance);
        }).ToList();

        var stamp = DateTime.Now.ToString("yyyy-MM-dd");
        Trace.WriteLine($"[{DateTime.Now:dd.MM.yyyy HH:mm:ss}] [{CurrentUser()}] Экспорт отчета по должникам (формат: {format}, строк: {rows.Count})");
        if (string.Equals(format, "csv", StringComparison.OrdinalIgnoreCase))
        {
            var csv = _excelService.BuildDebtorsCsv(rows);
            return File(csv, "text/csv; charset=utf-8", $"dolzhniki_{stamp}.csv");
        }

        var xlsx = _excelService.BuildDebtorsXlsx(rows);
        return File(
            xlsx,
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            $"dolzhniki_{stamp}.xlsx");
    }

    [HttpGet("summary")]
    public async Task<IActionResult> ExportMonthlySummary(
        [FromQuery] int? year = null,
        [FromQuery] int? month = null,
        [FromQuery] string format = "xlsx")
    {
        var y = year ?? DateTime.Now.Year;
        var m = month ?? DateTime.Now.Month;
        if (y < 2000 || y > 2100 || m < 1 || m > 12)
            return BadRequest("Некорректный год или месяц.");

        var periodStart = new DateOnly(y, m, 1);
        var periodEnd = new DateOnly(y, m, DateTime.DaysInMonth(y, m));
        var dtStart = new DateTime(y, m, 1);
        var dtNext = dtStart.AddMonths(1);

        var studentsMap = await _directory.GetDormitoryStudentsMapAsync();
        var residents = await _db.Residents
            .Include(r => r.Tariff)
            .Include(r => r.User)
            .ToListAsync();

        var monthCharges = await _db.Charges
            .Where(c => c.PeriodStart >= periodStart && c.PeriodStart <= periodEnd)
            .GroupBy(c => c.ResidentId)
            .Select(g => new { ResidentId = g.Key, Total = g.Sum(x => x.RentAmount + x.UtilitiesAmount) })
            .ToDictionaryAsync(x => x.ResidentId, x => x.Total);

        var monthPayments = await _db.Payments
            .Where(p => p.CreatedAt >= dtStart && p.CreatedAt < dtNext)
            .ToListAsync();

        var paidVerifiedMap = monthPayments
            .Where(p => p.IsVerified)
            .GroupBy(p => p.ResidentId)
            .ToDictionary(g => g.Key, g => g.Sum(x => x.Amount));

        var paidPendingMap = monthPayments
            .Where(p => !p.IsVerified)
            .GroupBy(p => p.ResidentId)
            .ToDictionary(g => g.Key, g => g.Sum(x => x.Amount));

        var balancesMap = await _db.ResidentBalances
            .ToDictionaryAsync(b => b.ResidentId, b => b.Balance);

        var rows = residents.Select(r =>
        {
            ExternalPersonInfo? ext = null;
            if (r.User?.IdUser != null)
                studentsMap.TryGetValue(r.User.IdUser, out ext);

            var fullName = !string.IsNullOrWhiteSpace(ext?.FullName)
                ? ext.FullName
                : (r.User?.IdUser ?? $"Жилец #{r.Id}");

            return new MonthlySummaryRow(
                r.Id,
                fullName,
                ext?.GroupName ?? "",
                r.Tariff?.CategoryName ?? "",
                monthCharges.GetValueOrDefault(r.Id, 0m),
                paidVerifiedMap.GetValueOrDefault(r.Id, 0m),
                paidPendingMap.GetValueOrDefault(r.Id, 0m),
                balancesMap.GetValueOrDefault(r.Id, 0m));
        })
        .OrderByDescending(x => x.TotalDebt)
        .ThenBy(x => x.FullName)
        .ToList();

        Trace.WriteLine($"[{DateTime.Now:dd.MM.yyyy HH:mm:ss}] [{CurrentUser()}] Экспорт сводки за {m:D2}.{y} (формат: {format}, строк: {rows.Count})");
        if (string.Equals(format, "csv", StringComparison.OrdinalIgnoreCase))
        {
            var csv = _excelService.BuildMonthlySummaryCsv(y, m, rows);
            return File(csv, "text/csv; charset=utf-8", $"svodka_{y}_{m:D2}.csv");
        }

        var xlsx = _excelService.BuildMonthlySummaryXlsx(y, m, rows);
        return File(
            xlsx,
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            $"svodka_{y}_{m:D2}.xlsx");
    }

    private string CurrentUser() => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "Гость";
}
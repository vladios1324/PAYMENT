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
public class ResidentsController : ControllerBase
{
    private readonly DatabaseManager _db;
    private readonly IConfiguration _config;
    private readonly ExternalDirectoryService _directory;

    public ResidentsController(
        DatabaseManager db,
        IConfiguration config,
        ExternalDirectoryService directory)
    {
        _db = db;
        _config = config;
        _directory = directory;
    }

    [HttpGet]
    [Authorize(Roles = "admin,accountant")]
    public async Task<IActionResult> GetAll()
    {
        var studentsMap = await EnsureDormitoryStudentsSyncedAsync(forceRefresh: false);

        var residents = await _db.Residents
            .Include(r => r.Tariff)
            .Include(r => r.User)
            .ToListAsync();

        var items = residents
            .OrderByDescending(r => r.User?.IsActive ?? true)
            .ThenBy(r => r.Id)
            .Select(r =>
            {
                ExternalPersonInfo? ext = null;
                if (r.User?.IdUser != null)
                    studentsMap.TryGetValue(r.User.IdUser, out ext);

                return new
                {
                    r.Id,
                    IdUser = r.User?.IdUser,
                    IsActive = r.User?.IsActive ?? true,
                    FullName = ext?.FullName,
                    GroupName = ext?.GroupName,
                    Email = ext?.Email,
                    Phone = ext?.Phone,
                    r.TariffId,
                    TariffName = r.Tariff.CategoryName,
                    TariffTotal = r.Tariff.RentAmount + r.Tariff.UtilitiesAmount,
                    r.BenefitDoc,
                    r.SyncedAt,
                    r.CreatedAt
                };
            });

        Trace.WriteLine($"[{DateTime.Now:dd.MM.yyyy HH:mm:ss}] [{CurrentUser()}] Просмотр списка жильцов (всего: {residents.Count})");
        return Ok(items);
    }

    [HttpPost("sync")]
    [Authorize(Roles = "admin,accountant")]
    public async Task<IActionResult> SyncDormitory()
    {
        var (total, addedIds, deactivated, reactivated) = await SyncDormitoryStudentsInternalAsync(forceRefresh: true);
        Trace.WriteLine($"[{DateTime.Now:dd.MM.yyyy HH:mm:ss}] [{CurrentUser()}] Синхронизация жильцов: получено {total}, добавлено {addedIds.Count}, отключено {deactivated}, восстановлено {reactivated}");
        return Ok(new UsersSyncResultDto(total, addedIds.Count, total - addedIds.Count, addedIds, deactivated, reactivated));
    }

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

        var studentsMap = await _directory.GetDormitoryStudentsMapAsync();
        ExternalPersonInfo? ext = null;
        if (resident.User?.IdUser != null)
            studentsMap.TryGetValue(resident.User.IdUser, out ext);

        Trace.WriteLine($"[{DateTime.Now:dd.MM.yyyy HH:mm:ss}] [{CurrentUser()}] Просмотр жильца #{id}");
        return Ok(new
        {
            resident.Id,
            IdUser = resident.User?.IdUser,
            IsActive = resident.User?.IsActive ?? true,
            FullName = ext?.FullName,
            GroupName = ext?.GroupName,
            Email = ext?.Email,
            Phone = ext?.Phone,
            resident.TariffId,
            TariffName = resident.Tariff.CategoryName,
            TariffTotal = resident.Tariff.RentAmount + resident.Tariff.UtilitiesAmount,
            resident.BenefitDoc,
            resident.SyncedAt,
            resident.CreatedAt
        });
    }

    [HttpGet("{id:int}/balance")]
    [Authorize(Roles = "admin,accountant,student")]
    public async Task<IActionResult> GetBalance(uint id)
    {
        if (IsForbiddenForStudent(id))
            return Forbid();

        var balance = await _db.ResidentBalances.FirstOrDefaultAsync(b => b.ResidentId == id);
        if (balance is null)
            return NotFound("Баланс не найден.");

        var studentsMap = await _directory.GetDormitoryStudentsMapAsync();
        ExternalPersonInfo? ext = null;
        if (balance.IdUser != null)
            studentsMap.TryGetValue(balance.IdUser, out ext);

        Trace.WriteLine($"[{DateTime.Now:dd.MM.yyyy HH:mm:ss}] [{CurrentUser()}] Просмотр баланса жильца #{id} (баланс: {balance.Balance:F2} руб.)");
        return Ok(new
        {
            balance.ResidentId,
            balance.IdUser,
            FullName = ext?.FullName,
            GroupName = ext?.GroupName,
            balance.TariffId,
            balance.CategoryName,
            balance.TotalCharged,
            balance.TotalPaidVerified,
            balance.Balance
        });
    }

    [HttpGet("debtors")]
    [Authorize(Roles = "admin,accountant")]
    public async Task<IActionResult> GetDebtors()
    {
        var studentsMap = await _directory.GetDormitoryStudentsMapAsync();
        var debtors = await _db.ResidentBalances
            .Where(b => b.Balance > 0)
            .OrderByDescending(b => b.Balance)
            .ToListAsync();

        var items = debtors.Select(b =>
        {
            ExternalPersonInfo? ext = null;
            if (b.IdUser != null)
                studentsMap.TryGetValue(b.IdUser, out ext);

            return new
            {
                b.ResidentId,
                b.IdUser,
                FullName = ext?.FullName,
                GroupName = ext?.GroupName,
                b.TariffId,
                b.CategoryName,
                b.TotalCharged,
                b.TotalPaidVerified,
                b.Balance
            };
        });
        Trace.WriteLine($"[{DateTime.Now:dd.MM.yyyy HH:mm:ss}] [{CurrentUser()}] Просмотр списка должников (всего: {debtors.Count})");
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
        Trace.WriteLine($"[{DateTime.Now:dd.MM.yyyy HH:mm:ss}] [{CurrentUser()}] Добавлен жилец #{entity.Id} (тариф #{entity.TariffId})");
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
        Trace.WriteLine($"[{DateTime.Now:dd.MM.yyyy HH:mm:ss}] [{CurrentUser()}] Обновлен жилец #{id} (тариф #{dto.TariffId}, льгота: {dto.BenefitDoc ?? "нет"})");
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
            Trace.WriteLine($"[{DateTime.Now:dd.MM.yyyy HH:mm:ss}] [{CurrentUser()}] Удален жилец #{id}");
            return NoContent();
        }
        catch (DbUpdateException)
        {
            Trace.WriteLine($"[{DateTime.Now:dd.MM.yyyy HH:mm:ss}] [{CurrentUser()}] Ошибка удаления жильца #{id}: есть история операций");
            return Conflict("Нельзя удалить жильца с историей операций.");
        }
    }

    private async Task<Dictionary<string, ExternalPersonInfo>> EnsureDormitoryStudentsSyncedAsync(bool forceRefresh)
    {
        await SyncDormitoryStudentsInternalAsync(forceRefresh);
        return await _directory.GetDormitoryStudentsMapAsync();
    }

    private async Task<(int Total, List<string> AddedIds, int Deactivated, int Reactivated)> SyncDormitoryStudentsInternalAsync(bool forceRefresh)
    {
        var studentsMap = await _directory.GetDormitoryStudentsMapAsync(forceRefresh);
        if (studentsMap.Count == 0)
            return (0, new List<string>(), 0, 0);

        var defaultTariffId = _config.GetValue<uint>("StudentsApi:DefaultTariffId", 1);
        if (!await _db.Tariffs.AnyAsync(t => t.Id == defaultTariffId))
            defaultTariffId = await _db.Tariffs.Select(t => t.Id).FirstOrDefaultAsync();

        if (defaultTariffId == 0)
            return (studentsMap.Count, new List<string>(), 0, 0);

        var studentRoleId = await _db.Roles
            .Where(r => r.Code.ToLower() == "student")
            .Select(r => r.Id)
            .FirstOrDefaultAsync();
        if (studentRoleId == 0)
            studentRoleId = 3u;

        var existingUsers = (await _db.Users.ToListAsync())
            .ToDictionary(u => u.IdUser, StringComparer.OrdinalIgnoreCase);

        var addedIds = new List<string>();
        int deactivated = 0;
        int reactivated = 0;
        var hasChanges = false;

        foreach (var st in studentsMap.Values)
        {
            if (existingUsers.TryGetValue(st.IdUser, out var existing))
            {
                if (existing.IsActive != true)
                {
                    existing.IsActive = true;
                    reactivated++;
                    hasChanges = true;
                }

                if (!existing.ResidentId.HasValue)
                {
                    existing.Resident = new Resident
                    {
                        TariffId = defaultTariffId,
                        SyncedAt = DateTime.Now
                    };
                    hasChanges = true;
                }
                continue;
            }

            _db.Users.Add(new User
            {
                IdUser = st.IdUser,
                RoleId = studentRoleId,
                Resident = new Resident
                {
                    TariffId = defaultTariffId,
                    SyncedAt = DateTime.Now
                },
                IsActive = true
            });

            addedIds.Add(st.IdUser);
            hasChanges = true;
        }

        foreach (var existing in existingUsers.Values)
        {
            if (!existing.ResidentId.HasValue)
                continue;

            if (!studentsMap.ContainsKey(existing.IdUser) && existing.IsActive != false)
            {
                existing.IsActive = false;
                deactivated++;
                hasChanges = true;
            }
        }

        if (hasChanges)
            await _db.SaveChangesAsync();

        return (studentsMap.Count, addedIds, deactivated, reactivated);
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
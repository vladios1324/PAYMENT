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
public class PaymentsController : ControllerBase
{
    private static readonly HashSet<string> AllowedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".png", ".webp", ".pdf"
    };

    private readonly DatabaseManager _db;
    private readonly ExternalDirectoryService _directory;
    private readonly GigaChatService _gigaChat;

    public PaymentsController(
        DatabaseManager db,
        ExternalDirectoryService directory,
        GigaChatService gigaChat)
    {
        _db = db;
        _directory = directory;
        _gigaChat = gigaChat;
    }

    [HttpGet]
    [Authorize(Roles = "admin,accountant")]
    public async Task<IActionResult> GetAll()
    {
        var names = await _directory.GetAllNamesAsync();
        var payments = await _db.Payments.OrderByDescending(p => p.CreatedAt).ToListAsync();
        Trace.WriteLine($"[{DateTime.Now:dd.MM.yyyy HH:mm:ss}] [{CurrentUser()}] Просмотр всех платежей (всего: {payments.Count})");
        return Ok(MapPayments(payments, names));
    }

    [HttpGet("resident/{residentId:int}")]
    [Authorize(Roles = "admin,accountant,student")]
    public async Task<IActionResult> GetByResident(uint residentId)
    {
        if (IsForbiddenForStudent(residentId))
            return Forbid();

        var names = await _directory.GetAllNamesAsync();
        var payments = await _db.Payments
            .Where(p => p.ResidentId == residentId)
            .OrderByDescending(p => p.CreatedAt)
            .ToListAsync();
        Trace.WriteLine($"[{DateTime.Now:dd.MM.yyyy HH:mm:ss}] [{CurrentUser()}] Просмотр платежей жильца #{residentId} (всего: {payments.Count})");
        return Ok(MapPayments(payments, names));
    }

    [HttpGet("unverified")]
    [Authorize(Roles = "admin,accountant")]
    public async Task<IActionResult> GetUnverified()
    {
        var names = await _directory.GetAllNamesAsync();
        var payments = await _db.Payments
            .Where(p => !p.IsVerified)
            .OrderBy(p => p.CreatedAt)
            .ToListAsync();
        Trace.WriteLine($"[{DateTime.Now:dd.MM.yyyy HH:mm:ss}] [{CurrentUser()}] Просмотр неподтвержденных платежей (всего: {payments.Count})");
        return Ok(MapPayments(payments, names));
    }

    [HttpPost("submit-receipt")]
    [Authorize(Roles = "admin,accountant,student")]
    [RequestSizeLimit(10 * 1024 * 1024)]
    [Consumes("multipart/form-data")]
    public async Task<IActionResult> SubmitReceipt(
        [FromForm] SubmitReceiptRequest request,
        CancellationToken ct)
    {
        var file = request.File;
        var residentId = request.ResidentId;

        uint targetResidentId;
        if (User.IsInRole("student"))
        {
            var claimVal = User.FindFirstValue("resident_id");
            if (!uint.TryParse(claimVal, out targetResidentId))
                return Forbid();
        }
        else
        {
            if (!residentId.HasValue || residentId.Value == 0)
                return BadRequest("Укажите жильца.");
            targetResidentId = residentId.Value;
        }

        if (file is null || file.Length == 0)
            return BadRequest("Файл чека не передан.");

        if (file.Length > 10 * 1024 * 1024)
            return BadRequest("Размер файла не должен превышать 10 МБ.");

        var ext = Path.GetExtension(file.FileName);
        if (string.IsNullOrWhiteSpace(ext) || !AllowedExtensions.Contains(ext))
            return BadRequest("Допустимы только файлы форматов PDF, JPG, PNG или WEBP.");

        var uploadsDir = GetReceiptsDirectory();
        Directory.CreateDirectory(uploadsDir);

        var safeFileName = $"{DateTime.UtcNow:yyyyMMdd_HHmmss}_{Guid.NewGuid():N}{ext.ToLowerInvariant()}";
        var fullPath = Path.Combine(uploadsDir, safeFileName);

        await using (var stream = new FileStream(fullPath, FileMode.Create, FileAccess.Write))
        {
            await file.CopyToAsync(stream, ct);
        }

        ParsedReceiptDto parsed;
        try
        {
            parsed = await _gigaChat.ParseReceiptAsync(fullPath, ext, ct);
        }
        catch (Exception ex)
        {
            if (System.IO.File.Exists(fullPath))
                System.IO.File.Delete(fullPath);
            Trace.WriteLine($"[{DateTime.Now:dd.MM.yyyy HH:mm:ss}] [{CurrentUser()}] Ошибка распознавания чека через GigaChat (жилец #{targetResidentId}): {ex.Message}");
            return StatusCode(502, $"Не удалось распознать чек через GigaChat: {ex.Message}");
        }

        if (parsed.Amount <= 0)
        {
            if (System.IO.File.Exists(fullPath))
                System.IO.File.Delete(fullPath);
            return BadRequest("GigaChat не смог определить сумму платежа на чеке. Проверьте файл и попробуйте снова.");
        }

        var entity = new Payment
        {
            ResidentId = targetResidentId,
            ChargeId = null,
            Amount = parsed.Amount,
            ServiceRecipient = parsed.ServiceRecipient,
            PaymentPurpose = parsed.PaymentPurpose,
            ReceiptNumber = parsed.ReceiptNumber,
            ReceiptUrl = $"/api/payments/receipts/{safeFileName}",
            IsVerified = false
        };

        _db.Payments.Add(entity);
        await _db.SaveChangesAsync(ct);
        Trace.WriteLine($"[{DateTime.Now:dd.MM.yyyy HH:mm:ss}] [{CurrentUser()}] Загружен и распознан чек (GigaChat): платеж #{entity.Id}, жилец #{entity.ResidentId}, сумма {entity.Amount:F2} руб., файл {safeFileName}");

        return CreatedAtAction(nameof(GetByResident), new { residentId = entity.ResidentId }, new
        {
            entity.Id,
            entity.ResidentId,
            entity.ChargeId,
            entity.Amount,
            entity.ServiceRecipient,
            entity.PaymentPurpose,
            entity.ReceiptNumber,
            entity.ReceiptUrl,
            entity.IsVerified,
            entity.VerifiedByUserId,
            entity.CreatedAt
        });
    }

    [HttpPost("upload-receipt")]
    [Authorize(Roles = "admin,accountant,student")]
    [RequestSizeLimit(10 * 1024 * 1024)]
    public async Task<IActionResult> UploadReceipt(IFormFile? file)
    {
        if (file is null || file.Length == 0)
            return BadRequest("Файл чека не передан.");

        if (file.Length > 10 * 1024 * 1024)
            return BadRequest("Размер файла не должен превышать 10 МБ.");

        var ext = Path.GetExtension(file.FileName);
        if (string.IsNullOrWhiteSpace(ext) || !AllowedExtensions.Contains(ext))
            return BadRequest("Допустимы только файлы форматов JPG, PNG, WEBP или PDF.");

        var uploadsDir = GetReceiptsDirectory();
        Directory.CreateDirectory(uploadsDir);

        var safeFileName = $"{DateTime.UtcNow:yyyyMMdd_HHmmss}_{Guid.NewGuid():N}{ext.ToLowerInvariant()}";
        var fullPath = Path.Combine(uploadsDir, safeFileName);

        await using (var stream = new FileStream(fullPath, FileMode.Create, FileAccess.Write))
        {
            await file.CopyToAsync(stream);
        }

        Trace.WriteLine($"[{DateTime.Now:dd.MM.yyyy HH:mm:ss}] [{CurrentUser()}] Загружен файл чека: {safeFileName}");
        return Ok(new ReceiptUploadResultDto($"/api/payments/receipts/{safeFileName}", safeFileName));
    }

    [HttpGet("receipts/{fileName}")]
    [Authorize(Roles = "admin,accountant,student")]
    public IActionResult GetReceiptFile(string fileName)
    {
        var safeName = Path.GetFileName(fileName);
        if (string.IsNullOrWhiteSpace(safeName))
            return BadRequest("Некорректное имя файла.");

        var fullPath = Path.Combine(GetReceiptsDirectory(), safeName);
        if (!System.IO.File.Exists(fullPath))
            return NotFound("Файл чека не найден.");

        var ext = Path.GetExtension(safeName).ToLowerInvariant();
        var contentType = ext switch
        {
            ".pdf" => "application/pdf",
            ".png" => "image/png",
            ".webp" => "image/webp",
            ".jpg" or ".jpeg" => "image/jpeg",
            _ => "application/octet-stream"
        };

        Trace.WriteLine($"[{DateTime.Now:dd.MM.yyyy HH:mm:ss}] [{CurrentUser()}] Просмотр файла чека: {safeName}");
        return PhysicalFile(fullPath, contentType, safeName, enableRangeProcessing: true);
    }

    [HttpPost]
    [Authorize(Roles = "admin,accountant,student")]
    public async Task<IActionResult> Create(PaymentDto dto)
    {
        if (IsForbiddenForStudent(dto.ResidentId))
            return Forbid();

        var entity = new Payment
        {
            ResidentId = dto.ResidentId,
            ChargeId = dto.ChargeId,
            Amount = dto.Amount,
            ServiceRecipient = dto.ServiceRecipient,
            PaymentPurpose = dto.PaymentPurpose,
            ReceiptNumber = dto.ReceiptNumber,
            ReceiptUrl = dto.ReceiptUrl,
            IsVerified = false
        };

        _db.Payments.Add(entity);
        await _db.SaveChangesAsync();
        Trace.WriteLine($"[{DateTime.Now:dd.MM.yyyy HH:mm:ss}] [{CurrentUser()}] Создан платеж #{entity.Id} для жильца #{entity.ResidentId} на сумму {entity.Amount:F2} руб.");
        return CreatedAtAction(nameof(GetByResident), new { residentId = entity.ResidentId }, entity);
    }

    [HttpPatch("{id:long}/verify")]
    [Authorize(Roles = "admin,accountant")]
    public async Task<IActionResult> Verify(ulong id, PaymentVerifyDto dto)
    {
        var entity = await _db.Payments.FindAsync(id);
        if (entity is null)
            return NotFound("Платеж не найден.");

        entity.IsVerified = dto.IsVerified;
        entity.VerifiedByUserId = dto.VerifiedByUserId;
        await _db.SaveChangesAsync();

        Trace.WriteLine($"[{DateTime.Now:dd.MM.yyyy HH:mm:ss}] [{CurrentUser()}] Изменен статус платежа #{entity.Id}: {(entity.IsVerified ? "Подтвержден" : "Отклонен")}");
        return Ok(new { entity.Id, entity.IsVerified, entity.VerifiedByUserId });
    }

    [HttpDelete("{id:long}")]
    [Authorize(Roles = "admin,accountant")]
    public async Task<IActionResult> Delete(ulong id)
    {
        var entity = await _db.Payments.FindAsync(id);
        if (entity is null)
            return NotFound("Платеж не найден.");

        _db.Payments.Remove(entity);
        await _db.SaveChangesAsync();
        Trace.WriteLine($"[{DateTime.Now:dd.MM.yyyy HH:mm:ss}] [{CurrentUser()}] Удален платеж #{id} (жилец #{entity.ResidentId}, сумма {entity.Amount:F2} руб.)");
        return NoContent();
    }

    private static IEnumerable<object> MapPayments(List<Payment> payments, Dictionary<string, string> names)
    {
        return payments.Select(p => new
        {
            p.Id,
            p.ResidentId,
            p.ChargeId,
            p.Amount,
            p.ServiceRecipient,
            p.PaymentPurpose,
            p.ReceiptNumber,
            p.ReceiptUrl,
            p.IsVerified,
            p.VerifiedByUserId,
            VerifiedByName = p.VerifiedByUserId != null ? names.GetValueOrDefault(p.VerifiedByUserId) : null,
            p.CreatedAt
        });
    }

    private static string GetReceiptsDirectory() =>
        Path.Combine(AppContext.BaseDirectory, "uploads", "receipts");

    private string CurrentUser() => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "Гость";

    private bool IsForbiddenForStudent(uint targetResidentId)
    {
        if (!User.IsInRole("student"))
            return false;
        var claimVal = User.FindFirstValue("resident_id");
        return !uint.TryParse(claimVal, out var myResidentId) || myResidentId != targetResidentId;
    }
}

public class SubmitReceiptRequest
{
    public IFormFile? File { get; set; }
    public uint? ResidentId { get; set; }
}
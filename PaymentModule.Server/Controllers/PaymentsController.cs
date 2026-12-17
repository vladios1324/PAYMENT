using System.Security.Claims;
using System.Security.Cryptography;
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
        return Ok(MapPayments(payments, names));
    }

    /// <summary>
    /// Шаг 1: загрузка и распознавание чека через GigaChat без сохранения платежа в БД (предпросмотр)
    /// </summary>
    [HttpPost("recognize-receipt")]
    [Authorize(Roles = "admin,accountant,student")]
    [RequestSizeLimit(10 * 1024 * 1024)]
    [Consumes("multipart/form-data")]
    public async Task<IActionResult> RecognizeReceipt(
        [FromForm] RecognizeReceiptRequest request,
        CancellationToken ct)
    {
        var file = request.File;
        if (file is null || file.Length == 0)
            return BadRequest("Файл чека не передан.");

        if (file.Length > 10 * 1024 * 1024)
            return BadRequest("Размер файла не должен превышать 10 МБ.");

        var ext = Path.GetExtension(file.FileName);
        if (string.IsNullOrWhiteSpace(ext) || !AllowedExtensions.Contains(ext))
            return BadRequest("Допустимы только файлы форматов PDF, JPG, PNG или WEBP.");

        // Проверка 1: дубликат по SHA-256 хэшу файла (до вызова GigaChat)
        string fileHash;
        await using (var hashStream = file.OpenReadStream())
        {
            var hashBytes = await SHA256.HashDataAsync(hashStream, ct);
            fileHash = Convert.ToHexString(hashBytes).ToLowerInvariant();
        }

        var hashUrlPrefix = $"/api/payments/receipts/{fileHash}_";
        var duplicateByFile = await _db.Payments
            .AsNoTracking()
            .AnyAsync(p =>
                (!request.ExcludePaymentId.HasValue || p.Id != request.ExcludePaymentId.Value) &&
                p.ReceiptUrl != null &&
                p.ReceiptUrl.StartsWith(hashUrlPrefix), ct);

        if (duplicateByFile)
            return Conflict("Этот файл чека уже был загружен ранее. Повторная отправка одного и того же чека запрещена.");

        var uploadsDir = GetReceiptsDirectory();
        Directory.CreateDirectory(uploadsDir);

        var safeFileName = $"{fileHash}_{DateTime.UtcNow:yyyyMMdd_HHmmss}_{Guid.NewGuid():N}{ext.ToLowerInvariant()}";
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
            return StatusCode(502, $"Не удалось распознать чек через GigaChat: {ex.Message}");
        }

        if (parsed.Amount <= 0)
        {
            if (System.IO.File.Exists(fullPath))
                System.IO.File.Delete(fullPath);
            return BadRequest("GigaChat не смог определить сумму платежа на чеке. Проверьте файл и попробуйте снова.");
        }

        // Проверка 2: дубликат по номеру чека (СУИП / СБП ID / УПНО)
        var normalizedReceiptNumber = NormalizeReceiptNumber(parsed.ReceiptNumber);
        if (!string.IsNullOrEmpty(normalizedReceiptNumber))
        {
            var duplicateByNumber = await ExistsReceiptNumberAsync(normalizedReceiptNumber, request.ExcludePaymentId, ct);
            if (duplicateByNumber)
            {
                if (System.IO.File.Exists(fullPath))
                    System.IO.File.Delete(fullPath);
                return Conflict($"Чек с номером {normalizedReceiptNumber} уже был загружен ранее. Повторная отправка запрещена.");
            }
        }

        return Ok(new RecognizedReceiptPreviewDto(
            parsed.Amount,
            parsed.ServiceRecipient,
            parsed.PaymentPurpose,
            normalizedReceiptNumber ?? parsed.ReceiptNumber,
            $"/api/payments/receipts/{safeFileName}"));
    }

    /// <summary>
    /// Шаг 2: подтверждение и отправка ранее распознанного чека на проверку бухгалтеру
    /// </summary>
    [HttpPost("confirm-receipt")]
    [Authorize(Roles = "admin,accountant,student")]
    public async Task<IActionResult> ConfirmReceipt([FromBody] ConfirmReceiptDto dto, CancellationToken ct)
    {
        uint targetResidentId;
        if (User.IsInRole("student"))
        {
            var claimVal = User.FindFirstValue("resident_id");
            if (!uint.TryParse(claimVal, out targetResidentId))
                return Forbid();
        }
        else
        {
            if (!dto.ResidentId.HasValue || dto.ResidentId.Value == 0)
                return BadRequest("Укажите жильца.");
            targetResidentId = dto.ResidentId.Value;
        }

        if (dto.Amount <= 0)
            return BadRequest("Сумма платежа должна быть больше нуля.");

        var safeFileName = ExtractSafeFileName(dto.ReceiptUrl);
        if (string.IsNullOrWhiteSpace(safeFileName))
            return BadRequest("Некорректная ссылка на файл чека.");

        var fullPath = Path.Combine(GetReceiptsDirectory(), safeFileName);
        if (!System.IO.File.Exists(fullPath))
            return BadRequest("Файл чека не найден на сервере. Повторите распознавание.");

        var hashPrefix = ExtractHashPrefix(safeFileName);
        if (hashPrefix != null)
        {
            var duplicateByFile = await _db.Payments
                .AsNoTracking()
                .AnyAsync(p => p.ReceiptUrl != null && p.ReceiptUrl.StartsWith($"/api/payments/receipts/{hashPrefix}_"), ct);

            if (duplicateByFile)
                return Conflict("Этот файл чека уже был отправлен ранее.");
        }

        var normalizedReceiptNumber = NormalizeReceiptNumber(dto.ReceiptNumber);
        if (!string.IsNullOrEmpty(normalizedReceiptNumber))
        {
            if (await ExistsReceiptNumberAsync(normalizedReceiptNumber, null, ct))
                return Conflict($"Чек с номером {normalizedReceiptNumber} уже был отправлен ранее.");
        }

        var entity = new Payment
        {
            ResidentId = targetResidentId,
            ChargeId = null,
            Amount = dto.Amount,
            ServiceRecipient = dto.ServiceRecipient,
            PaymentPurpose = dto.PaymentPurpose,
            ReceiptNumber = normalizedReceiptNumber ?? dto.ReceiptNumber,
            ReceiptUrl = $"/api/payments/receipts/{safeFileName}",
            IsVerified = false
        };

        _db.Payments.Add(entity);
        await _db.SaveChangesAsync(ct);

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

    /// <summary>
    /// Замена чека у ранее отправленного неподтверждённого платежа
    /// </summary>
    [HttpPut("{id:long}/receipt")]
    [Authorize(Roles = "admin,accountant,student")]
    public async Task<IActionResult> UpdateReceipt(ulong id, [FromBody] ConfirmReceiptDto dto, CancellationToken ct)
    {
        var entity = await _db.Payments.FindAsync(new object[] { id }, ct);
        if (entity is null)
            return NotFound("Платеж не найден.");

        if (IsForbiddenForStudent(entity.ResidentId))
            return Forbid();

        if (entity.IsVerified)
            return BadRequest("Нельзя изменить чек у уже подтверждённого платежа.");

        if (dto.Amount <= 0)
            return BadRequest("Сумма платежа должна быть больше нуля.");

        var safeFileName = ExtractSafeFileName(dto.ReceiptUrl);
        if (string.IsNullOrWhiteSpace(safeFileName))
            return BadRequest("Некорректная ссылка на файл чека.");

        var fullPath = Path.Combine(GetReceiptsDirectory(), safeFileName);
        if (!System.IO.File.Exists(fullPath))
            return BadRequest("Файл чека не найден на сервере. Повторите распознавание.");

        var hashPrefix = ExtractHashPrefix(safeFileName);
        if (hashPrefix != null)
        {
            var duplicateByFile = await _db.Payments
                .AsNoTracking()
                .AnyAsync(p => p.Id != entity.Id && p.ReceiptUrl != null && p.ReceiptUrl.StartsWith($"/api/payments/receipts/{hashPrefix}_"), ct);

            if (duplicateByFile)
                return Conflict("Этот файл чека уже используется в другом платеже.");
        }

        var normalizedReceiptNumber = NormalizeReceiptNumber(dto.ReceiptNumber);
        if (!string.IsNullOrEmpty(normalizedReceiptNumber))
        {
            if (await ExistsReceiptNumberAsync(normalizedReceiptNumber, entity.Id, ct))
                return Conflict($"Чек с номером {normalizedReceiptNumber} уже используется в другом платеже.");
        }

        var oldReceiptUrl = entity.ReceiptUrl;

        if (!User.IsInRole("student") && dto.ResidentId.HasValue && dto.ResidentId.Value > 0)
            entity.ResidentId = dto.ResidentId.Value;

        entity.Amount = dto.Amount;
        entity.ServiceRecipient = dto.ServiceRecipient;
        entity.PaymentPurpose = dto.PaymentPurpose;
        entity.ReceiptNumber = normalizedReceiptNumber ?? dto.ReceiptNumber;
        entity.ReceiptUrl = $"/api/payments/receipts/{safeFileName}";

        await _db.SaveChangesAsync(ct);

        if (!string.Equals(oldReceiptUrl, entity.ReceiptUrl, StringComparison.OrdinalIgnoreCase))
            await TryDeleteReceiptFileIfUnusedAsync(oldReceiptUrl, entity.Id, ct);

        return Ok(new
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

        return PhysicalFile(fullPath, contentType, safeName, enableRangeProcessing: true);
    }

    [HttpPost]
    [Authorize(Roles = "admin,accountant,student")]
    public async Task<IActionResult> Create(PaymentDto dto, CancellationToken ct)
    {
        if (IsForbiddenForStudent(dto.ResidentId))
            return Forbid();

        var normalizedReceiptNumber = NormalizeReceiptNumber(dto.ReceiptNumber);
        if (!string.IsNullOrEmpty(normalizedReceiptNumber))
        {
            if (await ExistsReceiptNumberAsync(normalizedReceiptNumber, null, ct))
                return Conflict($"Чек с номером {normalizedReceiptNumber} уже существует в системе.");
        }

        var entity = new Payment
        {
            ResidentId = dto.ResidentId,
            ChargeId = dto.ChargeId,
            Amount = dto.Amount,
            ServiceRecipient = dto.ServiceRecipient,
            PaymentPurpose = dto.PaymentPurpose,
            ReceiptNumber = normalizedReceiptNumber ?? dto.ReceiptNumber,
            ReceiptUrl = dto.ReceiptUrl,
            IsVerified = false
        };

        _db.Payments.Add(entity);
        await _db.SaveChangesAsync(ct);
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

        return Ok(new { entity.Id, entity.IsVerified, entity.VerifiedByUserId });
    }

    [HttpDelete("{id:long}")]
    [Authorize(Roles = "admin,accountant,student")]
    public async Task<IActionResult> Delete(ulong id, CancellationToken ct)
    {
        var entity = await _db.Payments.FindAsync(new object[] { id }, ct);
        if (entity is null)
            return NotFound("Платеж не найден.");

        if (User.IsInRole("student"))
        {
            if (IsForbiddenForStudent(entity.ResidentId))
                return Forbid();
            if (entity.IsVerified)
                return BadRequest("Нельзя удалить уже подтверждённый платёж.");
        }

        var oldReceiptUrl = entity.ReceiptUrl;
        _db.Payments.Remove(entity);
        await _db.SaveChangesAsync(ct);

        await TryDeleteReceiptFileIfUnusedAsync(oldReceiptUrl, id, ct);
        return NoContent();
    }

    private async Task<bool> ExistsReceiptNumberAsync(string normalizedNumber, ulong? excludePaymentId, CancellationToken ct)
    {
        var query = _db.Payments
            .AsNoTracking()
            .Where(p => p.ReceiptNumber != null && p.ReceiptNumber != "");

        if (excludePaymentId.HasValue)
            query = query.Where(p => p.Id != excludePaymentId.Value);

        var existingNumbers = await query.Select(p => p.ReceiptNumber!).ToListAsync(ct);
        return existingNumbers.Any(n =>
            string.Equals(NormalizeReceiptNumber(n), normalizedNumber, StringComparison.OrdinalIgnoreCase));
    }

    private async Task TryDeleteReceiptFileIfUnusedAsync(string? receiptUrl, ulong? excludePaymentId, CancellationToken ct)
    {
        var safeName = ExtractSafeFileName(receiptUrl);
        if (string.IsNullOrWhiteSpace(safeName))
            return;

        var stillUsed = await _db.Payments
            .AsNoTracking()
            .AnyAsync(p =>
                (!excludePaymentId.HasValue || p.Id != excludePaymentId.Value) &&
                p.ReceiptUrl == receiptUrl, ct);

        if (stillUsed)
            return;

        var fullPath = Path.Combine(GetReceiptsDirectory(), safeName);
        if (System.IO.File.Exists(fullPath))
        {
            try { System.IO.File.Delete(fullPath); }
            catch { /* не блокируем ответ при ошибке удаления файла */ }
        }
    }

    private static string? ExtractSafeFileName(string? receiptUrl)
    {
        if (string.IsNullOrWhiteSpace(receiptUrl))
            return null;
        return Path.GetFileName(receiptUrl.Trim());
    }

    private static string? ExtractHashPrefix(string safeFileName)
    {
        var idx = safeFileName.IndexOf('_');
        if (idx == 64)
            return safeFileName[..64];
        return null;
    }

    private static string? NormalizeReceiptNumber(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;

        var cleaned = new string(value.Where(c => !char.IsWhiteSpace(c)).ToArray()).ToUpperInvariant();
        return cleaned.Length > 0 ? cleaned : null;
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

    private bool IsForbiddenForStudent(uint targetResidentId)
    {
        if (!User.IsInRole("student"))
            return false;
        var claimVal = User.FindFirstValue("resident_id");
        return !uint.TryParse(claimVal, out var myResidentId) || myResidentId != targetResidentId;
    }
}

public class RecognizeReceiptRequest
{
    public IFormFile? File { get; set; }
    public ulong? ExcludePaymentId { get; set; }
}

public record RecognizedReceiptPreviewDto(
    decimal Amount,
    string? ServiceRecipient,
    string? PaymentPurpose,
    string? ReceiptNumber,
    string ReceiptUrl);

public record ConfirmReceiptDto(
    uint? ResidentId,
    decimal Amount,
    string? ServiceRecipient,
    string? PaymentPurpose,
    string? ReceiptNumber,
    string ReceiptUrl);
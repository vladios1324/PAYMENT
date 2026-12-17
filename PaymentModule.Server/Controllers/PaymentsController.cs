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
        var payments = await _db.Payments
            .AsNoTracking()
            .OrderByDescending(p => p.CreatedAt)
            .Select(p => new PaymentListProjection(
                p.Id, p.ResidentId, p.ChargeId, p.Amount,
                p.ServiceRecipient, p.PaymentPurpose, p.ReceiptNumber,
                p.ReceiptUrl, p.IsVerified, p.VerifiedByUserId, p.CreatedAt))
            .ToListAsync();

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
            .AsNoTracking()
            .Where(p => p.ResidentId == residentId)
            .OrderByDescending(p => p.CreatedAt)
            .Select(p => new PaymentListProjection(
                p.Id, p.ResidentId, p.ChargeId, p.Amount,
                p.ServiceRecipient, p.PaymentPurpose, p.ReceiptNumber,
                p.ReceiptUrl, p.IsVerified, p.VerifiedByUserId, p.CreatedAt))
            .ToListAsync();

        return Ok(MapPayments(payments, names));
    }

    [HttpGet("unverified")]
    [Authorize(Roles = "admin,accountant")]
    public async Task<IActionResult> GetUnverified()
    {
        var names = await _directory.GetAllNamesAsync();
        var payments = await _db.Payments
            .AsNoTracking()
            .Where(p => !p.IsVerified)
            .OrderBy(p => p.CreatedAt)
            .Select(p => new PaymentListProjection(
                p.Id, p.ResidentId, p.ChargeId, p.Amount,
                p.ServiceRecipient, p.PaymentPurpose, p.ReceiptNumber,
                p.ReceiptUrl, p.IsVerified, p.VerifiedByUserId, p.CreatedAt))
            .ToListAsync();

        return Ok(MapPayments(payments, names));
    }

    /// <summary>
    /// распознавание чека через GigaChat без сохранения в БД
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

        string fileHash;
        await using (var hashStream = file.OpenReadStream())
        {
            var hashBytes = await SHA256.HashDataAsync(hashStream, ct);
            fileHash = Convert.ToHexString(hashBytes).ToLowerInvariant();
        }

        if (await ExistsFileHashAsync(fileHash, request.ExcludePaymentId, ct))
            return Conflict("Этот файл чека уже был загружен ранее. Повторная отправка одного и того же чека запрещена.");

        var pendingDir = GetPendingReceiptsDirectory();
        Directory.CreateDirectory(pendingDir);

        var safeFileName = $"{fileHash}_{DateTime.UtcNow:yyyyMMdd_HHmmss}_{Guid.NewGuid():N}{ext.ToLowerInvariant()}";
        var fullPath = Path.Combine(pendingDir, safeFileName);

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
            TryDeleteFile(fullPath);
            return StatusCode(502, $"Не удалось распознать чек через GigaChat: {ex.Message}");
        }

        if (parsed.Amount <= 0)
        {
            TryDeleteFile(fullPath);
            return BadRequest("GigaChat не смог определить сумму платежа на чеке. Проверьте файл и попробуйте снова.");
        }

        var normalizedReceiptNumber = NormalizeReceiptNumber(parsed.ReceiptNumber);
        if (!string.IsNullOrEmpty(normalizedReceiptNumber))
        {
            if (await ExistsReceiptNumberAsync(normalizedReceiptNumber, request.ExcludePaymentId, ct))
            {
                TryDeleteFile(fullPath);
                return Conflict($"Чек с номером {normalizedReceiptNumber} уже был загружен ранее. Повторная отправка запрещена.");
            }
        }

        return Ok(new RecognizedReceiptPreviewDto(
            parsed.Amount,
            parsed.ServiceRecipient,
            parsed.PaymentPurpose,
            normalizedReceiptNumber ?? parsed.ReceiptNumber,
            $"/api/payments/pending/{safeFileName}"));
    }

    /// <summary>
    /// подтверждение и сохранение платежа + самого файла чека в БД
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

        var pendingPath = Path.Combine(GetPendingReceiptsDirectory(), safeFileName);
        if (!System.IO.File.Exists(pendingPath))
            return BadRequest("Временный файл чека не найден. Повторите распознавание.");

        var fileBytes = await System.IO.File.ReadAllBytesAsync(pendingPath, ct);
        var fileHash = Convert.ToHexString(SHA256.HashData(fileBytes)).ToLowerInvariant();
        var contentType = GetContentType(safeFileName);

        if (await ExistsFileHashAsync(fileHash, null, ct))
        {
            TryDeleteFile(pendingPath);
            return Conflict("Этот файл чека уже был отправлен ранее.");
        }

        var normalizedReceiptNumber = NormalizeReceiptNumber(dto.ReceiptNumber);
        if (!string.IsNullOrEmpty(normalizedReceiptNumber))
        {
            if (await ExistsReceiptNumberAsync(normalizedReceiptNumber, null, ct))
            {
                TryDeleteFile(pendingPath);
                return Conflict($"Чек с номером {normalizedReceiptNumber} уже был отправлен ранее.");
            }
        }

        var entity = new Payment
        {
            ResidentId = targetResidentId,
            ChargeId = null,
            Amount = dto.Amount,
            ServiceRecipient = dto.ServiceRecipient,
            PaymentPurpose = dto.PaymentPurpose,
            ReceiptNumber = normalizedReceiptNumber ?? dto.ReceiptNumber,
            ReceiptFileData = fileBytes,
            ReceiptFileName = safeFileName,
            ReceiptContentType = contentType,
            ReceiptFileHash = fileHash,
            IsVerified = false
        };

        _db.Payments.Add(entity);
        await _db.SaveChangesAsync(ct);

        entity.ReceiptUrl = $"/api/payments/{entity.Id}/receipt-file";
        await _db.SaveChangesAsync(ct);

        TryDeleteFile(pendingPath);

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
    /// Замена чека у неподтверждённого платежа с перезаписью файла в БД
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

        var pendingPath = Path.Combine(GetPendingReceiptsDirectory(), safeFileName);
        if (!System.IO.File.Exists(pendingPath))
            return BadRequest("Временный файл чека не найден. Повторите распознавание.");

        var fileBytes = await System.IO.File.ReadAllBytesAsync(pendingPath, ct);
        var fileHash = Convert.ToHexString(SHA256.HashData(fileBytes)).ToLowerInvariant();
        var contentType = GetContentType(safeFileName);

        if (await ExistsFileHashAsync(fileHash, entity.Id, ct))
        {
            TryDeleteFile(pendingPath);
            return Conflict("Этот файл чека уже используется в другом платеже.");
        }

        var normalizedReceiptNumber = NormalizeReceiptNumber(dto.ReceiptNumber);
        if (!string.IsNullOrEmpty(normalizedReceiptNumber))
        {
            if (await ExistsReceiptNumberAsync(normalizedReceiptNumber, entity.Id, ct))
            {
                TryDeleteFile(pendingPath);
                return Conflict($"Чек с номером {normalizedReceiptNumber} уже используется в другом платеже.");
            }
        }

        if (!User.IsInRole("student") && dto.ResidentId.HasValue && dto.ResidentId.Value > 0)
            entity.ResidentId = dto.ResidentId.Value;

        entity.Amount = dto.Amount;
        entity.ServiceRecipient = dto.ServiceRecipient;
        entity.PaymentPurpose = dto.PaymentPurpose;
        entity.ReceiptNumber = normalizedReceiptNumber ?? dto.ReceiptNumber;
        entity.ReceiptFileData = fileBytes;
        entity.ReceiptFileName = safeFileName;
        entity.ReceiptContentType = contentType;
        entity.ReceiptFileHash = fileHash;
        entity.ReceiptUrl = $"/api/payments/{entity.Id}/receipt-file";

        await _db.SaveChangesAsync(ct);
        TryDeleteFile(pendingPath);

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

    /// <summary>
    /// Скачивание файла чека напрямую из БД
    /// </summary>
    [HttpGet("{id:long}/receipt-file")]
    [Authorize(Roles = "admin,accountant,student")]
    public async Task<IActionResult> GetReceiptFileFromDb(ulong id, CancellationToken ct)
    {
        var row = await _db.Payments
            .AsNoTracking()
            .Where(p => p.Id == id)
            .Select(p => new
            {
                p.ResidentId,
                p.ReceiptFileData,
                p.ReceiptFileName,
                p.ReceiptContentType
            })
            .FirstOrDefaultAsync(ct);

        if (row is null)
            return NotFound("Платеж не найден.");

        if (IsForbiddenForStudent(row.ResidentId))
            return Forbid();

        if (row.ReceiptFileData is null || row.ReceiptFileData.Length == 0)
            return NotFound("Файл чека в базе данных отсутствует.");

        var fileName = !string.IsNullOrWhiteSpace(row.ReceiptFileName)
            ? row.ReceiptFileName
            : $"receipt_{id}.pdf";

        var contentType = !string.IsNullOrWhiteSpace(row.ReceiptContentType)
            ? row.ReceiptContentType
            : GetContentType(fileName);

        return File(row.ReceiptFileData, contentType, fileName);
    }

    /// <summary>
    /// Запасной маршрут для старых чеков, загруженных до переноса в БД
    /// </summary>
    [HttpGet("receipts/{fileName}")]
    [Authorize(Roles = "admin,accountant,student")]
    public IActionResult GetLegacyReceiptFile(string fileName)
    {
        var safeName = Path.GetFileName(fileName);
        if (string.IsNullOrWhiteSpace(safeName))
            return BadRequest("Некорректное имя файла.");

        var fullPath = Path.Combine(AppContext.BaseDirectory, "uploads", "receipts", safeName);
        if (!System.IO.File.Exists(fullPath))
            return NotFound("Файл чека не найден.");

        return PhysicalFile(fullPath, GetContentType(safeName), safeName, enableRangeProcessing: true);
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

        _db.Payments.Remove(entity);
        await _db.SaveChangesAsync(ct);
        return NoContent();
    }

    private async Task<bool> ExistsFileHashAsync(string fileHash, ulong? excludePaymentId, CancellationToken ct)
    {
        var legacyPrefix = $"/api/payments/receipts/{fileHash}_";
        return await _db.Payments
            .AsNoTracking()
            .AnyAsync(p =>
                (!excludePaymentId.HasValue || p.Id != excludePaymentId.Value) &&
                (p.ReceiptFileHash == fileHash ||
                 (p.ReceiptUrl != null && p.ReceiptUrl.StartsWith(legacyPrefix))), ct);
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

    private static string GetContentType(string fileName)
    {
        return Path.GetExtension(fileName).ToLowerInvariant() switch
        {
            ".pdf" => "application/pdf",
            ".png" => "image/png",
            ".webp" => "image/webp",
            ".jpg" or ".jpeg" => "image/jpeg",
            _ => "application/octet-stream"
        };
    }

    private static void TryDeleteFile(string path)
    {
        if (System.IO.File.Exists(path))
        {
            try { System.IO.File.Delete(path); }
            catch { }
        }
    }

    private static string? ExtractSafeFileName(string? receiptUrl)
    {
        if (string.IsNullOrWhiteSpace(receiptUrl))
            return null;
        return Path.GetFileName(receiptUrl.Trim());
    }

    private static string? NormalizeReceiptNumber(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;

        var cleaned = new string(value.Where(c => !char.IsWhiteSpace(c)).ToArray()).ToUpperInvariant();
        return cleaned.Length > 0 ? cleaned : null;
    }

    private static IEnumerable<object> MapPayments(List<PaymentListProjection> payments, Dictionary<string, string> names)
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

    private static string GetPendingReceiptsDirectory() =>
        Path.Combine(AppContext.BaseDirectory, "uploads", "pending");

    private bool IsForbiddenForStudent(uint targetResidentId)
    {
        if (!User.IsInRole("student"))
            return false;
        var claimVal = User.FindFirstValue("resident_id");
        return !uint.TryParse(claimVal, out var myResidentId) || myResidentId != targetResidentId;
    }
}

public record PaymentListProjection(
    ulong Id,
    uint ResidentId,
    ulong? ChargeId,
    decimal Amount,
    string? ServiceRecipient,
    string? PaymentPurpose,
    string? ReceiptNumber,
    string? ReceiptUrl,
    bool IsVerified,
    string? VerifiedByUserId,
    DateTime? CreatedAt);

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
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
    private readonly DatabaseManager _db;
    private readonly ExternalDirectoryService _directory;

    public PaymentsController(DatabaseManager db, ExternalDirectoryService directory)
    {
        _db = db;
        _directory = directory;
    }

    [HttpGet]
    [Authorize(Roles = "admin,accountant")]
    public async Task<IActionResult> GetAll()
    {
        var names = await _directory.GetAllNamesAsync();
        var payments = await _db.Payments.OrderByDescending(p => p.CreatedAt).ToListAsync();

        var items = payments.Select(p => new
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
        return Ok(items);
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

        var items = payments.Select(p => new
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
        return Ok(items);
    }

    [HttpGet("unverified")]
    [Authorize(Roles = "admin,accountant")]
    public async Task<IActionResult> GetUnverified()
    {
        var items = await _db.Payments
            .Where(p => !p.IsVerified)
            .OrderBy(p => p.CreatedAt)
            .ToListAsync();
        return Ok(items);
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
    [Authorize(Roles = "admin,accountant")]
    public async Task<IActionResult> Delete(ulong id)
    {
        var entity = await _db.Payments.FindAsync(id);
        if (entity is null)
            return NotFound("Платеж не найден.");

        _db.Payments.Remove(entity);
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
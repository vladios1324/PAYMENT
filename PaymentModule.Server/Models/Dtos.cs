using System.ComponentModel.DataAnnotations;

namespace PaymentModule.Server.Models;

public record LoginDto(string Login, string Password);

public record AuthResponseDto(
    string Token,
    DateTime ExpiresAt,
    string IdUser,
    string Role,
    uint? ResidentId,
    string? FullName,
    string? Position);

public class TariffDto
{
    [Required]
    public string ResidentType { get; set; } = "full_time";

    [Required, MaxLength(255)]
    public string CategoryName { get; set; } = null!;

    [Required]
    public string BillingUnit { get; set; } = "month";

    [Range(0, 100000)]
    public decimal RentAmount { get; set; }

    [Range(0, 100000)]
    public decimal UtilitiesAmount { get; set; }

    public DateOnly ValidFrom { get; set; }

    public DateOnly? ValidTo { get; set; }

    [MaxLength(255)]
    public string? Note { get; set; }
}

public class ResidentDto
{
    public uint TariffId { get; set; }

    [MaxLength(255)]
    public string? BenefitDoc { get; set; }

    public DateTime? SyncedAt { get; set; }
}

public class ChargeDto
{
    public uint ResidentId { get; set; }
    public uint TariffId { get; set; }
    public DateOnly PeriodStart { get; set; }
    public DateOnly PeriodEnd { get; set; }
    public DateOnly DueDate { get; set; }

    [MaxLength(64)]
    public string? CreatedByUserId { get; set; }
}

public class BulkChargeDto
{
    [Range(2000, 2100)]
    public int Year { get; set; }

    [Range(1, 12)]
    public int Month { get; set; }

    public DateOnly DueDate { get; set; }

    [MaxLength(64)]
    public string? CreatedByUserId { get; set; }
}

public record BulkChargeResultDto(
    int Created,
    int Skipped,
    decimal TotalAmount,
    DateOnly PeriodStart,
    DateOnly PeriodEnd);

public class PaymentDto
{
    public uint ResidentId { get; set; }
    public ulong? ChargeId { get; set; }

    [Range(0.01, 1000000)]
    public decimal Amount { get; set; }

    [MaxLength(255)]
    public string? ServiceRecipient { get; set; }

    [MaxLength(300)]
    public string? PaymentPurpose { get; set; }

    [MaxLength(100)]
    public string? ReceiptNumber { get; set; }

    [MaxLength(500)]
    public string? ReceiptUrl { get; set; }
}

public class PaymentVerifyDto
{
    public bool IsVerified { get; set; }

    [MaxLength(64)]
    public string? VerifiedByUserId { get; set; }
}

public record ReceiptUploadResultDto(string ReceiptUrl, string FileName);

public record ParsedReceiptDto(
    decimal Amount,
    string? ServiceRecipient,
    string? PaymentPurpose,
    string? ReceiptNumber);

public class UserDto
{
    [MaxLength(64)]
    public string IdUser { get; set; } = string.Empty;

    public uint RoleId { get; set; }
    public uint? ResidentId { get; set; }
    public bool IsActive { get; set; } = true;
}

public record UsersSyncResultDto(
    int TotalReceived,
    int Added,
    int Skipped,
    List<string> AddedUserIds,
    int Deactivated = 0,
    int Reactivated = 0);

public record DashboardSummaryDto(
    decimal MonthCharged,
    decimal MonthPaid,
    decimal TotalDebt,
    int UnverifiedCount,
    int ActiveResidentsCount,
    int DebtorsCount);

public record AiTextResponseDto(string Text);
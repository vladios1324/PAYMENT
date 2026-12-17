using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace PaymentModule.Server.Models;

[Table("payments")]
[Index("ChargeId", Name = "idx_payments_charge")]
[Index("ResidentId", Name = "idx_payments_resident")]
[Index("VerifiedByUserId", Name = "idx_payments_verified_by")]
public class Payment
{
    [Key]
    [Column("id")]
    public ulong Id { get; set; }

    [Column("resident_id")]
    public uint ResidentId { get; set; }

    [Column("charge_id")]
    public ulong? ChargeId { get; set; }

    [Column("amount")]
    [Precision(10, 2)]
    public decimal Amount { get; set; }

    [Column("service_recipient")]
    [StringLength(255)]
    public string? ServiceRecipient { get; set; }

    [Column("payment_purpose")]
    [StringLength(300)]
    public string? PaymentPurpose { get; set; }

    [Column("receipt_number")]
    [StringLength(100)]
    public string? ReceiptNumber { get; set; }

    [Column("receipt_url")]
    [StringLength(500)]
    public string? ReceiptUrl { get; set; }

    [Column("receipt_file_data", TypeName = "longblob")]
    public byte[]? ReceiptFileData { get; set; }

    [Column("receipt_file_name")]
    [StringLength(255)]
    public string? ReceiptFileName { get; set; }

    [Column("receipt_content_type")]
    [StringLength(100)]
    public string? ReceiptContentType { get; set; }

    [Column("receipt_file_hash")]
    [StringLength(64)]
    public string? ReceiptFileHash { get; set; }

    [Column("is_verified")]
    public bool IsVerified { get; set; }

    [Column("verified_by_user_id")]
    [StringLength(64)]
    public string? VerifiedByUserId { get; set; }

    [Column("created_at", TypeName = "timestamp")]
    public DateTime? CreatedAt { get; set; }

    [ForeignKey("ChargeId")]
    [InverseProperty("Payments")]
    public virtual Charge? Charge { get; set; }

    [ForeignKey("ResidentId")]
    [InverseProperty("Payments")]
    public virtual Resident Resident { get; set; } = null!;

    [ForeignKey("VerifiedByUserId")]
    [InverseProperty("Payments")]
    public virtual User? VerifiedByUser { get; set; }
}
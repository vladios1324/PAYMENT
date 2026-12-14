using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace PaymentModule.Server.Models;

[Table("charges")]
[Index("CreatedByUserId", Name = "idx_charges_created_by")]
[Index("ResidentId", Name = "idx_charges_resident")]
[Index("TariffId", Name = "idx_charges_tariff")]
public class Charge
{
    [Key]
    [Column("id")]
    public ulong Id { get; set; }

    [Column("resident_id")]
    public uint ResidentId { get; set; }

    [Column("tariff_id")]
    public uint TariffId { get; set; }

    [Column("period_start")]
    public DateOnly PeriodStart { get; set; }

    [Column("period_end")]
    public DateOnly PeriodEnd { get; set; }

    [Column("days_count")]
    public ushort? DaysCount { get; set; }

    [Column("rent_amount")]
    [Precision(10, 2)]
    public decimal RentAmount { get; set; }

    [Column("utilities_amount")]
    [Precision(10, 2)]
    public decimal UtilitiesAmount { get; set; }

    [Column("due_date")]
    public DateOnly DueDate { get; set; }

    [Column("created_by_user_id")]
    [StringLength(64)]
    public string? CreatedByUserId { get; set; }

    [Column("created_at", TypeName = "timestamp")]
    public DateTime? CreatedAt { get; set; }

    [ForeignKey("CreatedByUserId")]
    [InverseProperty("Charges")]
    public virtual User? CreatedByUser { get; set; }

    [InverseProperty("Charge")]
    public virtual ICollection<Payment> Payments { get; set; } = new List<Payment>();

    [ForeignKey("ResidentId")]
    [InverseProperty("Charges")]
    public virtual Resident Resident { get; set; } = null!;

    [ForeignKey("TariffId")]
    [InverseProperty("Charges")]
    public virtual Tariff Tariff { get; set; } = null!;
}

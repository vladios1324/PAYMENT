using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace PaymentModule.Server.Models;

[Table("tariffs")]
public class Tariff
{
    [Key]
    [Column("id")]
    public uint Id { get; set; }

    [Column("resident_type", TypeName = "enum('full_time','part_time','external')")]
    public string ResidentType { get; set; } = null!;

    [Column("category_name")]
    [StringLength(255)]
    public string CategoryName { get; set; } = null!;

    [Column("billing_unit", TypeName = "enum('month','day')")]
    public string BillingUnit { get; set; } = null!;

    [Column("rent_amount")]
    [Precision(10, 2)]
    public decimal RentAmount { get; set; }

    [Column("utilities_amount")]
    [Precision(10, 2)]
    public decimal UtilitiesAmount { get; set; }

    [Column("valid_from")]
    public DateOnly ValidFrom { get; set; }

    [Column("valid_to")]
    public DateOnly? ValidTo { get; set; }

    [Column("note")]
    [StringLength(255)]
    public string? Note { get; set; }

    [InverseProperty("Tariff")]
    public virtual ICollection<Charge> Charges { get; set; } = new List<Charge>();

    [InverseProperty("Tariff")]
    public virtual ICollection<Resident> Residents { get; set; } = new List<Resident>();
}

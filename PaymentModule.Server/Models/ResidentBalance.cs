using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace PaymentModule.Server.Models;

[Keyless]
public class ResidentBalance
{
    [Column("resident_id")]
    public uint ResidentId { get; set; }

    [Column("id_user")]
    [StringLength(64)]
    public string? IdUser { get; set; }

    [Column("tariff_id")]
    public uint TariffId { get; set; }

    [Column("category_name")]
    [StringLength(255)]
    public string CategoryName { get; set; } = null!;

    [Column("total_charged")]
    [Precision(33, 2)]
    public decimal TotalCharged { get; set; }

    [Column("total_paid_verified")]
    [Precision(32, 2)]
    public decimal TotalPaidVerified { get; set; }

    [Column("balance")]
    [Precision(34, 2)]
    public decimal Balance { get; set; }
}

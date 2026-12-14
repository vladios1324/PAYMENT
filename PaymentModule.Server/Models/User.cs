using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace PaymentModule.Server.Models;

[Table("users")]
[Index("RoleId", Name = "idx_users_role")]
[Index("ResidentId", Name = "uq_users_resident", IsUnique = true)]
public class User
{
    [Key]
    [Column("id_user")]
    [StringLength(64)]
    public string IdUser { get; set; } = null!;

    [Column("full_name")]
    [StringLength(255)]
    public string? FullName { get; set; }

    [Column("role_id")]
    public uint RoleId { get; set; }

    [Column("resident_id")]
    public uint? ResidentId { get; set; }

    [Required]
    [Column("is_active")]
    public bool? IsActive { get; set; }

    [Column("created_at", TypeName = "timestamp")]
    public DateTime? CreatedAt { get; set; }

    [InverseProperty("CreatedByUser")]
    public virtual ICollection<Charge> Charges { get; set; } = new List<Charge>();

    [InverseProperty("VerifiedByUser")]
    public virtual ICollection<Payment> Payments { get; set; } = new List<Payment>();

    [ForeignKey("ResidentId")]
    [InverseProperty("User")]
    public virtual Resident? Resident { get; set; }

    [ForeignKey("RoleId")]
    [InverseProperty("Users")]
    public virtual Role Role { get; set; } = null!;
}
namespace PaymentModule.Client.Models;

public class UserModel
{
    public string IdUser { get; set; } = string.Empty;
    public string? FullName { get; set; }
    public uint RoleId { get; set; }
    public string RoleCode { get; set; } = string.Empty;
    public string RoleName { get; set; } = string.Empty;
    public uint? ResidentId { get; set; }
    public bool IsActive { get; set; }
}

public class SyncResultModel
{
    public int TotalReceived { get; set; }
    public int Added { get; set; }
    public int Skipped { get; set; }
    public int Deactivated { get; set; }
    public int Reactivated { get; set; }
}
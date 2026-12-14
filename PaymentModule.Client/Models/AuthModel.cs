namespace PaymentModule.Client.Models;

public class AuthModel
{
    public string Token { get; set; } = string.Empty;
    public DateTime ExpiresAt { get; set; }
    public string IdUser { get; set; } = string.Empty;
    public string Role { get; set; } = string.Empty;
    public uint? ResidentId { get; set; }
    public string? FullName { get; set; }
    public string? Position { get; set; }
}

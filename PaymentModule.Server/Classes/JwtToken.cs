using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.IdentityModel.Tokens;
using PaymentModule.Server.Models;

namespace PaymentModule.Server.Classes;

public class JwtToken
{
    private readonly IConfiguration _config;

    public JwtToken(IConfiguration config)
    {
        _config = config;
    }

    public (string Token, DateTime ExpiresAt) Generate(User user, string? fullName, string? position)
    {
        var section = _config.GetSection("Jwt");
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(section["Key"]!));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
        var expiresAt = DateTime.UtcNow.AddMinutes(double.Parse(section["ExpireMinutes"] ?? "120"));

        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, user.IdUser),
            new(ClaimTypes.NameIdentifier, user.IdUser),
            new(ClaimTypes.Role, user.Role.Code)
        };

        if (user.ResidentId.HasValue)
            claims.Add(new Claim("resident_id", user.ResidentId.Value.ToString()));
        if (!string.IsNullOrWhiteSpace(fullName))
            claims.Add(new Claim("full_name", fullName));
        if (!string.IsNullOrWhiteSpace(position))
            claims.Add(new Claim("position", position));

        var token = new JwtSecurityToken(
            issuer: section["Issuer"],
            audience: section["Audience"],
            claims: claims,
            expires: expiresAt,
            signingCredentials: credentials);

        return (new JwtSecurityTokenHandler().WriteToken(token), expiresAt);
    }
}

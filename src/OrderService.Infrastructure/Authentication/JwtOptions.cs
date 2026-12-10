using System.ComponentModel.DataAnnotations;
using System.Text;
using Microsoft.IdentityModel.Tokens;

namespace OrderService.Infrastructure.Authentication;

public sealed class JwtOptions
{
    public const string SectionName = "Jwt";

    [Required] public string Issuer { get; init; } = null!;
    [Required] public string Audience { get; init; } = null!;

    /// <summary>HMAC-SHA256 key; at least 32 bytes.</summary>
    [Required, MinLength(32)] public string SigningKey { get; init; } = null!;

    [Range(1, 1440)] public int ExpirationMinutes { get; init; } = 60;

    public SymmetricSecurityKey CreateSigningKey() => new(Encoding.UTF8.GetBytes(SigningKey));
}

public sealed class AuthUsersOptions
{
    public const string SectionName = "Auth";

    public List<ConfiguredUser> Users { get; init; } = [];
}

/// <summary>Demo user store. In production this is replaced by an identity provider.</summary>
public sealed class ConfiguredUser
{
    public string Username { get; init; } = null!;
    public string Password { get; init; } = null!;
    public string Role { get; init; } = null!;
    public Guid? CustomerId { get; init; }
}
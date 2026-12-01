using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace HorasProyecto.Api.Auth;

/// <summary>
/// Emite el JWT propio de la aplicación. Solo lleva la identidad (email): el rol se resuelve
/// en cada petición contra la Intranet (ver CurrentUserMiddleware).
/// </summary>
public sealed class AppTokenService(IOptions<JwtOptions> options)
{
    private readonly JwtOptions _options = options.Value;

    public (string Token, DateTime ExpiresAt) Create(string email, string? nombre)
    {
        var credentials = new SigningCredentials(
            new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_options.Key)),
            SecurityAlgorithms.HmacSha256);
        var now = DateTime.UtcNow;
        var expires = now.AddMinutes(_options.ExpireMinutes);
        var token = new JwtSecurityToken(
            issuer: _options.Issuer,
            audience: _options.Audience,
            claims: [new Claim("sub", email), new Claim("name", nombre ?? "")],
            notBefore: now,
            expires: expires,
            signingCredentials: credentials);
        return (new JwtSecurityTokenHandler().WriteToken(token), expires);
    }
}

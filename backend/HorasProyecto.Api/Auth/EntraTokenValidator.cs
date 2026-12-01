using System.IdentityModel.Tokens.Jwt;
using HorasProyecto.Api.Common;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;

namespace HorasProyecto.Api.Auth;

/// <summary>Valida el id_token de Microsoft Entra que envía el front tras el login con MSAL.</summary>
public sealed class EntraTokenValidator
{
    private readonly ConfigurationManager<OpenIdConnectConfiguration> _configurationManager;
    private readonly string _clientId;
    private readonly ILogger<EntraTokenValidator> _logger;

    public EntraTokenValidator(IOptions<AzureAdOptions> options, ILogger<EntraTokenValidator> logger)
    {
        _logger = logger;
        var azure = options.Value;
        _clientId = azure.ClientId.Trim();
        var tenant = string.IsNullOrWhiteSpace(azure.TenantId) ? "common" : azure.TenantId.Trim();
        _configurationManager = new ConfigurationManager<OpenIdConnectConfiguration>(
            $"https://login.microsoftonline.com/{tenant}/v2.0/.well-known/openid-configuration",
            new OpenIdConnectConfigurationRetriever());
    }

    public async Task<IReadOnlyDictionary<string, string>> ValidateAsync(string idToken, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(_clientId))
        {
            throw new ApiException(StatusCodes.Status500InternalServerError, "Falta AzureAd:ClientId en la configuración.");
        }

        var handler = new JwtSecurityTokenHandler();
        if (!handler.CanReadToken(idToken))
        {
            throw new ApiException(StatusCodes.Status401Unauthorized, "Token de Microsoft mal formado.");
        }

        OpenIdConnectConfiguration configuration;
        try
        {
            configuration = await _configurationManager.GetConfigurationAsync(ct);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "No se pudo obtener la configuración OpenID de Microsoft Entra.");
            throw new ApiException(
                StatusCodes.Status503ServiceUnavailable,
                "No se pudo contactar con Microsoft Entra para validar la sesión.");
        }

        var parameters = new TokenValidationParameters
        {
            // Tenant "common": el emisor varía por tenant, se comprueba el dominio abajo.
            ValidateIssuer = false,
            ValidateAudience = true,
            ValidAudience = _clientId,
            ValidateLifetime = true,
            IssuerSigningKeys = configuration.SigningKeys,
            ValidAlgorithms = [SecurityAlgorithms.RsaSha256],
        };

        try
        {
            handler.ValidateToken(idToken, parameters, out var validated);
            if (validated is not JwtSecurityToken jwt)
            {
                throw new ApiException(StatusCodes.Status401Unauthorized, "Token de Microsoft inválido.");
            }

            var issuer = jwt.Issuer ?? "";
            if (!issuer.StartsWith("https://login.microsoftonline.com/", StringComparison.OrdinalIgnoreCase)
                && !issuer.StartsWith("https://sts.windows.net/", StringComparison.OrdinalIgnoreCase))
            {
                throw new ApiException(StatusCodes.Status401Unauthorized, "Emisor del token no válido.");
            }

            var claims = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var claim in jwt.Claims)
            {
                claims.TryAdd(claim.Type, claim.Value);
            }
            return claims;
        }
        catch (ApiException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "id_token de Microsoft rechazado.");
            throw new ApiException(StatusCodes.Status401Unauthorized, "Token de Microsoft inválido.");
        }
    }

    public static string? ExtractEmail(IReadOnlyDictionary<string, string> claims)
    {
        foreach (var field in new[] { "preferred_username", "upn", "email" })
        {
            if (claims.TryGetValue(field, out var value) && !string.IsNullOrWhiteSpace(value))
            {
                return value.Trim().ToLowerInvariant();
            }
        }
        return null;
    }
}

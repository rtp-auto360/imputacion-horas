namespace HorasProyecto.Api.Auth;

public sealed class AzureAdOptions
{
    public const string SectionName = "AzureAd";

    public string TenantId { get; set; } = "common";
    public string ClientId { get; set; } = "";
}

public sealed class JwtOptions
{
    public const string SectionName = "Jwt";

    public string Issuer { get; set; } = "HorasProyecto";
    public string Audience { get; set; } = "HorasProyecto";
    public string Key { get; set; } = "";
    public int ExpireMinutes { get; set; } = 720;
}

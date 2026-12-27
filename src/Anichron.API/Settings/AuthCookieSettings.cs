namespace Anichron.API.Settings;

public sealed record AuthCookieSettings
{
    public double AccessTokenMinutes { get; init; } = AppDefaults.Jwt.AccessTokenMinutes;
    public int RefreshTokenDays { get; init; } = AppDefaults.Jwt.RefreshTokenDays;
}

using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using FarmaDeyMuo.Api.Common.Domain;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace FarmaDeyMuo.Api.Common.Auth;

public class JwtOptions
{
    public const string SectionName = "Jwt";
    public string Secret { get; set; } = string.Empty;
    public string Issuer { get; set; } = "FarmaDeyMuo";
    public string Audience { get; set; } = "FarmaDeyMuoClient";
    public int AccessTokenMinutes { get; set; } = 15;
    public int RefreshTokenDays { get; set; } = 7;
}

public class CookieSettings
{
    public const string SectionName = "Cookies";
    public bool Secure { get; set; } = true;
    public string SameSite { get; set; } = "Lax";
}

public interface IJwtTokenService
{
    string GenerateAccessToken(Usuario usuario);
    (string PlainToken, string TokenHash, DateTime ExpiresAtUtc) GenerateRefreshToken();
    string ComputeTokenHash(string plainToken);
    void SetAuthCookies(HttpResponse response, string accessToken, string refreshToken, DateTime refreshExpiresUtc);
    void ClearAuthCookies(HttpResponse response);
}

public class JwtTokenService(IOptions<JwtOptions> jwtOptions, IOptions<CookieSettings> cookieOptions) : IJwtTokenService
{
    public const string AccessCookieName = "fdm_access_token";
    public const string RefreshCookieName = "fdm_refresh_token";

    private readonly JwtOptions _jwt = jwtOptions.Value;
    private readonly CookieSettings _cookies = cookieOptions.Value;

    public string GenerateAccessToken(Usuario usuario)
    {
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_jwt.Secret));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, usuario.Id.ToString()),
            new(ClaimTypes.NameIdentifier, usuario.Id.ToString()),
            new(JwtRegisteredClaimNames.Email, usuario.Email),
            new(ClaimTypes.Email, usuario.Email),
            new(ClaimTypes.Name, usuario.NombreCompleto),
            new(ClaimTypes.Role, usuario.Rol.ToString()),
            new("sucursal_id", usuario.SucursalId.ToString()),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())
        };

        var token = new JwtSecurityToken(
            issuer: _jwt.Issuer,
            audience: _jwt.Audience,
            claims: claims,
            notBefore: DateTime.UtcNow,
            expires: DateTime.UtcNow.AddMinutes(_jwt.AccessTokenMinutes),
            signingCredentials: credentials);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    public (string PlainToken, string TokenHash, DateTime ExpiresAtUtc) GenerateRefreshToken()
    {
        var bytes = RandomNumberGenerator.GetBytes(64);
        var plain = Convert.ToBase64String(bytes);
        return (plain, ComputeTokenHash(plain), DateTime.UtcNow.AddDays(_jwt.RefreshTokenDays));
    }

    public string ComputeTokenHash(string plainToken)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(plainToken));
        return Convert.ToHexString(hash);
    }

    public void SetAuthCookies(HttpResponse response, string accessToken, string refreshToken, DateTime refreshExpiresUtc)
    {
        var sameSite = Enum.TryParse<SameSiteMode>(_cookies.SameSite, true, out var mode)
            ? mode
            : SameSiteMode.Lax;

        response.Cookies.Append(AccessCookieName, accessToken, new CookieOptions
        {
            HttpOnly = true,
            Secure = _cookies.Secure,
            SameSite = sameSite,
            Path = "/",
            Expires = DateTimeOffset.UtcNow.AddMinutes(_jwt.AccessTokenMinutes)
        });

        response.Cookies.Append(RefreshCookieName, refreshToken, new CookieOptions
        {
            HttpOnly = true,
            Secure = _cookies.Secure,
            SameSite = sameSite,
            Path = "/",
            Expires = new DateTimeOffset(refreshExpiresUtc, TimeSpan.Zero)
        });
    }

    public void ClearAuthCookies(HttpResponse response)
    {
        var sameSite = Enum.TryParse<SameSiteMode>(_cookies.SameSite, true, out var mode)
            ? mode
            : SameSiteMode.Lax;

        var opts = new CookieOptions
        {
            HttpOnly = true,
            Secure = _cookies.Secure,
            SameSite = sameSite,
            Path = "/"
        };

        response.Cookies.Delete(AccessCookieName, opts);
        response.Cookies.Delete(RefreshCookieName, opts);
    }
}

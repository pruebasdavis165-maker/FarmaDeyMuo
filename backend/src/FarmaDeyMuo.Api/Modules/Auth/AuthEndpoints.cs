using FarmaDeyMuo.Api.Common;
using FarmaDeyMuo.Api.Common.Auth;
using FarmaDeyMuo.Api.Common.Domain;
using FarmaDeyMuo.Api.Common.Persistence;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace FarmaDeyMuo.Api.Modules.Auth;

public record LoginRequest(string Email, string Password);

public record VerifyPinRequest(string Pin);

public record AuthUserDto(
    Guid Id,
    string NombreCompleto,
    string Email,
    string Rol,
    Guid SucursalId,
    string SucursalNombre
);

public record VerifyPinResponse(bool Valido, Guid? AutorizadoPorId, string? AutorizadoPorNombre);

public class LoginRequestValidator : AbstractValidator<LoginRequest>
{
    public LoginRequestValidator()
    {
        RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(200);
        RuleFor(x => x.Password).NotEmpty().MinimumLength(6).MaximumLength(128);
    }
}

public class VerifyPinRequestValidator : AbstractValidator<VerifyPinRequest>
{
    public VerifyPinRequestValidator()
    {
        RuleFor(x => x.Pin).NotEmpty().Length(4, 12);
    }
}

public static class AuthEndpoints
{
    public static void MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/auth").WithTags("Auth");

        group.MapPost("/login", async (
            LoginRequest request,
            IValidator<LoginRequest> validator,
            AppDbContext db,
            IPasswordHasher hasher,
            IJwtTokenService jwtService,
            HttpContext httpContext,
            CancellationToken ct) =>
        {
            await validator.ValidateAndThrowAsync(request, ct);

            var email = request.Email.Trim().ToLowerInvariant();
            var user = await db.Usuarios
                .IgnoreQueryFilters()
                .Include(u => u.Sucursal)
                .FirstOrDefaultAsync(u => u.Email == email, ct);

            if (user == null || !user.Activo || !user.Sucursal.Activa || !hasher.Verify(request.Password, user.PasswordHash))
                throw new DomainException("Credenciales inválidas o cuenta inactiva.", StatusCodes.Status401Unauthorized, "INVALID_CREDENTIALS");

            var accessToken = jwtService.GenerateAccessToken(user);
            var (plainRefresh, refreshHash, expiresUtc) = jwtService.GenerateRefreshToken();

            db.RefreshTokens.Add(new RefreshToken
            {
                UsuarioId = user.Id,
                TokenHash = refreshHash,
                ExpiresAtUtc = expiresUtc,
                CreatedByIp = httpContext.Connection.RemoteIpAddress?.ToString(),
                UserAgent = httpContext.Request.Headers.UserAgent.ToString()[..Math.Min(250, httpContext.Request.Headers.UserAgent.ToString().Length)]
            });

            await db.SaveChangesAsync(ct);

            jwtService.SetAuthCookies(httpContext.Response, accessToken, plainRefresh, expiresUtc);

            return Results.Ok(new AuthUserDto(
                user.Id,
                user.NombreCompleto,
                user.Email,
                user.Rol.ToString(),
                user.SucursalId,
                user.Sucursal.Nombre));
        })
        .AllowAnonymous()
        .RequireRateLimiting("auth");

        group.MapPost("/refresh", async (
            AppDbContext db,
            IJwtTokenService jwtService,
            HttpContext httpContext,
            CancellationToken ct) =>
        {
            var plainRefresh = httpContext.Request.Cookies[JwtTokenService.RefreshCookieName];
            if (string.IsNullOrWhiteSpace(plainRefresh))
                throw new DomainException("Sesión expirada. Inicia sesión nuevamente.", StatusCodes.Status401Unauthorized, "REFRESH_MISSING");

            var tokenHash = jwtService.ComputeTokenHash(plainRefresh);
            var existing = await db.RefreshTokens
                .IgnoreQueryFilters()
                .Include(r => r.Usuario)
                .ThenInclude(u => u.Sucursal)
                .FirstOrDefaultAsync(r => r.TokenHash == tokenHash, ct);

            if (existing == null)
            {
                jwtService.ClearAuthCookies(httpContext.Response);
                throw new DomainException("Token de sesión inválido.", StatusCodes.Status401Unauthorized, "REFRESH_INVALID");
            }

            // Detección de reutilización de token revocado (posible robo): revocar toda la familia activa del usuario
            if (existing.RevokedAtUtc != null)
            {
                var activeTokens = await db.RefreshTokens
                    .IgnoreQueryFilters()
                    .Where(r => r.UsuarioId == existing.UsuarioId && r.RevokedAtUtc == null)
                    .ToListAsync(ct);

                foreach (var t in activeTokens)
                    t.RevokedAtUtc = DateTime.UtcNow;

                await db.SaveChangesAsync(ct);
                jwtService.ClearAuthCookies(httpContext.Response);
                throw new DomainException("Se detectó reutilización de sesión. Inicia sesión nuevamente.", StatusCodes.Status401Unauthorized, "REFRESH_REUSE_DETECTED");
            }

            if (existing.ExpiresAtUtc <= DateTime.UtcNow || !existing.Usuario.Activo || !existing.Usuario.Sucursal.Activa)
            {
                existing.RevokedAtUtc = DateTime.UtcNow;
                await db.SaveChangesAsync(ct);
                jwtService.ClearAuthCookies(httpContext.Response);
                throw new DomainException("Tu sesión ha expirado.", StatusCodes.Status401Unauthorized, "REFRESH_EXPIRED");
            }

            // Rotación de refresh token
            var (newPlain, newHash, newExpires) = jwtService.GenerateRefreshToken();
            existing.RevokedAtUtc = DateTime.UtcNow;
            existing.ReplacedByTokenHash = newHash;

            db.RefreshTokens.Add(new RefreshToken
            {
                UsuarioId = existing.UsuarioId,
                TokenHash = newHash,
                ExpiresAtUtc = newExpires,
                CreatedByIp = httpContext.Connection.RemoteIpAddress?.ToString(),
                UserAgent = httpContext.Request.Headers.UserAgent.ToString()[..Math.Min(250, httpContext.Request.Headers.UserAgent.ToString().Length)]
            });

            await db.SaveChangesAsync(ct);

            var accessToken = jwtService.GenerateAccessToken(existing.Usuario);
            jwtService.SetAuthCookies(httpContext.Response, accessToken, newPlain, newExpires);

            return Results.Ok(new AuthUserDto(
                existing.Usuario.Id,
                existing.Usuario.NombreCompleto,
                existing.Usuario.Email,
                existing.Usuario.Rol.ToString(),
                existing.Usuario.SucursalId,
                existing.Usuario.Sucursal.Nombre));
        })
        .AllowAnonymous()
        .RequireRateLimiting("auth");

        group.MapPost("/logout", async (
            AppDbContext db,
            IJwtTokenService jwtService,
            HttpContext httpContext,
            CancellationToken ct) =>
        {
            var plainRefresh = httpContext.Request.Cookies[JwtTokenService.RefreshCookieName];
            if (!string.IsNullOrWhiteSpace(plainRefresh))
            {
                var tokenHash = jwtService.ComputeTokenHash(plainRefresh);
                var existing = await db.RefreshTokens
                    .IgnoreQueryFilters()
                    .FirstOrDefaultAsync(r => r.TokenHash == tokenHash, ct);

                if (existing != null && existing.RevokedAtUtc == null)
                {
                    existing.RevokedAtUtc = DateTime.UtcNow;
                    await db.SaveChangesAsync(ct);
                }
            }

            jwtService.ClearAuthCookies(httpContext.Response);
            return Results.Ok(new { message = "Sesión cerrada correctamente." });
        }).AllowAnonymous();

        group.MapGet("/me", async (
            ICurrentUserService currentUser,
            AppDbContext db,
            CancellationToken ct) =>
        {
            var user = await db.Usuarios
                .IgnoreQueryFilters()
                .Include(u => u.Sucursal)
                .FirstOrDefaultAsync(u => u.Id == currentUser.UserId && u.Activo, ct);

            if (user == null)
                throw new DomainException("Usuario no encontrado.", StatusCodes.Status401Unauthorized);

            var activeSucursal = user.Sucursal;
            if (user.Rol == RolUsuario.AdminGlobal && currentUser.SucursalId != user.SucursalId)
            {
                var selected = await db.Sucursales.IgnoreQueryFilters()
                    .FirstOrDefaultAsync(s => s.Id == currentUser.SucursalId && s.Activa, ct);
                if (selected != null) activeSucursal = selected;
            }

            return Results.Ok(new AuthUserDto(
                user.Id,
                user.NombreCompleto,
                user.Email,
                user.Rol.ToString(),
                activeSucursal.Id,
                activeSucursal.Nombre));
        }).RequireAuthorization(AuthPolicies.PosOperator);

        group.MapPost("/verify-pin", async (
            VerifyPinRequest request,
            IValidator<VerifyPinRequest> validator,
            ICurrentUserService currentUser,
            AppDbContext db,
            IPasswordHasher hasher,
            CancellationToken ct) =>
        {
            await validator.ValidateAndThrowAsync(request, ct);

            var admins = await db.Usuarios
                .IgnoreQueryFilters()
                .Where(u => u.Activo &&
                            u.PinSupervisorHash != null &&
                            (u.Rol == RolUsuario.AdminGlobal ||
                             (u.Rol == RolUsuario.AdminSucursal && u.SucursalId == currentUser.SucursalId)))
                .ToListAsync(ct);

            var matched = admins.FirstOrDefault(a => hasher.Verify(request.Pin, a.PinSupervisorHash!));
            if (matched == null)
                return Results.Ok(new VerifyPinResponse(false, null, null));

            return Results.Ok(new VerifyPinResponse(true, matched.Id, matched.NombreCompleto));
        })
        .RequireAuthorization(AuthPolicies.PosOperator)
        .RequireRateLimiting("auth");
    }
}

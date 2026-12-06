using System.Security.Claims;
using FarmaDeyMuo.Api.Common.Domain;

namespace FarmaDeyMuo.Api.Common.Auth;

public interface ICurrentUserService
{
    bool IsAuthenticated { get; }
    Guid UserId { get; }
    string Email { get; }
    RolUsuario Rol { get; }
    Guid SucursalId { get; }
    string? IpAddress { get; }
}

public class HttpCurrentUserService(IHttpContextAccessor httpContextAccessor) : ICurrentUserService
{
    private ClaimsPrincipal? User => httpContextAccessor.HttpContext?.User;

    public bool IsAuthenticated => User?.Identity?.IsAuthenticated == true;

    public Guid UserId =>
        Guid.TryParse(User?.FindFirstValue(ClaimTypes.NameIdentifier) ?? User?.FindFirstValue("sub"), out var id)
            ? id
            : Guid.Empty;

    public string Email => User?.FindFirstValue(ClaimTypes.Email) ?? User?.FindFirstValue("email") ?? string.Empty;

    public RolUsuario Rol =>
        Enum.TryParse<RolUsuario>(User?.FindFirstValue(ClaimTypes.Role), out var rol)
            ? rol
            : RolUsuario.Cajero;

    public Guid SucursalId
    {
        get
        {
            if (!IsAuthenticated) return Guid.Empty;

            // Solo AdminGlobal puede cambiar explícitamente de sucursal activa vía header X-Sucursal-Id
            if (Rol == RolUsuario.AdminGlobal)
            {
                var headerVal = httpContextAccessor.HttpContext?.Request.Headers["X-Sucursal-Id"].FirstOrDefault();
                if (Guid.TryParse(headerVal, out var overrideId) && overrideId != Guid.Empty)
                    return overrideId;
            }

            // AdminSucursal y Cajero quedan estrictamente bloqueados al SucursalId firmado en el JWT (Anti-IDOR)
            return Guid.TryParse(User?.FindFirstValue("sucursal_id"), out var sucursalId)
                ? sucursalId
                : Guid.Empty;
        }
    }

    public string? IpAddress =>
        httpContextAccessor.HttpContext?.Request.Headers["X-Forwarded-For"].FirstOrDefault()?.Split(',')[0].Trim()
        ?? httpContextAccessor.HttpContext?.Connection.RemoteIpAddress?.ToString();
}

public static class AuthPolicies
{
    public const string AdminGlobalOnly = "AdminGlobalOnly";
    public const string AdminAny = "AdminAny";
    public const string PosOperator = "PosOperator";
}

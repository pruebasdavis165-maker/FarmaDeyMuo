using FarmaDeyMuo.Api.Common.Auth;
using FarmaDeyMuo.Api.Common.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FarmaDeyMuo.Api.Modules.Auditoria;

public record AuditLogDto(
    Guid Id,
    string? UsuarioEmail,
    string Accion,
    string Entidad,
    string EntidadId,
    string? ValorAnteriorJson,
    string? ValorNuevoJson,
    string? IpAddress,
    DateTime FechaUtc
);

public static class AuditoriaEndpoints
{
    public static void MapAuditoriaEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/auditoria").WithTags("Auditoría").RequireAuthorization(AuthPolicies.AdminAny);

        group.MapGet("/", async (string? accion, int? limit, AppDbContext db, CancellationToken ct) =>
        {
            var query = db.AuditLogs.AsNoTracking().AsQueryable();
            if (!string.IsNullOrWhiteSpace(accion))
                query = query.Where(a => a.Accion == accion.Trim().ToUpperInvariant());

            var take = Math.Clamp(limit ?? 100, 1, 500);
            var list = await query
                .OrderByDescending(a => a.FechaUtc)
                .Take(take)
                .Select(a => new AuditLogDto(
                    a.Id, a.UsuarioEmail, a.Accion, a.Entidad, a.EntidadId,
                    a.ValorAnteriorJson, a.ValorNuevoJson, a.IpAddress, a.FechaUtc))
                .ToListAsync(ct);

            return Results.Ok(list);
        });
    }
}

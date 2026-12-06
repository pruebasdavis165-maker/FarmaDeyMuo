using FarmaDeyMuo.Api.Common;
using FarmaDeyMuo.Api.Common.Auth;
using FarmaDeyMuo.Api.Common.Domain;
using FarmaDeyMuo.Api.Common.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FarmaDeyMuo.Api.Modules.Ventas;

public record VentaResumenDto(
    Guid Id,
    string NumeroTicket,
    DateTime FechaUtc,
    string CajeroNombre,
    decimal Total,
    string MonedaPago,
    decimal VueltoCordobas,
    string Estado,
    int CantidadItems,
    string? MotivoAnulacion
);

public static class VentasEndpoints
{
    public static void MapVentasEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/ventas").WithTags("Ventas (POS)").RequireAuthorization(AuthPolicies.PosOperator);

        group.MapPost("/", async (CrearVentaRequest request, VentasService service, CancellationToken ct) =>
        {
            var ticket = await service.RegistrarVentaAsync(request, ct);
            return Results.Ok(ticket);
        });

        group.MapGet("/", async (DateOnly? desde, DateOnly? hasta, string? ticket, ICurrentUserService currentUser, AppDbContext db, CancellationToken ct) =>
        {
            var query = db.Ventas
                .AsNoTracking()
                .Include(v => v.Usuario)
                .Include(v => v.Detalles)
                .AsQueryable();

            if (currentUser.Rol == RolUsuario.Cajero)
                query = query.Where(v => v.UsuarioId == currentUser.UserId);

            if (desde.HasValue)
            {
                var start = DateTime.SpecifyKind(desde.Value.ToDateTime(TimeOnly.MinValue), DateTimeKind.Utc);
                query = query.Where(v => v.FechaUtc >= start);
            }

            if (hasta.HasValue)
            {
                var end = DateTime.SpecifyKind(hasta.Value.AddDays(1).ToDateTime(TimeOnly.MinValue), DateTimeKind.Utc);
                query = query.Where(v => v.FechaUtc < end);
            }

            if (!string.IsNullOrWhiteSpace(ticket))
            {
                var t = ticket.Trim().ToLower();
                query = query.Where(v => v.NumeroTicket.ToLower().Contains(t));
            }

            var list = await query
                .OrderByDescending(v => v.FechaUtc)
                .Take(100)
                .Select(v => new VentaResumenDto(
                    v.Id,
                    v.NumeroTicket,
                    v.FechaUtc,
                    v.Usuario.NombreCompleto,
                    v.Total,
                    v.MonedaPago.ToString(),
                    v.VueltoCordobas,
                    v.Estado.ToString(),
                    v.Detalles.Count,
                    v.MotivoAnulacion))
                .ToListAsync(ct);

            return Results.Ok(list);
        });

        group.MapGet("/ultimo-ticket", async (ICurrentUserService currentUser, AppDbContext db, VentasService service, CancellationToken ct) =>
        {
            var ultima = await db.Ventas
                .AsNoTracking()
                .Where(v => v.UsuarioId == currentUser.UserId && v.Estado == EstadoVenta.Completada)
                .OrderByDescending(v => v.FechaUtc)
                .Select(v => v.Id)
                .FirstOrDefaultAsync(ct);

            if (ultima == Guid.Empty)
                throw new DomainException("Aún no has registrado ventas en esta sucursal.", StatusCodes.Status404NotFound);

            var ticket = await service.CargarVentaTicketAsync(v => v.Id == ultima, ct);
            return Results.Ok(ticket);
        });

        group.MapGet("/{id:guid}/ticket", async (Guid id, VentasService service, CancellationToken ct) =>
        {
            var ticket = await service.CargarVentaTicketAsync(v => v.Id == id, ct)
                ?? throw new DomainException("Ticket de venta no encontrado.", StatusCodes.Status404NotFound);

            return Results.Ok(ticket);
        });

        group.MapPost("/{id:guid}/anular", async (Guid id, AnularVentaRequest request, VentasService service, CancellationToken ct) =>
        {
            var ticket = await service.AnularVentaAsync(id, request, ct);
            return Results.Ok(ticket);
        });
    }
}

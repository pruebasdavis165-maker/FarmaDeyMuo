using FarmaDeyMuo.Api.Common;
using FarmaDeyMuo.Api.Common.Auth;
using FarmaDeyMuo.Api.Common.Domain;
using FarmaDeyMuo.Api.Common.Persistence;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace FarmaDeyMuo.Api.Modules.Caja;

public record MovimientoCajaDto(Guid Id, string Tipo, decimal Monto, string Concepto, DateTime FechaUtc);

public record TurnoCajaDto(
    Guid Id,
    Guid UsuarioId,
    string UsuarioNombre,
    DateTime FechaAperturaUtc,
    decimal FondoInicial,
    string Estado,
    DateTime? FechaCierreUtc,
    decimal TotalVentasEfectivo,
    int CantidadVentas,
    int CantidadAnuladas,
    decimal TotalEgresos,
    decimal TotalIngresosExtra,
    decimal EfectivoEsperado,
    decimal? EfectivoContado,
    decimal? Diferencia,
    string? ObservacionesCierre,
    List<MovimientoCajaDto> Movimientos
);

public record AbrirTurnoRequest(decimal FondoInicial);
public record RegistrarMovimientoRequest(string Tipo, decimal Monto, string Concepto);
public record CerrarTurnoRequest(decimal EfectivoContado, string? ObservacionesCierre);

public class AbrirTurnoValidator : AbstractValidator<AbrirTurnoRequest>
{
    public AbrirTurnoValidator() => RuleFor(x => x.FondoInicial).GreaterThanOrEqualTo(0);
}

public class RegistrarMovimientoValidator : AbstractValidator<RegistrarMovimientoRequest>
{
    public RegistrarMovimientoValidator()
    {
        RuleFor(x => x.Tipo).Must(t => Enum.TryParse<TipoMovimientoCaja>(t, true, out _)).WithMessage("Tipo de movimiento inválido.");
        RuleFor(x => x.Monto).GreaterThan(0);
        RuleFor(x => x.Concepto).NotEmpty().MinimumLength(3).MaximumLength(300);
    }
}

public class CerrarTurnoValidator : AbstractValidator<CerrarTurnoRequest>
{
    public CerrarTurnoValidator()
    {
        RuleFor(x => x.EfectivoContado).GreaterThanOrEqualTo(0);
        RuleFor(x => x.ObservacionesCierre).MaximumLength(500);
    }
}

public static class CajaEndpoints
{
    public static void MapCajaEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/caja").WithTags("Caja").RequireAuthorization(AuthPolicies.PosOperator);

        group.MapGet("/turno-actual", async (ICurrentUserService currentUser, AppDbContext db, CancellationToken ct) =>
        {
            var turno = await db.TurnosCaja
                .AsNoTracking()
                .Include(t => t.Usuario)
                .Include(t => t.Movimientos)
                .Include(t => t.Ventas)
                .FirstOrDefaultAsync(t => t.UsuarioId == currentUser.UserId && t.Estado == EstadoTurnoCaja.Abierto, ct);

            if (turno == null)
                return Results.Ok(new { abierto = false, turno = (TurnoCajaDto?)null });

            return Results.Ok(new { abierto = true, turno = ToDto(turno) });
        });

        group.MapPost("/abrir", async (
            AbrirTurnoRequest request,
            IValidator<AbrirTurnoRequest> validator,
            ICurrentUserService currentUser,
            AppDbContext db,
            CancellationToken ct) =>
        {
            await validator.ValidateAndThrowAsync(request, ct);

            var yaAbierto = await db.TurnosCaja
                .AnyAsync(t => t.UsuarioId == currentUser.UserId && t.Estado == EstadoTurnoCaja.Abierto, ct);

            if (yaAbierto)
                throw new DomainException("Ya tienes un turno de caja abierto.", StatusCodes.Status409Conflict, "SHIFT_ALREADY_OPEN");

            var turno = new TurnoCaja
            {
                SucursalId = currentUser.SucursalId,
                UsuarioId = currentUser.UserId,
                FondoInicial = request.FondoInicial,
                Estado = EstadoTurnoCaja.Abierto,
                FechaAperturaUtc = DateTime.UtcNow
            };

            db.TurnosCaja.Add(turno);
            await db.SaveChangesAsync(ct);

            var loaded = await db.TurnosCaja.AsNoTracking()
                .Include(t => t.Usuario)
                .Include(t => t.Movimientos)
                .Include(t => t.Ventas)
                .FirstAsync(t => t.Id == turno.Id, ct);

            return Results.Created($"/api/v1/caja/{turno.Id}", ToDto(loaded));
        });

        group.MapPost("/movimientos", async (
            RegistrarMovimientoRequest request,
            IValidator<RegistrarMovimientoRequest> validator,
            ICurrentUserService currentUser,
            AppDbContext db,
            CancellationToken ct) =>
        {
            await validator.ValidateAndThrowAsync(request, ct);

            var turno = await db.TurnosCaja
                .FirstOrDefaultAsync(t => t.UsuarioId == currentUser.UserId && t.Estado == EstadoTurnoCaja.Abierto, ct)
                ?? throw new DomainException("No tienes un turno de caja abierto.", StatusCodes.Status409Conflict, "NO_OPEN_SHIFT");

            var mov = new MovimientoCaja
            {
                SucursalId = currentUser.SucursalId,
                TurnoCajaId = turno.Id,
                Tipo = Enum.Parse<TipoMovimientoCaja>(request.Tipo, true),
                Monto = request.Monto,
                Concepto = request.Concepto.Trim(),
                UsuarioId = currentUser.UserId,
                FechaUtc = DateTime.UtcNow
            };

            db.MovimientosCaja.Add(mov);
            await db.SaveChangesAsync(ct);

            return Results.Created($"/api/v1/caja/movimientos/{mov.Id}",
                new MovimientoCajaDto(mov.Id, mov.Tipo.ToString(), mov.Monto, mov.Concepto, mov.FechaUtc));
        });

        group.MapPost("/cerrar", async (
            CerrarTurnoRequest request,
            IValidator<CerrarTurnoRequest> validator,
            ICurrentUserService currentUser,
            AppDbContext db,
            CancellationToken ct) =>
        {
            await validator.ValidateAndThrowAsync(request, ct);

            var turno = await db.TurnosCaja
                .Include(t => t.Usuario)
                .Include(t => t.Movimientos)
                .Include(t => t.Ventas)
                .FirstOrDefaultAsync(t => t.UsuarioId == currentUser.UserId && t.Estado == EstadoTurnoCaja.Abierto, ct)
                ?? throw new DomainException("No tienes un turno de caja abierto para cerrar.", StatusCodes.Status409Conflict, "NO_OPEN_SHIFT");

            var ventasEfectivo = turno.Ventas.Where(v => v.Estado == EstadoVenta.Completada).Sum(v => v.Total);
            var egresos = turno.Movimientos.Where(m => m.Tipo == TipoMovimientoCaja.EgresoMenor).Sum(m => m.Monto);
            var ingresosExtra = turno.Movimientos.Where(m => m.Tipo == TipoMovimientoCaja.IngresoExtra).Sum(m => m.Monto);
            var esperado = Math.Round(turno.FondoInicial + ventasEfectivo + ingresosExtra - egresos, 2);

            turno.Estado = EstadoTurnoCaja.Cerrado;
            turno.FechaCierreUtc = DateTime.UtcNow;
            turno.EfectivoEsperado = esperado;
            turno.EfectivoContado = request.EfectivoContado;
            turno.Diferencia = Math.Round(request.EfectivoContado - esperado, 2);
            turno.ObservacionesCierre = string.IsNullOrWhiteSpace(request.ObservacionesCierre) ? null : request.ObservacionesCierre.Trim();

            await db.SaveChangesAsync(ct);

            return Results.Ok(ToDto(turno));
        });

        group.MapGet("/historial", async (ICurrentUserService currentUser, AppDbContext db, CancellationToken ct) =>
        {
            var query = db.TurnosCaja
                .AsNoTracking()
                .Include(t => t.Usuario)
                .Include(t => t.Movimientos)
                .Include(t => t.Ventas)
                .AsQueryable();

            if (currentUser.Rol == RolUsuario.Cajero)
                query = query.Where(t => t.UsuarioId == currentUser.UserId);

            var turnos = await query.OrderByDescending(t => t.FechaAperturaUtc).Take(50).ToListAsync(ct);
            return Results.Ok(turnos.Select(ToDto).ToList());
        });
    }

    private static TurnoCajaDto ToDto(TurnoCaja t)
    {
        var completadas = t.Ventas.Where(v => v.Estado == EstadoVenta.Completada).ToList();
        var anuladas = t.Ventas.Count(v => v.Estado == EstadoVenta.Anulada);
        var ventasEfectivo = completadas.Sum(v => v.Total);
        var egresos = t.Movimientos.Where(m => m.Tipo == TipoMovimientoCaja.EgresoMenor).Sum(m => m.Monto);
        var ingresosExtra = t.Movimientos.Where(m => m.Tipo == TipoMovimientoCaja.IngresoExtra).Sum(m => m.Monto);
        var esperado = t.EfectivoEsperado ?? Math.Round(t.FondoInicial + ventasEfectivo + ingresosExtra - egresos, 2);

        return new TurnoCajaDto(
            t.Id,
            t.UsuarioId,
            t.Usuario?.NombreCompleto ?? "",
            t.FechaAperturaUtc,
            t.FondoInicial,
            t.Estado.ToString(),
            t.FechaCierreUtc,
            ventasEfectivo,
            completadas.Count,
            anuladas,
            egresos,
            ingresosExtra,
            esperado,
            t.EfectivoContado,
            t.Diferencia,
            t.ObservacionesCierre,
            t.Movimientos.OrderByDescending(m => m.FechaUtc)
                .Select(m => new MovimientoCajaDto(m.Id, m.Tipo.ToString(), m.Monto, m.Concepto, m.FechaUtc))
                .ToList());
    }
}

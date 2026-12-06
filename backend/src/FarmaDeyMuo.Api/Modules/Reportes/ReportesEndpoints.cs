using FarmaDeyMuo.Api.Common.Auth;
using FarmaDeyMuo.Api.Common.Domain;
using FarmaDeyMuo.Api.Common.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FarmaDeyMuo.Api.Modules.Reportes;

public record DesgloseCategoriaDto(
    string Categoria,
    decimal VentasTotales,
    decimal CostosTotales,
    decimal GananciaNeta,
    decimal MargenPorcentaje,
    int UnidadesVendidas
);

public record SerieDiariaDto(
    DateOnly Fecha,
    decimal Ventas,
    decimal Costos,
    decimal Ganancia
);

public record ValorizacionInventarioDto(
    decimal ValorCostoTotal,
    decimal ValorVentaPotencialTotal,
    decimal ValorCostoFarmacia,
    decimal ValorCostoVarios,
    int TotalUnidadesBaseDisponibles,
    int CantidadProductosActivos
);

public record ReporteRentabilidadResponse(
    DateOnly Desde,
    DateOnly Hasta,
    int CantidadVentasCompletadas,
    int CantidadVentasAnuladas,
    decimal VentasTotales,
    decimal DescuentosTotales,
    decimal IvaTotal,
    decimal CostosTotales,
    decimal GananciaNeta,
    decimal MargenPorcentaje,
    DesgloseCategoriaDto Farmacia,
    DesgloseCategoriaDto Varios,
    List<SerieDiariaDto> SerieDiaria,
    ValorizacionInventarioDto ValorizacionInventario
);

public static class ReportesEndpoints
{
    public static void MapReportesEndpoints(this IEndpointRouteBuilder app)
    {
        // RF-15: Solo Admin Global y Admin Sucursal (Cajeros bloqueados con 403 Forbidden)
        var group = app.MapGroup("/api/v1/reportes").WithTags("Reportes").RequireAuthorization(AuthPolicies.AdminAny);

        group.MapGet("/rentabilidad", async (DateOnly? desde, DateOnly? hasta, AppDbContext db, CancellationToken ct) =>
        {
            var hoy = DateOnly.FromDateTime(DateTime.UtcNow);
            var startDate = desde ?? hoy.AddDays(-29);
            var endDate = hasta ?? hoy;

            var startUtc = DateTime.SpecifyKind(startDate.ToDateTime(TimeOnly.MinValue), DateTimeKind.Utc);
            var endUtc = DateTime.SpecifyKind(endDate.AddDays(1).ToDateTime(TimeOnly.MinValue), DateTimeKind.Utc);

            var ventas = await db.Ventas
                .AsNoTracking()
                .Include(v => v.Detalles)
                .Where(v => v.FechaUtc >= startUtc && v.FechaUtc < endUtc)
                .ToListAsync(ct);

            var completadas = ventas.Where(v => v.Estado == EstadoVenta.Completada).ToList();
            var anuladas = ventas.Count(v => v.Estado == EstadoVenta.Anulada);
            var detalles = completadas.SelectMany(v => v.Detalles).ToList();

            var ventasTotales = completadas.Sum(v => v.Total);
            var descuentosTotales = completadas.Sum(v => v.Descuento);
            var ivaTotal = completadas.Sum(v => v.IvaCalculado);

            // RF-14: Usa estrictamente CostoUnitarioBaseSnapshot almacenado en cada detalle histórico
            var costosTotales = Math.Round(detalles.Sum(d => d.CostoUnitarioBaseSnapshot * d.CantidadUnidadesBase), 2);
            var gananciaNeta = Math.Round(detalles.Sum(d => d.GananciaLinea), 2);
            var margenGlobal = ventasTotales > 0 ? Math.Round((gananciaNeta / ventasTotales) * 100m, 2) : 0m;

            var desgloseFarmacia = BuildDesglose("Farmacia", detalles.Where(d => d.TipoProductoSnapshot == TipoProducto.Farmacia));
            var desgloseVarios = BuildDesglose("Varios", detalles.Where(d => d.TipoProductoSnapshot == TipoProducto.Varios));

            var serieDiaria = completadas
                .GroupBy(v => DateOnly.FromDateTime(v.FechaUtc))
                .OrderBy(g => g.Key)
                .Select(g =>
                {
                    var det = g.SelectMany(v => v.Detalles).ToList();
                    var vDia = g.Sum(v => v.Total);
                    var cDia = Math.Round(det.Sum(d => d.CostoUnitarioBaseSnapshot * d.CantidadUnidadesBase), 2);
                    var gDia = Math.Round(det.Sum(d => d.GananciaLinea), 2);
                    return new SerieDiariaDto(g.Key, vDia, cDia, gDia);
                })
                .ToList();

            // Valorización total del inventario vigente actual
            var productos = await db.Productos.AsNoTracking().Include(p => p.Lotes).Where(p => p.Activo).ToListAsync(ct);
            decimal valorCostoFar = 0m, valorCostoVar = 0m, valorVentaPotencial = 0m;
            int totalUnidades = 0;

            foreach (var p in productos)
            {
                var lotesVigentes = p.Lotes.Where(l => l.CantidadDisponible > 0 && (l.FechaVencimiento == null || l.FechaVencimiento >= hoy));
                foreach (var l in lotesVigentes)
                {
                    var costoUnit = l.CostoUnitarioBase > 0 ? l.CostoUnitarioBase : p.CostoUnitarioBase;
                    var costoLote = l.CantidadDisponible * costoUnit;
                    if (p.TipoProducto == TipoProducto.Farmacia) valorCostoFar += costoLote;
                    else valorCostoVar += costoLote;

                    valorVentaPotencial += l.CantidadDisponible * p.PrecioVentaUnidad;
                    totalUnidades += l.CantidadDisponible;
                }
            }

            var valorizacion = new ValorizacionInventarioDto(
                Math.Round(valorCostoFar + valorCostoVar, 2),
                Math.Round(valorVentaPotencial, 2),
                Math.Round(valorCostoFar, 2),
                Math.Round(valorCostoVar, 2),
                totalUnidades,
                productos.Count);

            return Results.Ok(new ReporteRentabilidadResponse(
                startDate,
                endDate,
                completadas.Count,
                anuladas,
                Math.Round(ventasTotales, 2),
                Math.Round(descuentosTotales, 2),
                Math.Round(ivaTotal, 2),
                costosTotales,
                gananciaNeta,
                margenGlobal,
                desgloseFarmacia,
                desgloseVarios,
                serieDiaria,
                valorizacion));
        });
    }

    private static DesgloseCategoriaDto BuildDesglose(string label, IEnumerable<DetalleVenta> items)
    {
        var list = items.ToList();
        var ventas = Math.Round(list.Sum(d => Math.Max(0, d.SubtotalLinea - d.DescuentoLinea)), 2);
        var costos = Math.Round(list.Sum(d => d.CostoUnitarioBaseSnapshot * d.CantidadUnidadesBase), 2);
        var ganancia = Math.Round(list.Sum(d => d.GananciaLinea), 2);
        var margen = ventas > 0 ? Math.Round((ganancia / ventas) * 100m, 2) : 0m;
        var unidades = list.Sum(d => d.CantidadUnidadesBase);
        return new DesgloseCategoriaDto(label, ventas, costos, ganancia, margen, unidades);
    }
}

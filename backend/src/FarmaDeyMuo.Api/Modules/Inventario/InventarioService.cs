using FarmaDeyMuo.Api.Common;
using FarmaDeyMuo.Api.Common.Domain;
using FarmaDeyMuo.Api.Common.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FarmaDeyMuo.Api.Modules.Inventario;

public record FefoDeductionItem(Lote Lote, int CantidadDescontada, decimal CostoUnitarioBaseLote);

/// <summary>
/// Motor de inventario: generación de SKU automático, fraccionamiento (Unidad/Blíster/Caja),
/// regla FEFO (First Expired, First Out) y restauración de lotes en anulaciones.
/// </summary>
public class InventarioService(AppDbContext db)
{
    public async Task<string> GenerarSkuInternoAsync(TipoProducto tipo, CancellationToken ct = default)
    {
        var cfg = await db.ConfiguracionesSucursal.FirstOrDefaultAsync(ct)
            ?? throw new DomainException("Configuración de sucursal no encontrada.", StatusCodes.Status500InternalServerError);

        string candidate;
        do
        {
            if (tipo == TipoProducto.Farmacia)
            {
                cfg.UltimoSecuencialSkuFar++;
                candidate = $"FAR-{cfg.UltimoSecuencialSkuFar:D4}";
            }
            else
            {
                cfg.UltimoSecuencialSkuVar++;
                candidate = $"VAR-{cfg.UltimoSecuencialSkuVar:D4}";
            }
        }
        while (await db.Productos.AnyAsync(p => p.SkuInterno == candidate, ct));

        return candidate;
    }

    public static int CalcularUnidadesBase(Producto producto, UnidadVenta unidadVenta, int cantidadPresentacion)
    {
        if (cantidadPresentacion <= 0)
            throw new DomainException("La cantidad a vender debe ser mayor a cero.");

        return unidadVenta switch
        {
            UnidadVenta.Unidad => cantidadPresentacion,
            UnidadVenta.Blister => producto.TipoProducto == TipoProducto.Farmacia && producto.UnidadesPorBlister is > 0
                ? cantidadPresentacion * producto.UnidadesPorBlister.Value
                : throw new DomainException($"El producto '{producto.Nombre}' no tiene configuradas unidades por blíster."),
            UnidadVenta.Caja => producto.UnidadesPorCaja > 0
                ? cantidadPresentacion * producto.UnidadesPorCaja
                : throw new DomainException($"El producto '{producto.Nombre}' no tiene configuradas unidades por caja."),
            _ => throw new DomainException("Unidad de venta inválida.")
        };
    }

    public static decimal ObtenerPrecioPorPresentacion(Producto producto, UnidadVenta unidadVenta)
    {
        return unidadVenta switch
        {
            UnidadVenta.Unidad => producto.PrecioVentaUnidad,
            UnidadVenta.Blister => producto.PrecioVentaBlister
                ?? (producto.UnidadesPorBlister is > 0
                    ? Math.Round(producto.PrecioVentaUnidad * producto.UnidadesPorBlister.Value, 2)
                    : throw new DomainException($"El producto '{producto.Nombre}' no se vende por blíster.")),
            UnidadVenta.Caja => producto.PrecioVentaCaja
                ?? Math.Round(producto.PrecioVentaUnidad * Math.Max(1, producto.UnidadesPorCaja), 2),
            _ => throw new DomainException("Unidad de venta inválida.")
        };
    }

    /// <summary>
    /// RF-03: Regla FEFO (First Expired, First Out).
    /// Descuenta automáticamente del lote vigente con fecha de vencimiento más próxima.
    /// Excluye lotes vencidos para productos de Farmacia.
    /// </summary>
    public async Task<List<FefoDeductionItem>> DescontarStockFefoAsync(
        Producto producto,
        int cantidadUnidadesBase,
        DateOnly? referenciaHoy = null,
        CancellationToken ct = default)
    {
        if (cantidadUnidadesBase <= 0)
            throw new DomainException("La cantidad a descontar debe ser positiva.");

        var hoy = referenciaHoy ?? DateOnly.FromDateTime(DateTime.UtcNow);

        var lotesActivos = await db.Lotes
            .Where(l => l.ProductoId == producto.Id &&
                        l.CantidadDisponible > 0 &&
                        (l.FechaVencimiento == null || l.FechaVencimiento >= hoy))
            .OrderBy(l => l.FechaVencimiento == null) // primero los que tienen fecha de vencimiento
            .ThenBy(l => l.FechaVencimiento)          // fecha más próxima primero (FEFO)
            .ThenBy(l => l.CreatedAtUtc)              // empate por FIFO
            .ToListAsync(ct);

        var totalDisponible = lotesActivos.Sum(l => l.CantidadDisponible);
        if (totalDisponible < cantidadUnidadesBase)
        {
            throw new DomainException(
                $"Stock insuficiente para '{producto.Nombre}'. Disponible vigente: {totalDisponible} unidades base; solicitado: {cantidadUnidadesBase}.",
                StatusCodes.Status409Conflict,
                "INSUFFICIENT_STOCK");
        }

        var restante = cantidadUnidadesBase;
        var deducciones = new List<FefoDeductionItem>();

        foreach (var lote in lotesActivos)
        {
            if (restante <= 0) break;

            var descontar = Math.Min(lote.CantidadDisponible, restante);
            lote.CantidadDisponible -= descontar;
            restante -= descontar;

            deducciones.Add(new FefoDeductionItem(lote, descontar, lote.CostoUnitarioBase > 0 ? lote.CostoUnitarioBase : producto.CostoUnitarioBase));
        }

        return deducciones;
    }

    /// <summary>
    /// Ingresa stock a un lote (para Varios usa el lote genérico; para Farmacia crea o suma al lote con igual número y vencimiento).
    /// </summary>
    public async Task<Lote> IngresarStockLoteAsync(
        Producto producto,
        int cantidadUnidadesBase,
        decimal costoUnitarioBase,
        string? numeroLote,
        DateOnly? fechaVencimiento,
        CancellationToken ct = default)
    {
        if (cantidadUnidadesBase <= 0)
            throw new DomainException("La cantidad a ingresar debe ser mayor a cero.");

        if (producto.TipoProducto == TipoProducto.Varios)
        {
            var loteGenerico = await db.Lotes
                .FirstOrDefaultAsync(l => l.ProductoId == producto.Id && l.EsLoteGenerico, ct);

            if (loteGenerico == null)
            {
                loteGenerico = new Lote
                {
                    SucursalId = producto.SucursalId,
                    ProductoId = producto.Id,
                    NumeroLote = "GENERAL",
                    FechaVencimiento = null,
                    CantidadInicial = cantidadUnidadesBase,
                    CantidadDisponible = cantidadUnidadesBase,
                    CostoUnitarioBase = costoUnitarioBase,
                    EsLoteGenerico = true
                };
                db.Lotes.Add(loteGenerico);
            }
            else
            {
                loteGenerico.CantidadInicial += cantidadUnidadesBase;
                loteGenerico.CantidadDisponible += cantidadUnidadesBase;
                loteGenerico.CostoUnitarioBase = costoUnitarioBase;
            }

            return loteGenerico;
        }

        var loteNorm = string.IsNullOrWhiteSpace(numeroLote)
            ? $"L-{DateTime.UtcNow:yyyyMMdd}"
            : numeroLote.Trim().ToUpperInvariant();

        var existente = await db.Lotes.FirstOrDefaultAsync(
            l => l.ProductoId == producto.Id &&
                 l.NumeroLote == loteNorm &&
                 l.FechaVencimiento == fechaVencimiento,
            ct);

        if (existente != null)
        {
            existente.CantidadInicial += cantidadUnidadesBase;
            existente.CantidadDisponible += cantidadUnidadesBase;
            existente.CostoUnitarioBase = costoUnitarioBase;
            return existente;
        }

        var nuevoLote = new Lote
        {
            SucursalId = producto.SucursalId,
            ProductoId = producto.Id,
            NumeroLote = loteNorm,
            FechaVencimiento = fechaVencimiento,
            CantidadInicial = cantidadUnidadesBase,
            CantidadDisponible = cantidadUnidadesBase,
            CostoUnitarioBase = costoUnitarioBase,
            EsLoteGenerico = false
        };

        db.Lotes.Add(nuevoLote);
        return nuevoLote;
    }

    public async Task RestaurarStockLotesAsync(IEnumerable<DetalleVentaLote> lotesDescontados, CancellationToken ct = default)
    {
        var ids = lotesDescontados.Select(x => x.LoteId).Distinct().ToList();
        var lotes = await db.Lotes.Where(l => ids.Contains(l.Id)).ToDictionaryAsync(l => l.Id, ct);

        foreach (var item in lotesDescontados)
        {
            if (lotes.TryGetValue(item.LoteId, out var lote))
            {
                lote.CantidadDisponible += item.CantidadUnidadesBase;
            }
        }
    }
}

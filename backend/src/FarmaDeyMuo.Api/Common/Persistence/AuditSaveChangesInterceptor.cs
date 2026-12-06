using System.Text.Json;
using FarmaDeyMuo.Api.Common.Auth;
using FarmaDeyMuo.Api.Common.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace FarmaDeyMuo.Api.Common.Persistence;

/// <summary>
/// Interceptor de EF Core que registra automáticamente en AuditLog toda anulación de venta,
/// ajuste manual de stock, cambio de precio/costo, ingreso de factura y cambio de configuración.
/// </summary>
public class AuditSaveChangesInterceptor(ICurrentUserService currentUser) : SaveChangesInterceptor
{
    private static readonly string[] AuditedProductProps =
    [
        nameof(Producto.PrecioVentaUnidad),
        nameof(Producto.PrecioVentaBlister),
        nameof(Producto.PrecioVentaCaja),
        nameof(Producto.CostoUnitarioBase),
        nameof(Producto.EsExentoIva),
        nameof(Producto.Activo)
    ];

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        if (eventData.Context is not AppDbContext db)
            return base.SavingChangesAsync(eventData, result, cancellationToken);

        var logs = new List<AuditLog>();
        var now = DateTime.UtcNow;

        foreach (var entry in db.ChangeTracker.Entries<IAuditableEntity>().ToList())
        {
            if (entry.Entity is AjusteInventario ajuste && entry.State == EntityState.Added)
            {
                logs.Add(CreateLog(
                    ajuste.SucursalId,
                    "AJUSTE_STOCK",
                    nameof(AjusteInventario),
                    ajuste.Id.ToString(),
                    null,
                    new
                    {
                        ajuste.ProductoId,
                        ajuste.LoteId,
                        TipoAjuste = ajuste.TipoAjuste.ToString(),
                        ajuste.CantidadUnidadesBase,
                        ajuste.Motivo
                    },
                    now));
            }
            else if (entry.Entity is Producto producto && entry.State == EntityState.Modified)
            {
                var oldVals = new Dictionary<string, object?>();
                var newVals = new Dictionary<string, object?>();

                foreach (var propName in AuditedProductProps)
                {
                    var prop = entry.Property(propName);
                    if (!Equals(prop.OriginalValue, prop.CurrentValue))
                    {
                        oldVals[propName] = prop.OriginalValue;
                        newVals[propName] = prop.CurrentValue;
                    }
                }

                if (newVals.Count > 0)
                {
                    logs.Add(CreateLog(
                        producto.SucursalId,
                        "CAMBIO_PRECIO_COSTO",
                        nameof(Producto),
                        producto.Id.ToString(),
                        oldVals,
                        newVals,
                        now));
                }
            }
            else if (entry.Entity is Venta venta && entry.State == EntityState.Modified)
            {
                var estadoProp = entry.Property(nameof(Venta.Estado));
                if (!Equals(estadoProp.OriginalValue, estadoProp.CurrentValue) && venta.Estado == EstadoVenta.Anulada)
                {
                    logs.Add(CreateLog(
                        venta.SucursalId,
                        "ANULACION_VENTA",
                        nameof(Venta),
                        venta.Id.ToString(),
                        new { Estado = estadoProp.OriginalValue?.ToString(), venta.NumeroTicket, venta.Total },
                        new
                        {
                            Estado = venta.Estado.ToString(),
                            venta.NumeroTicket,
                            venta.Total,
                            venta.AnuladaPorUsuarioId,
                            venta.MotivoAnulacion
                        },
                        now));
                }
            }
            else if (entry.Entity is FacturaCompra factura && entry.State == EntityState.Added)
            {
                logs.Add(CreateLog(
                    factura.SucursalId,
                    "INGRESO_FACTURA",
                    nameof(FacturaCompra),
                    factura.Id.ToString(),
                    null,
                    new
                    {
                        factura.ProveedorId,
                        factura.NumeroFactura,
                        factura.TotalFactura,
                        factura.FechaFactura
                    },
                    now));
            }
            else if (entry.Entity is ConfiguracionSucursal cfg && entry.State == EntityState.Modified)
            {
                var oldVals = new Dictionary<string, object?>();
                var newVals = new Dictionary<string, object?>();
                var ignored = new HashSet<string>
                {
                    nameof(ConfiguracionSucursal.UltimoNumeroTicket),
                    nameof(ConfiguracionSucursal.UltimoSecuencialSkuFar),
                    nameof(ConfiguracionSucursal.UltimoSecuencialSkuVar),
                    nameof(ConfiguracionSucursal.UpdatedAtUtc)
                };

                foreach (var prop in entry.Properties.Where(p => !ignored.Contains(p.Metadata.Name)))
                {
                    if (!Equals(prop.OriginalValue, prop.CurrentValue))
                    {
                        oldVals[prop.Metadata.Name] = prop.OriginalValue;
                        newVals[prop.Metadata.Name] = prop.CurrentValue;
                    }
                }

                if (newVals.Count > 0)
                {
                    logs.Add(CreateLog(
                        cfg.SucursalId,
                        "ACTUALIZACION_CONFIGURACION",
                        nameof(ConfiguracionSucursal),
                        cfg.Id.ToString(),
                        oldVals,
                        newVals,
                        now));
                }
            }
        }

        if (logs.Count > 0)
        {
            db.AuditLogs.AddRange(logs);
        }

        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    private AuditLog CreateLog(
        Guid sucursalId,
        string accion,
        string entidad,
        string entidadId,
        object? valorAnterior,
        object? valorNuevo,
        DateTime now)
    {
        return new AuditLog
        {
            SucursalId = sucursalId != Guid.Empty ? sucursalId : currentUser.SucursalId,
            UsuarioId = currentUser.UserId != Guid.Empty ? currentUser.UserId : null,
            UsuarioEmail = string.IsNullOrWhiteSpace(currentUser.Email) ? "system" : currentUser.Email,
            Accion = accion,
            Entidad = entidad,
            EntidadId = entidadId,
            ValorAnteriorJson = valorAnterior == null ? null : JsonSerializer.Serialize(valorAnterior),
            ValorNuevoJson = valorNuevo == null ? null : JsonSerializer.Serialize(valorNuevo),
            IpAddress = currentUser.IpAddress,
            FechaUtc = now
        };
    }
}

using FarmaDeyMuo.Api.Common;
using FarmaDeyMuo.Api.Common.Auth;
using FarmaDeyMuo.Api.Common.Domain;
using FarmaDeyMuo.Api.Common.Persistence;
using FarmaDeyMuo.Api.Modules.Inventario;
using Microsoft.EntityFrameworkCore;

namespace FarmaDeyMuo.Api.Modules.Ventas;

public record CrearVentaItemRequest(
    Guid ProductoId,
    string UnidadVendida, // "Unidad" | "Blister" | "Caja"
    int CantidadPresentacion
);

public record CrearVentaRequest(
    Guid IdempotencyKey,
    List<CrearVentaItemRequest> Items,
    decimal Descuento,
    string? PinSupervisorDescuento,
    string MonedaPago, // "NIO" | "USD"
    decimal MontoRecibido
);

public record AnularVentaRequest(string PinSupervisor, string Motivo);

public record TicketDetalleDto(
    string NombreProducto,
    string UnidadVendida,
    int CantidadPresentacion,
    int CantidadUnidadesBase,
    decimal PrecioUnitarioVenta,
    decimal SubtotalLinea,
    bool EsExentoIva
);

public record TicketEncabezadoDto(
    string NombreComercial,
    string? Ruc,
    string Direccion,
    string Telefono,
    string MensajePieTicket,
    int AnchoTicketMm,
    string SimboloMoneda
);

public record VentaTicketDto(
    Guid Id,
    string NumeroTicket,
    Guid IdempotencyKey,
    DateTime FechaUtc,
    string CajeroNombre,
    decimal Subtotal,
    decimal Descuento,
    decimal IvaCalculado,
    decimal Total,
    string MonedaPago,
    decimal? TasaCambioAplicada,
    decimal MontoRecibido,
    decimal MontoRecibidoCordobas,
    decimal VueltoCordobas,
    string Estado,
    string? MotivoAnulacion,
    TicketEncabezadoDto Encabezado,
    List<TicketDetalleDto> Detalles
);

public class VentasService(
    AppDbContext db,
    ICurrentUserService currentUser,
    IPasswordHasher passwordHasher,
    InventarioService inventarioService)
{
    public async Task<VentaTicketDto> RegistrarVentaAsync(CrearVentaRequest request, CancellationToken ct = default)
    {
        if (request.IdempotencyKey == Guid.Empty)
            throw new DomainException("IdempotencyKey es obligatorio para prevenir cobros duplicados.");

        if (request.Items == null || request.Items.Count == 0)
            throw new DomainException("El carrito de venta no puede estar vacío.");

        if (request.Descuento < 0)
            throw new DomainException("El descuento no puede ser negativo.");

        if (!Enum.TryParse<MonedaPago>(request.MonedaPago, true, out var monedaPago))
            throw new DomainException("Moneda de pago inválida. Usa NIO o USD.");

        // RF-10: Idempotencia anti-doble clic y anti-cold-start
        var existente = await CargarVentaTicketAsync(v => v.IdempotencyKey == request.IdempotencyKey, ct);
        if (existente != null)
            return existente;

        var turno = await db.TurnosCaja
            .FirstOrDefaultAsync(t => t.UsuarioId == currentUser.UserId && t.Estado == EstadoTurnoCaja.Abierto, ct)
            ?? throw new DomainException("Debes abrir un turno de caja antes de registrar ventas.", StatusCodes.Status409Conflict, "NO_OPEN_SHIFT");

        var cfg = await db.ConfiguracionesSucursal.FirstOrDefaultAsync(ct)
            ?? throw new DomainException("Configuración de sucursal no encontrada.", StatusCodes.Status500InternalServerError);

        await using var tx = await db.Database.BeginTransactionAsync(ct);

        var productIds = request.Items.Select(i => i.ProductoId).Distinct().ToList();
        var productosMap = await db.Productos
            .Where(p => productIds.Contains(p.Id) && p.Activo)
            .ToDictionaryAsync(p => p.Id, ct);

        if (productosMap.Count != productIds.Count)
            throw new DomainException("Uno o más productos del carrito no existen o están inactivos.", StatusCodes.Status404NotFound);

        var subtotalBruto = 0m;
        var detalles = new List<DetalleVenta>();

        foreach (var item in request.Items)
        {
            if (!Enum.TryParse<UnidadVenta>(item.UnidadVendida, true, out var unidad))
                throw new DomainException($"Unidad de venta inválida: {item.UnidadVendida}");

            var prod = productosMap[item.ProductoId];
            var unidadesBase = InventarioService.CalcularUnidadesBase(prod, unidad, item.CantidadPresentacion);
            var precioPresentacion = InventarioService.ObtenerPrecioPorPresentacion(prod, unidad);
            var subtotalLinea = Math.Round(precioPresentacion * item.CantidadPresentacion, 2);
            subtotalBruto += subtotalLinea;

            // RF-03: Descuento automático FEFO de lotes activos
            var lotesDescontados = await inventarioService.DescontarStockFefoAsync(prod, unidadesBase, null, ct);

            // RF-14: Costo unitario vigente exacto ponderado de los lotes descontados
            var costoTotalLinea = lotesDescontados.Sum(l => l.CantidadDescontada * l.CostoUnitarioBaseLote);
            var costoUnitarioBaseSnapshot = unidadesBase > 0 ? Math.Round(costoTotalLinea / unidadesBase, 4) : prod.CostoUnitarioBase;

            var detalle = new DetalleVenta
            {
                ProductoId = prod.Id,
                TipoProductoSnapshot = prod.TipoProducto,
                NombreProductoSnapshot = prod.Nombre,
                UnidadVendida = unidad,
                CantidadPresentacion = item.CantidadPresentacion,
                CantidadUnidadesBase = unidadesBase,
                PrecioUnitarioVenta = precioPresentacion,
                CostoUnitarioBaseSnapshot = costoUnitarioBaseSnapshot,
                EsExentoIva = prod.EsExentoIva,
                SubtotalLinea = subtotalLinea,
                LotesDescontados = lotesDescontados.Select(l => new DetalleVentaLote
                {
                    LoteId = l.Lote.Id,
                    CantidadUnidadesBase = l.CantidadDescontada,
                    CostoUnitarioBaseLote = l.CostoUnitarioBaseLote
                }).ToList()
            };

            detalles.Add(detalle);
        }

        // Validación de descuentos según política de sucursal o PIN Admin
        Guid? descuentoAutorizadoPor = null;
        if (request.Descuento > 0)
        {
            if (request.Descuento > subtotalBruto)
                throw new DomainException("El descuento no puede superar el subtotal de la venta.");

            var porcentajeDescuento = subtotalBruto > 0 ? (request.Descuento / subtotalBruto) * 100m : 0m;
            var esAdmin = currentUser.Rol is RolUsuario.AdminGlobal or RolUsuario.AdminSucursal;

            if (!esAdmin)
            {
                var necesitaPin = !cfg.PermitirDescuentoCajero || porcentajeDescuento > cfg.TopeDescuentoPorcentaje;
                if (necesitaPin)
                {
                    if (string.IsNullOrWhiteSpace(request.PinSupervisorDescuento))
                        throw new DomainException("El descuento requiere autorización con PIN de Administrador.", StatusCodes.Status403Forbidden, "DISCOUNT_PIN_REQUIRED");

                    descuentoAutorizadoPor = await ValidarPinSupervisorAsync(request.PinSupervisorDescuento, ct);
                }
            }
            else
            {
                descuentoAutorizadoPor = currentUser.UserId;
            }
        }

        // Distribución proporcional de descuento, IVA (Nicaragua: PrecioIncluyeIva=true por defecto) y ganancia histórica
        var tasaIva = cfg.PorcentajeIva / 100m;
        var descuentoRestante = request.Descuento;
        var ivaTotal = 0m;
        var totalFinal = 0m;

        for (var i = 0; i < detalles.Count; i++)
        {
            var d = detalles[i];
            var descLinea = i == detalles.Count - 1
                ? descuentoRestante
                : subtotalBruto > 0 ? Math.Round(request.Descuento * (d.SubtotalLinea / subtotalBruto), 2) : 0m;
            descuentoRestante -= descLinea;
            d.DescuentoLinea = descLinea;

            var netoLinea = Math.Max(0m, d.SubtotalLinea - descLinea);

            decimal ivaLinea;
            decimal ingresoSinIva;
            decimal totalLineaCobrar;

            if (d.EsExentoIva || tasaIva <= 0)
            {
                ivaLinea = 0m;
                ingresoSinIva = netoLinea;
                totalLineaCobrar = netoLinea;
            }
            else if (cfg.PrecioIncluyeIva)
            {
                ingresoSinIva = Math.Round(netoLinea / (1m + tasaIva), 2);
                ivaLinea = Math.Round(netoLinea - ingresoSinIva, 2);
                totalLineaCobrar = netoLinea;
            }
            else
            {
                ivaLinea = Math.Round(netoLinea * tasaIva, 2);
                ingresoSinIva = netoLinea;
                totalLineaCobrar = netoLinea + ivaLinea;
            }

            d.IvaLinea = ivaLinea;
            var costoTotalLinea = Math.Round(d.CostoUnitarioBaseSnapshot * d.CantidadUnidadesBase, 2);
            // RF-14: Ganancia = PrecioVenta - CostoUnitario
            d.GananciaLinea = Math.Round(netoLinea - costoTotalLinea, 2);

            ivaTotal += ivaLinea;
            totalFinal += totalLineaCobrar;
        }

        totalFinal = Math.Round(totalFinal, 2);

        // RF-11: Cobro exclusivo en efectivo (C$ base + opción USD con vuelto en C$)
        decimal? tasaAplicada = monedaPago == MonedaPago.USD ? cfg.TasaCambioUsd : null;
        var montoRecibidoCordobas = monedaPago == MonedaPago.USD
            ? Math.Round(request.MontoRecibido * cfg.TasaCambioUsd, 2)
            : Math.Round(request.MontoRecibido, 2);

        if (montoRecibidoCordobas < totalFinal)
            throw new DomainException($"Monto recibido insuficiente ({cfg.SimboloMoneda}{montoRecibidoCordobas:F2}) para cubrir el total ({cfg.SimboloMoneda}{totalFinal:F2}).");

        var vueltoCordobas = Math.Round(montoRecibidoCordobas - totalFinal, 2);

        cfg.UltimoNumeroTicket++;
        var numeroTicket = $"T-{cfg.UltimoNumeroTicket:D6}";

        var venta = new Venta
        {
            SucursalId = currentUser.SucursalId,
            TurnoCajaId = turno.Id,
            UsuarioId = currentUser.UserId,
            NumeroTicket = numeroTicket,
            IdempotencyKey = request.IdempotencyKey,
            FechaUtc = DateTime.UtcNow,
            Subtotal = Math.Round(subtotalBruto, 2),
            Descuento = Math.Round(request.Descuento, 2),
            DescuentoAutorizadoPorId = descuentoAutorizadoPor,
            IvaCalculado = Math.Round(ivaTotal, 2),
            Total = totalFinal,
            MonedaPago = monedaPago,
            TasaCambioAplicada = tasaAplicada,
            MontoRecibido = Math.Round(request.MontoRecibido, 2),
            MontoRecibidoCordobas = montoRecibidoCordobas,
            VueltoCordobas = vueltoCordobas,
            Estado = EstadoVenta.Completada,
            Detalles = detalles
        };

        db.Ventas.Add(venta);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        return (await CargarVentaTicketAsync(v => v.Id == venta.Id, ct))!;
    }

    public async Task<VentaTicketDto> AnularVentaAsync(Guid ventaId, AnularVentaRequest request, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.Motivo) || request.Motivo.Trim().Length < 5)
            throw new DomainException("Debes indicar un motivo de anulación (mínimo 5 caracteres).");

        var adminId = await ValidarPinSupervisorAsync(request.PinSupervisor, ct);

        await using var tx = await db.Database.BeginTransactionAsync(ct);

        var venta = await db.Ventas
            .Include(v => v.Detalles)
            .ThenInclude(d => d.LotesDescontados)
            .FirstOrDefaultAsync(v => v.Id == ventaId, ct)
            ?? throw new DomainException("Venta no encontrada en esta sucursal.", StatusCodes.Status404NotFound);

        if (venta.Estado == EstadoVenta.Anulada)
            throw new DomainException("Esta venta ya fue anulada previamente.", StatusCodes.Status409Conflict);

        // RF-13: Devolver stock exacto a los lotes originales
        var todosLosLotes = venta.Detalles.SelectMany(d => d.LotesDescontados).ToList();
        await inventarioService.RestaurarStockLotesAsync(todosLosLotes, ct);

        venta.Estado = EstadoVenta.Anulada;
        venta.AnuladaAtUtc = DateTime.UtcNow;
        venta.AnuladaPorUsuarioId = adminId;
        venta.MotivoAnulacion = request.Motivo.Trim();

        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        return (await CargarVentaTicketAsync(v => v.Id == venta.Id, ct))!;
    }

    public async Task<VentaTicketDto?> CargarVentaTicketAsync(
        System.Linq.Expressions.Expression<Func<Venta, bool>> predicate,
        CancellationToken ct = default)
    {
        var venta = await db.Ventas
            .AsNoTracking()
            .Include(v => v.Usuario)
            .Include(v => v.Detalles)
            .FirstOrDefaultAsync(predicate, ct);

        if (venta == null) return null;

        var cfg = await db.ConfiguracionesSucursal.AsNoTracking().FirstOrDefaultAsync(ct);
        var encabezado = new TicketEncabezadoDto(
            cfg?.NombreComercial ?? "FarmaDeyMuo",
            cfg?.Ruc,
            cfg?.Direccion ?? "",
            cfg?.Telefono ?? "",
            cfg?.MensajePieTicket ?? "¡Gracias por su compra!",
            cfg?.AnchoTicketMm ?? 80,
            cfg?.SimboloMoneda ?? "C$");

        return new VentaTicketDto(
            venta.Id,
            venta.NumeroTicket,
            venta.IdempotencyKey,
            venta.FechaUtc,
            venta.Usuario?.NombreCompleto ?? "",
            venta.Subtotal,
            venta.Descuento,
            venta.IvaCalculado,
            venta.Total,
            venta.MonedaPago.ToString(),
            venta.TasaCambioAplicada,
            venta.MontoRecibido,
            venta.MontoRecibidoCordobas,
            venta.VueltoCordobas,
            venta.Estado.ToString(),
            venta.MotivoAnulacion,
            encabezado,
            venta.Detalles.Select(d => new TicketDetalleDto(
                d.NombreProductoSnapshot,
                d.UnidadVendida.ToString(),
                d.CantidadPresentacion,
                d.CantidadUnidadesBase,
                d.PrecioUnitarioVenta,
                d.SubtotalLinea,
                d.EsExentoIva)).ToList());
    }

    private async Task<Guid> ValidarPinSupervisorAsync(string pin, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(pin))
            throw new DomainException("PIN de supervisor obligatorio.", StatusCodes.Status403Forbidden, "INVALID_PIN");

        var admins = await db.Usuarios
            .IgnoreQueryFilters()
            .Where(u => u.Activo &&
                        u.PinSupervisorHash != null &&
                        (u.Rol == RolUsuario.AdminGlobal ||
                         (u.Rol == RolUsuario.AdminSucursal && u.SucursalId == currentUser.SucursalId)))
            .ToListAsync(ct);

        var matched = admins.FirstOrDefault(a => passwordHasher.Verify(pin.Trim(), a.PinSupervisorHash!));
        if (matched == null)
            throw new DomainException("PIN de Administrador incorrecto.", StatusCodes.Status403Forbidden, "INVALID_PIN");

        return matched.Id;
    }
}

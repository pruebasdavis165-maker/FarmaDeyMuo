namespace FarmaDeyMuo.Api.Common.Domain;

public class Sucursal
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Nombre { get; set; } = string.Empty;
    public bool Activa { get; set; } = true;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    public ConfiguracionSucursal Configuracion { get; set; } = null!;
    public ICollection<Usuario> Usuarios { get; set; } = [];
}

public class ConfiguracionSucursal : ITenantEntity, IAuditableEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid SucursalId { get; set; }
    public Sucursal Sucursal { get; set; } = null!;

    // Encabezado y pie de ticket térmico (RF-12 & REQ-FLEX-03)
    public string NombreComercial { get; set; } = "FarmaDeyMuo";
    public string? Ruc { get; set; }
    public string Direccion { get; set; } = "Managua, Nicaragua";
    public string Telefono { get; set; } = "0000-0000";
    public string MensajePieTicket { get; set; } = "¡Gracias por su compra! Revise su medicamento antes de retirarse.";
    public int AnchoTicketMm { get; set; } = 80; // 58 o 80 mm

    // Moneda, IVA y rentabilidad (REQ-FLEX-03)
    public string MonedaBase { get; set; } = "NIO";
    public string SimboloMoneda { get; set; } = "C$";
    public decimal TasaCambioUsd { get; set; } = 36.6243m;
    public decimal PorcentajeIva { get; set; } = 15.00m;
    public bool PrecioIncluyeIva { get; set; } = true;
    public decimal PorcentajeGananciaSugerido { get; set; } = 30.00m;

    // Reglas de POS
    public bool PermitirDescuentoCajero { get; set; } = false;
    public decimal TopeDescuentoPorcentaje { get; set; } = 10.00m;

    // Alertas de vencimiento (RF-05)
    public int DiasAlertaVencimiento1 { get; set; } = 30;
    public int DiasAlertaVencimiento2 { get; set; } = 60;
    public int DiasAlertaVencimiento3 { get; set; } = 90;

    // Secuencias internas por sucursal
    public int UltimoSecuencialSkuFar { get; set; } = 0;
    public int UltimoSecuencialSkuVar { get; set; } = 0;
    public int UltimoNumeroTicket { get; set; } = 0;

    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
}

public class Usuario : ITenantEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid SucursalId { get; set; }
    public Sucursal Sucursal { get; set; } = null!;

    public string NombreCompleto { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
    public string? PinSupervisorHash { get; set; }
    public RolUsuario Rol { get; set; } = RolUsuario.Cajero;
    public bool Activo { get; set; } = true;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    public ICollection<RefreshToken> RefreshTokens { get; set; } = [];
}

public class RefreshToken
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UsuarioId { get; set; }
    public Usuario Usuario { get; set; } = null!;

    public string TokenHash { get; set; } = string.Empty;
    public DateTime ExpiresAtUtc { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? RevokedAtUtc { get; set; }
    public string? ReplacedByTokenHash { get; set; }
    public string? CreatedByIp { get; set; }
    public string? UserAgent { get; set; }

    public bool IsActive => RevokedAtUtc == null && DateTime.UtcNow < ExpiresAtUtc;
}

public class Proveedor : ITenantEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid SucursalId { get; set; }
    public string Nombre { get; set; } = string.Empty;
    public string? Telefono { get; set; }
    public string? Ruc { get; set; }
    public string? Notas { get; set; }
    public bool Activo { get; set; } = true;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}

public class Producto : ITenantEntity, IAuditableEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid SucursalId { get; set; }

    public TipoProducto TipoProducto { get; set; } = TipoProducto.Farmacia;
    public string Nombre { get; set; } = string.Empty;
    public string Categoria { get; set; } = "General";
    public string SkuInterno { get; set; } = string.Empty;
    public string? CodigoBarras { get; set; }

    // Campos exclusivos de Farmacia (RF-01)
    public string? PrincipioActivo { get; set; }
    public string? Laboratorio { get; set; }
    public string? Presentacion { get; set; }
    public int? UnidadesPorBlister { get; set; }
    public int UnidadesPorCaja { get; set; } = 1;

    // Impuestos, stock y precios (RF-02, RF-14)
    public bool EsExentoIva { get; set; } = true;
    public int StockMinimo { get; set; } = 5;
    public decimal CostoUnitarioBase { get; set; } = 0m;
    public decimal PrecioVentaUnidad { get; set; } = 0m;
    public decimal? PrecioVentaBlister { get; set; }
    public decimal? PrecioVentaCaja { get; set; }

    public bool Activo { get; set; } = true;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;

    public ICollection<Lote> Lotes { get; set; } = [];
}

public class Lote : ITenantEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid SucursalId { get; set; }
    public Guid ProductoId { get; set; }
    public Producto Producto { get; set; } = null!;

    public string NumeroLote { get; set; } = "GENERAL";
    public DateOnly? FechaVencimiento { get; set; }
    public int CantidadInicial { get; set; }
    public int CantidadDisponible { get; set; }
    public decimal CostoUnitarioBase { get; set; }
    public bool EsLoteGenerico { get; set; } = false;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    // Token de concurrencia optimista (evita stock negativo bajo ventas concurrentes)
    public Guid ConcurrencyStamp { get; set; } = Guid.NewGuid();
}

public class AjusteInventario : ITenantEntity, IAuditableEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid SucursalId { get; set; }
    public Guid ProductoId { get; set; }
    public Producto Producto { get; set; } = null!;
    public Guid LoteId { get; set; }
    public Lote Lote { get; set; } = null!;

    public TipoAjusteInventario TipoAjuste { get; set; }
    public int CantidadUnidadesBase { get; set; } // positivo o negativo
    public string Motivo { get; set; } = string.Empty;
    public Guid UsuarioId { get; set; }
    public Usuario Usuario { get; set; } = null!;
    public DateTime FechaUtc { get; set; } = DateTime.UtcNow;
}

public class FacturaCompra : ITenantEntity, IAuditableEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid SucursalId { get; set; }
    public Guid ProveedorId { get; set; }
    public Proveedor Proveedor { get; set; } = null!;

    public string NumeroFactura { get; set; } = string.Empty;
    public DateOnly FechaFactura { get; set; } = DateOnly.FromDateTime(DateTime.UtcNow);
    public decimal TotalFactura { get; set; }
    public EstadoFacturaCompra Estado { get; set; } = EstadoFacturaCompra.Confirmada;
    public string? StoragePath { get; set; }
    public string? Notas { get; set; }

    public Guid RegistradoPorUsuarioId { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? ConfirmadoAtUtc { get; set; }

    public ICollection<DetalleFacturaCompra> Detalles { get; set; } = [];
}

public class DetalleFacturaCompra
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid FacturaCompraId { get; set; }
    public FacturaCompra FacturaCompra { get; set; } = null!;

    public Guid ProductoId { get; set; }
    public Producto Producto { get; set; } = null!;
    public Guid? LoteGeneradoId { get; set; }

    public int CantidadPresentacion { get; set; }
    public UnidadCompra UnidadCompra { get; set; } = UnidadCompra.Unidad;
    public int CantidadUnidadesBase { get; set; }
    public decimal CostoUnitarioCompra { get; set; }
    public decimal CostoUnitarioBaseNuevo { get; set; }
    public decimal CostoUnitarioBaseAnterior { get; set; }
    public bool AlertaSubidaCosto { get; set; }
    public string? NumeroLote { get; set; }
    public DateOnly? FechaVencimiento { get; set; }
}

public class TurnoCaja : ITenantEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid SucursalId { get; set; }
    public Guid UsuarioId { get; set; }
    public Usuario Usuario { get; set; } = null!;

    public DateTime FechaAperturaUtc { get; set; } = DateTime.UtcNow;
    public decimal FondoInicial { get; set; }
    public EstadoTurnoCaja Estado { get; set; } = EstadoTurnoCaja.Abierto;

    public DateTime? FechaCierreUtc { get; set; }
    public decimal? EfectivoEsperado { get; set; }
    public decimal? EfectivoContado { get; set; }
    public decimal? Diferencia { get; set; }
    public string? ObservacionesCierre { get; set; }

    public ICollection<MovimientoCaja> Movimientos { get; set; } = [];
    public ICollection<Venta> Ventas { get; set; } = [];
}

public class MovimientoCaja : ITenantEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid SucursalId { get; set; }
    public Guid TurnoCajaId { get; set; }
    public TurnoCaja TurnoCaja { get; set; } = null!;

    public TipoMovimientoCaja Tipo { get; set; } = TipoMovimientoCaja.EgresoMenor;
    public decimal Monto { get; set; }
    public string Concepto { get; set; } = string.Empty;
    public Guid UsuarioId { get; set; }
    public DateTime FechaUtc { get; set; } = DateTime.UtcNow;
}

public class Venta : ITenantEntity, IAuditableEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid SucursalId { get; set; }
    public Guid TurnoCajaId { get; set; }
    public TurnoCaja TurnoCaja { get; set; } = null!;
    public Guid UsuarioId { get; set; }
    public Usuario Usuario { get; set; } = null!;

    public string NumeroTicket { get; set; } = string.Empty;
    public Guid IdempotencyKey { get; set; }
    public DateTime FechaUtc { get; set; } = DateTime.UtcNow;

    public decimal Subtotal { get; set; }
    public decimal Descuento { get; set; }
    public Guid? DescuentoAutorizadoPorId { get; set; }
    public decimal IvaCalculado { get; set; }
    public decimal Total { get; set; }

    // Cobro exclusivo en efectivo (C$ base + opción USD con vuelto en C$)
    public MonedaPago MonedaPago { get; set; } = MonedaPago.NIO;
    public decimal? TasaCambioAplicada { get; set; }
    public decimal MontoRecibido { get; set; }
    public decimal MontoRecibidoCordobas { get; set; }
    public decimal VueltoCordobas { get; set; }

    public EstadoVenta Estado { get; set; } = EstadoVenta.Completada;
    public DateTime? AnuladaAtUtc { get; set; }
    public Guid? AnuladaPorUsuarioId { get; set; }
    public string? MotivoAnulacion { get; set; }

    public ICollection<DetalleVenta> Detalles { get; set; } = [];
}

public class DetalleVenta
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid VentaId { get; set; }
    public Venta Venta { get; set; } = null!;
    public Guid ProductoId { get; set; }
    public Producto Producto { get; set; } = null!;

    public TipoProducto TipoProductoSnapshot { get; set; }
    public string NombreProductoSnapshot { get; set; } = string.Empty;
    public UnidadVenta UnidadVendida { get; set; } = UnidadVenta.Unidad;
    public int CantidadPresentacion { get; set; }
    public int CantidadUnidadesBase { get; set; }

    public decimal PrecioUnitarioVenta { get; set; }
    // RF-14: Costo vigente al momento de la venta para utilidad histórica exacta
    public decimal CostoUnitarioBaseSnapshot { get; set; }
    public decimal DescuentoLinea { get; set; }
    public bool EsExentoIva { get; set; }
    public decimal IvaLinea { get; set; }
    public decimal SubtotalLinea { get; set; }
    public decimal GananciaLinea { get; set; }

    public ICollection<DetalleVentaLote> LotesDescontados { get; set; } = [];
}

public class DetalleVentaLote
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid DetalleVentaId { get; set; }
    public DetalleVenta DetalleVenta { get; set; } = null!;
    public Guid LoteId { get; set; }
    public Lote Lote { get; set; } = null!;

    public int CantidadUnidadesBase { get; set; }
    public decimal CostoUnitarioBaseLote { get; set; }
}

public class AuditLog : ITenantEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid SucursalId { get; set; }
    public Guid? UsuarioId { get; set; }
    public string? UsuarioEmail { get; set; }
    public string Accion { get; set; } = string.Empty;
    public string Entidad { get; set; } = string.Empty;
    public string EntidadId { get; set; } = string.Empty;
    public string? ValorAnteriorJson { get; set; }
    public string? ValorNuevoJson { get; set; }
    public string? IpAddress { get; set; }
    public DateTime FechaUtc { get; set; } = DateTime.UtcNow;
}

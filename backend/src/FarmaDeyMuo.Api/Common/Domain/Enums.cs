namespace FarmaDeyMuo.Api.Common.Domain;

public enum RolUsuario
{
    AdminGlobal = 1,
    AdminSucursal = 2,
    Cajero = 3
}

public enum TipoProducto
{
    Farmacia = 1,
    Varios = 2
}

public enum UnidadVenta
{
    Unidad = 1,
    Blister = 2,
    Caja = 3
}

public enum UnidadCompra
{
    Unidad = 1,
    Caja = 2
}

public enum TipoAjusteInventario
{
    Merma = 1,
    Vencimiento = 2,
    Dano = 3,
    CorreccionPositiva = 4,
    CorreccionNegativa = 5
}

public enum EstadoFacturaCompra
{
    Borrador = 1,
    Confirmada = 2,
    Anulada = 3
}

public enum EstadoTurnoCaja
{
    Abierto = 1,
    Cerrado = 2
}

public enum TipoMovimientoCaja
{
    EgresoMenor = 1,
    IngresoExtra = 2
}

public enum EstadoVenta
{
    Completada = 1,
    Anulada = 2
}

public enum MonedaPago
{
    NIO = 1,
    USD = 2
}

public interface ITenantEntity
{
    Guid SucursalId { get; set; }
}

public interface IAuditableEntity
{
    Guid Id { get; }
}

import { z } from "zod";

// REQ-FLEX-05: Contratos tipados y esquemas Zod sincronizados con los DTOs de ASP.NET Core

export const loginSchema = z.object({
  email: z.string().email("Ingresa un correo válido"),
  password: z.string().min(6, "Mínimo 6 caracteres"),
});

export interface AuthUser {
  id: string;
  nombreCompleto: string;
  email: string;
  rol: "AdminGlobal" | "AdminSucursal" | "Cajero";
  sucursalId: string;
  sucursalNombre: string;
}

export interface Sucursal {
  id: string;
  nombre: string;
  activa: boolean;
  createdAtUtc: string;
}

export interface ConfiguracionSucursal {
  id: string;
  sucursalId: string;
  nombreComercial: string;
  ruc: string | null;
  direccion: string;
  telefono: string;
  mensajePieTicket: string;
  anchoTicketMm: number;
  monedaBase: string;
  simboloMoneda: string;
  tasaCambioUsd: number;
  porcentajeIva: number;
  precioIncluyeIva: boolean;
  porcentajeGananciaSugerido: number;
  permitirDescuentoCajero: boolean;
  topeDescuentoPorcentaje: number;
  diasAlertaVencimiento1: number;
  diasAlertaVencimiento2: number;
  diasAlertaVencimiento3: number;
}

export interface UsuarioItem {
  id: string;
  sucursalId: string;
  sucursalNombre: string;
  nombreCompleto: string;
  email: string;
  rol: "AdminGlobal" | "AdminSucursal" | "Cajero";
  activo: boolean;
  tienePinSupervisor: boolean;
  createdAtUtc: string;
}

export interface Proveedor {
  id: string;
  nombre: string;
  telefono: string | null;
  ruc: string | null;
  notas: string | null;
  activo: boolean;
  createdAtUtc: string;
}

export interface Lote {
  id: string;
  numeroLote: string;
  fechaVencimiento: string | null;
  cantidadInicial: number;
  cantidadDisponible: number;
  costoUnitarioBase: number;
  esLoteGenerico: boolean;
  estaVencido: boolean;
}

export interface ProductoPos {
  id: string;
  tipoProducto: "Farmacia" | "Varios";
  nombre: string;
  categoria: string;
  skuInterno: string;
  codigoBarras: string | null;
  principioActivo: string | null;
  laboratorio: string | null;
  presentacion: string | null;
  unidadesPorBlister: number | null;
  unidadesPorCaja: number;
  esExentoIva: boolean;
  precioVentaUnidad: number;
  precioVentaBlister: number | null;
  precioVentaCaja: number | null;
  stockDisponibleUnidades: number;
  proximoVencimiento: string | null;
}

export interface ProductoAdmin extends ProductoPos {
  stockMinimo: number;
  costoUnitarioBase: number;
  margenUnidadPorcentaje: number;
  activo: boolean;
  lotes: Lote[];
}

export interface AlertasInventario {
  stockBajo: Array<{
    productoId: string;
    skuInterno: string;
    nombre: string;
    tipoProducto: string;
    stockDisponible: number;
    stockMinimo: number;
  }>;
  vencimientos: Array<{
    loteId: string;
    productoId: string;
    skuInterno: string;
    nombre: string;
    numeroLote: string;
    fechaVencimiento: string;
    diasRestantes: number;
    cantidadDisponible: number;
    nivel: string;
  }>;
}

export interface AjusteInventarioItem {
  id: string;
  productoId: string;
  productoNombre: string;
  numeroLote: string;
  tipoAjuste: string;
  cantidadUnidadesBase: number;
  motivo: string;
  usuarioNombre: string;
  fechaUtc: string;
}

export interface TurnoCaja {
  id: string;
  usuarioId: string;
  usuarioNombre: string;
  fechaAperturaUtc: string;
  fondoInicial: number;
  estado: "Abierto" | "Cerrado";
  fechaCierreUtc: string | null;
  totalVentasEfectivo: number;
  cantidadVentas: number;
  cantidadAnuladas: number;
  totalEgresos: number;
  totalIngresosExtra: number;
  efectivoEsperado: number;
  efectivoContado: number | null;
  diferencia: number | null;
  observacionesCierre: string | null;
  movimientos: Array<{
    id: string;
    tipo: "EgresoMenor" | "IngresoExtra";
    monto: number;
    concepto: string;
    fechaUtc: string;
  }>;
}

export interface VentaTicket {
  id: string;
  numeroTicket: string;
  idempotencyKey: string;
  fechaUtc: string;
  cajeroNombre: string;
  subtotal: number;
  descuento: number;
  ivaCalculado: number;
  total: number;
  monedaPago: "NIO" | "USD";
  tasaCambioAplicada: number | null;
  montoRecibido: number;
  montoRecibidoCordobas: number;
  vueltoCordobas: number;
  estado: "Completada" | "Anulada";
  motivoAnulacion: string | null;
  encabezado: {
    nombreComercial: string;
    ruc: string | null;
    direccion: string;
    telefono: string;
    mensajePieTicket: string;
    anchoTicketMm: number;
    simboloMoneda: string;
  };
  detalles: Array<{
    nombreProducto: string;
    unidadVendida: string;
    cantidadPresentacion: number;
    cantidadUnidadesBase: number;
    precioUnitarioVenta: number;
    subtotalLinea: number;
    esExentoIva: boolean;
  }>;
}

export interface VentaResumen {
  id: string;
  numeroTicket: string;
  fechaUtc: string;
  cajeroNombre: string;
  total: number;
  monedaPago: string;
  vueltoCordobas: number;
  estado: "Completada" | "Anulada";
  cantidadItems: number;
  motivoAnulacion: string | null;
}

export interface OcrFilaEditable {
  tempId: string;
  productoDetectado: string;
  productoCoincidenciaId: string | null;
  productoCoincidenciaNombre: string | null;
  productoCoincidenciaSku: string | null;
  tipoProductoSugerido: "Farmacia" | "Varios";
  unidadesPorCaja: number;
  cantidad: number;
  unidadCompra: "Caja" | "Unidad";
  costoUnitarioCompra: number;
  costoUnitarioBaseCalculado: number;
  costoUnitarioBaseAnterior: number | null;
  alertaSubidaCosto: boolean;
  precioVentaSugeridoUnidad: number;
  precioVentaActualUnidad: number | null;
  numeroLote: string | null;
  fechaVencimiento: string | null;
  seleccionado: boolean;
  actualizarPrecioVenta?: boolean;
}

export interface EscanearFacturaResponse {
  proveedorDetectado: string | null;
  proveedorCoincidenciaId: string | null;
  numeroFacturaDetectado: string | null;
  fechaFacturaDetectada: string;
  facturaDuplicada: boolean;
  proveedorOcrUsado: string;
  porcentajeGananciaConfigurado: number;
  filas: OcrFilaEditable[];
}

export interface FacturaCompraResumen {
  id: string;
  proveedorId: string;
  proveedorNombre: string;
  numeroFactura: string;
  fechaFactura: string;
  totalFactura: number;
  estado: string;
  tieneImagen: boolean;
  cantidadLineas: number;
  cantidadAlertasSubidaCosto: number;
  createdAtUtc: string;
}

export interface ReporteRentabilidad {
  desde: string;
  hasta: string;
  cantidadVentasCompletadas: number;
  cantidadVentasAnuladas: number;
  ventasTotales: number;
  descuentosTotales: number;
  ivaTotal: number;
  costosTotales: number;
  gananciaNeta: number;
  margenPorcentaje: number;
  farmacia: {
    categoria: string;
    ventasTotales: number;
    costosTotales: number;
    gananciaNeta: number;
    margenPorcentaje: number;
    unidadesVendidas: number;
  };
  varios: {
    categoria: string;
    ventasTotales: number;
    costosTotales: number;
    gananciaNeta: number;
    margenPorcentaje: number;
    unidadesVendidas: number;
  };
  serieDiaria: Array<{
    fecha: string;
    ventas: number;
    costos: number;
    ganancia: number;
  }>;
  valorizacionInventario: {
    valorCostoTotal: number;
    valorVentaPotencialTotal: number;
    valorCostoFarmacia: number;
    valorCostoVarios: number;
    totalUnidadesBaseDisponibles: number;
    cantidadProductosActivos: number;
  };
}

export interface AuditLogItem {
  id: string;
  usuarioEmail: string | null;
  accion: string;
  entidad: string;
  entidadId: string;
  valorAnteriorJson: string | null;
  valorNuevoJson: string | null;
  ipAddress: string | null;
  fechaUtc: string;
}

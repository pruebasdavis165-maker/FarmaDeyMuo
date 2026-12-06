"use client";

import React, { useCallback, useEffect, useState } from "react";
import {
  Camera,
  Upload,
  Loader2,
  AlertTriangle,
  CheckCircle2,
  Eye,
  TrendingUp,
  FileWarning,
  X,
} from "lucide-react";
import { apiFetch, ApiError } from "@/lib/api/client";
import { useAuth } from "@/components/AuthProvider";
import { compressInvoiceImage, formatDateOnly, formatMoney } from "@/lib/utils/format";
import type {
  EscanearFacturaResponse,
  FacturaCompraResumen,
  OcrFilaEditable,
  ProductoAdmin,
  Proveedor,
} from "@/lib/contracts/schemas";

export default function FacturasOcrPage() {
  const { config } = useAuth();
  const sym = config?.simboloMoneda || "C$";

  const [proveedores, setProveedores] = useState<Proveedor[]>([]);
  const [catalogo, setCatalogo] = useState<ProductoAdmin[]>([]);
  const [historial, setHistorial] = useState<FacturaCompraResumen[]>([]);

  // Captura móvil & compresión (<200KB)
  const [compressedFile, setCompressedFile] = useState<File | null>(null);
  const [compressionInfo, setCompressionInfo] = useState<string | null>(null);
  const [scanning, setScanning] = useState(false);

  // Tabla editable OCR (RF-07 & RF-08)
  const [ocrResult, setOcrResult] = useState<EscanearFacturaResponse | null>(null);
  const [proveedorId, setProveedorId] = useState("");
  const [numeroFactura, setNumeroFactura] = useState("");
  const [fechaFactura, setFechaFactura] = useState(() => new Date().toISOString().slice(0, 10));
  const [duplicada, setDuplicada] = useState(false);
  const [filas, setFilas] = useState<OcrFilaEditable[]>([]);
  const [confirmando, setConfirmando] = useState(false);

  const [msg, setMsg] = useState<{ type: "error" | "success"; text: string } | null>(null);
  const [alertasPostConfirm, setAlertasPostConfirm] = useState<string[]>([]);
  const [previewUrl, setPreviewUrl] = useState<string | null>(null);

  const loadBase = useCallback(async () => {
    try {
      const [provs, prods, facts] = await Promise.all([
        apiFetch<Proveedor[]>("/api/v1/proveedores"),
        apiFetch<ProductoAdmin[]>("/api/v1/inventario/productos?soloActivos=true"),
        apiFetch<FacturaCompraResumen[]>("/api/v1/facturas"),
      ]);
      setProveedores(provs);
      setCatalogo(prods);
      setHistorial(facts);
    } catch (err) {
      if (err instanceof ApiError) setMsg({ type: "error", text: err.message });
    }
  }, []);

  useEffect(() => {
    loadBase();
  }, [loadBase]);

  // RF-08: Validación en vivo de Proveedor + N° Factura duplicados
  useEffect(() => {
    if (!proveedorId || !numeroFactura.trim()) {
      setDuplicada(false);
      return;
    }
    const t = setTimeout(() => {
      apiFetch<{ duplicada: boolean }>(
        `/api/v1/facturas/verificar-duplicado?proveedorId=${encodeURIComponent(proveedorId)}&numeroFactura=${encodeURIComponent(numeroFactura)}`
      )
        .then((r) => setDuplicada(r.duplicada))
        .catch(() => {});
    }, 250);
    return () => clearTimeout(t);
  }, [proveedorId, numeroFactura]);

  async function handleFileSelect(e: React.ChangeEvent<HTMLInputElement>) {
    const rawFile = e.target.files?.[0];
    if (!rawFile) return;

    setMsg(null);
    setAlertasPostConfirm([]);
    setScanning(true);

    try {
      // RF-06: Comprimir foto en el cliente (<200 KB) antes de enviar
      const { file, originalKb, compressedKb } = await compressInvoiceImage(rawFile, 195);
      setCompressedFile(file);
      setCompressionInfo(`Imagen optimizada: ${originalKb} KB → ${compressedKb} KB (${file.type})`);

      const formData = new FormData();
      formData.append("archivo", file);

      const res = await apiFetch<EscanearFacturaResponse>("/api/v1/facturas/escanear", {
        method: "POST",
        body: formData,
      });

      setOcrResult(res);
      setProveedorId(res.proveedorCoincidenciaId || proveedores[0]?.id || "");
      setNumeroFactura(res.numeroFacturaDetectado || "");
      setFechaFactura(res.fechaFacturaDetectada || new Date().toISOString().slice(0, 10));
      setDuplicada(res.facturaDuplicada);
      setFilas(res.filas.map((f) => ({ ...f, actualizarPrecioVenta: f.alertaSubidaCosto })));
    } catch (err) {
      if (err instanceof ApiError) setMsg({ type: "error", text: err.message });
      else setMsg({ type: "error", text: "Error al comprimir o escanear la factura." });
    } finally {
      setScanning(false);
    }
  }

  function updateFila(tempId: string, patch: Partial<OcrFilaEditable>) {
    setFilas((prev) =>
      prev.map((f) => {
        if (f.tempId !== tempId) return f;
        const next = { ...f, ...patch };
        const factor = next.unidadCompra === "Caja" ? Math.max(1, next.unidadesPorCaja) : 1;
        next.costoUnitarioBaseCalculado = Number((next.costoUnitarioCompra / factor).toFixed(4));
        next.alertaSubidaCosto =
          next.costoUnitarioBaseAnterior != null &&
          next.costoUnitarioBaseAnterior > 0 &&
          next.costoUnitarioBaseCalculado > next.costoUnitarioBaseAnterior;
        return next;
      })
    );
  }

  async function handleConfirmarIngreso(e: React.FormEvent) {
    e.preventDefault();
    const seleccionadas = filas.filter((f) => f.seleccionado);
    if (seleccionadas.length === 0) {
      setMsg({ type: "error", text: "Selecciona al menos un producto para confirmar el ingreso." });
      return;
    }
    if (!proveedorId) {
      setMsg({ type: "error", text: "Selecciona o crea primero un proveedor." });
      return;
    }

    setConfirmando(true);
    setMsg(null);
    try {
      const payload = {
        proveedorId,
        numeroFactura,
        fechaFactura,
        notas: `Escaneado con ${ocrResult?.proveedorOcrUsado || "OCR"}`,
        filas: seleccionadas.map((f) => ({
          productoId: f.productoCoincidenciaId || null,
          nombreProductoNuevo: f.productoDetectado,
          tipoProductoNuevo: f.tipoProductoSugerido,
          categoriaNueva: f.tipoProductoSugerido === "Farmacia" ? "Medicamentos" : "Productos Varios",
          unidadesPorCajaNuevo: Math.max(1, f.unidadesPorCaja || 1),
          esExentoIvaNuevo: f.tipoProductoSugerido === "Farmacia",
          cantidadPresentacion: f.cantidad,
          unidadCompra: f.unidadCompra,
          costoUnitarioCompra: f.costoUnitarioCompra,
          numeroLote: f.numeroLote || null,
          fechaVencimiento: f.fechaVencimiento || null,
          actualizarPrecioVenta: Boolean(f.actualizarPrecioVenta),
          nuevoPrecioVentaUnidad: f.precioVentaSugeridoUnidad,
        })),
      };

      const formData = new FormData();
      formData.append("payload", JSON.stringify(payload));
      if (compressedFile) {
        formData.append("archivo", compressedFile);
      }

      const res = await apiFetch<{ factura: FacturaCompraResumen; alertasSubidaCosto: string[] }>(
        "/api/v1/facturas/confirmar",
        { method: "POST", body: formData }
      );

      setMsg({
        type: "success",
        text: `Factura ${res.factura.numeroFactura} confirmada. Stock actualizado y foto guardada de forma segura.`,
      });
      setAlertasPostConfirm(res.alertasSubidaCosto);
      setOcrResult(null);
      setFilas([]);
      setCompressedFile(null);
      await loadBase();
    } catch (err) {
      if (err instanceof ApiError) setMsg({ type: "error", text: err.message });
    } finally {
      setConfirmando(false);
    }
  }

  async function handleVerImagen(facturaId: string) {
    setMsg(null);
    try {
      const res = await apiFetch<{ url: string }>(`/api/v1/facturas/${facturaId}/imagen-url`);
      // Si es local-preview de desarrollo, pasa por el proxy First-Party
      const finalUrl = res.url.startsWith("/api/") ? `/api/backend${res.url}` : res.url;
      setPreviewUrl(finalUrl);
    } catch (err) {
      if (err instanceof ApiError) setMsg({ type: "error", text: err.message });
    }
  }

  return (
    <div className="space-y-6">
      <div>
        <h1 className="text-xl font-bold text-slate-900">Escaneo de Facturas con Cámara Móvil (OCR)</h1>
        <p className="text-xs text-slate-500">
          Compresión automática en cliente (&lt;200 KB), validación humana editable, control de duplicados y alertas de margen.
        </p>
      </div>

      {msg && (
        <div
          className={`flex items-center gap-2 rounded-xl border p-3 text-sm ${
            msg.type === "error"
              ? "border-red-200 bg-red-50 text-red-700"
              : "border-emerald-200 bg-emerald-50 text-emerald-800"
          }`}
        >
          {msg.type === "error" ? <AlertTriangle className="h-4 w-4" /> : <CheckCircle2 className="h-4 w-4" />}
          <span>{msg.text}</span>
        </div>
      )}

      {alertasPostConfirm.length > 0 && (
        <div className="rounded-xl border border-amber-300 bg-amber-50 p-4 text-xs text-amber-900 space-y-1">
          <div className="flex items-center gap-2 font-bold">
            <TrendingUp className="h-4 w-4 text-amber-600" />
            Alertas de subida de costo detectadas en la factura confirmada:
          </div>
          <ul className="list-disc pl-5">
            {alertasPostConfirm.map((a, i) => (
              <li key={i}>{a}</li>
            ))}
          </ul>
        </div>
      )}

      {/* Captura móvil / galería */}
      <div className="rounded-2xl border border-slate-200 bg-white p-5 shadow-sm">
        <div className="flex flex-wrap items-center gap-3">
          <label className="flex cursor-pointer items-center gap-2 rounded-xl bg-emerald-600 px-4 py-3 text-sm font-bold text-white shadow-sm hover:bg-emerald-700">
            <Camera className="h-5 w-5" />
            <span>Tomar Foto (Cámara Trasera)</span>
            <input
              type="file"
              accept="image/*"
              capture="environment"
              onChange={handleFileSelect}
              className="hidden"
            />
          </label>

          <label className="flex cursor-pointer items-center gap-2 rounded-xl border border-slate-300 bg-slate-50 px-4 py-3 text-sm font-semibold text-slate-700 hover:bg-slate-100">
            <Upload className="h-4 w-4" />
            <span>Subir desde Galería</span>
            <input type="file" accept="image/*" onChange={handleFileSelect} className="hidden" />
          </label>

          {scanning && (
            <div className="flex items-center gap-2 text-sm font-semibold text-emerald-700">
              <Loader2 className="h-4 w-4 animate-spin" />
              Procesando OCR de factura...
            </div>
          )}
        </div>

        {compressionInfo && (
          <p className="mt-2.5 text-xs font-medium text-emerald-700">{compressionInfo}</p>
        )}
      </div>

      {/* Tabla editable de validación humana (RF-07, RF-08, RF-09) */}
      {ocrResult && (
        <form
          onSubmit={handleConfirmarIngreso}
          className="rounded-2xl border-2 border-emerald-500/40 bg-white p-5 shadow-md space-y-4"
        >
          <div className="flex flex-wrap items-center justify-between gap-2 border-b border-slate-100 pb-3">
            <div>
              <h2 className="text-base font-bold text-slate-900">
                Revisión Humana de Factura ({ocrResult.proveedorOcrUsado})
              </h2>
              <p className="text-xs text-slate-500">
                Ningún dato modifica el inventario hasta que pulses &quot;Confirmar Ingreso&quot;.
              </p>
            </div>
            {duplicada && (
              <div className="flex items-center gap-1.5 rounded-xl bg-red-100 px-3 py-1.5 text-xs font-bold text-red-700">
                <FileWarning className="h-4 w-4" />
                ¡ALERTA! Esta factura ya fue ingresada para este proveedor.
              </div>
            )}
          </div>

          <div className="grid grid-cols-1 gap-3 sm:grid-cols-3">
            <div>
              <label className="mb-1 block text-xs font-semibold text-slate-700">Proveedor *</label>
              <select
                required
                value={proveedorId}
                onChange={(e) => setProveedorId(e.target.value)}
                className="w-full rounded-xl border border-slate-300 px-3 py-2 text-sm"
              >
                <option value="">-- Seleccionar proveedor --</option>
                {proveedores.map((p) => (
                  <option key={p.id} value={p.id}>
                    {p.nombre}
                  </option>
                ))}
              </select>
              {ocrResult.proveedorDetectado && (
                <p className="mt-1 text-[11px] text-slate-400">Detectado: {ocrResult.proveedorDetectado}</p>
              )}
            </div>
            <div>
              <label className="mb-1 block text-xs font-semibold text-slate-700">N° de Factura *</label>
              <input
                required
                value={numeroFactura}
                onChange={(e) => setNumeroFactura(e.target.value)}
                className={`w-full rounded-xl border px-3 py-2 text-sm font-mono ${
                  duplicada ? "border-red-500 bg-red-50" : "border-slate-300"
                }`}
              />
            </div>
            <div>
              <label className="mb-1 block text-xs font-semibold text-slate-700">Fecha de Factura *</label>
              <input
                type="date"
                required
                value={fechaFactura}
                onChange={(e) => setFechaFactura(e.target.value)}
                className="w-full rounded-xl border border-slate-300 px-3 py-2 text-sm"
              />
            </div>
          </div>

          <div className="overflow-x-auto">
            <table className="w-full text-left text-xs">
              <thead className="bg-slate-50 uppercase text-slate-500">
                <tr>
                  <th className="px-2 py-2">Inc.</th>
                  <th className="px-2 py-2">Detectado / Catálogo</th>
                  <th className="px-2 py-2">Cant / Unidad</th>
                  <th className="px-2 py-2">Costo ({sym})</th>
                  <th className="px-2 py-2">Lote / Vence</th>
                  <th className="px-2 py-2">Precio Venta ({sym})</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-slate-100">
                {filas.map((f) => (
                  <tr key={f.tempId} className={!f.seleccionado ? "opacity-40" : ""}>
                    <td className="px-2 py-2">
                      <input
                        type="checkbox"
                        checked={f.seleccionado}
                        onChange={(e) => updateFila(f.tempId, { seleccionado: e.target.checked })}
                        className="h-4 w-4 rounded text-emerald-600"
                      />
                    </td>
                    <td className="px-2 py-2 min-w-[200px] space-y-1">
                      <input
                        value={f.productoDetectado}
                        onChange={(e) => updateFila(f.tempId, { productoDetectado: e.target.value })}
                        className="w-full rounded-lg border border-slate-300 px-2 py-1 text-xs font-semibold"
                      />
                      <select
                        value={f.productoCoincidenciaId || ""}
                        onChange={(e) => {
                          const prod = catalogo.find((p) => p.id === e.target.value);
                          updateFila(f.tempId, {
                            productoCoincidenciaId: prod ? prod.id : null,
                            unidadesPorCaja: prod ? prod.unidadesPorCaja : f.unidadesPorCaja,
                            costoUnitarioBaseAnterior: prod ? prod.costoUnitarioBase : null,
                            precioVentaActualUnidad: prod ? prod.precioVentaUnidad : null,
                          });
                        }}
                        className="w-full rounded-lg border border-slate-200 bg-slate-50 px-2 py-1 text-[11px]"
                      >
                        <option value="">+ Crear nuevo producto ({f.tipoProductoSugerido})</option>
                        {catalogo.map((p) => (
                          <option key={p.id} value={p.id}>
                            [{p.skuInterno}] {p.nombre}
                          </option>
                        ))}
                      </select>
                    </td>
                    <td className="px-2 py-2 space-y-1">
                      <input
                        type="number"
                        min="1"
                        value={f.cantidad}
                        onChange={(e) => updateFila(f.tempId, { cantidad: Math.max(1, Number(e.target.value) || 1) })}
                        className="w-20 rounded-lg border border-slate-300 px-2 py-1"
                      />
                      <select
                        value={f.unidadCompra}
                        onChange={(e) => updateFila(f.tempId, { unidadCompra: e.target.value as "Caja" | "Unidad" })}
                        className="block w-24 rounded-lg border border-slate-300 px-1.5 py-1 text-[11px]"
                      >
                        <option value="Unidad">Unidad</option>
                        <option value="Caja">Caja ({f.unidadesPorCaja}u)</option>
                      </select>
                    </td>
                    <td className="px-2 py-2 space-y-1">
                      <input
                        type="number"
                        step="0.01"
                        min="0"
                        value={f.costoUnitarioCompra}
                        onChange={(e) => updateFila(f.tempId, { costoUnitarioCompra: Number(e.target.value) || 0 })}
                        className="w-24 rounded-lg border border-slate-300 px-2 py-1 font-semibold"
                      />
                      <div className="text-[10px] text-slate-500">
                        Base: {formatMoney(f.costoUnitarioBaseCalculado, sym)}
                      </div>
                      {f.alertaSubidaCosto && (
                        <div className="inline-flex items-center gap-1 rounded bg-amber-100 px-1.5 py-0.5 text-[10px] font-bold text-amber-800">
                          <TrendingUp className="h-3 w-3" />
                          Subió costo (ant. {formatMoney(f.costoUnitarioBaseAnterior || 0, sym)})
                        </div>
                      )}
                    </td>
                    <td className="px-2 py-2 space-y-1">
                      <input
                        value={f.numeroLote || ""}
                        onChange={(e) => updateFila(f.tempId, { numeroLote: e.target.value })}
                        placeholder="Lote"
                        className="w-24 rounded-lg border border-slate-300 px-2 py-1 text-[11px]"
                      />
                      <input
                        type="date"
                        value={f.fechaVencimiento || ""}
                        onChange={(e) => updateFila(f.tempId, { fechaVencimiento: e.target.value || null })}
                        className="block w-32 rounded-lg border border-slate-300 px-2 py-1 text-[11px]"
                      />
                    </td>
                    <td className="px-2 py-2 space-y-1">
                      <input
                        type="number"
                        step="0.01"
                        min="0.01"
                        value={f.precioVentaSugeridoUnidad}
                        onChange={(e) =>
                          updateFila(f.tempId, { precioVentaSugeridoUnidad: Number(e.target.value) || 0 })
                        }
                        className="w-24 rounded-lg border border-slate-300 px-2 py-1 font-semibold text-emerald-700"
                      />
                      <label className="flex items-center gap-1 text-[10px] text-slate-600">
                        <input
                          type="checkbox"
                          checked={Boolean(f.actualizarPrecioVenta)}
                          onChange={(e) => updateFila(f.tempId, { actualizarPrecioVenta: e.target.checked })}
                        />
                        Actualizar precio
                      </label>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>

          <div className="flex justify-end gap-2 pt-2">
            <button
              type="button"
              onClick={() => setOcrResult(null)}
              className="rounded-xl border border-slate-300 px-4 py-2 text-xs font-semibold text-slate-700"
            >
              Descartar
            </button>
            <button
              type="submit"
              disabled={confirmando || duplicada}
              className="flex items-center gap-2 rounded-xl bg-emerald-600 px-5 py-2.5 text-xs font-bold text-white hover:bg-emerald-700 disabled:bg-slate-300"
            >
              {confirmando && <Loader2 className="h-4 w-4 animate-spin" />}
              Confirmar Ingreso al Inventario
            </button>
          </div>
        </form>
      )}

      {/* Historial de Facturas */}
      <div className="overflow-x-auto rounded-2xl border border-slate-200 bg-white shadow-sm">
        <div className="border-b border-slate-200 px-5 py-3.5">
          <h3 className="text-sm font-bold text-slate-900">Historial de Facturas Ingresadas</h3>
        </div>
        <table className="w-full text-left text-xs">
          <thead className="bg-slate-50 uppercase text-slate-500">
            <tr>
              <th className="px-4 py-3">N° Factura</th>
              <th className="px-4 py-3">Proveedor</th>
              <th className="px-4 py-3">Fecha</th>
              <th className="px-4 py-3">Total</th>
              <th className="px-4 py-3">Líneas</th>
              <th className="px-4 py-3 text-right">Foto Privada</th>
            </tr>
          </thead>
          <tbody className="divide-y divide-slate-100">
            {historial.map((f) => (
              <tr key={f.id}>
                <td className="px-4 py-3 font-mono font-bold text-slate-900">{f.numeroFactura}</td>
                <td className="px-4 py-3 font-medium">{f.proveedorNombre}</td>
                <td className="px-4 py-3 text-slate-600">{formatDateOnly(f.fechaFactura)}</td>
                <td className="px-4 py-3 font-semibold">{formatMoney(f.totalFactura, sym)}</td>
                <td className="px-4 py-3">
                  {f.cantidadLineas}
                  {f.cantidadAlertasSubidaCosto > 0 && (
                    <span className="ml-1.5 rounded-full bg-amber-100 px-2 py-0.5 text-[10px] font-bold text-amber-800">
                      {f.cantidadAlertasSubidaCosto} ↑ costo
                    </span>
                  )}
                </td>
                <td className="px-4 py-3 text-right">
                  {f.tieneImagen ? (
                    <button
                      type="button"
                      onClick={() => handleVerImagen(f.id)}
                      className="inline-flex items-center gap-1 rounded-lg border border-slate-300 px-2.5 py-1 text-xs font-semibold text-slate-700 hover:bg-slate-100"
                    >
                      <Eye className="h-3.5 w-3.5" />
                      Ver Foto (Signed URL)
                    </button>
                  ) : (
                    <span className="text-slate-400">Sin imagen</span>
                  )}
                </td>
              </tr>
            ))}
            {historial.length === 0 && (
              <tr>
                <td colSpan={6} className="px-4 py-8 text-center text-slate-400">
                  Aún no hay facturas confirmadas.
                </td>
              </tr>
            )}
          </tbody>
        </table>
      </div>

      {/* Modal Foto Signed URL */}
      {previewUrl && (
        <div className="fixed inset-0 z-50 flex items-center justify-center bg-slate-900/75 p-4">
          <div className="max-h-[90vh] max-w-3xl overflow-auto rounded-2xl bg-white p-4 shadow-2xl">
            <div className="mb-3 flex items-center justify-between">
              <span className="text-xs font-bold text-slate-700">Respaldo fotográfico (URL temporal segura)</span>
              <button type="button" onClick={() => setPreviewUrl(null)}>
                <X className="h-5 w-5 text-slate-500" />
              </button>
            </div>
            <img src={previewUrl} alt="Factura escaneada" className="max-h-[75vh] w-auto rounded-xl object-contain" />
          </div>
        </div>
      )}
    </div>
  );
}

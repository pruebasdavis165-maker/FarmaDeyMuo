"use client";

import React, { useCallback, useEffect, useState } from "react";
import {
  Plus,
  Search,
  AlertTriangle,
  CheckCircle2,
  SlidersHorizontal,
  Package,
  CalendarClock,
  Pill,
  ShoppingBag,
  X,
} from "lucide-react";
import { apiFetch, ApiError } from "@/lib/api/client";
import { useAuth } from "@/components/AuthProvider";
import { formatDateOnly, formatDateTime, formatMoney } from "@/lib/utils/format";
import type {
  AjusteInventarioItem,
  AlertasInventario,
  ProductoAdmin,
  ProductoPos,
} from "@/lib/contracts/schemas";

export default function InventarioPage() {
  const { config, isAdmin } = useAuth();
  const sym = config?.simboloMoneda || "C$";

  const [tab, setTab] = useState<"catalogo" | "alertas" | "ajustes">(isAdmin ? "catalogo" : "alertas");
  const [search, setSearch] = useState("");
  const [tipoFiltro, setTipoFiltro] = useState<string>("");
  const [productosAdmin, setProductosAdmin] = useState<ProductoAdmin[]>([]);
  const [productosPos, setProductosPos] = useState<ProductoPos[]>([]);
  const [alertas, setAlertas] = useState<AlertasInventario>({ stockBajo: [], vencimientos: [] });
  const [ajustes, setAjustes] = useState<AjusteInventarioItem[]>([]);
  const [msg, setMsg] = useState<{ type: "error" | "success"; text: string } | null>(null);

  // Create Product modal state (RF-01 & RF-04)
  const [showCreate, setShowCreate] = useState(false);
  const [tipoNuevo, setTipoNuevo] = useState<"Farmacia" | "Varios">("Farmacia");
  const [nombre, setNombre] = useState("");
  const [categoria, setCategoria] = useState("Medicamentos");
  const [codigoBarras, setCodigoBarras] = useState("");
  const [principioActivo, setPrincipioActivo] = useState("");
  const [laboratorio, setLaboratorio] = useState("");
  const [presentacion, setPresentacion] = useState("");
  const [unidadesPorBlister, setUnidadesPorBlister] = useState("10");
  const [unidadesPorCaja, setUnidadesPorCaja] = useState("100");
  const [esExentoIva, setEsExentoIva] = useState(true);
  const [stockMinimo, setStockMinimo] = useState("10");
  const [costoBase, setCostoBase] = useState("0");
  const [precioUnidad, setPrecioUnidad] = useState("");
  const [precioBlister, setPrecioBlister] = useState("");
  const [precioCaja, setPrecioCaja] = useState("");
  const [stockInicial, setStockInicial] = useState("0");
  const [loteInicial, setLoteInicial] = useState("");
  const [vencimientoInicial, setVencimientoInicial] = useState("");

  // Adjustment modal state (RF-05)
  const [ajusteTarget, setAjusteTarget] = useState<ProductoAdmin | null>(null);
  const [ajusteLoteId, setAjusteLoteId] = useState("");
  const [ajusteTipo, setAjusteTipo] = useState("Merma");
  const [ajusteCantidad, setAjusteCantidad] = useState("1");
  const [ajusteMotivo, setAjusteMotivo] = useState("");

  const loadAll = useCallback(async () => {
    try {
      const alertasData = await apiFetch<AlertasInventario>("/api/v1/inventario/alertas");
      setAlertas(alertasData);

      if (isAdmin) {
        const [prods, aj] = await Promise.all([
          apiFetch<ProductoAdmin[]>(
            `/api/v1/inventario/productos?q=${encodeURIComponent(search)}&tipo=${encodeURIComponent(tipoFiltro)}`
          ),
          apiFetch<AjusteInventarioItem[]>("/api/v1/inventario/ajustes"),
        ]);
        setProductosAdmin(prods);
        setAjustes(aj);
      } else {
        const posCat = await apiFetch<ProductoPos[]>(
          `/api/v1/inventario/pos-catalogo?q=${encodeURIComponent(search)}`
        );
        setProductosPos(posCat);
      }
    } catch (err) {
      if (err instanceof ApiError) setMsg({ type: "error", text: err.message });
    }
  }, [isAdmin, search, tipoFiltro]);

  useEffect(() => {
    const t = setTimeout(loadAll, 150);
    return () => clearTimeout(t);
  }, [loadAll]);

  function openCreateModal(tipo: "Farmacia" | "Varios") {
    setTipoNuevo(tipo);
    setCategoria(tipo === "Farmacia" ? "Medicamentos" : "Productos Varios");
    setEsExentoIva(tipo === "Farmacia");
    setNombre("");
    setCodigoBarras("");
    setPrincipioActivo("");
    setLaboratorio("");
    setPresentacion("");
    setUnidadesPorBlister(tipo === "Farmacia" ? "10" : "");
    setUnidadesPorCaja(tipo === "Farmacia" ? "100" : "1");
    setStockMinimo("10");
    setCostoBase("0");
    setPrecioUnidad("");
    setPrecioBlister("");
    setPrecioCaja("");
    setStockInicial("0");
    setLoteInicial("");
    setVencimientoInicial("");
    setShowCreate(true);
  }

  async function handleCreateProduct(e: React.FormEvent) {
    e.preventDefault();
    setMsg(null);
    try {
      const created = await apiFetch<ProductoAdmin>("/api/v1/inventario/productos", {
        method: "POST",
        body: JSON.stringify({
          tipoProducto: tipoNuevo,
          nombre,
          categoria,
          codigoBarras: codigoBarras || null,
          principioActivo: tipoNuevo === "Farmacia" ? principioActivo || null : null,
          laboratorio: tipoNuevo === "Farmacia" ? laboratorio || null : null,
          presentacion: tipoNuevo === "Farmacia" ? presentacion || null : null,
          unidadesPorBlister: tipoNuevo === "Farmacia" && unidadesPorBlister ? Number(unidadesPorBlister) : null,
          unidadesPorCaja: tipoNuevo === "Farmacia" ? Math.max(1, Number(unidadesPorCaja) || 1) : 1,
          esExentoIva,
          stockMinimo: Number(stockMinimo) || 0,
          costoUnitarioBase: Number(costoBase) || 0,
          precioVentaUnidad: Number(precioUnidad),
          precioVentaBlister: tipoNuevo === "Farmacia" && precioBlister ? Number(precioBlister) : null,
          precioVentaCaja: tipoNuevo === "Farmacia" && precioCaja ? Number(precioCaja) : null,
          stockInicialUnidades: Number(stockInicial) || 0,
          loteInicial: loteInicial || null,
          fechaVencimientoInicial: tipoNuevo === "Farmacia" && vencimientoInicial ? vencimientoInicial : null,
        }),
      });
      setShowCreate(false);
      setMsg({ type: "success", text: `Producto '${created.nombre}' creado con SKU ${created.skuInterno}.` });
      await loadAll();
    } catch (err) {
      if (err instanceof ApiError) setMsg({ type: "error", text: err.message });
    }
  }

  async function handleSubmitAjuste(e: React.FormEvent) {
    e.preventDefault();
    if (!ajusteTarget || !ajusteLoteId) return;
    setMsg(null);
    try {
      await apiFetch("/api/v1/inventario/ajustes", {
        method: "POST",
        body: JSON.stringify({
          productoId: ajusteTarget.id,
          loteId: ajusteLoteId,
          tipoAjuste: ajusteTipo,
          cantidadUnidadesBase: Number(ajusteCantidad),
          motivo: ajusteMotivo,
        }),
      });
      setAjusteTarget(null);
      setAjusteMotivo("");
      setMsg({ type: "success", text: "Ajuste de inventario registrado y auditado correctamente." });
      await loadAll();
    } catch (err) {
      if (err instanceof ApiError) setMsg({ type: "error", text: err.message });
    }
  }

  const totalAlertas = alertas.stockBajo.length + alertas.vencimientos.length;

  return (
    <div className="space-y-5">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div>
          <h1 className="text-xl font-bold text-slate-900">Catálogo Mixto e Inventario FEFO</h1>
          <p className="text-xs text-slate-500">
            Farmacia (fraccionado, lotes y vencimiento) y Productos Varios (SKU automático sin código de barras).
          </p>
        </div>

        {isAdmin && (
          <div className="flex flex-wrap gap-2">
            <button
              type="button"
              onClick={() => openCreateModal("Farmacia")}
              className="flex items-center gap-1.5 rounded-xl bg-emerald-600 px-3.5 py-2 text-xs font-semibold text-white hover:bg-emerald-700"
            >
              <Pill className="h-4 w-4" />
              + Medicamento (Farmacia)
            </button>
            <button
              type="button"
              onClick={() => openCreateModal("Varios")}
              className="flex items-center gap-1.5 rounded-xl bg-slate-900 px-3.5 py-2 text-xs font-semibold text-white hover:bg-slate-800"
            >
              <ShoppingBag className="h-4 w-4" />
              + Producto Vario
            </button>
          </div>
        )}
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

      {/* Tabs */}
      <div className="flex flex-wrap gap-2 border-b border-slate-200 pb-2">
        <button
          type="button"
          onClick={() => setTab("catalogo")}
          className={`flex items-center gap-1.5 rounded-xl px-3.5 py-2 text-xs font-semibold ${
            tab === "catalogo" ? "bg-emerald-600 text-white" : "bg-white text-slate-600 border border-slate-200"
          }`}
        >
          <Package className="h-4 w-4" />
          Catálogo y Stock
        </button>
        <button
          type="button"
          onClick={() => setTab("alertas")}
          className={`flex items-center gap-1.5 rounded-xl px-3.5 py-2 text-xs font-semibold ${
            tab === "alertas" ? "bg-amber-600 text-white" : "bg-white text-slate-600 border border-slate-200"
          }`}
        >
          <CalendarClock className="h-4 w-4" />
          Alertas ({totalAlertas})
        </button>
        {isAdmin && (
          <button
            type="button"
            onClick={() => setTab("ajustes")}
            className={`flex items-center gap-1.5 rounded-xl px-3.5 py-2 text-xs font-semibold ${
              tab === "ajustes" ? "bg-slate-900 text-white" : "bg-white text-slate-600 border border-slate-200"
            }`}
          >
            <SlidersHorizontal className="h-4 w-4" />
            Historial de Ajustes
          </button>
        )}
      </div>

      {tab === "catalogo" && (
        <div className="space-y-3">
          <div className="flex flex-wrap gap-3">
            <div className="relative flex-1 min-w-[220px]">
              <Search className="pointer-events-none absolute left-3 top-2.5 h-4 w-4 text-slate-400" />
              <input
                type="text"
                value={search}
                onChange={(e) => setSearch(e.target.value)}
                placeholder="Buscar por nombre, principio activo, SKU o código de barras..."
                className="w-full rounded-xl border border-slate-300 bg-white py-2 pl-9 pr-3 text-sm"
              />
            </div>
            {isAdmin && (
              <select
                value={tipoFiltro}
                onChange={(e) => setTipoFiltro(e.target.value)}
                className="rounded-xl border border-slate-300 bg-white px-3 py-2 text-sm"
              >
                <option value="">Todos los tipos</option>
                <option value="Farmacia">Solo Farmacia</option>
                <option value="Varios">Solo Productos Varios</option>
              </select>
            )}
          </div>

          <div className="overflow-x-auto rounded-2xl border border-slate-200 bg-white shadow-sm">
            <table className="w-full text-left text-xs">
              <thead className="border-b border-slate-200 bg-slate-50 uppercase text-slate-500">
                <tr>
                  <th className="px-4 py-3">SKU / Producto</th>
                  <th className="px-4 py-3">Tipo</th>
                  <th className="px-4 py-3">Stock Vigente</th>
                  {isAdmin && <th className="px-4 py-3">Costo Base</th>}
                  <th className="px-4 py-3">Precios Venta</th>
                  {isAdmin && <th className="px-4 py-3">Margen</th>}
                  <th className="px-4 py-3">Próx. Vencimiento</th>
                  {isAdmin && <th className="px-4 py-3 text-right">Ajuste</th>}
                </tr>
              </thead>
              <tbody className="divide-y divide-slate-100">
                {isAdmin
                  ? productosAdmin.map((p) => (
                      <tr key={p.id} className="hover:bg-slate-50">
                        <td className="px-4 py-3">
                          <div className="font-bold text-slate-900">{p.nombre}</div>
                          <div className="text-[11px] text-slate-500">
                            {p.skuInterno}
                            {p.codigoBarras ? ` · CB: ${p.codigoBarras}` : ""}
                            {p.principioActivo ? ` · ${p.principioActivo}` : ""}
                          </div>
                        </td>
                        <td className="px-4 py-3">
                          <span
                            className={`rounded-full px-2 py-0.5 font-semibold ${
                              p.tipoProducto === "Farmacia"
                                ? "bg-blue-50 text-blue-700"
                                : "bg-purple-50 text-purple-700"
                            }`}
                          >
                            {p.tipoProducto}
                          </span>
                        </td>
                        <td className="px-4 py-3">
                          <span
                            className={`font-bold ${
                              p.stockDisponibleUnidades <= p.stockMinimo ? "text-red-600" : "text-emerald-700"
                            }`}
                          >
                            {p.stockDisponibleUnidades} u.
                          </span>
                          <div className="text-[10px] text-slate-400">Mín: {p.stockMinimo}</div>
                        </td>
                        <td className="px-4 py-3 font-medium">{formatMoney(p.costoUnitarioBase, sym)}</td>
                        <td className="px-4 py-3">
                          <div>U: <strong>{formatMoney(p.precioVentaUnidad, sym)}</strong></div>
                          {p.precioVentaBlister && <div className="text-[11px] text-slate-500">B: {formatMoney(p.precioVentaBlister, sym)}</div>}
                          {p.precioVentaCaja && <div className="text-[11px] text-slate-500">C: {formatMoney(p.precioVentaCaja, sym)}</div>}
                        </td>
                        <td className="px-4 py-3 font-semibold text-emerald-700">{p.margenUnidadPorcentaje.toFixed(1)}%</td>
                        <td className="px-4 py-3 text-slate-600">{formatDateOnly(p.proximoVencimiento)}</td>
                        <td className="px-4 py-3 text-right">
                          {p.lotes.length > 0 && (
                            <button
                              type="button"
                              onClick={() => {
                                setAjusteTarget(p);
                                setAjusteLoteId(p.lotes[0].id);
                              }}
                              className="rounded-lg border border-slate-300 px-2.5 py-1 font-semibold text-slate-700 hover:bg-slate-100"
                            >
                              Ajustar Lote
                            </button>
                          )}
                        </td>
                      </tr>
                    ))
                  : productosPos.map((p) => (
                      <tr key={p.id}>
                        <td className="px-4 py-3">
                          <div className="font-bold text-slate-900">{p.nombre}</div>
                          <div className="text-[11px] text-slate-500">{p.skuInterno}</div>
                        </td>
                        <td className="px-4 py-3">{p.tipoProducto}</td>
                        <td className="px-4 py-3 font-bold text-emerald-700">{p.stockDisponibleUnidades} u.</td>
                        <td className="px-4 py-3 font-bold">{formatMoney(p.precioVentaUnidad, sym)}</td>
                        <td className="px-4 py-3">{formatDateOnly(p.proximoVencimiento)}</td>
                      </tr>
                    ))}
              </tbody>
            </table>
          </div>
        </div>
      )}

      {tab === "alertas" && (
        <div className="grid grid-cols-1 gap-5 lg:grid-cols-2">
          <div className="rounded-2xl border border-slate-200 bg-white p-5 shadow-sm">
            <h3 className="mb-3 text-sm font-bold text-slate-900">
              Stock Mínimo ({alertas.stockBajo.length})
            </h3>
            <div className="space-y-2">
              {alertas.stockBajo.map((a) => (
                <div key={a.productoId} className="flex items-center justify-between rounded-xl bg-red-50/70 px-3 py-2 text-xs border border-red-100">
                  <div>
                    <p className="font-bold text-slate-900">{a.nombre}</p>
                    <p className="text-[11px] text-slate-500">{a.skuInterno} · {a.tipoProducto}</p>
                  </div>
                  <div className="text-right">
                    <p className="font-bold text-red-700">{a.stockDisponible} u.</p>
                    <p className="text-[10px] text-slate-500">Mínimo: {a.stockMinimo}</p>
                  </div>
                </div>
              ))}
              {alertas.stockBajo.length === 0 && (
                <p className="text-xs text-slate-400">Sin alertas de stock mínimo.</p>
              )}
            </div>
          </div>

          <div className="rounded-2xl border border-slate-200 bg-white p-5 shadow-sm">
            <h3 className="mb-3 text-sm font-bold text-slate-900">
              Vencimientos Próximos 30 / 60 / 90 días ({alertas.vencimientos.length})
            </h3>
            <div className="space-y-2">
              {alertas.vencimientos.map((v) => (
                <div
                  key={v.loteId}
                  className={`flex items-center justify-between rounded-xl px-3 py-2 text-xs border ${
                    v.diasRestantes <= 30
                      ? "border-red-200 bg-red-50"
                      : v.diasRestantes <= 60
                        ? "border-amber-200 bg-amber-50"
                        : "border-yellow-200 bg-yellow-50/70"
                  }`}
                >
                  <div>
                    <p className="font-bold text-slate-900">{v.nombre}</p>
                    <p className="text-[11px] text-slate-600">
                      Lote {v.numeroLote} · {v.cantidadDisponible} u.
                    </p>
                  </div>
                  <div className="text-right">
                    <span className="font-bold text-slate-900">{formatDateOnly(v.fechaVencimiento)}</span>
                    <div className="text-[11px] font-semibold text-red-700">{v.nivel}</div>
                  </div>
                </div>
              ))}
              {alertas.vencimientos.length === 0 && (
                <p className="text-xs text-slate-400">Sin lotes próximos a vencer.</p>
              )}
            </div>
          </div>
        </div>
      )}

      {tab === "ajustes" && isAdmin && (
        <div className="overflow-x-auto rounded-2xl border border-slate-200 bg-white shadow-sm">
          <table className="w-full text-left text-xs">
            <thead className="bg-slate-50 uppercase text-slate-500">
              <tr>
                <th className="px-4 py-3">Fecha</th>
                <th className="px-4 py-3">Producto / Lote</th>
                <th className="px-4 py-3">Tipo</th>
                <th className="px-4 py-3">Cantidad</th>
                <th className="px-4 py-3">Motivo</th>
                <th className="px-4 py-3">Usuario</th>
              </tr>
            </thead>
            <tbody className="divide-y divide-slate-100">
              {ajustes.map((a) => (
                <tr key={a.id}>
                  <td className="px-4 py-3 text-slate-500">{formatDateTime(a.fechaUtc)}</td>
                  <td className="px-4 py-3 font-semibold text-slate-900">
                    {a.productoNombre} <span className="text-slate-400">({a.numeroLote})</span>
                  </td>
                  <td className="px-4 py-3">{a.tipoAjuste}</td>
                  <td className={`px-4 py-3 font-bold ${a.cantidadUnidadesBase < 0 ? "text-red-600" : "text-emerald-700"}`}>
                    {a.cantidadUnidadesBase > 0 ? `+${a.cantidadUnidadesBase}` : a.cantidadUnidadesBase}
                  </td>
                  <td className="px-4 py-3">{a.motivo}</td>
                  <td className="px-4 py-3 text-slate-600">{a.usuarioNombre}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}

      {/* Modal Crear Producto (Diferenciado Farmacia vs Varios) */}
      {showCreate && (
        <div className="fixed inset-0 z-50 flex items-center justify-center bg-slate-900/60 p-4 overflow-y-auto">
          <form
            onSubmit={handleCreateProduct}
            className="w-full max-w-2xl rounded-2xl bg-white p-6 shadow-2xl space-y-4 my-8"
          >
            <div className="flex items-center justify-between border-b border-slate-100 pb-3">
              <h3 className="text-base font-bold text-slate-900">
                Nuevo Producto — Perfil {tipoNuevo}
              </h3>
              <button type="button" onClick={() => setShowCreate(false)}>
                <X className="h-5 w-5 text-slate-400" />
              </button>
            </div>

            <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
              <div className="sm:col-span-2">
                <label className="mb-1 block text-xs font-semibold text-slate-700">Nombre *</label>
                <input
                  required
                  value={nombre}
                  onChange={(e) => setNombre(e.target.value)}
                  placeholder={tipoNuevo === "Farmacia" ? "Ej. Acetaminofén 500mg" : "Ej. Bolsa de regalo mediana"}
                  className="w-full rounded-xl border border-slate-300 px-3 py-2 text-sm"
                />
              </div>

              <div>
                <label className="mb-1 block text-xs font-semibold text-slate-700">Categoría *</label>
                <input
                  required
                  value={categoria}
                  onChange={(e) => setCategoria(e.target.value)}
                  className="w-full rounded-xl border border-slate-300 px-3 py-2 text-sm"
                />
              </div>

              <div>
                <label className="mb-1 block text-xs font-semibold text-slate-700">
                  Código de Barras (opcional — SKU se genera solo)
                </label>
                <input
                  value={codigoBarras}
                  onChange={(e) => setCodigoBarras(e.target.value)}
                  placeholder="Dejar vacío para SKU interno automático"
                  className="w-full rounded-xl border border-slate-300 px-3 py-2 text-sm"
                />
              </div>

              {tipoNuevo === "Farmacia" && (
                <>
                  <div>
                    <label className="mb-1 block text-xs font-semibold text-slate-700">Principio Activo</label>
                    <input
                      value={principioActivo}
                      onChange={(e) => setPrincipioActivo(e.target.value)}
                      placeholder="Ej. Paracetamol"
                      className="w-full rounded-xl border border-slate-300 px-3 py-2 text-sm"
                    />
                  </div>
                  <div>
                    <label className="mb-1 block text-xs font-semibold text-slate-700">Laboratorio</label>
                    <input
                      value={laboratorio}
                      onChange={(e) => setLaboratorio(e.target.value)}
                      placeholder="Ej. Ramos / Bayer"
                      className="w-full rounded-xl border border-slate-300 px-3 py-2 text-sm"
                    />
                  </div>
                  <div>
                    <label className="mb-1 block text-xs font-semibold text-slate-700">Presentación</label>
                    <input
                      value={presentacion}
                      onChange={(e) => setPresentacion(e.target.value)}
                      placeholder="Ej. Tabletas / Jarabe 120ml"
                      className="w-full rounded-xl border border-slate-300 px-3 py-2 text-sm"
                    />
                  </div>
                  <div className="grid grid-cols-2 gap-2">
                    <div>
                      <label className="mb-1 block text-xs font-semibold text-slate-700">Unid/Blíster</label>
                      <input
                        type="number"
                        min="1"
                        value={unidadesPorBlister}
                        onChange={(e) => setUnidadesPorBlister(e.target.value)}
                        className="w-full rounded-xl border border-slate-300 px-3 py-2 text-sm"
                      />
                    </div>
                    <div>
                      <label className="mb-1 block text-xs font-semibold text-slate-700">Unid/Caja</label>
                      <input
                        type="number"
                        min="1"
                        value={unidadesPorCaja}
                        onChange={(e) => setUnidadesPorCaja(e.target.value)}
                        className="w-full rounded-xl border border-slate-300 px-3 py-2 text-sm"
                      />
                    </div>
                  </div>
                </>
              )}

              <div>
                <label className="mb-1 block text-xs font-semibold text-slate-700">Costo Unitario Base ({sym}) *</label>
                <input
                  type="number"
                  step="0.0001"
                  min="0"
                  required
                  value={costoBase}
                  onChange={(e) => setCostoBase(e.target.value)}
                  className="w-full rounded-xl border border-slate-300 px-3 py-2 text-sm"
                />
              </div>

              <div>
                <label className="mb-1 block text-xs font-semibold text-slate-700">Precio Venta Unidad ({sym}) *</label>
                <input
                  type="number"
                  step="0.01"
                  min="0.01"
                  required
                  value={precioUnidad}
                  onChange={(e) => setPrecioUnidad(e.target.value)}
                  className="w-full rounded-xl border border-slate-300 px-3 py-2 text-sm"
                />
              </div>

              {tipoNuevo === "Farmacia" && (
                <>
                  <div>
                    <label className="mb-1 block text-xs font-semibold text-slate-700">Precio Blíster ({sym}, opcional)</label>
                    <input
                      type="number"
                      step="0.01"
                      value={precioBlister}
                      onChange={(e) => setPrecioBlister(e.target.value)}
                      className="w-full rounded-xl border border-slate-300 px-3 py-2 text-sm"
                    />
                  </div>
                  <div>
                    <label className="mb-1 block text-xs font-semibold text-slate-700">Precio Caja ({sym}, opcional)</label>
                    <input
                      type="number"
                      step="0.01"
                      value={precioCaja}
                      onChange={(e) => setPrecioCaja(e.target.value)}
                      className="w-full rounded-xl border border-slate-300 px-3 py-2 text-sm"
                    />
                  </div>
                </>
              )}

              <div>
                <label className="mb-1 block text-xs font-semibold text-slate-700">Stock Mínimo (u. base)</label>
                <input
                  type="number"
                  min="0"
                  value={stockMinimo}
                  onChange={(e) => setStockMinimo(e.target.value)}
                  className="w-full rounded-xl border border-slate-300 px-3 py-2 text-sm"
                />
              </div>

              <div className="flex items-center gap-2 pt-5">
                <input
                  id="exentoIva"
                  type="checkbox"
                  checked={esExentoIva}
                  onChange={(e) => setEsExentoIva(e.target.checked)}
                  className="h-4 w-4 rounded border-slate-300 text-emerald-600"
                />
                <label htmlFor="exentoIva" className="text-xs font-semibold text-slate-700">
                  Producto Exento de IVA (Nicaragua)
                </label>
              </div>

              <div className="sm:col-span-2 grid grid-cols-1 gap-3 rounded-xl bg-slate-50 p-3 sm:grid-cols-3 border border-slate-200">
                <div>
                  <label className="mb-1 block text-[11px] font-semibold text-slate-600">Stock inicial (u. base)</label>
                  <input
                    type="number"
                    min="0"
                    value={stockInicial}
                    onChange={(e) => setStockInicial(e.target.value)}
                    className="w-full rounded-lg border border-slate-300 bg-white px-2.5 py-1.5 text-sm"
                  />
                </div>
                {tipoNuevo === "Farmacia" && (
                  <>
                    <div>
                      <label className="mb-1 block text-[11px] font-semibold text-slate-600">Lote inicial</label>
                      <input
                        value={loteInicial}
                        onChange={(e) => setLoteInicial(e.target.value)}
                        placeholder="LT-001"
                        className="w-full rounded-lg border border-slate-300 bg-white px-2.5 py-1.5 text-sm"
                      />
                    </div>
                    <div>
                      <label className="mb-1 block text-[11px] font-semibold text-slate-600">Vencimiento</label>
                      <input
                        type="date"
                        value={vencimientoInicial}
                        onChange={(e) => setVencimientoInicial(e.target.value)}
                        className="w-full rounded-lg border border-slate-300 bg-white px-2.5 py-1.5 text-sm"
                      />
                    </div>
                  </>
                )}
              </div>
            </div>

            <div className="flex justify-end gap-2 pt-2">
              <button
                type="button"
                onClick={() => setShowCreate(false)}
                className="rounded-xl border border-slate-300 px-4 py-2 text-xs font-semibold text-slate-700"
              >
                Cancelar
              </button>
              <button
                type="submit"
                className="flex items-center gap-1.5 rounded-xl bg-emerald-600 px-5 py-2 text-xs font-bold text-white hover:bg-emerald-700"
              >
                <Plus className="h-4 w-4" />
                Guardar Producto
              </button>
            </div>
          </form>
        </div>
      )}

      {/* Modal Ajuste Manual */}
      {ajusteTarget && (
        <div className="fixed inset-0 z-50 flex items-center justify-center bg-slate-900/60 p-4">
          <form onSubmit={handleSubmitAjuste} className="w-full max-w-md rounded-2xl bg-white p-6 shadow-2xl space-y-4">
            <h3 className="text-base font-bold text-slate-900">Ajuste de Stock: {ajusteTarget.nombre}</h3>
            <div>
              <label className="mb-1 block text-xs font-semibold text-slate-700">Lote</label>
              <select
                value={ajusteLoteId}
                onChange={(e) => setAjusteLoteId(e.target.value)}
                className="w-full rounded-xl border border-slate-300 px-3 py-2 text-sm"
              >
                {ajusteTarget.lotes.map((l) => (
                  <option key={l.id} value={l.id}>
                    {l.numeroLote} — Disp: {l.cantidadDisponible} u. {l.fechaVencimiento ? `(Vence ${l.fechaVencimiento})` : ""}
                  </option>
                ))}
              </select>
            </div>
            <div className="grid grid-cols-2 gap-3">
              <div>
                <label className="mb-1 block text-xs font-semibold text-slate-700">Tipo de ajuste</label>
                <select
                  value={ajusteTipo}
                  onChange={(e) => setAjusteTipo(e.target.value)}
                  className="w-full rounded-xl border border-slate-300 px-3 py-2 text-sm"
                >
                  <option value="Merma">Merma (-)</option>
                  <option value="Vencimiento">Vencimiento (-)</option>
                  <option value="Dano">Daño (-)</option>
                  <option value="CorreccionNegativa">Corrección Negativa (-)</option>
                  <option value="CorreccionPositiva">Corrección Positiva (+)</option>
                </select>
              </div>
              <div>
                <label className="mb-1 block text-xs font-semibold text-slate-700">Cantidad (u. base)</label>
                <input
                  type="number"
                  min="1"
                  required
                  value={ajusteCantidad}
                  onChange={(e) => setAjusteCantidad(e.target.value)}
                  className="w-full rounded-xl border border-slate-300 px-3 py-2 text-sm"
                />
              </div>
            </div>
            <div>
              <label className="mb-1 block text-xs font-semibold text-slate-700">Motivo obligatorio *</label>
              <textarea
                required
                minLength={5}
                value={ajusteMotivo}
                onChange={(e) => setAjusteMotivo(e.target.value)}
                rows={2}
                placeholder="Explica la causa del ajuste (quedará registrado en auditoría)"
                className="w-full rounded-xl border border-slate-300 px-3 py-2 text-sm"
              />
            </div>
            <div className="flex justify-end gap-2">
              <button
                type="button"
                onClick={() => setAjusteTarget(null)}
                className="rounded-xl border border-slate-300 px-4 py-2 text-xs font-semibold text-slate-700"
              >
                Cancelar
              </button>
              <button
                type="submit"
                className="rounded-xl bg-slate-900 px-4 py-2 text-xs font-semibold text-white hover:bg-slate-800"
              >
                Aplicar Ajuste
              </button>
            </div>
          </form>
        </div>
      )}
    </div>
  );
}

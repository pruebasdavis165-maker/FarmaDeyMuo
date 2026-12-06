"use client";

import React, { useCallback, useEffect, useMemo, useRef, useState } from "react";
import Link from "next/link";
import {
  Search,
  ShoppingCart,
  Trash2,
  Printer,
  Banknote,
  AlertTriangle,
  Plus,
  Minus,
  History,
  Ban,
  Loader2,
  CheckCircle2,
} from "lucide-react";
import { apiFetch, ApiError } from "@/lib/api/client";
import { useAuth } from "@/components/AuthProvider";
import { ThermalTicketModal } from "@/components/pos/ThermalTicketModal";
import { formatDateTime, formatMoney } from "@/lib/utils/format";
import type { ProductoPos, TurnoCaja, VentaResumen, VentaTicket } from "@/lib/contracts/schemas";

type UnidadVenta = "Unidad" | "Blister" | "Caja";

interface CartItem {
  key: string;
  producto: ProductoPos;
  unidadVendida: UnidadVenta;
  cantidad: number;
  precioUnitario: number;
  unidadesBasePorUnidad: number;
}

export default function PosPage() {
  const { config, isAdmin } = useAuth();
  const sym = config?.simboloMoneda || "C$";
  const tasaUsd = config?.tasaCambioUsd || 36.6243;

  const [tab, setTab] = useState<"venta" | "recientes">("venta");
  const [turnoAbierto, setTurnoAbierto] = useState<TurnoCaja | null>(null);
  const [loadingTurno, setLoadingTurno] = useState(true);

  const [search, setSearch] = useState("");
  const [productos, setProductos] = useState<ProductoPos[]>([]);
  const [cart, setCart] = useState<CartItem[]>([]);

  // Checkout state (RF-10 & RF-11)
  const [descuento, setDescuento] = useState("0");
  const [pinDescuento, setPinDescuento] = useState("");
  const [monedaPago, setMonedaPago] = useState<"NIO" | "USD">("NIO");
  const [montoRecibido, setMontoRecibido] = useState("");
  const [checkoutKey, setCheckoutKey] = useState<string>(() => crypto.randomUUID());
  const [procesando, setProcesando] = useState(false);

  const [feedback, setFeedback] = useState<{ type: "error" | "success"; text: string } | null>(null);
  const [activeTicket, setActiveTicket] = useState<VentaTicket | null>(null);

  // Recent sales & void modal (RF-13)
  const [ventasRecientes, setVentasRecientes] = useState<VentaResumen[]>([]);
  const [anularTarget, setAnularTarget] = useState<VentaResumen | null>(null);
  const [pinAnular, setPinAnular] = useState("");
  const [motivoAnular, setMotivoAnular] = useState("");
  const [anulando, setAnulando] = useState(false);

  const searchInputRef = useRef<HTMLInputElement>(null);

  const loadTurnoAndCatalog = useCallback(async (query = "") => {
    try {
      const [turnoRes, cat] = await Promise.all([
        apiFetch<{ abierto: boolean; turno: TurnoCaja | null }>("/api/v1/caja/turno-actual"),
        apiFetch<ProductoPos[]>(`/api/v1/inventario/pos-catalogo?q=${encodeURIComponent(query)}`),
      ]);
      setTurnoAbierto(turnoRes.abierto ? turnoRes.turno : null);
      setProductos(cat);
    } catch (err) {
      if (err instanceof ApiError) setFeedback({ type: "error", text: err.message });
    } finally {
      setLoadingTurno(false);
    }
  }, []);

  const loadRecientes = useCallback(async () => {
    try {
      const list = await apiFetch<VentaResumen[]>("/api/v1/ventas");
      setVentasRecientes(list);
    } catch {
      // ignore
    }
  }, []);

  useEffect(() => {
    loadTurnoAndCatalog("");
  }, [loadTurnoAndCatalog]);

  useEffect(() => {
    const t = setTimeout(() => {
      apiFetch<ProductoPos[]>(`/api/v1/inventario/pos-catalogo?q=${encodeURIComponent(search)}`)
        .then(setProductos)
        .catch(() => {});
    }, 180);
    return () => clearTimeout(t);
  }, [search]);

  useEffect(() => {
    if (tab === "recientes") loadRecientes();
  }, [tab, loadRecientes]);

  function getPrecioUnidad(p: ProductoPos, unidad: UnidadVenta): { precio: number; factor: number } {
    if (unidad === "Blister" && p.unidadesPorBlister) {
      return {
        precio: p.precioVentaBlister ?? Number((p.precioVentaUnidad * p.unidadesPorBlister).toFixed(2)),
        factor: p.unidadesPorBlister,
      };
    }
    if (unidad === "Caja" && p.unidadesPorCaja > 1) {
      return {
        precio: p.precioVentaCaja ?? Number((p.precioVentaUnidad * p.unidadesPorCaja).toFixed(2)),
        factor: p.unidadesPorCaja,
      };
    }
    return { precio: p.precioVentaUnidad, factor: 1 };
  }

  function addToCart(p: ProductoPos, unidad: UnidadVenta = "Unidad") {
    setFeedback(null);
    const { precio, factor } = getPrecioUnidad(p, unidad);
    if (p.stockDisponibleUnidades < factor) {
      setFeedback({ type: "error", text: `Stock insuficiente para '${p.nombre}' en presentación ${unidad}.` });
      return;
    }

    const key = `${p.id}_${unidad}`;
    setCart((prev) => {
      const existing = prev.find((i) => i.key === key);
      const alreadyReservedForProd = prev
        .filter((i) => i.producto.id === p.id)
        .reduce((acc, i) => acc + i.cantidad * i.unidadesBasePorUnidad, 0);

      if (alreadyReservedForProd + factor > p.stockDisponibleUnidades) {
        setFeedback({ type: "error", text: `No hay más stock vigente disponible para '${p.nombre}'.` });
        return prev;
      }

      if (existing) {
        return prev.map((i) => (i.key === key ? { ...i, cantidad: i.cantidad + 1 } : i));
      }
      return [
        ...prev,
        {
          key,
          producto: p,
          unidadVendida: unidad,
          cantidad: 1,
          precioUnitario: precio,
          unidadesBasePorUnidad: factor,
        },
      ];
    });
    // Regenerar IdempotencyKey al modificar el carrito
    setCheckoutKey(crypto.randomUUID());
  }

  function handleBarcodeEnter(e: React.KeyboardEvent<HTMLInputElement>) {
    if (e.key !== "Enter" || !search.trim()) return;
    e.preventDefault();
    const term = search.trim().toLowerCase();
    const exact = productos.find(
      (p) => p.codigoBarras?.toLowerCase() === term || p.skuInterno.toLowerCase() === term
    );
    if (exact) {
      addToCart(exact, "Unidad");
      setSearch("");
    } else if (productos.length === 1) {
      addToCart(productos[0], "Unidad");
      setSearch("");
    }
  }

  function updateQty(key: string, delta: number) {
    setCart((prev) =>
      prev
        .map((item) => {
          if (item.key !== key) return item;
          const next = item.cantidad + delta;
          if (next <= 0) return null;
          const otherBase = prev
            .filter((x) => x.producto.id === item.producto.id && x.key !== key)
            .reduce((acc, x) => acc + x.cantidad * x.unidadesBasePorUnidad, 0);
          if (otherBase + next * item.unidadesBasePorUnidad > item.producto.stockDisponibleUnidades) {
            setFeedback({ type: "error", text: `Stock máximo alcanzado para ${item.producto.nombre}.` });
            return item;
          }
          return { ...item, cantidad: next };
        })
        .filter(Boolean) as CartItem[]
    );
    setCheckoutKey(crypto.randomUUID());
  }

  const subtotal = useMemo(
    () => cart.reduce((acc, i) => acc + i.precioUnitario * i.cantidad, 0),
    [cart]
  );

  const descuentoNum = Math.max(0, Number(descuento) || 0);
  const totalEstimado = Math.max(0, Number((subtotal - descuentoNum).toFixed(2)));
  const montoRecibidoNum = Number(montoRecibido) || 0;
  const recibidoCordobas = monedaPago === "USD" ? montoRecibidoNum * tasaUsd : montoRecibidoNum;
  const vueltoEstimado = Math.max(0, Number((recibidoCordobas - totalEstimado).toFixed(2)));

  const descuentoPorc = subtotal > 0 ? (descuentoNum / subtotal) * 100 : 0;
  const requierePinDescuento =
    descuentoNum > 0 &&
    !isAdmin &&
    (!config?.permitirDescuentoCajero || descuentoPorc > (config?.topeDescuentoPorcentaje ?? 10));

  async function handleCobrar(e: React.FormEvent) {
    e.preventDefault();
    if (procesando || cart.length === 0) return;
    setFeedback(null);

    if (recibidoCordobas < totalEstimado) {
      setFeedback({ type: "error", text: "El monto en efectivo recibido es menor al total a cobrar." });
      return;
    }

    setProcesando(true);
    try {
      const ticket = await apiFetch<VentaTicket>("/api/v1/ventas", {
        method: "POST",
        body: JSON.stringify({
          idempotencyKey: checkoutKey,
          items: cart.map((i) => ({
            productoId: i.producto.id,
            unidadVendida: i.unidadVendida,
            cantidadPresentacion: i.cantidad,
          })),
          descuento: descuentoNum,
          pinSupervisorDescuento: requierePinDescuento ? pinDescuento : null,
          monedaPago,
          montoRecibido: montoRecibidoNum,
        }),
      });

      setActiveTicket(ticket);
      setCart([]);
      setDescuento("0");
      setPinDescuento("");
      setMontoRecibido("");
      setMonedaPago("NIO");
      setCheckoutKey(crypto.randomUUID());
      setFeedback({ type: "success", text: `Venta ${ticket.numeroTicket} cobrada. Vuelto: ${formatMoney(ticket.vueltoCordobas, sym)}` });
      await loadTurnoAndCatalog(search);
      searchInputRef.current?.focus();
    } catch (err) {
      if (err instanceof ApiError) {
        setFeedback({ type: "error", text: err.message });
      } else {
        setFeedback({ type: "error", text: "Error al registrar la venta." });
      }
    } finally {
      setProcesando(false);
    }
  }

  async function handleReimprimirUltimo() {
    setFeedback(null);
    try {
      const ticket = await apiFetch<VentaTicket>("/api/v1/ventas/ultimo-ticket");
      setActiveTicket(ticket);
    } catch (err) {
      if (err instanceof ApiError) setFeedback({ type: "error", text: err.message });
    }
  }

  async function handleConfirmarAnulacion(e: React.FormEvent) {
    e.preventDefault();
    if (!anularTarget) return;
    setAnulando(true);
    setFeedback(null);
    try {
      await apiFetch<VentaTicket>(`/api/v1/ventas/${anularTarget.id}/anular`, {
        method: "POST",
        body: JSON.stringify({ pinSupervisor: pinAnular, motivo: motivoAnular }),
      });
      setFeedback({ type: "success", text: `Venta ${anularTarget.numeroTicket} anulada y stock restaurado.` });
      setAnularTarget(null);
      setPinAnular("");
      setMotivoAnular("");
      await Promise.all([loadRecientes(), loadTurnoAndCatalog(search)]);
    } catch (err) {
      if (err instanceof ApiError) setFeedback({ type: "error", text: err.message });
    } finally {
      setAnulando(false);
    }
  }

  return (
    <div className="space-y-4">
      {/* Header */}
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div>
          <h1 className="text-xl font-bold text-slate-900">Punto de Venta (Solo Efectivo)</h1>
          <p className="text-xs text-slate-500">
            Descuento FEFO automático · Moneda base {sym} (Tasa USD: {tasaUsd.toFixed(4)})
          </p>
        </div>

        <div className="flex flex-wrap items-center gap-2">
          <button
            type="button"
            onClick={handleReimprimirUltimo}
            className="flex items-center gap-1.5 rounded-xl border border-slate-300 bg-white px-3 py-2 text-xs font-semibold text-slate-700 hover:bg-slate-50"
          >
            <Printer className="h-4 w-4 text-emerald-600" />
            Reimprimir último ticket
          </button>

          <div className="flex rounded-xl border border-slate-200 bg-white p-1">
            <button
              type="button"
              onClick={() => setTab("venta")}
              className={`rounded-lg px-3 py-1.5 text-xs font-semibold ${
                tab === "venta" ? "bg-emerald-600 text-white" : "text-slate-600 hover:bg-slate-100"
              }`}
            >
              Mostrador
            </button>
            <button
              type="button"
              onClick={() => setTab("recientes")}
              className={`flex items-center gap-1 rounded-lg px-3 py-1.5 text-xs font-semibold ${
                tab === "recientes" ? "bg-emerald-600 text-white" : "text-slate-600 hover:bg-slate-100"
              }`}
            >
              <History className="h-3.5 w-3.5" />
              Ventas y Anulaciones
            </button>
          </div>
        </div>
      </div>

      {/* Shift warning */}
      {!loadingTurno && !turnoAbierto && (
        <div className="flex flex-wrap items-center justify-between gap-3 rounded-xl border border-amber-300 bg-amber-50 p-4 text-sm text-amber-900">
          <div className="flex items-center gap-2">
            <AlertTriangle className="h-5 w-5 text-amber-600" />
            <span>Debes abrir un turno de caja con tu fondo inicial antes de poder cobrar ventas.</span>
          </div>
          <Link
            href="/caja"
            className="rounded-lg bg-amber-600 px-3.5 py-2 text-xs font-semibold text-white hover:bg-amber-700"
          >
            Ir a Abrir Caja
          </Link>
        </div>
      )}

      {feedback && (
        <div
          className={`flex items-center gap-2 rounded-xl border p-3 text-sm ${
            feedback.type === "error"
              ? "border-red-200 bg-red-50 text-red-700"
              : "border-emerald-200 bg-emerald-50 text-emerald-800"
          }`}
        >
          {feedback.type === "error" ? <AlertTriangle className="h-4 w-4" /> : <CheckCircle2 className="h-4 w-4" />}
          <span>{feedback.text}</span>
        </div>
      )}

      {tab === "venta" ? (
        <div className="grid grid-cols-1 gap-5 lg:grid-cols-12">
          {/* Left: Search + Catalog */}
          <div className="space-y-3 lg:col-span-7">
            <div className="relative">
              <Search className="pointer-events-none absolute left-3.5 top-3.5 h-4 w-4 text-slate-400" />
              <input
                ref={searchInputRef}
                type="text"
                value={search}
                onChange={(e) => setSearch(e.target.value)}
                onKeyDown={handleBarcodeEnter}
                placeholder="Buscar por nombre, principio activo, SKU o escanear código de barras (Enter)..."
                className="w-full rounded-xl border border-slate-300 bg-white py-3 pl-10 pr-4 text-sm shadow-sm focus:border-emerald-500 focus:outline-none focus:ring-2 focus:ring-emerald-500/20"
                autoFocus
              />
            </div>

            <div className="grid grid-cols-1 gap-2.5 sm:grid-cols-2">
              {productos.map((p) => {
                const sinStock = p.stockDisponibleUnidades <= 0;
                return (
                  <div
                    key={p.id}
                    className={`flex flex-col justify-between rounded-xl border bg-white p-3.5 shadow-sm transition ${
                      sinStock ? "border-slate-200 opacity-60" : "border-slate-200 hover:border-emerald-400"
                    }`}
                  >
                    <div>
                      <div className="flex items-start justify-between gap-2">
                        <h3 className="text-sm font-bold text-slate-900 leading-snug">{p.nombre}</h3>
                        <span
                          className={`shrink-0 rounded-full px-2 py-0.5 text-[10px] font-bold ${
                            p.tipoProducto === "Farmacia"
                              ? "bg-blue-50 text-blue-700"
                              : "bg-purple-50 text-purple-700"
                          }`}
                        >
                          {p.tipoProducto}
                        </span>
                      </div>
                      <p className="mt-0.5 text-xs text-slate-500">
                        {p.skuInterno}
                        {p.principioActivo ? ` · ${p.principioActivo}` : ""}
                        {p.presentacion ? ` · ${p.presentacion}` : ""}
                      </p>
                      <div className="mt-2 flex items-center justify-between text-xs">
                        <span className={sinStock ? "font-semibold text-red-600" : "font-semibold text-emerald-700"}>
                          Stock: {p.stockDisponibleUnidades} u.
                        </span>
                        <span className="text-[11px] text-slate-400">
                          {p.esExentoIva ? "Exento IVA" : "IVA incl."}
                        </span>
                      </div>
                    </div>

                    <div className="mt-3 flex flex-wrap gap-1.5 border-t border-slate-100 pt-2.5">
                      <button
                        type="button"
                        disabled={sinStock || !turnoAbierto}
                        onClick={() => addToCart(p, "Unidad")}
                        className="flex-1 rounded-lg bg-emerald-600 px-2.5 py-1.5 text-xs font-semibold text-white hover:bg-emerald-700 disabled:bg-slate-200 disabled:text-slate-400"
                      >
                        Unidad · {formatMoney(p.precioVentaUnidad, sym)}
                      </button>

                      {p.tipoProducto === "Farmacia" && p.unidadesPorBlister && p.unidadesPorBlister > 1 && (
                        <button
                          type="button"
                          disabled={p.stockDisponibleUnidades < p.unidadesPorBlister || !turnoAbierto}
                          onClick={() => addToCart(p, "Blister")}
                          className="rounded-lg border border-emerald-600 bg-emerald-50 px-2.5 py-1.5 text-xs font-semibold text-emerald-800 hover:bg-emerald-100 disabled:opacity-40"
                        >
                          Blíster ({p.unidadesPorBlister}) ·{" "}
                          {formatMoney(
                            p.precioVentaBlister ?? p.precioVentaUnidad * p.unidadesPorBlister,
                            sym
                          )}
                        </button>
                      )}

                      {p.tipoProducto === "Farmacia" && p.unidadesPorCaja > 1 && (
                        <button
                          type="button"
                          disabled={p.stockDisponibleUnidades < p.unidadesPorCaja || !turnoAbierto}
                          onClick={() => addToCart(p, "Caja")}
                          className="rounded-lg border border-slate-300 bg-slate-50 px-2.5 py-1.5 text-xs font-semibold text-slate-800 hover:bg-slate-100 disabled:opacity-40"
                        >
                          Caja ({p.unidadesPorCaja}) ·{" "}
                          {formatMoney(p.precioVentaCaja ?? p.precioVentaUnidad * p.unidadesPorCaja, sym)}
                        </button>
                      )}
                    </div>
                  </div>
                );
              })}

              {productos.length === 0 && (
                <div className="col-span-full rounded-xl border border-dashed border-slate-300 bg-white p-8 text-center text-sm text-slate-500">
                  No se encontraron productos. Registra tu catálogo en el módulo de Inventario.
                </div>
              )}
            </div>
          </div>

          {/* Right: Cart + Cash-Only Checkout */}
          <div className="lg:col-span-5">
            <form
              onSubmit={handleCobrar}
              className="sticky top-4 rounded-2xl border border-slate-200 bg-white p-5 shadow-sm space-y-4"
            >
              <div className="flex items-center justify-between border-b border-slate-100 pb-3">
                <div className="flex items-center gap-2">
                  <ShoppingCart className="h-5 w-5 text-emerald-600" />
                  <h2 className="text-base font-bold text-slate-900">Carrito ({cart.length})</h2>
                </div>
                {cart.length > 0 && (
                  <button
                    type="button"
                    onClick={() => setCart([])}
                    className="text-xs font-medium text-red-600 hover:underline"
                  >
                    Vaciar
                  </button>
                )}
              </div>

              <div className="max-h-64 space-y-2 overflow-y-auto pr-1">
                {cart.map((item) => (
                  <div
                    key={item.key}
                    className="flex items-center justify-between gap-2 rounded-xl bg-slate-50 p-2.5 text-xs"
                  >
                    <div className="min-w-0 flex-1">
                      <p className="truncate font-semibold text-slate-900">{item.producto.nombre}</p>
                      <p className="text-[11px] text-slate-500">
                        {item.unidadVendida} ({item.unidadesBasePorUnidad} u.) ·{" "}
                        {formatMoney(item.precioUnitario, sym)}
                      </p>
                    </div>
                    <div className="flex items-center gap-1">
                      <button
                        type="button"
                        onClick={() => updateQty(item.key, -1)}
                        className="rounded-lg border border-slate-300 bg-white p-1 hover:bg-slate-100"
                      >
                        <Minus className="h-3 w-3" />
                      </button>
                      <span className="w-7 text-center font-bold">{item.cantidad}</span>
                      <button
                        type="button"
                        onClick={() => updateQty(item.key, 1)}
                        className="rounded-lg border border-slate-300 bg-white p-1 hover:bg-slate-100"
                      >
                        <Plus className="h-3 w-3" />
                      </button>
                    </div>
                    <div className="w-20 text-right font-bold text-slate-900">
                      {formatMoney(item.precioUnitario * item.cantidad, sym)}
                    </div>
                    <button
                      type="button"
                      onClick={() => setCart((p) => p.filter((x) => x.key !== item.key))}
                      className="text-slate-400 hover:text-red-600"
                    >
                      <Trash2 className="h-4 w-4" />
                    </button>
                  </div>
                ))}

                {cart.length === 0 && (
                  <p className="py-8 text-center text-xs text-slate-400">
                    Agrega medicamentos o productos varios desde el catálogo.
                  </p>
                )}
              </div>

              {/* Discount & Cash Payment */}
              <div className="space-y-3 border-t border-slate-100 pt-3">
                <div className="grid grid-cols-2 gap-3">
                  <div>
                    <label className="mb-1 block text-xs font-semibold text-slate-600">
                      Descuento ({sym})
                    </label>
                    <input
                      type="number"
                      step="0.01"
                      min="0"
                      value={descuento}
                      onChange={(e) => setDescuento(e.target.value)}
                      className="w-full rounded-lg border border-slate-300 px-3 py-2 text-sm focus:border-emerald-500 focus:outline-none"
                    />
                  </div>
                  <div>
                    <label className="mb-1 block text-xs font-semibold text-slate-600">
                      Moneda Recibida
                    </label>
                    <select
                      value={monedaPago}
                      onChange={(e) => setMonedaPago(e.target.value as "NIO" | "USD")}
                      className="w-full rounded-lg border border-slate-300 px-3 py-2 text-sm focus:border-emerald-500 focus:outline-none"
                    >
                      <option value="NIO">Córdobas ({sym})</option>
                      <option value="USD">Dólares ($ USD)</option>
                    </select>
                  </div>
                </div>

                {requierePinDescuento && (
                  <div>
                    <label className="mb-1 block text-xs font-semibold text-amber-700">
                      PIN de Administrador (requerido para descuento)
                    </label>
                    <input
                      type="password"
                      value={pinDescuento}
                      onChange={(e) => setPinDescuento(e.target.value)}
                      required
                      placeholder="PIN Supervisor"
                      className="w-full rounded-lg border border-amber-300 bg-amber-50 px-3 py-2 text-sm focus:border-amber-500 focus:outline-none"
                    />
                  </div>
                )}

                <div>
                  <label className="mb-1 block text-xs font-semibold text-slate-600">
                    Efectivo recibido ({monedaPago === "USD" ? "USD $" : sym})
                  </label>
                  <input
                    type="number"
                    step="0.01"
                    min="0"
                    required
                    value={montoRecibido}
                    onChange={(e) => setMontoRecibido(e.target.value)}
                    placeholder={monedaPago === "USD" ? "Ej. 10.00" : `Mínimo ${totalEstimado.toFixed(2)}`}
                    className="w-full rounded-xl border border-slate-300 px-3 py-2.5 text-base font-bold text-slate-900 focus:border-emerald-500 focus:outline-none"
                  />
                  {monedaPago === "USD" && montoRecibidoNum > 0 && (
                    <p className="mt-1 text-xs text-slate-500">
                      Equivale a {formatMoney(recibidoCordobas, sym)} (tasa {tasaUsd.toFixed(4)})
                    </p>
                  )}
                </div>

                <div className="rounded-xl bg-slate-900 p-4 text-white space-y-1.5">
                  <div className="flex justify-between text-xs text-slate-300">
                    <span>Subtotal</span>
                    <span>{formatMoney(subtotal, sym)}</span>
                  </div>
                  {descuentoNum > 0 && (
                    <div className="flex justify-between text-xs text-amber-300">
                      <span>Descuento</span>
                      <span>-{formatMoney(descuentoNum, sym)}</span>
                    </div>
                  )}
                  <div className="flex justify-between text-lg font-bold pt-1 border-t border-slate-700">
                    <span>TOTAL A COBRAR</span>
                    <span className="text-emerald-400">{formatMoney(totalEstimado, sym)}</span>
                  </div>
                  <div className="flex justify-between text-sm font-semibold text-emerald-200">
                    <span>Vuelto en Córdobas</span>
                    <span>{formatMoney(vueltoEstimado, sym)}</span>
                  </div>
                </div>

                <button
                  type="submit"
                  disabled={!turnoAbierto || cart.length === 0 || procesando}
                  className="flex w-full items-center justify-center gap-2 rounded-xl bg-emerald-600 py-3.5 text-sm font-bold text-white shadow-md hover:bg-emerald-700 disabled:bg-slate-300 disabled:text-slate-500 transition-colors"
                >
                  {procesando ? <Loader2 className="h-4 w-4 animate-spin" /> : <Banknote className="h-5 w-5" />}
                  {procesando ? "Registrando cobro..." : "COBRAR EN EFECTIVO E IMPRIMIR"}
                </button>
              </div>
            </form>
          </div>
        </div>
      ) : (
        /* Recent Sales & Void */
        <div className="overflow-x-auto rounded-2xl border border-slate-200 bg-white shadow-sm">
          <table className="w-full text-left text-sm">
            <thead className="border-b border-slate-200 bg-slate-50 text-xs uppercase text-slate-500">
              <tr>
                <th className="px-4 py-3">Ticket</th>
                <th className="px-4 py-3">Fecha</th>
                <th className="px-4 py-3">Cajero</th>
                <th className="px-4 py-3">Total</th>
                <th className="px-4 py-3">Estado</th>
                <th className="px-4 py-3 text-right">Acciones</th>
              </tr>
            </thead>
            <tbody className="divide-y divide-slate-100">
              {ventasRecientes.map((v) => (
                <tr key={v.id} className="hover:bg-slate-50">
                  <td className="px-4 py-3 font-mono font-bold text-slate-900">{v.numeroTicket}</td>
                  <td className="px-4 py-3 text-xs text-slate-600">{formatDateTime(v.fechaUtc)}</td>
                  <td className="px-4 py-3 text-xs text-slate-700">{v.cajeroNombre}</td>
                  <td className="px-4 py-3 font-semibold">{formatMoney(v.total, sym)}</td>
                  <td className="px-4 py-3">
                    <span
                      className={`rounded-full px-2.5 py-0.5 text-xs font-semibold ${
                        v.estado === "Completada"
                          ? "bg-emerald-100 text-emerald-800"
                          : "bg-red-100 text-red-700"
                      }`}
                    >
                      {v.estado}
                    </span>
                  </td>
                  <td className="px-4 py-3 text-right space-x-2">
                    <button
                      type="button"
                      onClick={async () => {
                        const t = await apiFetch<VentaTicket>(`/api/v1/ventas/${v.id}/ticket`);
                        setActiveTicket(t);
                      }}
                      className="inline-flex items-center gap-1 rounded-lg border border-slate-300 px-2.5 py-1 text-xs font-semibold text-slate-700 hover:bg-slate-100"
                    >
                      <Printer className="h-3.5 w-3.5" />
                      Ticket
                    </button>
                    {v.estado === "Completada" && (
                      <button
                        type="button"
                        onClick={() => setAnularTarget(v)}
                        className="inline-flex items-center gap-1 rounded-lg border border-red-200 bg-red-50 px-2.5 py-1 text-xs font-semibold text-red-700 hover:bg-red-100"
                      >
                        <Ban className="h-3.5 w-3.5" />
                        Anular (PIN)
                      </button>
                    )}
                  </td>
                </tr>
              ))}
              {ventasRecientes.length === 0 && (
                <tr>
                  <td colSpan={6} className="px-4 py-8 text-center text-xs text-slate-400">
                    No hay ventas registradas aún.
                  </td>
                </tr>
              )}
            </tbody>
          </table>
        </div>
      )}

      {/* Modal Anulación con PIN */}
      {anularTarget && (
        <div className="fixed inset-0 z-50 flex items-center justify-center bg-slate-900/60 p-4">
          <form
            onSubmit={handleConfirmarAnulacion}
            className="w-full max-w-md rounded-2xl bg-white p-6 shadow-2xl space-y-4"
          >
            <h3 className="text-base font-bold text-slate-900">
              Anular Venta {anularTarget.numeroTicket}
            </h3>
            <p className="text-xs text-slate-600">
              Esta acción devolverá el stock exacto a los lotes originales y descontará el monto de caja.
              Requiere PIN de Administrador.
            </p>
            <div>
              <label className="mb-1 block text-xs font-semibold text-slate-700">PIN de Administrador</label>
              <input
                type="password"
                required
                value={pinAnular}
                onChange={(e) => setPinAnular(e.target.value)}
                className="w-full rounded-xl border border-slate-300 px-3 py-2 text-sm"
                placeholder="••••"
              />
            </div>
            <div>
              <label className="mb-1 block text-xs font-semibold text-slate-700">Motivo de anulación</label>
              <textarea
                required
                minLength={5}
                value={motivoAnular}
                onChange={(e) => setMotivoAnular(e.target.value)}
                rows={2}
                className="w-full rounded-xl border border-slate-300 px-3 py-2 text-sm"
                placeholder="Ej. Cliente devolvió producto antes de salir"
              />
            </div>
            <div className="flex justify-end gap-2 pt-2">
              <button
                type="button"
                onClick={() => setAnularTarget(null)}
                className="rounded-xl border border-slate-300 px-4 py-2 text-xs font-semibold text-slate-700"
              >
                Cancelar
              </button>
              <button
                type="submit"
                disabled={anulando}
                className="rounded-xl bg-red-600 px-4 py-2 text-xs font-semibold text-white hover:bg-red-700 disabled:opacity-50"
              >
                {anulando ? "Anulando..." : "Confirmar Anulación"}
              </button>
            </div>
          </form>
        </div>
      )}

      <ThermalTicketModal ticket={activeTicket} onClose={() => setActiveTicket(null)} />
    </div>
  );
}

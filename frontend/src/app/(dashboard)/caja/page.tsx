"use client";

import React, { useCallback, useEffect, useState } from "react";
import { Wallet, ArrowDownCircle, ArrowUpCircle, Lock, Unlock, AlertCircle, CheckCircle2 } from "lucide-react";
import { apiFetch, ApiError } from "@/lib/api/client";
import { useAuth } from "@/components/AuthProvider";
import { formatDateTime, formatMoney } from "@/lib/utils/format";
import type { TurnoCaja } from "@/lib/contracts/schemas";

export default function CajaPage() {
  const { config } = useAuth();
  const sym = config?.simboloMoneda || "C$";

  const [turno, setTurno] = useState<TurnoCaja | null>(null);
  const [historial, setHistorial] = useState<TurnoCaja[]>([]);
  const [loading, setLoading] = useState(true);
  const [msg, setMsg] = useState<{ type: "error" | "success"; text: string } | null>(null);

  const [fondoInicial, setFondoInicial] = useState("500");
  const [movTipo, setMovTipo] = useState<"EgresoMenor" | "IngresoExtra">("EgresoMenor");
  const [movMonto, setMovMonto] = useState("");
  const [movConcepto, setMovConcepto] = useState("");
  const [efectivoContado, setEfectivoContado] = useState("");
  const [obsCierre, setObsCierre] = useState("");

  const loadData = useCallback(async () => {
    try {
      const [actual, hist] = await Promise.all([
        apiFetch<{ abierto: boolean; turno: TurnoCaja | null }>("/api/v1/caja/turno-actual"),
        apiFetch<TurnoCaja[]>("/api/v1/caja/historial"),
      ]);
      setTurno(actual.abierto ? actual.turno : null);
      setHistorial(hist);
    } catch (err) {
      if (err instanceof ApiError) setMsg({ type: "error", text: err.message });
    } finally {
      setLoading(false);
    }
  }, []);

  useEffect(() => {
    loadData();
  }, [loadData]);

  async function handleAbrirTurno(e: React.FormEvent) {
    e.preventDefault();
    setMsg(null);
    try {
      await apiFetch("/api/v1/caja/abrir", {
        method: "POST",
        body: JSON.stringify({ fondoInicial: Number(fondoInicial) || 0 }),
      });
      setMsg({ type: "success", text: "Turno de caja abierto correctamente." });
      await loadData();
    } catch (err) {
      if (err instanceof ApiError) setMsg({ type: "error", text: err.message });
    }
  }

  async function handleMovimiento(e: React.FormEvent) {
    e.preventDefault();
    setMsg(null);
    try {
      await apiFetch("/api/v1/caja/movimientos", {
        method: "POST",
        body: JSON.stringify({
          tipo: movTipo,
          monto: Number(movMonto),
          concepto: movConcepto,
        }),
      });
      setMovMonto("");
      setMovConcepto("");
      setMsg({ type: "success", text: "Movimiento de caja registrado." });
      await loadData();
    } catch (err) {
      if (err instanceof ApiError) setMsg({ type: "error", text: err.message });
    }
  }

  async function handleCerrarTurno(e: React.FormEvent) {
    e.preventDefault();
    setMsg(null);
    try {
      const cerrado = await apiFetch<TurnoCaja>("/api/v1/caja/cerrar", {
        method: "POST",
        body: JSON.stringify({
          efectivoContado: Number(efectivoContado),
          observacionesCierre: obsCierre || null,
        }),
      });
      setEfectivoContado("");
      setObsCierre("");
      setMsg({
        type: "success",
        text: `Turno cerrado. Diferencia en arqueo: ${formatMoney(cerrado.diferencia ?? 0, sym)}`,
      });
      await loadData();
    } catch (err) {
      if (err instanceof ApiError) setMsg({ type: "error", text: err.message });
    }
  }

  if (loading) return <p className="text-sm text-slate-500">Cargando estado de caja...</p>;

  return (
    <div className="space-y-6">
      <div>
        <h1 className="text-xl font-bold text-slate-900">Control de Caja y Turnos</h1>
        <p className="text-xs text-slate-500">
          Apertura con fondo inicial, salidas menores de efectivo y arqueo de cierre (efectivo esperado vs. contado).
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
          {msg.type === "error" ? <AlertCircle className="h-4 w-4" /> : <CheckCircle2 className="h-4 w-4" />}
          <span>{msg.text}</span>
        </div>
      )}

      {!turno ? (
        <form
          onSubmit={handleAbrirTurno}
          className="max-w-md rounded-2xl border border-slate-200 bg-white p-6 shadow-sm space-y-4"
        >
          <div className="flex items-center gap-2 text-emerald-700">
            <Unlock className="h-5 w-5" />
            <h2 className="text-base font-bold text-slate-900">Abrir Nuevo Turno de Caja</h2>
          </div>
          <div>
            <label className="mb-1 block text-xs font-semibold text-slate-600">
              Fondo inicial en efectivo ({sym})
            </label>
            <input
              type="number"
              step="0.01"
              min="0"
              required
              value={fondoInicial}
              onChange={(e) => setFondoInicial(e.target.value)}
              className="w-full rounded-xl border border-slate-300 px-3 py-2.5 text-base font-bold"
            />
          </div>
          <button
            type="submit"
            className="w-full rounded-xl bg-emerald-600 py-3 text-sm font-bold text-white hover:bg-emerald-700"
          >
            Abrir Turno
          </button>
        </form>
      ) : (
        <div className="grid grid-cols-1 gap-5 lg:grid-cols-12">
          {/* Resumen del turno */}
          <div className="space-y-4 lg:col-span-7">
            <div className="grid grid-cols-2 gap-3 sm:grid-cols-4">
              <div className="rounded-xl border border-slate-200 bg-white p-4">
                <p className="text-xs text-slate-500">Fondo Inicial</p>
                <p className="mt-1 text-lg font-bold text-slate-900">{formatMoney(turno.fondoInicial, sym)}</p>
              </div>
              <div className="rounded-xl border border-slate-200 bg-white p-4">
                <p className="text-xs text-slate-500">Ventas ({turno.cantidadVentas})</p>
                <p className="mt-1 text-lg font-bold text-emerald-700">
                  {formatMoney(turno.totalVentasEfectivo, sym)}
                </p>
              </div>
              <div className="rounded-xl border border-slate-200 bg-white p-4">
                <p className="text-xs text-slate-500">Salidas Menores</p>
                <p className="mt-1 text-lg font-bold text-red-600">-{formatMoney(turno.totalEgresos, sym)}</p>
              </div>
              <div className="rounded-xl border border-emerald-300 bg-emerald-50 p-4">
                <p className="text-xs font-semibold text-emerald-800">Efectivo Esperado</p>
                <p className="mt-1 text-lg font-extrabold text-emerald-900">
                  {formatMoney(turno.efectivoEsperado, sym)}
                </p>
              </div>
            </div>

            {/* Registrar movimiento menor */}
            <form
              onSubmit={handleMovimiento}
              className="rounded-2xl border border-slate-200 bg-white p-5 shadow-sm space-y-3"
            >
              <h3 className="text-sm font-bold text-slate-900">Registrar Salida Menor / Ingreso Extra</h3>
              <div className="grid grid-cols-1 gap-3 sm:grid-cols-3">
                <select
                  value={movTipo}
                  onChange={(e) => setMovTipo(e.target.value as "EgresoMenor" | "IngresoExtra")}
                  className="rounded-xl border border-slate-300 px-3 py-2 text-sm"
                >
                  <option value="EgresoMenor">Salida menor (egreso)</option>
                  <option value="IngresoExtra">Ingreso extra</option>
                </select>
                <input
                  type="number"
                  step="0.01"
                  min="0.01"
                  required
                  value={movMonto}
                  onChange={(e) => setMovMonto(e.target.value)}
                  placeholder={`Monto (${sym})`}
                  className="rounded-xl border border-slate-300 px-3 py-2 text-sm"
                />
                <input
                  type="text"
                  required
                  minLength={3}
                  value={movConcepto}
                  onChange={(e) => setMovConcepto(e.target.value)}
                  placeholder="Motivo (ej. Pago de agua/bolsas)"
                  className="rounded-xl border border-slate-300 px-3 py-2 text-sm"
                />
              </div>
              <button
                type="submit"
                className="rounded-xl bg-slate-900 px-4 py-2 text-xs font-semibold text-white hover:bg-slate-800"
              >
                Registrar Movimiento
              </button>

              {turno.movimientos.length > 0 && (
                <div className="mt-3 divide-y divide-slate-100 border-t border-slate-100 pt-2">
                  {turno.movimientos.map((m) => (
                    <div key={m.id} className="flex items-center justify-between py-2 text-xs">
                      <div className="flex items-center gap-2">
                        {m.tipo === "EgresoMenor" ? (
                          <ArrowDownCircle className="h-4 w-4 text-red-500" />
                        ) : (
                          <ArrowUpCircle className="h-4 w-4 text-emerald-500" />
                        )}
                        <span className="font-medium text-slate-800">{m.concepto}</span>
                      </div>
                      <span className={m.tipo === "EgresoMenor" ? "font-bold text-red-600" : "font-bold text-emerald-700"}>
                        {m.tipo === "EgresoMenor" ? "-" : "+"}
                        {formatMoney(m.monto, sym)}
                      </span>
                    </div>
                  ))}
                </div>
              )}
            </form>
          </div>

          {/* Arqueo y Cierre */}
          <form
            onSubmit={handleCerrarTurno}
            className="rounded-2xl border border-slate-200 bg-white p-5 shadow-sm space-y-4 lg:col-span-5"
          >
            <div className="flex items-center gap-2">
              <Lock className="h-5 w-5 text-slate-700" />
              <h3 className="text-base font-bold text-slate-900">Arqueo y Cierre de Turno</h3>
            </div>
            <p className="text-xs text-slate-500">
              Abierto el {formatDateTime(turno.fechaAperturaUtc)} · Anulaciones: {turno.cantidadAnuladas}
            </p>
            <div>
              <label className="mb-1 block text-xs font-semibold text-slate-700">
                Efectivo físico contado en caja ({sym})
              </label>
              <input
                type="number"
                step="0.01"
                min="0"
                required
                value={efectivoContado}
                onChange={(e) => setEfectivoContado(e.target.value)}
                className="w-full rounded-xl border border-slate-300 px-3 py-2.5 text-base font-bold"
                placeholder={turno.efectivoEsperado.toFixed(2)}
              />
            </div>

            {efectivoContado !== "" && (
              <div className="rounded-xl bg-slate-50 p-3 text-xs space-y-1 border border-slate-200">
                <div className="flex justify-between">
                  <span>Esperado:</span>
                  <strong>{formatMoney(turno.efectivoEsperado, sym)}</strong>
                </div>
                <div className="flex justify-between">
                  <span>Contado:</span>
                  <strong>{formatMoney(Number(efectivoContado) || 0, sym)}</strong>
                </div>
                <div className="flex justify-between border-t border-slate-200 pt-1 text-sm">
                  <span>Diferencia:</span>
                  <strong
                    className={
                      (Number(efectivoContado) || 0) - turno.efectivoEsperado < 0
                        ? "text-red-600"
                        : "text-emerald-700"
                    }
                  >
                    {formatMoney((Number(efectivoContado) || 0) - turno.efectivoEsperado, sym)}
                  </strong>
                </div>
              </div>
            )}

            <div>
              <label className="mb-1 block text-xs font-semibold text-slate-700">Observaciones (opcional)</label>
              <textarea
                value={obsCierre}
                onChange={(e) => setObsCierre(e.target.value)}
                rows={2}
                className="w-full rounded-xl border border-slate-300 px-3 py-2 text-sm"
                placeholder="Notas del cierre de turno..."
              />
            </div>

            <button
              type="submit"
              className="flex w-full items-center justify-center gap-2 rounded-xl bg-red-600 py-3 text-sm font-bold text-white hover:bg-red-700"
            >
              <Wallet className="h-4 w-4" />
              Cerrar Turno y Guardar Arqueo
            </button>
          </form>
        </div>
      )}

      {/* Historial de Turnos */}
      <div className="rounded-2xl border border-slate-200 bg-white shadow-sm overflow-x-auto">
        <div className="border-b border-slate-200 px-5 py-3.5">
          <h3 className="text-sm font-bold text-slate-900">Historial de Turnos y Arqueos</h3>
        </div>
        <table className="w-full text-left text-xs">
          <thead className="bg-slate-50 uppercase text-slate-500">
            <tr>
              <th className="px-4 py-3">Usuario</th>
              <th className="px-4 py-3">Apertura</th>
              <th className="px-4 py-3">Fondo</th>
              <th className="px-4 py-3">Ventas</th>
              <th className="px-4 py-3">Esperado</th>
              <th className="px-4 py-3">Contado</th>
              <th className="px-4 py-3">Diferencia</th>
              <th className="px-4 py-3">Estado</th>
            </tr>
          </thead>
          <tbody className="divide-y divide-slate-100">
            {historial.map((h) => (
              <tr key={h.id}>
                <td className="px-4 py-3 font-semibold text-slate-900">{h.usuarioNombre}</td>
                <td className="px-4 py-3 text-slate-600">{formatDateTime(h.fechaAperturaUtc)}</td>
                <td className="px-4 py-3">{formatMoney(h.fondoInicial, sym)}</td>
                <td className="px-4 py-3 text-emerald-700 font-semibold">{formatMoney(h.totalVentasEfectivo, sym)}</td>
                <td className="px-4 py-3 font-semibold">{formatMoney(h.efectivoEsperado, sym)}</td>
                <td className="px-4 py-3">{h.efectivoContado != null ? formatMoney(h.efectivoContado, sym) : "-"}</td>
                <td className="px-4 py-3 font-bold">
                  {h.diferencia != null ? (
                    <span className={h.diferencia < 0 ? "text-red-600" : "text-emerald-700"}>
                      {formatMoney(h.diferencia, sym)}
                    </span>
                  ) : (
                    "-"
                  )}
                </td>
                <td className="px-4 py-3">
                  <span
                    className={`rounded-full px-2 py-0.5 font-semibold ${
                      h.estado === "Abierto" ? "bg-emerald-100 text-emerald-800" : "bg-slate-100 text-slate-700"
                    }`}
                  >
                    {h.estado}
                  </span>
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </div>
  );
}

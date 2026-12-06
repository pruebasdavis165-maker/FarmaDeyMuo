"use client";

import React, { useCallback, useEffect, useState } from "react";
import { BarChart3, TrendingUp, DollarSign, PackageCheck, AlertTriangle } from "lucide-react";
import { apiFetch, ApiError } from "@/lib/api/client";
import { useAuth } from "@/components/AuthProvider";
import { formatDateOnly, formatMoney } from "@/lib/utils/format";
import type { ReporteRentabilidad } from "@/lib/contracts/schemas";

export default function ReportesPage() {
  const { config } = useAuth();
  const sym = config?.simboloMoneda || "C$";

  const todayIso = new Date().toISOString().slice(0, 10);
  const thirtyDaysAgoIso = new Date(Date.now() - 29 * 86400000).toISOString().slice(0, 10);

  const [desde, setDesde] = useState(thirtyDaysAgoIso);
  const [hasta, setHasta] = useState(todayIso);
  const [data, setData] = useState<ReporteRentabilidad | null>(null);
  const [error, setError] = useState<string | null>(null);

  const load = useCallback(async (d: string, h: string) => {
    setError(null);
    try {
      const res = await apiFetch<ReporteRentabilidad>(
        `/api/v1/reportes/rentabilidad?desde=${encodeURIComponent(d)}&hasta=${encodeURIComponent(h)}`
      );
      setData(res);
    } catch (err) {
      if (err instanceof ApiError) setError(err.message);
    }
  }, []);

  useEffect(() => {
    load(desde, hasta);
  }, [load, desde, hasta]);

  function applyPreset(days: number) {
    const end = new Date();
    const start = new Date(Date.now() - (days - 1) * 86400000);
    setDesde(start.toISOString().slice(0, 10));
    setHasta(end.toISOString().slice(0, 10));
  }

  return (
    <div className="space-y-6">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div>
          <h1 className="text-xl font-bold text-slate-900">Reportes de Rentabilidad e Inventario</h1>
          <p className="text-xs text-slate-500">
            Utilidad histórica exacta (CostoUnitario congelado en cada venta), desglose Farmacia vs. Varios y valorización actual.
          </p>
        </div>

        <div className="flex flex-wrap items-center gap-2">
          <button type="button" onClick={() => applyPreset(1)} className="rounded-lg border border-slate-300 bg-white px-2.5 py-1.5 text-xs font-semibold text-slate-700 hover:bg-slate-50">
            Hoy
          </button>
          <button type="button" onClick={() => applyPreset(7)} className="rounded-lg border border-slate-300 bg-white px-2.5 py-1.5 text-xs font-semibold text-slate-700 hover:bg-slate-50">
            7 días
          </button>
          <button type="button" onClick={() => applyPreset(30)} className="rounded-lg border border-slate-300 bg-white px-2.5 py-1.5 text-xs font-semibold text-slate-700 hover:bg-slate-50">
            30 días
          </button>
          <input
            type="date"
            value={desde}
            onChange={(e) => setDesde(e.target.value)}
            className="rounded-lg border border-slate-300 bg-white px-2.5 py-1.5 text-xs"
          />
          <input
            type="date"
            value={hasta}
            onChange={(e) => setHasta(e.target.value)}
            className="rounded-lg border border-slate-300 bg-white px-2.5 py-1.5 text-xs"
          />
        </div>
      </div>

      {error && (
        <div className="flex items-center gap-2 rounded-xl border border-red-200 bg-red-50 p-3 text-sm text-red-700">
          <AlertTriangle className="h-4 w-4" />
          <span>{error}</span>
        </div>
      )}

      {data && (
        <>
          {/* KPIs */}
          <div className="grid grid-cols-1 gap-4 sm:grid-cols-2 lg:grid-cols-4">
            <div className="rounded-2xl border border-slate-200 bg-white p-5 shadow-sm">
              <div className="flex items-center justify-between text-xs text-slate-500">
                <span>Ventas Totales ({data.cantidadVentasCompletadas})</span>
                <DollarSign className="h-4 w-4 text-emerald-600" />
              </div>
              <p className="mt-2 text-2xl font-extrabold text-slate-900">{formatMoney(data.ventasTotales, sym)}</p>
              <p className="mt-1 text-[11px] text-slate-400">
                Descuentos: {formatMoney(data.descuentosTotales, sym)} · Anuladas: {data.cantidadVentasAnuladas}
              </p>
            </div>

            <div className="rounded-2xl border border-slate-200 bg-white p-5 shadow-sm">
              <div className="flex items-center justify-between text-xs text-slate-500">
                <span>Costo Histórico Vendido</span>
                <BarChart3 className="h-4 w-4 text-slate-500" />
              </div>
              <p className="mt-2 text-2xl font-extrabold text-slate-900">{formatMoney(data.costosTotales, sym)}</p>
              <p className="mt-1 text-[11px] text-slate-400">IVA reportado: {formatMoney(data.ivaTotal, sym)}</p>
            </div>

            <div className="rounded-2xl border border-emerald-300 bg-emerald-50 p-5 shadow-sm">
              <div className="flex items-center justify-between text-xs font-semibold text-emerald-800">
                <span>Ganancia Neta</span>
                <TrendingUp className="h-4 w-4 text-emerald-700" />
              </div>
              <p className="mt-2 text-2xl font-extrabold text-emerald-900">{formatMoney(data.gananciaNeta, sym)}</p>
              <p className="mt-1 text-xs font-bold text-emerald-700">Margen neto: {data.margenPorcentaje.toFixed(1)}%</p>
            </div>

            <div className="rounded-2xl border border-slate-200 bg-slate-900 p-5 text-white shadow-sm">
              <div className="flex items-center justify-between text-xs text-slate-300">
                <span>Valorización Inventario Actual</span>
                <PackageCheck className="h-4 w-4 text-emerald-400" />
              </div>
              <p className="mt-2 text-2xl font-extrabold text-emerald-400">
                {formatMoney(data.valorizacionInventario.valorCostoTotal, sym)}
              </p>
              <p className="mt-1 text-[11px] text-slate-300">
                Venta potencial: {formatMoney(data.valorizacionInventario.valorVentaPotencialTotal, sym)} (
                {data.valorizacionInventario.totalUnidadesBaseDisponibles} u.)
              </p>
            </div>
          </div>

          {/* Desglose Farmacia vs Varios */}
          <div className="grid grid-cols-1 gap-4 md:grid-cols-2">
            {[data.farmacia, data.varios].map((cat) => (
              <div key={cat.categoria} className="rounded-2xl border border-slate-200 bg-white p-5 shadow-sm">
                <div className="mb-3 flex items-center justify-between">
                  <h3 className="text-sm font-bold text-slate-900">Desglose: {cat.categoria}</h3>
                  <span className="rounded-full bg-emerald-100 px-2.5 py-0.5 text-xs font-bold text-emerald-800">
                    Margen {cat.margenPorcentaje.toFixed(1)}%
                  </span>
                </div>
                <div className="grid grid-cols-3 gap-3 text-xs">
                  <div className="rounded-xl bg-slate-50 p-3">
                    <p className="text-slate-500">Ventas</p>
                    <p className="mt-1 text-sm font-bold text-slate-900">{formatMoney(cat.ventasTotales, sym)}</p>
                  </div>
                  <div className="rounded-xl bg-slate-50 p-3">
                    <p className="text-slate-500">Costos</p>
                    <p className="mt-1 text-sm font-bold text-slate-900">{formatMoney(cat.costosTotales, sym)}</p>
                  </div>
                  <div className="rounded-xl bg-emerald-50 p-3">
                    <p className="text-emerald-700">Ganancia</p>
                    <p className="mt-1 text-sm font-bold text-emerald-900">{formatMoney(cat.gananciaNeta, sym)}</p>
                  </div>
                </div>
                <p className="mt-2.5 text-[11px] text-slate-500">
                  Unidades base vendidas: <strong>{cat.unidadesVendidas}</strong> · Inventario al costo:{" "}
                  <strong>
                    {formatMoney(
                      cat.categoria === "Farmacia"
                        ? data.valorizacionInventario.valorCostoFarmacia
                        : data.valorizacionInventario.valorCostoVarios,
                      sym
                    )}
                  </strong>
                </p>
              </div>
            ))}
          </div>

          {/* Serie Diaria */}
          <div className="overflow-x-auto rounded-2xl border border-slate-200 bg-white shadow-sm">
            <div className="border-b border-slate-200 px-5 py-3.5">
              <h3 className="text-sm font-bold text-slate-900">Desglose Diario del Período</h3>
            </div>
            <table className="w-full text-left text-xs">
              <thead className="bg-slate-50 uppercase text-slate-500">
                <tr>
                  <th className="px-4 py-3">Fecha</th>
                  <th className="px-4 py-3">Ventas</th>
                  <th className="px-4 py-3">Costos</th>
                  <th className="px-4 py-3">Ganancia Neta</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-slate-100">
                {data.serieDiaria.map((row) => (
                  <tr key={row.fecha}>
                    <td className="px-4 py-2.5 font-semibold text-slate-900">{formatDateOnly(row.fecha)}</td>
                    <td className="px-4 py-2.5">{formatMoney(row.ventas, sym)}</td>
                    <td className="px-4 py-2.5 text-slate-600">{formatMoney(row.costos, sym)}</td>
                    <td className="px-4 py-2.5 font-bold text-emerald-700">{formatMoney(row.ganancia, sym)}</td>
                  </tr>
                ))}
                {data.serieDiaria.length === 0 && (
                  <tr>
                    <td colSpan={4} className="px-4 py-8 text-center text-slate-400">
                      Sin ventas en el rango seleccionado.
                    </td>
                  </tr>
                )}
              </tbody>
            </table>
          </div>
        </>
      )}
    </div>
  );
}

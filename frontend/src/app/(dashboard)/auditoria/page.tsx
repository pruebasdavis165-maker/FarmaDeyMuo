"use client";

import React, { useEffect, useState } from "react";
import { ShieldCheck } from "lucide-react";
import { apiFetch } from "@/lib/api/client";
import { formatDateTime } from "@/lib/utils/format";
import type { AuditLogItem } from "@/lib/contracts/schemas";

export default function AuditoriaPage() {
  const [logs, setLogs] = useState<AuditLogItem[]>([]);
  const [filtro, setFiltro] = useState("");

  useEffect(() => {
    apiFetch<AuditLogItem[]>(`/api/v1/auditoria?accion=${encodeURIComponent(filtro)}`)
      .then(setLogs)
      .catch(() => {});
  }, [filtro]);

  return (
    <div className="space-y-5">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div>
          <h1 className="flex items-center gap-2 text-xl font-bold text-slate-900">
            <ShieldCheck className="h-5 w-5 text-emerald-600" />
            Auditoría del Sistema
          </h1>
          <p className="text-xs text-slate-500">
            Registro automático (EF Core Interceptor) de anulaciones, ajustes de stock, cambios de precio/costo y facturas.
          </p>
        </div>

        <select
          value={filtro}
          onChange={(e) => setFiltro(e.target.value)}
          className="rounded-xl border border-slate-300 bg-white px-3 py-2 text-xs font-semibold"
        >
          <option value="">Todas las acciones</option>
          <option value="ANULACION_VENTA">Anulaciones de Venta</option>
          <option value="AJUSTE_STOCK">Ajustes de Stock</option>
          <option value="CAMBIO_PRECIO_COSTO">Cambios de Precio / Costo</option>
          <option value="INGRESO_FACTURA">Ingresos de Facturas</option>
          <option value="ACTUALIZACION_CONFIGURACION">Cambios de Configuración</option>
        </select>
      </div>

      <div className="overflow-x-auto rounded-2xl border border-slate-200 bg-white shadow-sm">
        <table className="w-full text-left text-xs">
          <thead className="bg-slate-50 uppercase text-slate-500">
            <tr>
              <th className="px-4 py-3">Fecha</th>
              <th className="px-4 py-3">Usuario / IP</th>
              <th className="px-4 py-3">Acción</th>
              <th className="px-4 py-3">Valor Anterior</th>
              <th className="px-4 py-3">Valor Nuevo</th>
            </tr>
          </thead>
          <tbody className="divide-y divide-slate-100">
            {logs.map((l) => (
              <tr key={l.id} className="align-top">
                <td className="px-4 py-3 whitespace-nowrap text-slate-600">{formatDateTime(l.fechaUtc)}</td>
                <td className="px-4 py-3">
                  <div className="font-semibold text-slate-900">{l.usuarioEmail || "system"}</div>
                  <div className="text-[10px] text-slate-400">{l.ipAddress || "-"}</div>
                </td>
                <td className="px-4 py-3">
                  <span className="rounded-full bg-slate-100 px-2.5 py-0.5 font-mono text-[11px] font-bold text-slate-800">
                    {l.accion}
                  </span>
                </td>
                <td className="px-4 py-3 font-mono text-[11px] text-slate-500 max-w-xs break-all">
                  {l.valorAnteriorJson || "-"}
                </td>
                <td className="px-4 py-3 font-mono text-[11px] text-slate-800 max-w-xs break-all">
                  {l.valorNuevoJson || "-"}
                </td>
              </tr>
            ))}
            {logs.length === 0 && (
              <tr>
                <td colSpan={5} className="px-4 py-8 text-center text-slate-400">
                  Sin eventos registrados aún.
                </td>
              </tr>
            )}
          </tbody>
        </table>
      </div>
    </div>
  );
}

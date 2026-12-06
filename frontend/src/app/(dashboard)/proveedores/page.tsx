"use client";

import React, { useCallback, useEffect, useState } from "react";
import { Truck, Plus, CheckCircle2, AlertTriangle } from "lucide-react";
import { apiFetch, ApiError } from "@/lib/api/client";
import type { Proveedor } from "@/lib/contracts/schemas";

export default function ProveedoresPage() {
  const [list, setList] = useState<Proveedor[]>([]);
  const [nombre, setNombre] = useState("");
  const [telefono, setTelefono] = useState("");
  const [ruc, setRuc] = useState("");
  const [notas, setNotas] = useState("");
  const [msg, setMsg] = useState<{ type: "error" | "success"; text: string } | null>(null);

  const load = useCallback(async () => {
    try {
      setList(await apiFetch<Proveedor[]>("/api/v1/proveedores"));
    } catch (err) {
      if (err instanceof ApiError) setMsg({ type: "error", text: err.message });
    }
  }, []);

  useEffect(() => {
    load();
  }, [load]);

  async function handleAdd(e: React.FormEvent) {
    e.preventDefault();
    setMsg(null);
    try {
      await apiFetch("/api/v1/proveedores", {
        method: "POST",
        body: JSON.stringify({ nombre, telefono: telefono || null, ruc: ruc || null, notas: notas || null }),
      });
      setNombre("");
      setTelefono("");
      setRuc("");
      setNotas("");
      setMsg({ type: "success", text: "Proveedor registrado correctamente." });
      await load();
    } catch (err) {
      if (err instanceof ApiError) setMsg({ type: "error", text: err.message });
    }
  }

  return (
    <div className="space-y-6">
      <div>
        <h1 className="text-xl font-bold text-slate-900">Proveedores</h1>
        <p className="text-xs text-slate-500">
          Catálogo de distribuidoras y proveedores para control de facturas duplicadas (Proveedor + N° Factura).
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

      <form onSubmit={handleAdd} className="rounded-2xl border border-slate-200 bg-white p-5 shadow-sm space-y-3">
        <div className="flex items-center gap-2 text-sm font-bold text-slate-900">
          <Truck className="h-4 w-4 text-emerald-600" />
          Nuevo Proveedor
        </div>
        <div className="grid grid-cols-1 gap-3 sm:grid-cols-4">
          <input
            required
            value={nombre}
            onChange={(e) => setNombre(e.target.value)}
            placeholder="Nombre / Razón Social *"
            className="rounded-xl border border-slate-300 px-3 py-2 text-sm"
          />
          <input
            value={telefono}
            onChange={(e) => setTelefono(e.target.value)}
            placeholder="Teléfono"
            className="rounded-xl border border-slate-300 px-3 py-2 text-sm"
          />
          <input
            value={ruc}
            onChange={(e) => setRuc(e.target.value)}
            placeholder="RUC (opcional)"
            className="rounded-xl border border-slate-300 px-3 py-2 text-sm"
          />
          <input
            value={notas}
            onChange={(e) => setNotas(e.target.value)}
            placeholder="Notas"
            className="rounded-xl border border-slate-300 px-3 py-2 text-sm"
          />
        </div>
        <button
          type="submit"
          className="inline-flex items-center gap-1.5 rounded-xl bg-emerald-600 px-4 py-2 text-xs font-bold text-white hover:bg-emerald-700"
        >
          <Plus className="h-4 w-4" />
          Guardar Proveedor
        </button>
      </form>

      <div className="overflow-x-auto rounded-2xl border border-slate-200 bg-white shadow-sm">
        <table className="w-full text-left text-xs">
          <thead className="bg-slate-50 uppercase text-slate-500">
            <tr>
              <th className="px-4 py-3">Nombre</th>
              <th className="px-4 py-3">Teléfono</th>
              <th className="px-4 py-3">RUC</th>
              <th className="px-4 py-3">Notas</th>
            </tr>
          </thead>
          <tbody className="divide-y divide-slate-100">
            {list.map((p) => (
              <tr key={p.id}>
                <td className="px-4 py-3 font-bold text-slate-900">{p.nombre}</td>
                <td className="px-4 py-3 text-slate-600">{p.telefono || "-"}</td>
                <td className="px-4 py-3 font-mono text-slate-600">{p.ruc || "-"}</td>
                <td className="px-4 py-3 text-slate-500">{p.notas || "-"}</td>
              </tr>
            ))}
            {list.length === 0 && (
              <tr>
                <td colSpan={4} className="px-4 py-8 text-center text-slate-400">
                  Sin proveedores registrados.
                </td>
              </tr>
            )}
          </tbody>
        </table>
      </div>
    </div>
  );
}

"use client";

import React, { useCallback, useEffect, useState } from "react";
import { Settings, Users, Building2, CheckCircle2, AlertTriangle, Save, UserPlus } from "lucide-react";
import { apiFetch, ApiError } from "@/lib/api/client";
import { useAuth } from "@/components/AuthProvider";
import type { ConfiguracionSucursal, UsuarioItem } from "@/lib/contracts/schemas";

export default function ConfiguracionPage() {
  const { config, sucursales, isGlobalAdmin, refreshConfig, refreshAuth } = useAuth();

  const [tab, setTab] = useState<"parametros" | "usuarios" | "sucursales">("parametros");
  const [form, setForm] = useState<ConfiguracionSucursal | null>(null);
  const [usuarios, setUsuarios] = useState<UsuarioItem[]>([]);
  const [msg, setMsg] = useState<{ type: "error" | "success"; text: string } | null>(null);

  // Nuevo Usuario
  const [uNombre, setUNombre] = useState("");
  const [uEmail, setUEmail] = useState("");
  const [uPass, setUPass] = useState("");
  const [uRol, setURol] = useState("Cajero");
  const [uPin, setUPin] = useState("");

  // Nueva Sucursal (AdminGlobal)
  const [sNombre, setSNombre] = useState("");
  const [sDireccion, setSDireccion] = useState("");
  const [sTelefono, setSTelefono] = useState("");

  useEffect(() => {
    if (config) setForm(config);
  }, [config]);

  const loadUsers = useCallback(async () => {
    try {
      setUsuarios(await apiFetch<UsuarioItem[]>("/api/v1/usuarios"));
    } catch {
      // ignore
    }
  }, []);

  useEffect(() => {
    loadUsers();
  }, [loadUsers]);

  async function handleSaveConfig(e: React.FormEvent) {
    e.preventDefault();
    if (!form) return;
    setMsg(null);
    try {
      await apiFetch("/api/v1/configuracion", {
        method: "PUT",
        body: JSON.stringify(form),
      });
      await refreshConfig();
      setMsg({ type: "success", text: "Configuración de sucursal y ticket guardada correctamente." });
    } catch (err) {
      if (err instanceof ApiError) setMsg({ type: "error", text: err.message });
    }
  }

  async function handleCreateUser(e: React.FormEvent) {
    e.preventDefault();
    setMsg(null);
    try {
      await apiFetch("/api/v1/usuarios", {
        method: "POST",
        body: JSON.stringify({
          nombreCompleto: uNombre,
          email: uEmail,
          password: uPass,
          rol: uRol,
          pinSupervisor: uRol !== "Cajero" && uPin ? uPin : null,
        }),
      });
      setUNombre("");
      setUEmail("");
      setUPass("");
      setUPin("");
      setMsg({ type: "success", text: "Usuario creado correctamente." });
      await loadUsers();
    } catch (err) {
      if (err instanceof ApiError) setMsg({ type: "error", text: err.message });
    }
  }

  async function handleCreateSucursal(e: React.FormEvent) {
    e.preventDefault();
    setMsg(null);
    try {
      await apiFetch("/api/v1/sucursales", {
        method: "POST",
        body: JSON.stringify({
          nombre: sNombre,
          nombreComercial: `FarmaDeyMuo - ${sNombre}`,
          direccion: sDireccion,
          telefono: sTelefono,
        }),
      });
      setSNombre("");
      setSDireccion("");
      setSTelefono("");
      setMsg({ type: "success", text: "Sucursal creada correctamente." });
      await refreshAuth();
    } catch (err) {
      if (err instanceof ApiError) setMsg({ type: "error", text: err.message });
    }
  }

  return (
    <div className="space-y-5">
      <div>
        <h1 className="text-xl font-bold text-slate-900">Configuración, Usuarios y Sucursales</h1>
        <p className="text-xs text-slate-500">
          Reglas parametrizables en base de datos (ticket térmico 58/80mm, IVA, tasa USD, márgenes y permisos).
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

      <div className="flex flex-wrap gap-2 border-b border-slate-200 pb-2">
        <button
          type="button"
          onClick={() => setTab("parametros")}
          className={`flex items-center gap-1.5 rounded-xl px-3.5 py-2 text-xs font-semibold ${
            tab === "parametros" ? "bg-emerald-600 text-white" : "bg-white text-slate-600 border border-slate-200"
          }`}
        >
          <Settings className="h-4 w-4" />
          Ticket y Parámetros
        </button>
        <button
          type="button"
          onClick={() => setTab("usuarios")}
          className={`flex items-center gap-1.5 rounded-xl px-3.5 py-2 text-xs font-semibold ${
            tab === "usuarios" ? "bg-emerald-600 text-white" : "bg-white text-slate-600 border border-slate-200"
          }`}
        >
          <Users className="h-4 w-4" />
          Usuarios y Roles
        </button>
        {isGlobalAdmin && (
          <button
            type="button"
            onClick={() => setTab("sucursales")}
            className={`flex items-center gap-1.5 rounded-xl px-3.5 py-2 text-xs font-semibold ${
              tab === "sucursales" ? "bg-emerald-600 text-white" : "bg-white text-slate-600 border border-slate-200"
            }`}
          >
            <Building2 className="h-4 w-4" />
            Sucursales ({sucursales.length})
          </button>
        )}
      </div>

      {tab === "parametros" && form && (
        <form onSubmit={handleSaveConfig} className="rounded-2xl border border-slate-200 bg-white p-6 shadow-sm space-y-5">
          <div className="grid grid-cols-1 gap-4 sm:grid-cols-2 lg:grid-cols-3">
            <div>
              <label className="mb-1 block text-xs font-semibold text-slate-700">Nombre Comercial (Ticket)</label>
              <input
                required
                value={form.nombreComercial}
                onChange={(e) => setForm({ ...form, nombreComercial: e.target.value })}
                className="w-full rounded-xl border border-slate-300 px-3 py-2 text-sm"
              />
            </div>
            <div>
              <label className="mb-1 block text-xs font-semibold text-slate-700">RUC (opcional)</label>
              <input
                value={form.ruc || ""}
                onChange={(e) => setForm({ ...form, ruc: e.target.value })}
                className="w-full rounded-xl border border-slate-300 px-3 py-2 text-sm"
              />
            </div>
            <div>
              <label className="mb-1 block text-xs font-semibold text-slate-700">Teléfono</label>
              <input
                required
                value={form.telefono}
                onChange={(e) => setForm({ ...form, telefono: e.target.value })}
                className="w-full rounded-xl border border-slate-300 px-3 py-2 text-sm"
              />
            </div>
            <div className="sm:col-span-2">
              <label className="mb-1 block text-xs font-semibold text-slate-700">Dirección</label>
              <input
                required
                value={form.direccion}
                onChange={(e) => setForm({ ...form, direccion: e.target.value })}
                className="w-full rounded-xl border border-slate-300 px-3 py-2 text-sm"
              />
            </div>
            <div>
              <label className="mb-1 block text-xs font-semibold text-slate-700">Ancho de Ticket Térmico</label>
              <select
                value={form.anchoTicketMm}
                onChange={(e) => setForm({ ...form, anchoTicketMm: Number(e.target.value) })}
                className="w-full rounded-xl border border-slate-300 px-3 py-2 text-sm"
              >
                <option value={80}>80 mm (Estándar)</option>
                <option value={58}>58 mm (Compacto)</option>
              </select>
            </div>
            <div className="sm:col-span-3">
              <label className="mb-1 block text-xs font-semibold text-slate-700">Mensaje de Pie de Ticket</label>
              <input
                required
                value={form.mensajePieTicket}
                onChange={(e) => setForm({ ...form, mensajePieTicket: e.target.value })}
                className="w-full rounded-xl border border-slate-300 px-3 py-2 text-sm"
              />
            </div>

            <div>
              <label className="mb-1 block text-xs font-semibold text-slate-700">Tasa de Cambio USD (C$ por $1)</label>
              <input
                type="number"
                step="0.0001"
                required
                value={form.tasaCambioUsd}
                onChange={(e) => setForm({ ...form, tasaCambioUsd: Number(e.target.value) })}
                className="w-full rounded-xl border border-slate-300 px-3 py-2 text-sm"
              />
            </div>
            <div>
              <label className="mb-1 block text-xs font-semibold text-slate-700">Porcentaje IVA (%)</label>
              <input
                type="number"
                step="0.01"
                required
                value={form.porcentajeIva}
                onChange={(e) => setForm({ ...form, porcentajeIva: Number(e.target.value) })}
                className="w-full rounded-xl border border-slate-300 px-3 py-2 text-sm"
              />
            </div>
            <div>
              <label className="mb-1 block text-xs font-semibold text-slate-700">Ganancia Sugerida OCR (%)</label>
              <input
                type="number"
                step="0.1"
                required
                value={form.porcentajeGananciaSugerido}
                onChange={(e) => setForm({ ...form, porcentajeGananciaSugerido: Number(e.target.value) })}
                className="w-full rounded-xl border border-slate-300 px-3 py-2 text-sm"
              />
            </div>

            <div>
              <label className="mb-1 block text-xs font-semibold text-slate-700">Tope Descuento Cajero (%)</label>
              <input
                type="number"
                step="0.1"
                required
                value={form.topeDescuentoPorcentaje}
                onChange={(e) => setForm({ ...form, topeDescuentoPorcentaje: Number(e.target.value) })}
                className="w-full rounded-xl border border-slate-300 px-3 py-2 text-sm"
              />
            </div>

            <div className="flex items-center gap-2 pt-5">
              <input
                id="precioIncluyeIva"
                type="checkbox"
                checked={form.precioIncluyeIva}
                onChange={(e) => setForm({ ...form, precioIncluyeIva: e.target.checked })}
                className="h-4 w-4 rounded text-emerald-600"
              />
              <label htmlFor="precioIncluyeIva" className="text-xs font-semibold text-slate-700">
                El precio de venta ya incluye IVA
              </label>
            </div>

            <div className="flex items-center gap-2 pt-5">
              <input
                id="permitirDescuento"
                type="checkbox"
                checked={form.permitirDescuentoCajero}
                onChange={(e) => setForm({ ...form, permitirDescuentoCajero: e.target.checked })}
                className="h-4 w-4 rounded text-emerald-600"
              />
              <label htmlFor="permitirDescuento" className="text-xs font-semibold text-slate-700">
                Permitir descuento a Cajeros sin PIN
              </label>
            </div>
          </div>

          <button
            type="submit"
            className="inline-flex items-center gap-2 rounded-xl bg-emerald-600 px-5 py-2.5 text-xs font-bold text-white hover:bg-emerald-700"
          >
            <Save className="h-4 w-4" />
            Guardar Configuración
          </button>
        </form>
      )}

      {tab === "usuarios" && (
        <div className="space-y-5">
          <form onSubmit={handleCreateUser} className="rounded-2xl border border-slate-200 bg-white p-5 shadow-sm space-y-3">
            <h3 className="text-sm font-bold text-slate-900">Crear Usuario en Sucursal Activa</h3>
            <div className="grid grid-cols-1 gap-3 sm:grid-cols-5">
              <input
                required
                value={uNombre}
                onChange={(e) => setUNombre(e.target.value)}
                placeholder="Nombre completo *"
                className="rounded-xl border border-slate-300 px-3 py-2 text-sm"
              />
              <input
                required
                type="email"
                value={uEmail}
                onChange={(e) => setUEmail(e.target.value)}
                placeholder="Correo electrónico *"
                className="rounded-xl border border-slate-300 px-3 py-2 text-sm"
              />
              <input
                required
                type="password"
                minLength={8}
                value={uPass}
                onChange={(e) => setUPass(e.target.value)}
                placeholder="Contraseña (mín. 8) *"
                className="rounded-xl border border-slate-300 px-3 py-2 text-sm"
              />
              <select
                value={uRol}
                onChange={(e) => setURol(e.target.value)}
                className="rounded-xl border border-slate-300 px-3 py-2 text-sm"
              >
                <option value="Cajero">Cajero / Despachador</option>
                <option value="AdminSucursal">Admin Sucursal</option>
                {isGlobalAdmin && <option value="AdminGlobal">Admin Global</option>}
              </select>
              <input
                type="password"
                disabled={uRol === "Cajero"}
                value={uPin}
                onChange={(e) => setUPin(e.target.value)}
                placeholder={uRol === "Cajero" ? "Sin PIN (Cajero)" : "PIN Supervisor (4-12)"}
                className="rounded-xl border border-slate-300 px-3 py-2 text-sm disabled:bg-slate-100"
              />
            </div>
            <button
              type="submit"
              className="inline-flex items-center gap-1.5 rounded-xl bg-slate-900 px-4 py-2 text-xs font-bold text-white hover:bg-slate-800"
            >
              <UserPlus className="h-4 w-4" />
              Crear Usuario
            </button>
          </form>

          <div className="overflow-x-auto rounded-2xl border border-slate-200 bg-white shadow-sm">
            <table className="w-full text-left text-xs">
              <thead className="bg-slate-50 uppercase text-slate-500">
                <tr>
                  <th className="px-4 py-3">Nombre</th>
                  <th className="px-4 py-3">Correo</th>
                  <th className="px-4 py-3">Rol</th>
                  <th className="px-4 py-3">Sucursal</th>
                  <th className="px-4 py-3">PIN Supervisor</th>
                  <th className="px-4 py-3">Estado</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-slate-100">
                {usuarios.map((u) => (
                  <tr key={u.id}>
                    <td className="px-4 py-3 font-bold text-slate-900">{u.nombreCompleto}</td>
                    <td className="px-4 py-3">{u.email}</td>
                    <td className="px-4 py-3 font-semibold">{u.rol}</td>
                    <td className="px-4 py-3">{u.sucursalNombre}</td>
                    <td className="px-4 py-3">{u.tienePinSupervisor ? "Configurado" : "No"}</td>
                    <td className="px-4 py-3">
                      <span className={`rounded-full px-2 py-0.5 font-semibold ${u.activo ? "bg-emerald-100 text-emerald-800" : "bg-red-100 text-red-700"}`}>
                        {u.activo ? "Activo" : "Inactivo"}
                      </span>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </div>
      )}

      {tab === "sucursales" && isGlobalAdmin && (
        <div className="space-y-5">
          <form onSubmit={handleCreateSucursal} className="rounded-2xl border border-slate-200 bg-white p-5 shadow-sm space-y-3">
            <h3 className="text-sm font-bold text-slate-900">Agregar Nueva Sucursal</h3>
            <div className="grid grid-cols-1 gap-3 sm:grid-cols-3">
              <input
                required
                value={sNombre}
                onChange={(e) => setSNombre(e.target.value)}
                placeholder="Nombre de sucursal *"
                className="rounded-xl border border-slate-300 px-3 py-2 text-sm"
              />
              <input
                value={sDireccion}
                onChange={(e) => setSDireccion(e.target.value)}
                placeholder="Dirección"
                className="rounded-xl border border-slate-300 px-3 py-2 text-sm"
              />
              <input
                value={sTelefono}
                onChange={(e) => setSTelefono(e.target.value)}
                placeholder="Teléfono"
                className="rounded-xl border border-slate-300 px-3 py-2 text-sm"
              />
            </div>
            <button
              type="submit"
              className="rounded-xl bg-emerald-600 px-4 py-2 text-xs font-bold text-white hover:bg-emerald-700"
            >
              Crear Sucursal
            </button>
          </form>

          <div className="grid grid-cols-1 gap-3 sm:grid-cols-3">
            {sucursales.map((s) => (
              <div key={s.id} className="rounded-xl border border-slate-200 bg-white p-4 shadow-sm">
                <p className="font-bold text-slate-900">{s.nombre}</p>
                <p className="text-xs text-emerald-700 mt-1">{s.activa ? "Activa" : "Inactiva"}</p>
              </div>
            ))}
          </div>
        </div>
      )}
    </div>
  );
}

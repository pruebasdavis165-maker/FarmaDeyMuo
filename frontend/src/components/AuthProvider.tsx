"use client";

import React, { createContext, useCallback, useContext, useEffect, useState } from "react";
import { useRouter } from "next/navigation";
import { apiFetch, setActiveSucursalHeader } from "@/lib/api/client";
import type { AuthUser, ConfiguracionSucursal, Sucursal } from "@/lib/contracts/schemas";

interface AuthContextValue {
  user: AuthUser | null;
  config: ConfiguracionSucursal | null;
  sucursales: Sucursal[];
  loading: boolean;
  isAdmin: boolean;
  isGlobalAdmin: boolean;
  refreshAuth: () => Promise<void>;
  refreshConfig: () => Promise<void>;
  switchSucursal: (sucursalId: string) => Promise<void>;
  logout: () => Promise<void>;
}

const AuthContext = createContext<AuthContextValue | null>(null);

export function AuthProvider({ children }: { children: React.ReactNode }) {
  const router = useRouter();
  const [user, setUser] = useState<AuthUser | null>(null);
  const [config, setConfig] = useState<ConfiguracionSucursal | null>(null);
  const [sucursales, setSucursales] = useState<Sucursal[]>([]);
  const [loading, setLoading] = useState(true);

  const loadAll = useCallback(async () => {
    try {
      const me = await apiFetch<AuthUser>("/api/v1/auth/me");
      setUser(me);
      const [cfg, sucs] = await Promise.all([
        apiFetch<ConfiguracionSucursal>("/api/v1/configuracion"),
        apiFetch<Sucursal[]>("/api/v1/sucursales"),
      ]);
      setConfig(cfg);
      setSucursales(sucs);
    } catch {
      setUser(null);
      setConfig(null);
    } finally {
      setLoading(false);
    }
  }, []);

  useEffect(() => {
    loadAll();
  }, [loadAll]);

  const refreshConfig = useCallback(async () => {
    const cfg = await apiFetch<ConfiguracionSucursal>("/api/v1/configuracion");
    setConfig(cfg);
  }, []);

  const switchSucursal = useCallback(
    async (sucursalId: string) => {
      setActiveSucursalHeader(sucursalId);
      setLoading(true);
      await loadAll();
    },
    [loadAll]
  );

  const logout = useCallback(async () => {
    try {
      await apiFetch("/api/v1/auth/logout", { method: "POST", skipAuthRefresh: true });
    } catch {
      // ignore
    }
    setActiveSucursalHeader(null);
    setUser(null);
    setConfig(null);
    router.push("/login");
  }, [router]);

  const isGlobalAdmin = user?.rol === "AdminGlobal";
  const isAdmin = user?.rol === "AdminGlobal" || user?.rol === "AdminSucursal";

  return (
    <AuthContext.Provider
      value={{
        user,
        config,
        sucursales,
        loading,
        isAdmin,
        isGlobalAdmin,
        refreshAuth: loadAll,
        refreshConfig,
        switchSucursal,
        logout,
      }}
    >
      {children}
    </AuthContext.Provider>
  );
}

export function useAuth() {
  const ctx = useContext(AuthContext);
  if (!ctx) throw new Error("useAuth debe usarse dentro de AuthProvider");
  return ctx;
}

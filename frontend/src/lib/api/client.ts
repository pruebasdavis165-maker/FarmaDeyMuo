// Cliente HTTP con auto-refresh JWT (cookies HttpOnly), soporte multi-sucursal y detección de Cold Start de Render

type ColdStartListener = (connecting: boolean) => void;
const listeners = new Set<ColdStartListener>();

export function subscribeColdStart(fn: ColdStartListener): () => void {
  listeners.add(fn);
  return () => listeners.delete(fn);
}

function notifyColdStart(connecting: boolean) {
  listeners.forEach((fn) => fn(connecting));
}

export class ApiError extends Error {
  status: number;
  code: string;
  errors?: Record<string, string[]>;

  constructor(message: string, status: number, code = "API_ERROR", errors?: Record<string, string[]>) {
    super(message);
    this.status = status;
    this.code = code;
    this.errors = errors;
  }
}

let activeSucursalOverride: string | null = null;
export function setActiveSucursalHeader(sucursalId: string | null) {
  activeSucursalOverride = sucursalId;
}

let refreshPromise: Promise<boolean> | null = null;

async function tryRefreshSession(): Promise<boolean> {
  if (!refreshPromise) {
    refreshPromise = fetch("/api/backend/api/v1/auth/refresh", {
      method: "POST",
      credentials: "include",
    })
      .then((res) => res.ok)
      .catch(() => false)
      .finally(() => {
        refreshPromise = null;
      });
  }
  return refreshPromise;
}

export async function apiFetch<T>(
  path: string,
  options: RequestInit & { skipAuthRefresh?: boolean } = {}
): Promise<T> {
  const url = path.startsWith("/api/backend") ? path : `/api/backend${path}`;
  const headers = new Headers(options.headers);

  if (!(options.body instanceof FormData) && !headers.has("Content-Type")) {
    headers.set("Content-Type", "application/json");
  }
  if (activeSucursalOverride) {
    headers.set("X-Sucursal-Id", activeSucursalOverride);
  }

  // Indicador visual si el backend en Render está despertando (Cold Start > 2.5s)
  const slowTimer = setTimeout(() => notifyColdStart(true), 2500);

  try {
    let response = await fetch(url, {
      ...options,
      headers,
      credentials: "include",
    });

    if (response.status === 401 && !options.skipAuthRefresh && !path.includes("/auth/login") && !path.includes("/auth/refresh")) {
      const refreshed = await tryRefreshSession();
      if (refreshed) {
        response = await fetch(url, {
          ...options,
          headers,
          credentials: "include",
        });
      }
    }

    if (response.status === 502 || response.status === 503) {
      notifyColdStart(true);
    } else {
      notifyColdStart(false);
    }

    if (!response.ok) {
      let data: { message?: string; code?: string; errors?: Record<string, string[]> } = {};
      try {
        data = await response.json();
      } catch {
        // non-JSON response
      }
      throw new ApiError(
        data.message || `Error del servidor (${response.status})`,
        response.status,
        data.code || "HTTP_ERROR",
        data.errors
      );
    }

    if (response.status === 204) return undefined as T;
    return (await response.json()) as T;
  } catch (err) {
    if (err instanceof ApiError) throw err;
    notifyColdStart(true);
    throw new ApiError("Conectando con el servidor... Por favor intenta nuevamente en unos segundos.", 503, "NETWORK_ERROR");
  } finally {
    clearTimeout(slowTimer);
  }
}

export async function pingBackendHealth(): Promise<boolean> {
  try {
    const res = await fetch("/api/backend/health", { cache: "no-store" });
    if (res.ok) {
      notifyColdStart(false);
      return true;
    }
    return false;
  } catch {
    return false;
  }
}

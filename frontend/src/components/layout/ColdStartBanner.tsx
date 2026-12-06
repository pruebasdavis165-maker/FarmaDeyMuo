"use client";

import { useEffect, useState } from "react";
import { Loader2, WifiOff } from "lucide-react";
import { pingBackendHealth, subscribeColdStart } from "@/lib/api/client";

export function ColdStartBanner() {
  const [connecting, setConnecting] = useState(false);

  useEffect(() => {
    const unsub = subscribeColdStart((status) => setConnecting(status));
    return unsub;
  }, []);

  useEffect(() => {
    if (!connecting) return;
    const interval = setInterval(async () => {
      const ok = await pingBackendHealth();
      if (ok) setConnecting(false);
    }, 4000);
    return () => clearInterval(interval);
  }, [connecting]);

  if (!connecting) return null;

  return (
    <div className="no-print fixed bottom-4 right-4 z-50 flex items-center gap-3 rounded-xl border border-amber-300 bg-amber-50 px-4 py-3 text-sm font-medium text-amber-900 shadow-lg">
      <Loader2 className="h-4 w-4 animate-spin text-amber-600" />
      <WifiOff className="h-4 w-4 text-amber-600" />
      <span>Conectando con el servidor (activando backend, espera unos segundos)...</span>
    </div>
  );
}

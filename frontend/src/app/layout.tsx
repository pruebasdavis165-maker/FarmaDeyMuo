import type { Metadata } from "next";
import "./globals.css";
import { ColdStartBanner } from "@/components/layout/ColdStartBanner";

export const metadata: Metadata = {
  title: `${process.env.NEXT_PUBLIC_APP_NAME || "FarmaDeyMuo"} — Sistema de Farmacia`,
  description: "Sistema POS, Inventario FEFO, Escaneo OCR de Facturas y Reportes de Rentabilidad.",
};

export default function RootLayout({ children }: { children: React.ReactNode }) {
  return (
    <html lang="es">
      <body className="antialiased">
        {children}
        <ColdStartBanner />
      </body>
    </html>
  );
}

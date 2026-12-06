"use client";

import { Printer, X } from "lucide-react";
import type { VentaTicket } from "@/lib/contracts/schemas";
import { formatDateTime, formatMoney } from "@/lib/utils/format";

interface Props {
  ticket: VentaTicket | null;
  onClose: () => void;
}

export function ThermalTicketModal({ ticket, onClose }: Props) {
  if (!ticket) return null;

  const widthClass = ticket.encabezado.anchoTicketMm === 58 ? "ticket-58mm max-w-[240px]" : "ticket-80mm max-w-[320px]";
  const sym = ticket.encabezado.simboloMoneda || "C$";

  return (
    <div className="fixed inset-0 z-50 flex items-center justify-center bg-slate-900/60 p-4">
      <div className="flex max-h-[92vh] w-full max-w-md flex-col rounded-2xl bg-white shadow-2xl">
        <div className="no-print flex items-center justify-between border-b border-slate-200 px-5 py-3.5">
          <h3 className="text-sm font-bold text-slate-900">
            Ticket {ticket.numeroTicket} ({ticket.encabezado.anchoTicketMm} mm)
          </h3>
          <button type="button" onClick={onClose} className="rounded-lg p-1 text-slate-500 hover:bg-slate-100">
            <X className="h-5 w-5" />
          </button>
        </div>

        <div className="overflow-y-auto bg-slate-100 p-5 flex justify-center">
          <div
            id="thermal-ticket-print-area"
            className={`${widthClass} w-full rounded bg-white p-4 font-mono text-xs text-slate-900 shadow border border-slate-200`}
          >
            <div className="text-center border-b border-dashed border-slate-400 pb-2 mb-2">
              <p className="font-bold text-sm uppercase">{ticket.encabezado.nombreComercial}</p>
              {ticket.encabezado.ruc && <p>RUC: {ticket.encabezado.ruc}</p>}
              <p>{ticket.encabezado.direccion}</p>
              <p>Tel: {ticket.encabezado.telefono}</p>
            </div>

            <div className="mb-2 space-y-0.5 border-b border-dashed border-slate-400 pb-2 text-[11px]">
              <p>
                <strong>Ticket:</strong> {ticket.numeroTicket}
                {ticket.estado === "Anulada" && " [ANULADA]"}
              </p>
              <p>
                <strong>Fecha:</strong> {formatDateTime(ticket.fechaUtc)}
              </p>
              <p>
                <strong>Cajero:</strong> {ticket.cajeroNombre}
              </p>
            </div>

            <table className="w-full text-[11px] mb-2">
              <thead>
                <tr className="border-b border-dashed border-slate-400 text-left">
                  <th className="py-1">Cant/Desc</th>
                  <th className="py-1 text-right">Subt.</th>
                </tr>
              </thead>
              <tbody>
                {ticket.detalles.map((d, idx) => (
                  <tr key={idx} className="border-b border-dotted border-slate-200">
                    <td className="py-1 pr-2">
                      <div>{d.nombreProducto}</div>
                      <div className="text-[10px] text-slate-600">
                        {d.cantidadPresentacion} {d.unidadVendida} x {formatMoney(d.precioUnitarioVenta, sym)}{" "}
                        {d.esExentoIva ? "(E)" : "(G)"}
                      </div>
                    </td>
                    <td className="py-1 text-right align-top whitespace-nowrap">
                      {formatMoney(d.subtotalLinea, sym)}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>

            <div className="space-y-1 border-t border-dashed border-slate-400 pt-2 text-[11px]">
              <div className="flex justify-between">
                <span>Subtotal:</span>
                <span>{formatMoney(ticket.subtotal, sym)}</span>
              </div>
              {ticket.descuento > 0 && (
                <div className="flex justify-between">
                  <span>Descuento:</span>
                  <span>-{formatMoney(ticket.descuento, sym)}</span>
                </div>
              )}
              {ticket.ivaCalculado > 0 && (
                <div className="flex justify-between">
                  <span>IVA incluido:</span>
                  <span>{formatMoney(ticket.ivaCalculado, sym)}</span>
                </div>
              )}
              <div className="flex justify-between font-bold text-sm border-t border-dashed border-slate-400 pt-1">
                <span>TOTAL:</span>
                <span>{formatMoney(ticket.total, sym)}</span>
              </div>
              <div className="flex justify-between pt-1">
                <span>Efectivo ({ticket.monedaPago}):</span>
                <span>
                  {ticket.monedaPago === "USD"
                    ? `$ ${ticket.montoRecibido.toFixed(2)} (${formatMoney(ticket.montoRecibidoCordobas, sym)})`
                    : formatMoney(ticket.montoRecibido, sym)}
                </span>
              </div>
              <div className="flex justify-between font-semibold">
                <span>Vuelto ({sym}):</span>
                <span>{formatMoney(ticket.vueltoCordobas, sym)}</span>
              </div>
            </div>

            {ticket.motivoAnulacion && (
              <div className="mt-2 border border-dashed border-slate-500 p-1.5 text-center text-[10px]">
                ANULADA: {ticket.motivoAnulacion}
              </div>
            )}

            <div className="mt-3 border-t border-dashed border-slate-400 pt-2 text-center text-[10px]">
              <p>(E) Exento IVA · (G) Gravado IVA</p>
              <p className="mt-1 font-medium">{ticket.encabezado.mensajePieTicket}</p>
            </div>
          </div>
        </div>

        <div className="no-print flex items-center justify-end gap-2 border-t border-slate-200 px-5 py-3.5">
          <button
            type="button"
            onClick={onClose}
            className="rounded-xl border border-slate-300 px-4 py-2 text-xs font-semibold text-slate-700 hover:bg-slate-50"
          >
            Cerrar
          </button>
          <button
            type="button"
            onClick={() => window.print()}
            className="flex items-center gap-2 rounded-xl bg-emerald-600 px-4 py-2 text-xs font-semibold text-white hover:bg-emerald-700"
          >
            <Printer className="h-4 w-4" />
            Imprimir Ticket
          </button>
        </div>
      </div>
    </div>
  );
}

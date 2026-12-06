# FarmaDeyMuo — Sistema Integral de Gestión de Farmacia

Monorepo modular listo para multi-sucursal, diseñado para operación real de mostrador en Nicaragua y despliegue gratuito en **Vercel + Render (Docker) + Supabase**.

## Módulos Implementados

- **Roles y Seguridad**: `AdminGlobal`, `AdminSucursal`, `Cajero`. JWT (15 min) + Refresh Token (7 días con rotación y detección de reutilización) en cookies `HttpOnly` First-Party, Argon2id para contraseñas y PIN supervisor, EF Core Global Query Filters (Anti-IDOR), Rate Limiting y `AuditLog` automático vía interceptor.
- **Módulo A — Catálogo Mixto e Inventario FEFO**: Registro diferenciado (`Farmacia` vs `Productos Varios`), venta fraccionada (`Unidad` / `Blíster` / `Caja`), descuento automático FEFO, SKU automático (`FAR-XXXX` / `VAR-XXXX`), alertas de stock mínimo y vencimientos (30/60/90 días) y ajustes con motivo obligatorio.
- **Módulo B — Escaneo OCR Móvil de Facturas**: Captura desde cámara móvil (`capture="environment"`), compresión en cliente `< 200 KB`, validación de Magic Bytes (`<= 2 MB`), interfaz `IOcrFacturaService` (Gemini API + Mock), tabla editable, control de duplicados (`Proveedor + N° Factura`), alerta de subida de costo y respaldo en Supabase Storage privado con Signed URLs.
- **Módulo C — Punto de Venta (Solo Efectivo) y Caja**: Búsqueda rápida / lector USB, cobro exclusivo en efectivo (`C$` con opción `USD` y vuelto en `C$`), idempotencia (`IdempotencyKey`) contra doble clic y cold start de Render, ticket térmico `@media print` (58 mm / 80 mm), apertura/egresos/arqueo de caja y anulación con PIN de Administrador.
- **Módulo D — Rentabilidad y Auditoría**: Utilidad histórica exacta (`CostoUnitario` congelado por venta), desglose `Farmacia` vs `Productos Varios`, valorización de inventario y visor de auditoría.

## Inicio Rápido

Consulta [DEPLOY.md](./DEPLOY.md) para levantar el sistema en Docker conectado a Supabase o desplegarlo en cuentas nuevas de GitHub, Supabase, Render y Vercel.

# Guía de Despliegue Portable en Cuenta Nueva (GitHub + Supabase + Render + Vercel)

Este proyecto fue diseñado con **cero secretos en código**, migraciones EF Core versionadas y `DbInitializer` idempotente para que puedas subirlo a **otra cuenta completamente nueva** y dejarlo en producción en pocos minutos.

---

## Paso 1: Subir el repositorio a tu nueva cuenta de GitHub

```bash
git remote set-url origin https://github.com/<TU_NUEVA_CUENTA>/<TU_NUEVO_REPO>.git
git add .
git commit -m "feat: sistema de farmacia FarmaDeyMuo completo"
git push -u origin main
```

---

## Paso 2: Crear Base de Datos y Storage Privado en Supabase (Cuenta Nueva)

1. Crea un proyecto nuevo en [Supabase](https://supabase.com).
2. Ve a **Project Settings → Database → Connect → Transaction Pooler (Supavisor, puerto `6543`)** y construye tu cadena de conexión para `.NET`:
   ```text
   Host=aws-0-<REGION>.pooler.supabase.com;Port=6543;Database=postgres;Username=postgres.<PROJECT_REF>;Password=<TU_PASSWORD>;SSL Mode=Require;Trust Server Certificate=true;Pooling=true;Max Auto Prepare=0;No Reset On Close=true
   ```
   > **Importante**: `Max Auto Prepare=0;No Reset On Close=true` garantiza compatibilidad total con Supavisor en Transaction Mode y cuida el límite gratuito de conexiones.
3. Ve a **Storage → New Bucket**:
   - Nombre: `facturas-privadas`
   - **Public bucket**: **DESACTIVADO** (bucket 100% privado; solo `.NET` genera Signed URLs temporales).
4. Copia tu `Project URL` y tu `service_role` key desde **Project Settings → API** (nunca la pongas en el frontend).

---

## Paso 3: Desplegar el Backend en Render (Docker)

1. Entra a tu nueva cuenta en [Render](https://render.com) → **New → Blueprint** y conecta tu nuevo repositorio de GitHub.
2. Render detectará automáticamente `render.yaml` (`rootDir: backend`, `Dockerfile`, `healthCheckPath: /health`).
3. Completa las variables marcadas `sync: false`:
   - `ConnectionStrings__DefaultConnection`: cadena de Supavisor del Paso 2.
   - `Seed__AdminEmail`: correo del Dueño (Admin Global inicial).
   - `Seed__AdminPassword`: contraseña segura inicial.
   - `Seed__AdminPin`: PIN numérico (4-12 dígitos) para anular ventas y autorizar descuentos.
   - `Supabase__Url`: URL de tu proyecto Supabase.
   - `Supabase__ServiceRoleKey`: clave `service_role` de Supabase.
   - `Gemini__ApiKey`: tu API Key gratuita de [Google AI Studio](https://aistudio.google.com) (o cambia `Ocr__Provider=Mock` si quieres probar sin API key).
   - `Cors__AllowedOrigins`: URL de tu frontend en Vercel (ej. `https://tu-farmacia.vercel.app`).
4. Al arrancar por primera vez, el backend aplicará automáticamente las migraciones EF Core y creará **"Casa Matriz"** + tu **Admin Global**.
5. Verifica que `https://<tu-api>.onrender.com/health` responda `"status": "healthy"`.

---

## Paso 4: Desplegar el Frontend en Vercel

1. Entra a tu nueva cuenta en [Vercel](https://vercel.com) → **Add New Project** → importa tu nuevo repositorio.
2. Configura **Root Directory** = `frontend`.
3. Agrega las variables de entorno:
   - `BACKEND_INTERNAL_URL`: `https://<tu-api>.onrender.com` (sin `/` al final).
   - `NEXT_PUBLIC_APP_NAME`: `FarmaDeyMuo` (o el nombre de tu farmacia).
4. Pulsa **Deploy**.
   - Gracias al proxy First-Party (`/api/backend/[...path]`), las cookies `HttpOnly` de JWT y Refresh Token funcionan sin bloqueos en Chrome, Edge y Safari móvil (iOS/Android).

---

## Paso 5: Activar CI/CD Continuo en GitHub Actions (Opcional)

El archivo `.github/workflows/ci-cd.yml` ejecuta automáticamente en cada push/PR:
- Compilación y pruebas automatizadas `.NET 10` (`dotnet test`).
- Verificación de build del `backend/Dockerfile`.
- `typecheck`, `lint` y `build` de Next.js.

Si deseas que el push a `main` también dispare despliegues solo después de pasar todas las pruebas, agrega estos **GitHub Repository Secrets** en tu nueva cuenta (`Settings → Secrets and variables → Actions`):
- `RENDER_DEPLOY_HOOK_URL`: (Render Service → Settings → Deploy Hook)
- `VERCEL_DEPLOY_HOOK_URL`: (Vercel Project → Settings → Git → Deploy Hooks)

---

## Desarrollo Local con Docker conectado a Supabase

1. Copia `.env.example` a `.env` en la raíz del proyecto y pega tus credenciales de Supabase (`ConnectionStrings__DefaultConnection`, `Supabase__Url`, `Supabase__ServiceRoleKey`, `Gemini__ApiKey`).
2. Levanta todo el sistema con Docker:
   ```bash
   docker compose up --build
   ```
3. Abre `http://localhost:3000` (Frontend) y `http://localhost:8080/scalar/v1` (Documentación OpenAPI del Backend en desarrollo).
4. **Impresión térmica sin diálogo (mostrador)**: abre Chrome/Edge con el flag `--kiosk-printing` y selecciona `58 mm` o `80 mm` en **Configuración → Ticket y Parámetros**.

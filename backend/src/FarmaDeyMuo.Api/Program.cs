using System.Text;
using System.Threading.RateLimiting;
using FarmaDeyMuo.Api.Common;
using FarmaDeyMuo.Api.Common.Auth;
using FarmaDeyMuo.Api.Common.Domain;
using FarmaDeyMuo.Api.Common.Ocr;
using FarmaDeyMuo.Api.Common.Persistence;
using FarmaDeyMuo.Api.Common.Storage;
using FarmaDeyMuo.Api.Modules.Auditoria;
using FarmaDeyMuo.Api.Modules.Auth;
using FarmaDeyMuo.Api.Modules.Caja;
using FarmaDeyMuo.Api.Modules.FacturasOcr;
using FarmaDeyMuo.Api.Modules.Inventario;
using FarmaDeyMuo.Api.Modules.Proveedores;
using FarmaDeyMuo.Api.Modules.Reportes;
using FarmaDeyMuo.Api.Modules.Sucursales;
using FarmaDeyMuo.Api.Modules.Ventas;
using FluentValidation;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

// --- Configuración tipada ---
builder.Services.Configure<JwtOptions>(builder.Configuration.GetSection(JwtOptions.SectionName));
builder.Services.Configure<CookieSettings>(builder.Configuration.GetSection(CookieSettings.SectionName));
builder.Services.Configure<StorageOptions>(builder.Configuration.GetSection(StorageOptions.SectionName));
builder.Services.Configure<SupabaseStorageOptions>(builder.Configuration.GetSection(SupabaseStorageOptions.SectionName));
builder.Services.Configure<OcrOptions>(builder.Configuration.GetSection(OcrOptions.SectionName));
builder.Services.Configure<GeminiOptions>(builder.Configuration.GetSection(GeminiOptions.SectionName));

// --- Servicios Core & Seguridad ---
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUserService, HttpCurrentUserService>();
builder.Services.AddSingleton<IPasswordHasher, Argon2PasswordHasher>();
builder.Services.AddSingleton<IJwtTokenService, JwtTokenService>();
builder.Services.AddScoped<AuditSaveChangesInterceptor>();

// --- Base de Datos PostgreSQL (Supavisor compatible) ---
var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? "Host=localhost;Port=5432;Database=farmadeymuo;Username=postgres;Password=postgres;Pooling=true;Max Auto Prepare=0;No Reset On Close=true";

builder.Services.AddDbContext<AppDbContext>((sp, options) =>
{
    var auditInterceptor = sp.GetRequiredService<AuditSaveChangesInterceptor>();
    options.UseNpgsql(connectionString, npgsql =>
    {
        npgsql.EnableRetryOnFailure(3, TimeSpan.FromSeconds(5), null);
    })
    .AddInterceptors(auditInterceptor);
});

// --- Servicios de Negocio & Inversión de Dependencias (REQ-FLEX-02) ---
builder.Services.AddScoped<InventarioService>();
builder.Services.AddScoped<VentasService>();

var storageProvider = builder.Configuration.GetValue<string>("Storage:Provider") ?? "Local";
if (string.Equals(storageProvider, "Supabase", StringComparison.OrdinalIgnoreCase))
    builder.Services.AddHttpClient<IFileStorageService, SupabaseStorageService>();
else
    builder.Services.AddSingleton<IFileStorageService, LocalDevStorageService>();

var ocrProvider = builder.Configuration.GetValue<string>("Ocr:Provider") ?? "Mock";
if (string.Equals(ocrProvider, "Gemini", StringComparison.OrdinalIgnoreCase))
    builder.Services.AddHttpClient<IOcrFacturaService, GeminiOcrFacturaService>();
else
    builder.Services.AddSingleton<IOcrFacturaService, MockOcrFacturaService>();

// --- FluentValidation ---
builder.Services.AddValidatorsFromAssemblyContaining<Program>();

// --- Autenticación JWT (lee cookie HttpOnly o header Authorization Bearer) ---
var jwtSection = builder.Configuration.GetSection(JwtOptions.SectionName).Get<JwtOptions>() ?? new JwtOptions();
var jwtSecret = string.IsNullOrWhiteSpace(jwtSection.Secret)
    ? "DEV_FALLBACK_SECRET_KEY_REPLACE_IN_PRODUCTION_WITH_64_CHARS_MINIMUM!!"
    : jwtSection.Secret;

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = jwtSection.Issuer,
            ValidAudience = jwtSection.Audience,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSecret)),
            ClockSkew = TimeSpan.FromSeconds(30)
        };

        options.Events = new JwtBearerEvents
        {
            OnMessageReceived = context =>
            {
                if (string.IsNullOrEmpty(context.Token) &&
                    context.Request.Cookies.TryGetValue(JwtTokenService.AccessCookieName, out var cookieToken))
                {
                    context.Token = cookieToken;
                }
                return Task.CompletedTask;
            }
        };
    });

// --- Políticas explícitas de Autorización (Anti-IDOR + Roles) ---
builder.Services.AddAuthorizationBuilder()
    .AddPolicy(AuthPolicies.AdminGlobalOnly, p => p.RequireRole(nameof(RolUsuario.AdminGlobal)))
    .AddPolicy(AuthPolicies.AdminAny, p => p.RequireRole(nameof(RolUsuario.AdminGlobal), nameof(RolUsuario.AdminSucursal)))
    .AddPolicy(AuthPolicies.PosOperator, p => p.RequireRole(nameof(RolUsuario.AdminGlobal), nameof(RolUsuario.AdminSucursal), nameof(RolUsuario.Cajero)));

// --- Rate Limiting en /api/v1/auth/* y /api/v1/facturas/escanear ---
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddFixedWindowLimiter("auth", limiter =>
    {
        limiter.PermitLimit = 10;
        limiter.Window = TimeSpan.FromMinutes(1);
        limiter.QueueLimit = 0;
    });
    options.AddFixedWindowLimiter("ocr", limiter =>
    {
        limiter.PermitLimit = 12;
        limiter.Window = TimeSpan.FromMinutes(1);
        limiter.QueueLimit = 0;
    });
});

// --- CORS ---
var allowedOrigins = (builder.Configuration.GetValue<string>("Cors:AllowedOrigins") ?? "http://localhost:3000")
    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

builder.Services.AddCors(options =>
{
    options.AddPolicy("FrontendPolicy", policy =>
    {
        policy.WithOrigins(allowedOrigins)
            .AllowAnyHeader()
            .AllowAnyMethod()
            .AllowCredentials();
    });
});

builder.Services.AddOpenApi();

var app = builder.Build();

app.UseMiddleware<ApiExceptionMiddleware>();
app.UseCors("FrontendPolicy");
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapScalarApiReference();
}

// --- Endpoint /health (Render Health Check + Frontend Cold Start Wakeup) ---
app.MapGet("/health", async (AppDbContext db, CancellationToken ct) =>
{
    var dbOk = false;
    try { dbOk = await db.Database.CanConnectAsync(ct); } catch { dbOk = false; }
    return Results.Ok(new
    {
        status = dbOk ? "healthy" : "degraded",
        database = dbOk ? "connected" : "unreachable",
        timestampUtc = DateTime.UtcNow,
        service = "FarmaDeyMuo.Api"
    });
}).AllowAnonymous().WithTags("Health");

// --- Módulos API v1 (REQ-FLEX-04) ---
app.MapAuthEndpoints();
app.MapSucursalesEndpoints();
app.MapProveedoresEndpoints();
app.MapInventarioEndpoints();
app.MapCajaEndpoints();
app.MapVentasEndpoints();
app.MapFacturasOcrEndpoints();
app.MapReportesEndpoints();
app.MapAuditoriaEndpoints();

// --- Inicialización idempotente (Migraciones + Casa Matriz + Admin Global) ---
if (!app.Environment.IsEnvironment("Testing"))
{
    try
    {
        await DbInitializer.InitializeAsync(app.Services, app.Configuration, app.Logger);
    }
    catch (Exception ex)
    {
        app.Logger.LogError(ex, "No se pudo inicializar la base de datos al arrancar. Verifica ConnectionStrings__DefaultConnection.");
    }
}

app.Run();

public partial class Program;

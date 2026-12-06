using FarmaDeyMuo.Api.Common.Auth;
using FarmaDeyMuo.Api.Common.Domain;
using Microsoft.EntityFrameworkCore;

namespace FarmaDeyMuo.Api.Common.Persistence;

public class SeedOptions
{
    public const string SectionName = "Seed";
    public string SucursalNombre { get; set; } = "Casa Matriz";
    public string AdminEmail { get; set; } = "admin@farmadeymuo.local";
    public string AdminNombre { get; set; } = "Administrador Global";
    public string AdminPassword { get; set; } = "Admin123!ChangeMe";
    public string AdminPin { get; set; } = "1234";
}

/// <summary>
/// Inicializador idempotente para despliegues en cuentas nuevas.
/// Crea la sucursal "Casa Matriz", su ConfiguracionSucursal y el Admin Global inicial desde variables de entorno.
/// </summary>
public static class DbInitializer
{
    public static async Task InitializeAsync(
        IServiceProvider services,
        IConfiguration configuration,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher>();

        var autoMigrate = configuration.GetValue<bool>("Database:AutoMigrate", true);
        if (autoMigrate && db.Database.IsRelational())
        {
            logger.LogInformation("Aplicando migraciones de Entity Framework Core...");
            await db.Database.MigrateAsync(cancellationToken);
        }

        var seed = configuration.GetSection(SeedOptions.SectionName).Get<SeedOptions>() ?? new SeedOptions();

        var sucursal = await db.Sucursales
            .IgnoreQueryFilters()
            .Include(s => s.Configuracion)
            .FirstOrDefaultAsync(s => s.Nombre == seed.SucursalNombre, cancellationToken);

        if (sucursal == null)
        {
            sucursal = new Sucursal
            {
                Nombre = seed.SucursalNombre,
                Activa = true,
                Configuracion = new ConfiguracionSucursal
                {
                    NombreComercial = "FarmaDeyMuo",
                    Direccion = "Managua, Nicaragua",
                    Telefono = "0000-0000",
                    MensajePieTicket = "¡Gracias por su compra!",
                    AnchoTicketMm = 80,
                    MonedaBase = "NIO",
                    SimboloMoneda = "C$",
                    TasaCambioUsd = 36.6243m,
                    PorcentajeIva = 15.00m,
                    PrecioIncluyeIva = true,
                    PorcentajeGananciaSugerido = 30.00m,
                    PermitirDescuentoCajero = false,
                    TopeDescuentoPorcentaje = 10.00m,
                    DiasAlertaVencimiento1 = 30,
                    DiasAlertaVencimiento2 = 60,
                    DiasAlertaVencimiento3 = 90
                }
            };

            db.Sucursales.Add(sucursal);
            await db.SaveChangesAsync(cancellationToken);
            logger.LogInformation("Sucursal inicial '{Nombre}' creada.", sucursal.Nombre);
        }

        var normalizedEmail = seed.AdminEmail.Trim().ToLowerInvariant();
        var adminExists = await db.Usuarios
            .IgnoreQueryFilters()
            .AnyAsync(u => u.Email == normalizedEmail, cancellationToken);

        if (!adminExists)
        {
            var admin = new Usuario
            {
                SucursalId = sucursal.Id,
                NombreCompleto = seed.AdminNombre,
                Email = normalizedEmail,
                PasswordHash = hasher.Hash(seed.AdminPassword),
                PinSupervisorHash = hasher.Hash(seed.AdminPin),
                Rol = RolUsuario.AdminGlobal,
                Activo = true
            };

            db.Usuarios.Add(admin);
            await db.SaveChangesAsync(cancellationToken);
            logger.LogInformation("Usuario Admin Global inicial '{Email}' creado.", normalizedEmail);
        }
    }
}

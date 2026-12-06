using FarmaDeyMuo.Api.Common;
using FarmaDeyMuo.Api.Common.Auth;
using FarmaDeyMuo.Api.Common.Domain;
using FarmaDeyMuo.Api.Common.Persistence;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace FarmaDeyMuo.Api.Modules.Sucursales;

public record SucursalDto(Guid Id, string Nombre, bool Activa, DateTime CreatedAtUtc);
public record CreateSucursalRequest(string Nombre, string? NombreComercial, string? Direccion, string? Telefono);

public record ConfiguracionSucursalDto(
    Guid Id,
    Guid SucursalId,
    string NombreComercial,
    string? Ruc,
    string Direccion,
    string Telefono,
    string MensajePieTicket,
    int AnchoTicketMm,
    string MonedaBase,
    string SimboloMoneda,
    decimal TasaCambioUsd,
    decimal PorcentajeIva,
    bool PrecioIncluyeIva,
    decimal PorcentajeGananciaSugerido,
    bool PermitirDescuentoCajero,
    decimal TopeDescuentoPorcentaje,
    int DiasAlertaVencimiento1,
    int DiasAlertaVencimiento2,
    int DiasAlertaVencimiento3
);

public record UpdateConfiguracionRequest(
    string NombreComercial,
    string? Ruc,
    string Direccion,
    string Telefono,
    string MensajePieTicket,
    int AnchoTicketMm,
    decimal TasaCambioUsd,
    decimal PorcentajeIva,
    bool PrecioIncluyeIva,
    decimal PorcentajeGananciaSugerido,
    bool PermitirDescuentoCajero,
    decimal TopeDescuentoPorcentaje,
    int DiasAlertaVencimiento1,
    int DiasAlertaVencimiento2,
    int DiasAlertaVencimiento3
);

public record UsuarioDto(
    Guid Id,
    Guid SucursalId,
    string SucursalNombre,
    string NombreCompleto,
    string Email,
    string Rol,
    bool Activo,
    bool TienePinSupervisor,
    DateTime CreatedAtUtc
);

public record CreateUsuarioRequest(
    string NombreCompleto,
    string Email,
    string Password,
    string Rol,
    Guid? SucursalId,
    string? PinSupervisor
);

public record UpdateUsuarioRequest(
    string NombreCompleto,
    string Rol,
    bool Activo,
    string? NewPassword,
    string? NewPinSupervisor
);

public class UpdateConfiguracionValidator : AbstractValidator<UpdateConfiguracionRequest>
{
    public UpdateConfiguracionValidator()
    {
        RuleFor(x => x.NombreComercial).NotEmpty().MaximumLength(180);
        RuleFor(x => x.Direccion).NotEmpty().MaximumLength(300);
        RuleFor(x => x.Telefono).NotEmpty().MaximumLength(50);
        RuleFor(x => x.MensajePieTicket).NotEmpty().MaximumLength(400);
        RuleFor(x => x.AnchoTicketMm).Must(v => v is 58 or 80).WithMessage("El ancho de ticket debe ser 58 o 80 mm.");
        RuleFor(x => x.TasaCambioUsd).GreaterThan(0);
        RuleFor(x => x.PorcentajeIva).InclusiveBetween(0, 50);
        RuleFor(x => x.PorcentajeGananciaSugerido).InclusiveBetween(0, 500);
        RuleFor(x => x.TopeDescuentoPorcentaje).InclusiveBetween(0, 100);
        RuleFor(x => x.DiasAlertaVencimiento1).GreaterThan(0);
        RuleFor(x => x.DiasAlertaVencimiento2).GreaterThan(x => x.DiasAlertaVencimiento1);
        RuleFor(x => x.DiasAlertaVencimiento3).GreaterThan(x => x.DiasAlertaVencimiento2);
    }
}

public class CreateUsuarioValidator : AbstractValidator<CreateUsuarioRequest>
{
    public CreateUsuarioValidator()
    {
        RuleFor(x => x.NombreCompleto).NotEmpty().MaximumLength(150);
        RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(200);
        RuleFor(x => x.Password).NotEmpty().MinimumLength(8).MaximumLength(128);
        RuleFor(x => x.Rol).Must(r => Enum.TryParse<RolUsuario>(r, true, out _)).WithMessage("Rol inválido.");
        RuleFor(x => x.PinSupervisor).Length(4, 12).When(x => !string.IsNullOrWhiteSpace(x.PinSupervisor));
    }
}

public static class SucursalesEndpoints
{
    public static void MapSucursalesEndpoints(this IEndpointRouteBuilder app)
    {
        var sucursales = app.MapGroup("/api/v1/sucursales").WithTags("Sucursales").RequireAuthorization();

        sucursales.MapGet("/", async (ICurrentUserService currentUser, AppDbContext db, CancellationToken ct) =>
        {
            var query = db.Sucursales.AsNoTracking();
            if (currentUser.Rol != RolUsuario.AdminGlobal)
                query = query.Where(s => s.Id == currentUser.SucursalId);

            var list = await query
                .OrderBy(s => s.Nombre)
                .Select(s => new SucursalDto(s.Id, s.Nombre, s.Activa, s.CreatedAtUtc))
                .ToListAsync(ct);

            return Results.Ok(list);
        }).RequireAuthorization(AuthPolicies.PosOperator);

        sucursales.MapPost("/", async (CreateSucursalRequest request, AppDbContext db, CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(request.Nombre))
                throw new DomainException("El nombre de la sucursal es obligatorio.");

            var nombre = request.Nombre.Trim();
            if (await db.Sucursales.AnyAsync(s => s.Nombre == nombre, ct))
                throw new DomainException("Ya existe una sucursal con ese nombre.", StatusCodes.Status409Conflict);

            var sucursal = new Sucursal
            {
                Nombre = nombre,
                Activa = true,
                Configuracion = new ConfiguracionSucursal
                {
                    NombreComercial = string.IsNullOrWhiteSpace(request.NombreComercial) ? $"FarmaDeyMuo - {nombre}" : request.NombreComercial.Trim(),
                    Direccion = string.IsNullOrWhiteSpace(request.Direccion) ? "Managua, Nicaragua" : request.Direccion.Trim(),
                    Telefono = string.IsNullOrWhiteSpace(request.Telefono) ? "0000-0000" : request.Telefono.Trim()
                }
            };

            db.Sucursales.Add(sucursal);
            await db.SaveChangesAsync(ct);

            return Results.Created($"/api/v1/sucursales/{sucursal.Id}", new SucursalDto(sucursal.Id, sucursal.Nombre, sucursal.Activa, sucursal.CreatedAtUtc));
        }).RequireAuthorization(AuthPolicies.AdminGlobalOnly);

        // --- ConfiguracionSucursal (REQ-FLEX-03) ---
        var config = app.MapGroup("/api/v1/configuracion").WithTags("Configuración").RequireAuthorization();

        config.MapGet("/", async (AppDbContext db, CancellationToken ct) =>
        {
            var cfg = await db.ConfiguracionesSucursal.AsNoTracking().FirstOrDefaultAsync(ct)
                ?? throw new DomainException("Configuración de sucursal no encontrada.", StatusCodes.Status404NotFound);

            return Results.Ok(ToDto(cfg));
        }).RequireAuthorization(AuthPolicies.PosOperator);

        config.MapPut("/", async (
            UpdateConfiguracionRequest request,
            IValidator<UpdateConfiguracionRequest> validator,
            AppDbContext db,
            CancellationToken ct) =>
        {
            await validator.ValidateAndThrowAsync(request, ct);

            var cfg = await db.ConfiguracionesSucursal.FirstOrDefaultAsync(ct)
                ?? throw new DomainException("Configuración de sucursal no encontrada.", StatusCodes.Status404NotFound);

            cfg.NombreComercial = request.NombreComercial.Trim();
            cfg.Ruc = string.IsNullOrWhiteSpace(request.Ruc) ? null : request.Ruc.Trim();
            cfg.Direccion = request.Direccion.Trim();
            cfg.Telefono = request.Telefono.Trim();
            cfg.MensajePieTicket = request.MensajePieTicket.Trim();
            cfg.AnchoTicketMm = request.AnchoTicketMm;
            cfg.TasaCambioUsd = request.TasaCambioUsd;
            cfg.PorcentajeIva = request.PorcentajeIva;
            cfg.PrecioIncluyeIva = request.PrecioIncluyeIva;
            cfg.PorcentajeGananciaSugerido = request.PorcentajeGananciaSugerido;
            cfg.PermitirDescuentoCajero = request.PermitirDescuentoCajero;
            cfg.TopeDescuentoPorcentaje = request.TopeDescuentoPorcentaje;
            cfg.DiasAlertaVencimiento1 = request.DiasAlertaVencimiento1;
            cfg.DiasAlertaVencimiento2 = request.DiasAlertaVencimiento2;
            cfg.DiasAlertaVencimiento3 = request.DiasAlertaVencimiento3;
            cfg.UpdatedAtUtc = DateTime.UtcNow;

            await db.SaveChangesAsync(ct);
            return Results.Ok(ToDto(cfg));
        }).RequireAuthorization(AuthPolicies.AdminAny);

        // --- Usuarios ---
        var usuarios = app.MapGroup("/api/v1/usuarios").WithTags("Usuarios").RequireAuthorization(AuthPolicies.AdminAny);

        usuarios.MapGet("/", async (AppDbContext db, CancellationToken ct) =>
        {
            var list = await db.Usuarios
                .AsNoTracking()
                .Include(u => u.Sucursal)
                .OrderBy(u => u.NombreCompleto)
                .Select(u => new UsuarioDto(
                    u.Id,
                    u.SucursalId,
                    u.Sucursal.Nombre,
                    u.NombreCompleto,
                    u.Email,
                    u.Rol.ToString(),
                    u.Activo,
                    u.PinSupervisorHash != null,
                    u.CreatedAtUtc))
                .ToListAsync(ct);

            return Results.Ok(list);
        });

        usuarios.MapPost("/", async (
            CreateUsuarioRequest request,
            IValidator<CreateUsuarioRequest> validator,
            ICurrentUserService currentUser,
            IPasswordHasher hasher,
            AppDbContext db,
            CancellationToken ct) =>
        {
            await validator.ValidateAndThrowAsync(request, ct);

            var rol = Enum.Parse<RolUsuario>(request.Rol, true);
            if (currentUser.Rol != RolUsuario.AdminGlobal && rol == RolUsuario.AdminGlobal)
                throw new DomainException("Solo un Admin Global puede crear usuarios Admin Global.", StatusCodes.Status403Forbidden);

            var targetSucursalId = currentUser.Rol == RolUsuario.AdminGlobal && request.SucursalId.HasValue
                ? request.SucursalId.Value
                : currentUser.SucursalId;

            var sucursal = await db.Sucursales.FirstOrDefaultAsync(s => s.Id == targetSucursalId, ct)
                ?? throw new DomainException("Sucursal no encontrada.", StatusCodes.Status404NotFound);

            var email = request.Email.Trim().ToLowerInvariant();
            if (await db.Usuarios.IgnoreQueryFilters().AnyAsync(u => u.Email == email, ct))
                throw new DomainException("Ya existe un usuario con ese correo.", StatusCodes.Status409Conflict);

            var user = new Usuario
            {
                SucursalId = sucursal.Id,
                NombreCompleto = request.NombreCompleto.Trim(),
                Email = email,
                PasswordHash = hasher.Hash(request.Password),
                PinSupervisorHash = !string.IsNullOrWhiteSpace(request.PinSupervisor) && rol != RolUsuario.Cajero
                    ? hasher.Hash(request.PinSupervisor.Trim())
                    : null,
                Rol = rol,
                Activo = true
            };

            db.Usuarios.Add(user);
            await db.SaveChangesAsync(ct);

            return Results.Created($"/api/v1/usuarios/{user.Id}", new UsuarioDto(
                user.Id, user.SucursalId, sucursal.Nombre, user.NombreCompleto, user.Email,
                user.Rol.ToString(), user.Activo, user.PinSupervisorHash != null, user.CreatedAtUtc));
        });

        usuarios.MapPut("/{id:guid}", async (
            Guid id,
            UpdateUsuarioRequest request,
            ICurrentUserService currentUser,
            IPasswordHasher hasher,
            AppDbContext db,
            CancellationToken ct) =>
        {
            var user = await db.Usuarios.Include(u => u.Sucursal).FirstOrDefaultAsync(u => u.Id == id, ct)
                ?? throw new DomainException("Usuario no encontrado en esta sucursal.", StatusCodes.Status404NotFound);

            if (!Enum.TryParse<RolUsuario>(request.Rol, true, out var newRol))
                throw new DomainException("Rol inválido.");

            if (currentUser.Rol != RolUsuario.AdminGlobal && (newRol == RolUsuario.AdminGlobal || user.Rol == RolUsuario.AdminGlobal))
                throw new DomainException("No tienes permisos para modificar un Admin Global.", StatusCodes.Status403Forbidden);

            user.NombreCompleto = request.NombreCompleto.Trim();
            user.Rol = newRol;
            user.Activo = request.Activo;

            if (!string.IsNullOrWhiteSpace(request.NewPassword))
            {
                if (request.NewPassword.Length < 8)
                    throw new DomainException("La contraseña debe tener al menos 8 caracteres.");
                user.PasswordHash = hasher.Hash(request.NewPassword);
            }

            if (!string.IsNullOrWhiteSpace(request.NewPinSupervisor) && newRol != RolUsuario.Cajero)
            {
                if (request.NewPinSupervisor.Length < 4)
                    throw new DomainException("El PIN debe tener al menos 4 dígitos.");
                user.PinSupervisorHash = hasher.Hash(request.NewPinSupervisor.Trim());
            }

            await db.SaveChangesAsync(ct);

            return Results.Ok(new UsuarioDto(
                user.Id, user.SucursalId, user.Sucursal.Nombre, user.NombreCompleto, user.Email,
                user.Rol.ToString(), user.Activo, user.PinSupervisorHash != null, user.CreatedAtUtc));
        });
    }

    private static ConfiguracionSucursalDto ToDto(ConfiguracionSucursal c) => new(
        c.Id, c.SucursalId, c.NombreComercial, c.Ruc, c.Direccion, c.Telefono, c.MensajePieTicket,
        c.AnchoTicketMm, c.MonedaBase, c.SimboloMoneda, c.TasaCambioUsd, c.PorcentajeIva,
        c.PrecioIncluyeIva, c.PorcentajeGananciaSugerido, c.PermitirDescuentoCajero,
        c.TopeDescuentoPorcentaje, c.DiasAlertaVencimiento1, c.DiasAlertaVencimiento2, c.DiasAlertaVencimiento3);
}

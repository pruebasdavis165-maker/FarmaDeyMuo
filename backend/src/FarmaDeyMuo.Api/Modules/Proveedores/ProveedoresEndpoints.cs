using FarmaDeyMuo.Api.Common;
using FarmaDeyMuo.Api.Common.Auth;
using FarmaDeyMuo.Api.Common.Domain;
using FarmaDeyMuo.Api.Common.Persistence;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace FarmaDeyMuo.Api.Modules.Proveedores;

public record ProveedorDto(Guid Id, string Nombre, string? Telefono, string? Ruc, string? Notas, bool Activo, DateTime CreatedAtUtc);
public record SaveProveedorRequest(string Nombre, string? Telefono, string? Ruc, string? Notas, bool Activo = true);

public class SaveProveedorValidator : AbstractValidator<SaveProveedorRequest>
{
    public SaveProveedorValidator()
    {
        RuleFor(x => x.Nombre).NotEmpty().MaximumLength(180);
        RuleFor(x => x.Telefono).MaximumLength(50);
        RuleFor(x => x.Ruc).MaximumLength(50);
        RuleFor(x => x.Notas).MaximumLength(400);
    }
}

public static class ProveedoresEndpoints
{
    public static void MapProveedoresEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/proveedores").WithTags("Proveedores").RequireAuthorization(AuthPolicies.AdminAny);

        group.MapGet("/", async (string? q, AppDbContext db, CancellationToken ct) =>
        {
            var query = db.Proveedores.AsNoTracking();
            if (!string.IsNullOrWhiteSpace(q))
            {
                var term = q.Trim().ToLower();
                query = query.Where(p => p.Nombre.ToLower().Contains(term) || (p.Ruc != null && p.Ruc.ToLower().Contains(term)));
            }

            var list = await query
                .OrderBy(p => p.Nombre)
                .Select(p => new ProveedorDto(p.Id, p.Nombre, p.Telefono, p.Ruc, p.Notas, p.Activo, p.CreatedAtUtc))
                .ToListAsync(ct);

            return Results.Ok(list);
        });

        group.MapPost("/", async (
            SaveProveedorRequest request,
            IValidator<SaveProveedorRequest> validator,
            ICurrentUserService currentUser,
            AppDbContext db,
            CancellationToken ct) =>
        {
            await validator.ValidateAndThrowAsync(request, ct);

            var prov = new Proveedor
            {
                SucursalId = currentUser.SucursalId,
                Nombre = request.Nombre.Trim(),
                Telefono = string.IsNullOrWhiteSpace(request.Telefono) ? null : request.Telefono.Trim(),
                Ruc = string.IsNullOrWhiteSpace(request.Ruc) ? null : request.Ruc.Trim(),
                Notas = string.IsNullOrWhiteSpace(request.Notas) ? null : request.Notas.Trim(),
                Activo = true
            };

            db.Proveedores.Add(prov);
            await db.SaveChangesAsync(ct);

            return Results.Created($"/api/v1/proveedores/{prov.Id}",
                new ProveedorDto(prov.Id, prov.Nombre, prov.Telefono, prov.Ruc, prov.Notas, prov.Activo, prov.CreatedAtUtc));
        });

        group.MapPut("/{id:guid}", async (
            Guid id,
            SaveProveedorRequest request,
            IValidator<SaveProveedorRequest> validator,
            AppDbContext db,
            CancellationToken ct) =>
        {
            await validator.ValidateAndThrowAsync(request, ct);

            var prov = await db.Proveedores.FirstOrDefaultAsync(p => p.Id == id, ct)
                ?? throw new DomainException("Proveedor no encontrado.", StatusCodes.Status404NotFound);

            prov.Nombre = request.Nombre.Trim();
            prov.Telefono = string.IsNullOrWhiteSpace(request.Telefono) ? null : request.Telefono.Trim();
            prov.Ruc = string.IsNullOrWhiteSpace(request.Ruc) ? null : request.Ruc.Trim();
            prov.Notas = string.IsNullOrWhiteSpace(request.Notas) ? null : request.Notas.Trim();
            prov.Activo = request.Activo;

            await db.SaveChangesAsync(ct);

            return Results.Ok(new ProveedorDto(prov.Id, prov.Nombre, prov.Telefono, prov.Ruc, prov.Notas, prov.Activo, prov.CreatedAtUtc));
        });
    }
}

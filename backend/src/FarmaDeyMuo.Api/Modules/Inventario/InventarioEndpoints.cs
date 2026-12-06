using FarmaDeyMuo.Api.Common;
using FarmaDeyMuo.Api.Common.Auth;
using FarmaDeyMuo.Api.Common.Domain;
using FarmaDeyMuo.Api.Common.Persistence;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace FarmaDeyMuo.Api.Modules.Inventario;

// DTO seguro para Cajeros (POS): NUNCA expone CostoUnitario ni márgenes de ganancia
public record ProductoPosDto(
    Guid Id,
    string TipoProducto,
    string Nombre,
    string Categoria,
    string SkuInterno,
    string? CodigoBarras,
    string? PrincipioActivo,
    string? Laboratorio,
    string? Presentacion,
    int? UnidadesPorBlister,
    int UnidadesPorCaja,
    bool EsExentoIva,
    decimal PrecioVentaUnidad,
    decimal? PrecioVentaBlister,
    decimal? PrecioVentaCaja,
    int StockDisponibleUnidades,
    DateOnly? ProximoVencimiento
);

public record LoteDto(
    Guid Id,
    string NumeroLote,
    DateOnly? FechaVencimiento,
    int CantidadInicial,
    int CantidadDisponible,
    decimal CostoUnitarioBase,
    bool EsLoteGenerico,
    bool EstaVencido
);

// DTO completo para Administradores (incluye costos, márgenes y lotes)
public record ProductoAdminDto(
    Guid Id,
    string TipoProducto,
    string Nombre,
    string Categoria,
    string SkuInterno,
    string? CodigoBarras,
    string? PrincipioActivo,
    string? Laboratorio,
    string? Presentacion,
    int? UnidadesPorBlister,
    int UnidadesPorCaja,
    bool EsExentoIva,
    int StockMinimo,
    decimal CostoUnitarioBase,
    decimal PrecioVentaUnidad,
    decimal? PrecioVentaBlister,
    decimal? PrecioVentaCaja,
    decimal MargenUnidadPorcentaje,
    int StockDisponibleUnidades,
    DateOnly? ProximoVencimiento,
    bool Activo,
    List<LoteDto> Lotes
);

public record CreateProductoRequest(
    string TipoProducto, // "Farmacia" | "Varios"
    string Nombre,
    string Categoria,
    string? SkuInterno,
    string? CodigoBarras,
    string? PrincipioActivo,
    string? Laboratorio,
    string? Presentacion,
    int? UnidadesPorBlister,
    int UnidadesPorCaja,
    bool EsExentoIva,
    int StockMinimo,
    decimal CostoUnitarioBase,
    decimal PrecioVentaUnidad,
    decimal? PrecioVentaBlister,
    decimal? PrecioVentaCaja,
    // Stock inicial opcional al crear
    int StockInicialUnidades = 0,
    string? LoteInicial = null,
    DateOnly? FechaVencimientoInicial = null
);

public record UpdateProductoRequest(
    string Nombre,
    string Categoria,
    string? CodigoBarras,
    string? PrincipioActivo,
    string? Laboratorio,
    string? Presentacion,
    int? UnidadesPorBlister,
    int UnidadesPorCaja,
    bool EsExentoIva,
    int StockMinimo,
    decimal CostoUnitarioBase,
    decimal PrecioVentaUnidad,
    decimal? PrecioVentaBlister,
    decimal? PrecioVentaCaja,
    bool Activo
);

public record CreateLoteManualRequest(
    string NumeroLote,
    DateOnly? FechaVencimiento,
    int CantidadUnidadesBase,
    decimal CostoUnitarioBase
);

public record CreateAjusteRequest(
    Guid ProductoId,
    Guid LoteId,
    string TipoAjuste, // Merma, Vencimiento, Dano, CorreccionPositiva, CorreccionNegativa
    int CantidadUnidadesBase, // siempre positivo; el signo lo determina TipoAjuste
    string Motivo
);

public record AjusteInventarioDto(
    Guid Id,
    Guid ProductoId,
    string ProductoNombre,
    string NumeroLote,
    string TipoAjuste,
    int CantidadUnidadesBase,
    string Motivo,
    string UsuarioNombre,
    DateTime FechaUtc
);

public record AlertaStockBajoDto(Guid ProductoId, string SkuInterno, string Nombre, string TipoProducto, int StockDisponible, int StockMinimo);
public record AlertaVencimientoDto(Guid LoteId, Guid ProductoId, string SkuInterno, string Nombre, string NumeroLote, DateOnly FechaVencimiento, int DiasRestantes, int CantidadDisponible, string Nivel);
public record AlertasInventarioResponse(List<AlertaStockBajoDto> StockBajo, List<AlertaVencimientoDto> Vencimientos);

public class CreateProductoValidator : AbstractValidator<CreateProductoRequest>
{
    public CreateProductoValidator()
    {
        RuleFor(x => x.TipoProducto).Must(t => Enum.TryParse<TipoProducto>(t, true, out _)).WithMessage("TipoProducto debe ser Farmacia o Varios.");
        RuleFor(x => x.Nombre).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Categoria).NotEmpty().MaximumLength(100);
        RuleFor(x => x.UnidadesPorCaja).GreaterThanOrEqualTo(1);
        RuleFor(x => x.UnidadesPorBlister).GreaterThanOrEqualTo(1).When(x => x.UnidadesPorBlister.HasValue);
        RuleFor(x => x.StockMinimo).GreaterThanOrEqualTo(0);
        RuleFor(x => x.CostoUnitarioBase).GreaterThanOrEqualTo(0);
        RuleFor(x => x.PrecioVentaUnidad).GreaterThan(0);
        RuleFor(x => x.StockInicialUnidades).GreaterThanOrEqualTo(0);
    }
}

public class CreateAjusteValidator : AbstractValidator<CreateAjusteRequest>
{
    public CreateAjusteValidator()
    {
        RuleFor(x => x.ProductoId).NotEmpty();
        RuleFor(x => x.LoteId).NotEmpty();
        RuleFor(x => x.TipoAjuste).Must(t => Enum.TryParse<TipoAjusteInventario>(t, true, out _)).WithMessage("Tipo de ajuste inválido.");
        RuleFor(x => x.CantidadUnidadesBase).GreaterThan(0);
        RuleFor(x => x.Motivo).NotEmpty().MinimumLength(5).MaximumLength(500).WithMessage("El motivo es obligatorio (mínimo 5 caracteres).");
    }
}

public static class InventarioEndpoints
{
    public static void MapInventarioEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/inventario").WithTags("Inventario").RequireAuthorization();

        // Catálogo rápido para POS (Cajeros + Admins — SIN costos ni márgenes)
        group.MapGet("/pos-catalogo", async (string? q, AppDbContext db, CancellationToken ct) =>
        {
            var hoy = DateOnly.FromDateTime(DateTime.UtcNow);
            var query = db.Productos
                .AsNoTracking()
                .Include(p => p.Lotes)
                .Where(p => p.Activo);

            if (!string.IsNullOrWhiteSpace(q))
            {
                var term = q.Trim().ToLower();
                query = query.Where(p =>
                    p.Nombre.ToLower().Contains(term) ||
                    p.SkuInterno.ToLower().Contains(term) ||
                    (p.CodigoBarras != null && p.CodigoBarras.ToLower().Contains(term)) ||
                    (p.PrincipioActivo != null && p.PrincipioActivo.ToLower().Contains(term)) ||
                    p.Categoria.ToLower().Contains(term));
            }

            var productos = await query.OrderBy(p => p.Nombre).Take(100).ToListAsync(ct);

            var result = productos.Select(p =>
            {
                var lotesVigentes = p.Lotes.Where(l => l.CantidadDisponible > 0 && (l.FechaVencimiento == null || l.FechaVencimiento >= hoy)).ToList();
                return new ProductoPosDto(
                    p.Id,
                    p.TipoProducto.ToString(),
                    p.Nombre,
                    p.Categoria,
                    p.SkuInterno,
                    p.CodigoBarras,
                    p.PrincipioActivo,
                    p.Laboratorio,
                    p.Presentacion,
                    p.UnidadesPorBlister,
                    p.UnidadesPorCaja,
                    p.EsExentoIva,
                    p.PrecioVentaUnidad,
                    p.PrecioVentaBlister,
                    p.PrecioVentaCaja,
                    lotesVigentes.Sum(l => l.CantidadDisponible),
                    lotesVigentes.Where(l => l.FechaVencimiento.HasValue).Min(l => l.FechaVencimiento)
                );
            }).ToList();

            return Results.Ok(result);
        }).RequireAuthorization(AuthPolicies.PosOperator);

        // Catálogo completo de inventario (SOLO Admins — incluye costos y lotes)
        group.MapGet("/productos", async (string? q, string? tipo, bool? soloActivos, AppDbContext db, CancellationToken ct) =>
        {
            var hoy = DateOnly.FromDateTime(DateTime.UtcNow);
            var query = db.Productos.AsNoTracking().Include(p => p.Lotes).AsQueryable();

            if (soloActivos == true)
                query = query.Where(p => p.Activo);

            if (!string.IsNullOrWhiteSpace(tipo) && Enum.TryParse<TipoProducto>(tipo, true, out var tipoEnum))
                query = query.Where(p => p.TipoProducto == tipoEnum);

            if (!string.IsNullOrWhiteSpace(q))
            {
                var term = q.Trim().ToLower();
                query = query.Where(p =>
                    p.Nombre.ToLower().Contains(term) ||
                    p.SkuInterno.ToLower().Contains(term) ||
                    (p.CodigoBarras != null && p.CodigoBarras.ToLower().Contains(term)) ||
                    (p.PrincipioActivo != null && p.PrincipioActivo.ToLower().Contains(term)) ||
                    p.Categoria.ToLower().Contains(term));
            }

            var productos = await query.OrderBy(p => p.Nombre).ToListAsync(ct);
            return Results.Ok(productos.Select(p => ToAdminDto(p, hoy)).ToList());
        }).RequireAuthorization(AuthPolicies.AdminAny);

        group.MapGet("/productos/{id:guid}", async (Guid id, AppDbContext db, CancellationToken ct) =>
        {
            var hoy = DateOnly.FromDateTime(DateTime.UtcNow);
            var prod = await db.Productos.AsNoTracking().Include(p => p.Lotes).FirstOrDefaultAsync(p => p.Id == id, ct)
                ?? throw new DomainException("Producto no encontrado.", StatusCodes.Status404NotFound);

            return Results.Ok(ToAdminDto(prod, hoy));
        }).RequireAuthorization(AuthPolicies.AdminAny);

        // RF-01 & RF-04: Crear producto (Farmacia o Varios) con SKU automático
        group.MapPost("/productos", async (
            CreateProductoRequest request,
            IValidator<CreateProductoRequest> validator,
            ICurrentUserService currentUser,
            AppDbContext db,
            InventarioService inventarioService,
            CancellationToken ct) =>
        {
            await validator.ValidateAndThrowAsync(request, ct);

            var tipo = Enum.Parse<TipoProducto>(request.TipoProducto, true);
            var barcode = string.IsNullOrWhiteSpace(request.CodigoBarras) ? null : request.CodigoBarras.Trim();

            if (barcode != null && await db.Productos.AnyAsync(p => p.CodigoBarras == barcode, ct))
                throw new DomainException("Ya existe un producto con ese código de barras en esta sucursal.", StatusCodes.Status409Conflict);

            var sku = string.IsNullOrWhiteSpace(request.SkuInterno)
                ? await inventarioService.GenerarSkuInternoAsync(tipo, ct)
                : request.SkuInterno.Trim().ToUpperInvariant();

            if (await db.Productos.AnyAsync(p => p.SkuInterno == sku, ct))
                throw new DomainException("Ya existe un producto con ese SKU interno.", StatusCodes.Status409Conflict);

            var producto = new Producto
            {
                SucursalId = currentUser.SucursalId,
                TipoProducto = tipo,
                Nombre = request.Nombre.Trim(),
                Categoria = request.Categoria.Trim(),
                SkuInterno = sku,
                CodigoBarras = barcode,
                PrincipioActivo = tipo == TipoProducto.Farmacia ? request.PrincipioActivo?.Trim() : null,
                Laboratorio = tipo == TipoProducto.Farmacia ? request.Laboratorio?.Trim() : null,
                Presentacion = tipo == TipoProducto.Farmacia ? request.Presentacion?.Trim() : null,
                UnidadesPorBlister = tipo == TipoProducto.Farmacia ? request.UnidadesPorBlister : null,
                UnidadesPorCaja = tipo == TipoProducto.Farmacia ? Math.Max(1, request.UnidadesPorCaja) : 1,
                EsExentoIva = request.EsExentoIva,
                StockMinimo = request.StockMinimo,
                CostoUnitarioBase = request.CostoUnitarioBase,
                PrecioVentaUnidad = request.PrecioVentaUnidad,
                PrecioVentaBlister = tipo == TipoProducto.Farmacia ? request.PrecioVentaBlister : null,
                PrecioVentaCaja = tipo == TipoProducto.Farmacia ? request.PrecioVentaCaja : null,
                Activo = true
            };

            db.Productos.Add(producto);

            if (request.StockInicialUnidades > 0)
            {
                await inventarioService.IngresarStockLoteAsync(
                    producto,
                    request.StockInicialUnidades,
                    request.CostoUnitarioBase,
                    request.LoteInicial,
                    tipo == TipoProducto.Farmacia ? request.FechaVencimientoInicial : null,
                    ct);
            }

            await db.SaveChangesAsync(ct);

            var created = await db.Productos.AsNoTracking().Include(p => p.Lotes).FirstAsync(p => p.Id == producto.Id, ct);
            return Results.Created($"/api/v1/inventario/productos/{created.Id}", ToAdminDto(created, DateOnly.FromDateTime(DateTime.UtcNow)));
        }).RequireAuthorization(AuthPolicies.AdminAny);

        group.MapPut("/productos/{id:guid}", async (
            Guid id,
            UpdateProductoRequest request,
            AppDbContext db,
            CancellationToken ct) =>
        {
            var producto = await db.Productos.Include(p => p.Lotes).FirstOrDefaultAsync(p => p.Id == id, ct)
                ?? throw new DomainException("Producto no encontrado.", StatusCodes.Status404NotFound);

            var barcode = string.IsNullOrWhiteSpace(request.CodigoBarras) ? null : request.CodigoBarras.Trim();
            if (barcode != null && await db.Productos.AnyAsync(p => p.Id != id && p.CodigoBarras == barcode, ct))
                throw new DomainException("Otro producto ya utiliza ese código de barras.", StatusCodes.Status409Conflict);

            producto.Nombre = request.Nombre.Trim();
            producto.Categoria = request.Categoria.Trim();
            producto.CodigoBarras = barcode;
            if (producto.TipoProducto == TipoProducto.Farmacia)
            {
                producto.PrincipioActivo = request.PrincipioActivo?.Trim();
                producto.Laboratorio = request.Laboratorio?.Trim();
                producto.Presentacion = request.Presentacion?.Trim();
                producto.UnidadesPorBlister = request.UnidadesPorBlister;
                producto.UnidadesPorCaja = Math.Max(1, request.UnidadesPorCaja);
                producto.PrecioVentaBlister = request.PrecioVentaBlister;
                producto.PrecioVentaCaja = request.PrecioVentaCaja;
            }

            producto.EsExentoIva = request.EsExentoIva;
            producto.StockMinimo = Math.Max(0, request.StockMinimo);
            producto.CostoUnitarioBase = Math.Max(0, request.CostoUnitarioBase);
            producto.PrecioVentaUnidad = Math.Max(0.01m, request.PrecioVentaUnidad);
            producto.Activo = request.Activo;
            producto.UpdatedAtUtc = DateTime.UtcNow;

            await db.SaveChangesAsync(ct);
            return Results.Ok(ToAdminDto(producto, DateOnly.FromDateTime(DateTime.UtcNow)));
        }).RequireAuthorization(AuthPolicies.AdminAny);

        // Agregar lote manual (útil para carga inicial de inventario)
        group.MapPost("/productos/{id:guid}/lotes", async (
            Guid id,
            CreateLoteManualRequest request,
            AppDbContext db,
            InventarioService inventarioService,
            CancellationToken ct) =>
        {
            var producto = await db.Productos.FirstOrDefaultAsync(p => p.Id == id, ct)
                ?? throw new DomainException("Producto no encontrado.", StatusCodes.Status404NotFound);

            var lote = await inventarioService.IngresarStockLoteAsync(
                producto,
                request.CantidadUnidadesBase,
                request.CostoUnitarioBase > 0 ? request.CostoUnitarioBase : producto.CostoUnitarioBase,
                request.NumeroLote,
                producto.TipoProducto == TipoProducto.Farmacia ? request.FechaVencimiento : null,
                ct);

            if (request.CostoUnitarioBase > 0)
                producto.CostoUnitarioBase = request.CostoUnitarioBase;

            await db.SaveChangesAsync(ct);
            var hoy = DateOnly.FromDateTime(DateTime.UtcNow);
            return Results.Created($"/api/v1/inventario/productos/{id}/lotes/{lote.Id}", new LoteDto(
                lote.Id, lote.NumeroLote, lote.FechaVencimiento, lote.CantidadInicial,
                lote.CantidadDisponible, lote.CostoUnitarioBase, lote.EsLoteGenerico,
                lote.FechaVencimiento.HasValue && lote.FechaVencimiento.Value < hoy));
        }).RequireAuthorization(AuthPolicies.AdminAny);

        // RF-05: Alertas de stock mínimo y vencimientos (30, 60, 90 días configurables)
        group.MapGet("/alertas", async (AppDbContext db, CancellationToken ct) =>
        {
            var hoy = DateOnly.FromDateTime(DateTime.UtcNow);
            var cfg = await db.ConfiguracionesSucursal.AsNoTracking().FirstOrDefaultAsync(ct);
            var d1 = cfg?.DiasAlertaVencimiento1 ?? 30;
            var d2 = cfg?.DiasAlertaVencimiento2 ?? 60;
            var d3 = cfg?.DiasAlertaVencimiento3 ?? 90;

            var productos = await db.Productos.AsNoTracking().Include(p => p.Lotes).Where(p => p.Activo).ToListAsync(ct);

            var stockBajo = new List<AlertaStockBajoDto>();
            var vencimientos = new List<AlertaVencimientoDto>();

            foreach (var p in productos)
            {
                var stockVigente = p.Lotes
                    .Where(l => l.CantidadDisponible > 0 && (l.FechaVencimiento == null || l.FechaVencimiento >= hoy))
                    .Sum(l => l.CantidadDisponible);

                if (stockVigente <= p.StockMinimo)
                {
                    stockBajo.Add(new AlertaStockBajoDto(p.Id, p.SkuInterno, p.Nombre, p.TipoProducto.ToString(), stockVigente, p.StockMinimo));
                }

                foreach (var l in p.Lotes.Where(x => x.CantidadDisponible > 0 && x.FechaVencimiento.HasValue))
                {
                    var dias = l.FechaVencimiento!.Value.DayNumber - hoy.DayNumber;
                    if (dias <= d3)
                    {
                        var nivel = dias < 0 ? "Vencido"
                            : dias <= d1 ? $"Crítico ({d1}d)"
                            : dias <= d2 ? $"Próximo ({d2}d)"
                            : $"Preventivo ({d3}d)";

                        vencimientos.Add(new AlertaVencimientoDto(
                            l.Id, p.Id, p.SkuInterno, p.Nombre, l.NumeroLote, l.FechaVencimiento.Value, dias, l.CantidadDisponible, nivel));
                    }
                }
            }

            return Results.Ok(new AlertasInventarioResponse(
                stockBajo.OrderBy(x => x.StockDisponible).ToList(),
                vencimientos.OrderBy(x => x.DiasRestantes).ToList()));
        }).RequireAuthorization(AuthPolicies.PosOperator);

        // RF-05: Ajustes manuales de stock (motivo obligatorio + auditoría)
        group.MapPost("/ajustes", async (
            CreateAjusteRequest request,
            IValidator<CreateAjusteRequest> validator,
            ICurrentUserService currentUser,
            AppDbContext db,
            CancellationToken ct) =>
        {
            await validator.ValidateAndThrowAsync(request, ct);

            var tipo = Enum.Parse<TipoAjusteInventario>(request.TipoAjuste, true);
            var delta = tipo == TipoAjusteInventario.CorreccionPositiva
                ? request.CantidadUnidadesBase
                : -request.CantidadUnidadesBase;

            await using var tx = await db.Database.BeginTransactionAsync(ct);

            var lote = await db.Lotes
                .Include(l => l.Producto)
                .FirstOrDefaultAsync(l => l.Id == request.LoteId && l.ProductoId == request.ProductoId, ct)
                ?? throw new DomainException("Lote o producto no encontrado en esta sucursal.", StatusCodes.Status404NotFound);

            if (lote.CantidadDisponible + delta < 0)
                throw new DomainException($"El ajuste dejaría el lote en negativo. Disponible actual: {lote.CantidadDisponible}.");

            lote.CantidadDisponible += delta;

            var ajuste = new AjusteInventario
            {
                SucursalId = currentUser.SucursalId,
                ProductoId = request.ProductoId,
                LoteId = request.LoteId,
                TipoAjuste = tipo,
                CantidadUnidadesBase = delta,
                Motivo = request.Motivo.Trim(),
                UsuarioId = currentUser.UserId,
                FechaUtc = DateTime.UtcNow
            };

            db.AjustesInventario.Add(ajuste);
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);

            return Results.Created($"/api/v1/inventario/ajustes/{ajuste.Id}", new AjusteInventarioDto(
                ajuste.Id, ajuste.ProductoId, lote.Producto.Nombre, lote.NumeroLote,
                ajuste.TipoAjuste.ToString(), ajuste.CantidadUnidadesBase, ajuste.Motivo, currentUser.Email, ajuste.FechaUtc));
        }).RequireAuthorization(AuthPolicies.AdminAny);

        group.MapGet("/ajustes", async (AppDbContext db, CancellationToken ct) =>
        {
            var list = await db.AjustesInventario
                .AsNoTracking()
                .Include(a => a.Producto)
                .Include(a => a.Lote)
                .Include(a => a.Usuario)
                .OrderByDescending(a => a.FechaUtc)
                .Take(100)
                .Select(a => new AjusteInventarioDto(
                    a.Id, a.ProductoId, a.Producto.Nombre, a.Lote.NumeroLote,
                    a.TipoAjuste.ToString(), a.CantidadUnidadesBase, a.Motivo,
                    a.Usuario.NombreCompleto, a.FechaUtc))
                .ToListAsync(ct);

            return Results.Ok(list);
        }).RequireAuthorization(AuthPolicies.AdminAny);
    }

    private static ProductoAdminDto ToAdminDto(Producto p, DateOnly hoy)
    {
        var lotesVigentes = p.Lotes.Where(l => l.CantidadDisponible > 0 && (l.FechaVencimiento == null || l.FechaVencimiento >= hoy)).ToList();
        var margen = p.CostoUnitarioBase > 0
            ? Math.Round(((p.PrecioVentaUnidad - p.CostoUnitarioBase) / p.CostoUnitarioBase) * 100m, 2)
            : 100m;

        return new ProductoAdminDto(
            p.Id,
            p.TipoProducto.ToString(),
            p.Nombre,
            p.Categoria,
            p.SkuInterno,
            p.CodigoBarras,
            p.PrincipioActivo,
            p.Laboratorio,
            p.Presentacion,
            p.UnidadesPorBlister,
            p.UnidadesPorCaja,
            p.EsExentoIva,
            p.StockMinimo,
            p.CostoUnitarioBase,
            p.PrecioVentaUnidad,
            p.PrecioVentaBlister,
            p.PrecioVentaCaja,
            margen,
            lotesVigentes.Sum(l => l.CantidadDisponible),
            lotesVigentes.Where(l => l.FechaVencimiento.HasValue).Min(l => l.FechaVencimiento),
            p.Activo,
            p.Lotes
                .OrderBy(l => l.FechaVencimiento == null)
                .ThenBy(l => l.FechaVencimiento)
                .Select(l => new LoteDto(
                    l.Id, l.NumeroLote, l.FechaVencimiento, l.CantidadInicial,
                    l.CantidadDisponible, l.CostoUnitarioBase, l.EsLoteGenerico,
                    l.FechaVencimiento.HasValue && l.FechaVencimiento.Value < hoy))
                .ToList()
        );
    }
}

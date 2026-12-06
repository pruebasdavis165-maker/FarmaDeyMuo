using System.Text.Json;
using FarmaDeyMuo.Api.Common;
using FarmaDeyMuo.Api.Common.Auth;
using FarmaDeyMuo.Api.Common.Domain;
using FarmaDeyMuo.Api.Common.Ocr;
using FarmaDeyMuo.Api.Common.Persistence;
using FarmaDeyMuo.Api.Common.Security;
using FarmaDeyMuo.Api.Common.Storage;
using FarmaDeyMuo.Api.Modules.Inventario;
using Microsoft.EntityFrameworkCore;

namespace FarmaDeyMuo.Api.Modules.FacturasOcr;

public record OcrFilaEditableDto(
    string TempId,
    string ProductoDetectado,
    Guid? ProductoCoincidenciaId,
    string? ProductoCoincidenciaNombre,
    string? ProductoCoincidenciaSku,
    string TipoProductoSugerido,
    int UnidadesPorCaja,
    int Cantidad,
    string UnidadCompra, // "Caja" | "Unidad"
    decimal CostoUnitarioCompra,
    decimal CostoUnitarioBaseCalculado,
    decimal? CostoUnitarioBaseAnterior,
    bool AlertaSubidaCosto,
    decimal PrecioVentaSugeridoUnidad,
    decimal? PrecioVentaActualUnidad,
    string? NumeroLote,
    DateOnly? FechaVencimiento,
    bool Seleccionado
);

public record EscanearFacturaResponse(
    string? ProveedorDetectado,
    Guid? ProveedorCoincidenciaId,
    string? NumeroFacturaDetectado,
    DateOnly FechaFacturaDetectada,
    bool FacturaDuplicada,
    string ProveedorOcrUsado,
    decimal PorcentajeGananciaConfigurado,
    List<OcrFilaEditableDto> Filas
);

public record ConfirmarFacturaFilaRequest(
    Guid? ProductoId,
    string NombreProductoNuevo,
    string TipoProductoNuevo, // "Farmacia" | "Varios"
    string? CategoriaNueva,
    int UnidadesPorCajaNuevo,
    bool EsExentoIvaNuevo,
    int CantidadPresentacion,
    string UnidadCompra, // "Caja" | "Unidad"
    decimal CostoUnitarioCompra,
    string? NumeroLote,
    DateOnly? FechaVencimiento,
    bool ActualizarPrecioVenta,
    decimal? NuevoPrecioVentaUnidad
);

public record ConfirmarFacturaRequest(
    Guid ProveedorId,
    string NumeroFactura,
    DateOnly FechaFactura,
    string? Notas,
    List<ConfirmarFacturaFilaRequest> Filas
);

public record FacturaCompraResumenDto(
    Guid Id,
    Guid ProveedorId,
    string ProveedorNombre,
    string NumeroFactura,
    DateOnly FechaFactura,
    decimal TotalFactura,
    string Estado,
    bool TieneImagen,
    int CantidadLineas,
    int CantidadAlertasSubidaCosto,
    DateTime CreatedAtUtc
);

public record ConfirmarFacturaResponse(
    FacturaCompraResumenDto Factura,
    List<string> AlertasSubidaCosto
);

public static class FacturasOcrEndpoints
{
    private static readonly JsonSerializerOptions JsonOpts = new() { PropertyNameCaseInsensitive = true };

    public static void MapFacturasOcrEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/facturas").WithTags("Facturas OCR").RequireAuthorization(AuthPolicies.AdminAny);

        // RF-06 & RF-07: Escanear imagen con validación de tamaño + Magic Bytes + RateLimit + OCR
        group.MapPost("/escanear", async (
            HttpRequest httpRequest,
            IOcrFacturaService ocrService,
            AppDbContext db,
            CancellationToken ct) =>
        {
            if (!httpRequest.HasFormContentType)
                throw new DomainException("Debes enviar la imagen como multipart/form-data.");

            var form = await httpRequest.ReadFormAsync(ct);
            var file = form.Files.GetFile("archivo") ?? form.Files.FirstOrDefault()
                ?? throw new DomainException("Debes adjuntar una fotografía de la factura.");

            await using var ms = new MemoryStream();
            await file.CopyToAsync(ms, ct);
            var bytes = ms.ToArray();

            var validation = FileSignatureValidator.ValidateImage(bytes);
            if (!validation.IsValid)
                throw new DomainException(validation.Error!, StatusCodes.Status400BadRequest, "INVALID_FILE_SIGNATURE");

            var extraction = await ocrService.ExtraerFacturaAsync(bytes, validation.DetectedContentType, ct);

            var cfg = await db.ConfiguracionesSucursal.AsNoTracking().FirstOrDefaultAsync(ct);
            var margenSugerido = cfg?.PorcentajeGananciaSugerido ?? 30m;

            var proveedores = await db.Proveedores.AsNoTracking().Where(p => p.Activo).ToListAsync(ct);
            Proveedor? provMatch = null;
            if (!string.IsNullOrWhiteSpace(extraction.ProveedorDetectado))
            {
                var pNorm = extraction.ProveedorDetectado.ToLowerInvariant();
                provMatch = proveedores.FirstOrDefault(p =>
                    p.Nombre.ToLowerInvariant().Contains(pNorm) || pNorm.Contains(p.Nombre.ToLowerInvariant()));
            }

            var duplicada = false;
            if (provMatch != null && !string.IsNullOrWhiteSpace(extraction.NumeroFacturaDetectado))
            {
                var numNorm = extraction.NumeroFacturaDetectado.Trim().ToUpperInvariant();
                duplicada = await db.FacturasCompra.AnyAsync(
                    f => f.ProveedorId == provMatch.Id && f.NumeroFactura == numNorm, ct);
            }

            var catalogo = await db.Productos.AsNoTracking().Where(p => p.Activo).ToListAsync(ct);
            var filas = new List<OcrFilaEditableDto>();

            foreach (var item in extraction.Items)
            {
                var match = FindBestProductMatch(catalogo, item.NombreDetectado, item.CodigoBarrasDetectado);
                var unidadesCaja = match?.UnidadesPorCaja ?? 1;
                var esCaja = string.Equals(item.UnidadCompra, "Caja", StringComparison.OrdinalIgnoreCase);
                var factor = esCaja ? Math.Max(1, unidadesCaja) : 1;
                var costoBase = Math.Round(item.CostoUnitario / factor, 4);
                var costoAnterior = match?.CostoUnitarioBase;
                var subioCosto = costoAnterior.HasValue && costoAnterior.Value > 0 && costoBase > costoAnterior.Value;
                var precioSugerido = Math.Round(costoBase * (1m + margenSugerido / 100m), 2);
                var tipoSugerido = match?.TipoProducto.ToString()
                    ?? (!string.IsNullOrWhiteSpace(item.NumeroLote) || item.FechaVencimiento.HasValue ? "Farmacia" : "Varios");

                filas.Add(new OcrFilaEditableDto(
                    Guid.NewGuid().ToString("N")[..8],
                    item.NombreDetectado,
                    match?.Id,
                    match?.Nombre,
                    match?.SkuInterno,
                    tipoSugerido,
                    unidadesCaja,
                    item.Cantidad,
                    esCaja ? "Caja" : "Unidad",
                    item.CostoUnitario,
                    costoBase,
                    costoAnterior,
                    subioCosto,
                    precioSugerido > 0 ? precioSugerido : 1m,
                    match?.PrecioVentaUnidad,
                    item.NumeroLote,
                    item.FechaVencimiento,
                    true));
            }

            return Results.Ok(new EscanearFacturaResponse(
                extraction.ProveedorDetectado,
                provMatch?.Id,
                extraction.NumeroFacturaDetectado,
                extraction.FechaFacturaDetectada ?? DateOnly.FromDateTime(DateTime.UtcNow),
                duplicada,
                extraction.ProveedorOcrUsado,
                margenSugerido,
                filas));
        })
        .RequireRateLimiting("ocr")
        .DisableAntiforgery();

        // RF-08: Verificación en vivo de factura duplicada (Proveedor + Número de Factura)
        group.MapGet("/verificar-duplicado", async (Guid proveedorId, string numeroFactura, AppDbContext db, CancellationToken ct) =>
        {
            var numNorm = (numeroFactura ?? string.Empty).Trim().ToUpperInvariant();
            if (proveedorId == Guid.Empty || string.IsNullOrWhiteSpace(numNorm))
                return Results.Ok(new { duplicada = false });

            var duplicada = await db.FacturasCompra
                .AnyAsync(f => f.ProveedorId == proveedorId && f.NumeroFactura == numNorm, ct);

            return Results.Ok(new { duplicada });
        });

        // RF-09: Solo al pulsar "Confirmar ingreso" se suma stock, actualiza costo y guarda foto en Storage privado
        group.MapPost("/confirmar", async (
            HttpRequest httpRequest,
            ICurrentUserService currentUser,
            AppDbContext db,
            InventarioService inventarioService,
            IFileStorageService storageService,
            CancellationToken ct) =>
        {
            ConfirmarFacturaRequest? request;
            byte[]? imageBytes = null;
            string? imageContentType = null;
            string? imageExt = null;

            if (httpRequest.HasFormContentType)
            {
                var form = await httpRequest.ReadFormAsync(ct);
                var payloadStr = form["payload"].FirstOrDefault()
                    ?? throw new DomainException("Falta el campo payload con los datos de la factura.");

                request = JsonSerializer.Deserialize<ConfirmarFacturaRequest>(payloadStr, JsonOpts);
                var file = form.Files.GetFile("archivo") ?? form.Files.FirstOrDefault();
                if (file != null && file.Length > 0)
                {
                    await using var ms = new MemoryStream();
                    await file.CopyToAsync(ms, ct);
                    var bytes = ms.ToArray();
                    var val = FileSignatureValidator.ValidateImage(bytes);
                    if (!val.IsValid)
                        throw new DomainException(val.Error!, StatusCodes.Status400BadRequest, "INVALID_FILE_SIGNATURE");

                    imageBytes = bytes;
                    imageContentType = val.DetectedContentType;
                    imageExt = val.Extension;
                }
            }
            else
            {
                request = await httpRequest.ReadFromJsonAsync<ConfirmarFacturaRequest>(JsonOpts, ct);
            }

            if (request == null || request.Filas == null || request.Filas.Count == 0)
                throw new DomainException("Debes confirmar al menos un producto en la factura.");

            var numFacturaNorm = request.NumeroFactura.Trim().ToUpperInvariant();
            if (string.IsNullOrWhiteSpace(numFacturaNorm))
                throw new DomainException("El número de factura es obligatorio.");

            var proveedor = await db.Proveedores.FirstOrDefaultAsync(p => p.Id == request.ProveedorId, ct)
                ?? throw new DomainException("Proveedor no encontrado en esta sucursal.", StatusCodes.Status404NotFound);

            // RF-08: Control estricto de duplicados Proveedor + N° Factura
            if (await db.FacturasCompra.AnyAsync(f => f.ProveedorId == proveedor.Id && f.NumeroFactura == numFacturaNorm, ct))
                throw new DomainException($"La factura '{numFacturaNorm}' del proveedor '{proveedor.Nombre}' ya fue ingresada previamente.", StatusCodes.Status409Conflict, "DUPLICATE_INVOICE");

            await using var tx = await db.Database.BeginTransactionAsync(ct);

            var factura = new FacturaCompra
            {
                SucursalId = currentUser.SucursalId,
                ProveedorId = proveedor.Id,
                NumeroFactura = numFacturaNorm,
                FechaFactura = request.FechaFactura,
                Estado = EstadoFacturaCompra.Confirmada,
                Notas = string.IsNullOrWhiteSpace(request.Notas) ? null : request.Notas.Trim(),
                RegistradoPorUsuarioId = currentUser.UserId,
                ConfirmadoAtUtc = DateTime.UtcNow
            };

            var alertasSubida = new List<string>();
            var totalFactura = 0m;

            foreach (var fila in request.Filas)
            {
                if (fila.CantidadPresentacion <= 0)
                    throw new DomainException("Todas las cantidades confirmadas deben ser mayores a cero.");

                Producto producto;
                if (fila.ProductoId.HasValue)
                {
                    producto = await db.Productos.FirstOrDefaultAsync(p => p.Id == fila.ProductoId.Value, ct)
                        ?? throw new DomainException($"Producto no encontrado: {fila.ProductoId}");
                }
                else
                {
                    if (string.IsNullOrWhiteSpace(fila.NombreProductoNuevo))
                        throw new DomainException("Debes asignar un producto existente o indicar el nombre del nuevo producto.");

                    var tipoNuevo = Enum.TryParse<TipoProducto>(fila.TipoProductoNuevo, true, out var t) ? t : TipoProducto.Farmacia;
                    var sku = await inventarioService.GenerarSkuInternoAsync(tipoNuevo, ct);
                    var cajas = tipoNuevo == TipoProducto.Farmacia ? Math.Max(1, fila.UnidadesPorCajaNuevo) : 1;
                    var factorInicial = string.Equals(fila.UnidadCompra, "Caja", StringComparison.OrdinalIgnoreCase) ? cajas : 1;
                    var costoBaseInicial = Math.Round(fila.CostoUnitarioCompra / factorInicial, 4);

                    producto = new Producto
                    {
                        SucursalId = currentUser.SucursalId,
                        TipoProducto = tipoNuevo,
                        Nombre = fila.NombreProductoNuevo.Trim(),
                        Categoria = string.IsNullOrWhiteSpace(fila.CategoriaNueva) ? (tipoNuevo == TipoProducto.Farmacia ? "Medicamentos" : "Varios") : fila.CategoriaNueva.Trim(),
                        SkuInterno = sku,
                        UnidadesPorCaja = cajas,
                        EsExentoIva = fila.EsExentoIvaNuevo,
                        CostoUnitarioBase = costoBaseInicial,
                        PrecioVentaUnidad = fila.NuevoPrecioVentaUnidad is > 0
                            ? fila.NuevoPrecioVentaUnidad.Value
                            : Math.Round(Math.Max(1m, costoBaseInicial * 1.30m), 2),
                        Activo = true
                    };
                    db.Productos.Add(producto);
                }

                var unidadCompra = string.Equals(fila.UnidadCompra, "Caja", StringComparison.OrdinalIgnoreCase)
                    ? UnidadCompra.Caja
                    : UnidadCompra.Unidad;

                var factor = unidadCompra == UnidadCompra.Caja ? Math.Max(1, producto.UnidadesPorCaja) : 1;
                var unidadesBase = fila.CantidadPresentacion * factor;
                var costoAnterior = producto.CostoUnitarioBase;
                var costoBaseNuevo = Math.Round(fila.CostoUnitarioCompra / factor, 4);
                var subioCosto = costoAnterior > 0 && costoBaseNuevo > costoAnterior;

                if (subioCosto)
                {
                    alertasSubida.Add($"{producto.Nombre}: costo base subió de C$ {costoAnterior:F2} a C$ {costoBaseNuevo:F2}.");
                }

                var lote = await inventarioService.IngresarStockLoteAsync(
                    producto,
                    unidadesBase,
                    costoBaseNuevo,
                    fila.NumeroLote,
                    producto.TipoProducto == TipoProducto.Farmacia ? fila.FechaVencimiento : null,
                    ct);

                producto.CostoUnitarioBase = costoBaseNuevo;
                if (fila.ActualizarPrecioVenta && fila.NuevoPrecioVentaUnidad is > 0)
                {
                    producto.PrecioVentaUnidad = fila.NuevoPrecioVentaUnidad.Value;
                }
                producto.UpdatedAtUtc = DateTime.UtcNow;

                totalFactura += Math.Round(fila.CantidadPresentacion * fila.CostoUnitarioCompra, 2);

                factura.Detalles.Add(new DetalleFacturaCompra
                {
                    ProductoId = producto.Id,
                    LoteGeneradoId = lote.Id,
                    CantidadPresentacion = fila.CantidadPresentacion,
                    UnidadCompra = unidadCompra,
                    CantidadUnidadesBase = unidadesBase,
                    CostoUnitarioCompra = fila.CostoUnitarioCompra,
                    CostoUnitarioBaseNuevo = costoBaseNuevo,
                    CostoUnitarioBaseAnterior = costoAnterior,
                    AlertaSubidaCosto = subioCosto,
                    NumeroLote = lote.NumeroLote,
                    FechaVencimiento = lote.FechaVencimiento
                });
            }

            factura.TotalFactura = Math.Round(totalFactura, 2);

            if (imageBytes != null && imageContentType != null && imageExt != null)
            {
                var path = $"sucursales/{currentUser.SucursalId}/facturas/{DateTime.UtcNow:yyyy/MM}/{factura.Id}{imageExt}";
                factura.StoragePath = await storageService.UploadPrivateAsync(path, imageBytes, imageContentType, ct);
            }

            db.FacturasCompra.Add(factura);
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);

            var resumen = new FacturaCompraResumenDto(
                factura.Id,
                proveedor.Id,
                proveedor.Nombre,
                factura.NumeroFactura,
                factura.FechaFactura,
                factura.TotalFactura,
                factura.Estado.ToString(),
                !string.IsNullOrWhiteSpace(factura.StoragePath),
                factura.Detalles.Count,
                factura.Detalles.Count(d => d.AlertaSubidaCosto),
                factura.CreatedAtUtc);

            return Results.Created($"/api/v1/facturas/{factura.Id}", new ConfirmarFacturaResponse(resumen, alertasSubida));
        }).DisableAntiforgery();

        group.MapGet("/", async (AppDbContext db, CancellationToken ct) =>
        {
            var list = await db.FacturasCompra
                .AsNoTracking()
                .Include(f => f.Proveedor)
                .Include(f => f.Detalles)
                .OrderByDescending(f => f.CreatedAtUtc)
                .Take(100)
                .Select(f => new FacturaCompraResumenDto(
                    f.Id,
                    f.ProveedorId,
                    f.Proveedor.Nombre,
                    f.NumeroFactura,
                    f.FechaFactura,
                    f.TotalFactura,
                    f.Estado.ToString(),
                    f.StoragePath != null,
                    f.Detalles.Count,
                    f.Detalles.Count(d => d.AlertaSubidaCosto),
                    f.CreatedAtUtc))
                .ToListAsync(ct);

            return Results.Ok(list);
        });

        // Signed URL temporal generada exclusivamente por .NET para el bucket privado
        group.MapGet("/{id:guid}/imagen-url", async (Guid id, AppDbContext db, IFileStorageService storageService, CancellationToken ct) =>
        {
            var factura = await db.FacturasCompra.AsNoTracking().FirstOrDefaultAsync(f => f.Id == id, ct)
                ?? throw new DomainException("Factura no encontrada en esta sucursal.", StatusCodes.Status404NotFound);

            if (string.IsNullOrWhiteSpace(factura.StoragePath))
                throw new DomainException("Esta factura no tiene imagen adjunta.", StatusCodes.Status404NotFound);

            var signedUrl = await storageService.GetSignedUrlAsync(factura.StoragePath, 300, ct);
            return Results.Ok(new { url = signedUrl, expiresInSeconds = 300 });
        });

        // Preview local protegido por SucursalId (solo activo cuando Storage__Provider=Local)
        group.MapGet("/local-preview", async (string path, ICurrentUserService currentUser, IFileStorageService storageService, CancellationToken ct) =>
        {
            var expectedPrefix = $"sucursales/{currentUser.SucursalId}/";
            if (string.IsNullOrWhiteSpace(path) || !path.StartsWith(expectedPrefix, StringComparison.OrdinalIgnoreCase))
                throw new DomainException("Acceso denegado a este archivo.", StatusCodes.Status403Forbidden);

            var file = await storageService.ReadLocalFileAsync(path, ct);
            if (file == null)
                return Results.NotFound();

            return Results.File(file.Value.Data, file.Value.ContentType);
        });
    }

    private static Producto? FindBestProductMatch(List<Producto> catalogo, string nombreDetectado, string? codigoBarras)
    {
        if (!string.IsNullOrWhiteSpace(codigoBarras))
        {
            var byBarcode = catalogo.FirstOrDefault(p =>
                string.Equals(p.CodigoBarras, codigoBarras.Trim(), StringComparison.OrdinalIgnoreCase));
            if (byBarcode != null) return byBarcode;
        }

        var tokens = Tokenize(nombreDetectado);
        if (tokens.Count == 0) return null;

        Producto? best = null;
        var bestScore = 0.0;

        foreach (var p in catalogo)
        {
            var prodTokens = Tokenize($"{p.Nombre} {p.PrincipioActivo}");
            if (prodTokens.Count == 0) continue;

            var overlap = tokens.Intersect(prodTokens).Count();
            var score = (double)overlap / Math.Max(1, Math.Min(tokens.Count, prodTokens.Count));
            if (score > bestScore && score >= 0.5)
            {
                bestScore = score;
                best = p;
            }
        }

        return best;
    }

    private static HashSet<string> Tokenize(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return [];
        return text.ToLowerInvariant()
            .Split([' ', '-', '/', ',', '.', '(', ')'], StringSplitOptions.RemoveEmptyEntries)
            .Where(t => t.Length >= 3)
            .ToHashSet();
    }
}

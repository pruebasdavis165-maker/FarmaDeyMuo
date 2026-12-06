using FarmaDeyMuo.Api.Common;
using FarmaDeyMuo.Api.Common.Auth;
using FarmaDeyMuo.Api.Common.Domain;
using FarmaDeyMuo.Api.Common.Persistence;
using FarmaDeyMuo.Api.Common.Security;
using FarmaDeyMuo.Api.Modules.Inventario;
using FarmaDeyMuo.Api.Modules.Ventas;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace FarmaDeyMuo.Tests;

internal sealed class FakeCurrentUser(Guid userId, Guid sucursalId, RolUsuario rol = RolUsuario.AdminGlobal, string email = "admin@test.local") : ICurrentUserService
{
    public bool IsAuthenticated => true;
    public Guid UserId { get; set; } = userId;
    public string Email { get; set; } = email;
    public RolUsuario Rol { get; set; } = rol;
    public Guid SucursalId { get; set; } = sucursalId;
    public string? IpAddress => "127.0.0.1";
}

public class FarmaciaCoreTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly Argon2PasswordHasher _hasher = new();

    public FarmaciaCoreTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();
    }

    private AppDbContext CreateContext(ICurrentUserService currentUser)
    {
        var opts = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(_connection)
            .AddInterceptors(new AuditSaveChangesInterceptor(currentUser))
            .Options;

        var ctx = new AppDbContext(opts, currentUser);
        ctx.Database.EnsureCreated();
        return ctx;
    }

    private async Task<(Sucursal sucursal, Usuario admin, Usuario cajero, TurnoCaja turno)> SeedBaseAsync(AppDbContext db)
    {
        var sucursal = new Sucursal
        {
            Nombre = "Casa Matriz",
            Activa = true,
            Configuracion = new ConfiguracionSucursal
            {
                NombreComercial = "FarmaDeyMuo Test",
                PorcentajeIva = 15m,
                PrecioIncluyeIva = true,
                TasaCambioUsd = 36.60m,
                PermitirDescuentoCajero = false,
                TopeDescuentoPorcentaje = 10m
            }
        };
        db.Sucursales.Add(sucursal);

        var admin = new Usuario
        {
            SucursalId = sucursal.Id,
            NombreCompleto = "Dueño Admin",
            Email = "admin@test.local",
            PasswordHash = _hasher.Hash("Admin123!"),
            PinSupervisorHash = _hasher.Hash("9988"),
            Rol = RolUsuario.AdminGlobal,
            Activo = true
        };

        var cajero = new Usuario
        {
            SucursalId = sucursal.Id,
            NombreCompleto = "Cajero Turno",
            Email = "cajero@test.local",
            PasswordHash = _hasher.Hash("Cajero123!"),
            Rol = RolUsuario.Cajero,
            Activo = true
        };

        db.Usuarios.AddRange(admin, cajero);

        var turno = new TurnoCaja
        {
            SucursalId = sucursal.Id,
            UsuarioId = cajero.Id,
            FondoInicial = 1000m,
            Estado = EstadoTurnoCaja.Abierto
        };
        db.TurnosCaja.Add(turno);
        await db.SaveChangesAsync();

        return (sucursal, admin, cajero, turno);
    }

    [Fact]
    public async Task VentaFraccionada_ConReglaFEFO_DescuentaPrimeroLoteMasProximoEIgnoraVencidos()
    {
        var tempUser = new FakeCurrentUser(Guid.NewGuid(), Guid.NewGuid());
        await using var setupDb = CreateContext(tempUser);
        var (sucursal, _, cajero, _) = await SeedBaseAsync(setupDb);

        var cajeroUser = new FakeCurrentUser(cajero.Id, sucursal.Id, RolUsuario.Cajero, cajero.Email);
        await using var db = CreateContext(cajeroUser);

        var hoy = DateOnly.FromDateTime(DateTime.UtcNow);
        var prod = new Producto
        {
            SucursalId = sucursal.Id,
            TipoProducto = TipoProducto.Farmacia,
            Nombre = "Acetaminofén 500mg",
            Categoria = "Analgésicos",
            SkuInterno = "FAR-0001",
            UnidadesPorBlister = 10,
            UnidadesPorCaja = 100,
            EsExentoIva = true,
            CostoUnitarioBase = 1.50m,
            PrecioVentaUnidad = 3.00m,
            PrecioVentaBlister = 25.00m,
            PrecioVentaCaja = 220.00m
        };
        db.Productos.Add(prod);

        // Lote vencido (debe ignorarse)
        var loteVencido = new Lote
        {
            SucursalId = sucursal.Id, ProductoId = prod.Id, NumeroLote = "L-VENCIDO",
            FechaVencimiento = hoy.AddDays(-5), CantidadInicial = 50, CantidadDisponible = 50, CostoUnitarioBase = 1.00m
        };
        // Lote próximo a vencer (FEFO: debe descontarse primero)
        var lotePrimero = new Lote
        {
            SucursalId = sucursal.Id, ProductoId = prod.Id, NumeroLote = "L-PRONTO",
            FechaVencimiento = hoy.AddDays(30), CantidadInicial = 15, CantidadDisponible = 15, CostoUnitarioBase = 1.20m
        };
        // Lote lejano (debe recibir el remanente)
        var loteSegundo = new Lote
        {
            SucursalId = sucursal.Id, ProductoId = prod.Id, NumeroLote = "L-LEJANO",
            FechaVencimiento = hoy.AddDays(180), CantidadInicial = 100, CantidadDisponible = 100, CostoUnitarioBase = 1.80m
        };
        db.Lotes.AddRange(loteVencido, lotePrimero, loteSegundo);
        await db.SaveChangesAsync();

        var invService = new InventarioService(db);
        var ventasService = new VentasService(db, cajeroUser, _hasher, invService);

        // Vender 2 blísteres = 20 unidades base -> 15 de L-PRONTO + 5 de L-LEJANO
        var ticket = await ventasService.RegistrarVentaAsync(new CrearVentaRequest(
            Guid.NewGuid(),
            [new CrearVentaItemRequest(prod.Id, "Blister", 2)],
            0m,
            null,
            "NIO",
            100m));

        Assert.Equal(50m, ticket.Total); // 2 * C$25
        Assert.Equal(50m, ticket.VueltoCordobas);
        Assert.Equal(0m, ticket.IvaCalculado); // Exento IVA

        var lVencido = await db.Lotes.AsNoTracking().FirstAsync(l => l.Id == loteVencido.Id);
        var lPrimero = await db.Lotes.AsNoTracking().FirstAsync(l => l.Id == lotePrimero.Id);
        var lSegundo = await db.Lotes.AsNoTracking().FirstAsync(l => l.Id == loteSegundo.Id);

        Assert.Equal(50, lVencido.CantidadDisponible); // intacto (vencido)
        Assert.Equal(0, lPrimero.CantidadDisponible);  // agotado primero (FEFO)
        Assert.Equal(95, lSegundo.CantidadDisponible); // 100 - 5
    }

    [Fact]
    public async Task IdempotencyKey_EvitaVentasDuplicadasYDescuentoDobleEnReintentos()
    {
        var tempUser = new FakeCurrentUser(Guid.NewGuid(), Guid.NewGuid());
        await using var setupDb = CreateContext(tempUser);
        var (sucursal, _, cajero, _) = await SeedBaseAsync(setupDb);

        var cajeroUser = new FakeCurrentUser(cajero.Id, sucursal.Id, RolUsuario.Cajero, cajero.Email);
        await using var db = CreateContext(cajeroUser);

        var prod = new Producto
        {
            SucursalId = sucursal.Id,
            TipoProducto = TipoProducto.Varios,
            Nombre = "Bolsa de Regalo",
            Categoria = "Regalos",
            SkuInterno = "VAR-0001",
            EsExentoIva = false,
            CostoUnitarioBase = 10m,
            PrecioVentaUnidad = 23m // Incluye 15% IVA (base=20, iva=3)
        };
        db.Productos.Add(prod);
        db.Lotes.Add(new Lote
        {
            SucursalId = sucursal.Id, ProductoId = prod.Id, NumeroLote = "GENERAL",
            EsLoteGenerico = true, CantidadInicial = 10, CantidadDisponible = 10, CostoUnitarioBase = 10m
        });
        await db.SaveChangesAsync();

        var service = new VentasService(db, cajeroUser, _hasher, new InventarioService(db));
        var idempotencyKey = Guid.NewGuid();
        var req = new CrearVentaRequest(idempotencyKey, [new CrearVentaItemRequest(prod.Id, "Unidad", 2)], 0m, null, "NIO", 50m);

        var first = await service.RegistrarVentaAsync(req);
        var second = await service.RegistrarVentaAsync(req);

        Assert.Equal(first.Id, second.Id);
        Assert.Equal(first.NumeroTicket, second.NumeroTicket);
        Assert.Equal(6m, first.IvaCalculado); // 46 - 46/1.15 = 6.00 (IVA incluido)
        Assert.Equal(46m, first.Total);

        var stockRestante = await db.Lotes.Where(l => l.ProductoId == prod.Id).SumAsync(l => l.CantidadDisponible);
        Assert.Equal(8, stockRestante); // Solo descontó 2 unidades, no 4
    }

    [Fact]
    public async Task AnularVenta_ExigePinValido_RestauraLotesYGrabaAuditLog()
    {
        var tempUser = new FakeCurrentUser(Guid.NewGuid(), Guid.NewGuid());
        await using var setupDb = CreateContext(tempUser);
        var (sucursal, _, cajero, _) = await SeedBaseAsync(setupDb);

        var cajeroUser = new FakeCurrentUser(cajero.Id, sucursal.Id, RolUsuario.Cajero, cajero.Email);
        await using var db = CreateContext(cajeroUser);

        var prod = new Producto
        {
            SucursalId = sucursal.Id, TipoProducto = TipoProducto.Varios, Nombre = "Cortauñas",
            Categoria = "Personal", SkuInterno = "VAR-0002", EsExentoIva = false,
            CostoUnitarioBase = 15m, PrecioVentaUnidad = 35m
        };
        var lote = new Lote
        {
            SucursalId = sucursal.Id, Producto = prod, NumeroLote = "GENERAL",
            EsLoteGenerico = true, CantidadInicial = 5, CantidadDisponible = 5, CostoUnitarioBase = 15m
        };
        db.Productos.Add(prod);
        db.Lotes.Add(lote);
        await db.SaveChangesAsync();

        var service = new VentasService(db, cajeroUser, _hasher, new InventarioService(db));
        var ticket = await service.RegistrarVentaAsync(new CrearVentaRequest(
            Guid.NewGuid(), [new CrearVentaItemRequest(prod.Id, "Unidad", 3)], 0m, null, "NIO", 150m));

        // PIN incorrecto debe fallar con 403
        await Assert.ThrowsAsync<DomainException>(() =>
            service.AnularVentaAsync(ticket.Id, new AnularVentaRequest("0000", "Error en cobro")));

        // PIN correcto ("9988") debe restaurar stock y registrar AuditLog
        var anulada = await service.AnularVentaAsync(ticket.Id, new AnularVentaRequest("9988", "Cliente canceló la compra"));
        Assert.Equal("Anulada", anulada.Estado);

        var stockFinal = await db.Lotes.AsNoTracking().FirstAsync(l => l.Id == lote.Id);
        Assert.Equal(5, stockFinal.CantidadDisponible);

        var audit = await db.AuditLogs.AsNoTracking().FirstOrDefaultAsync(a => a.Accion == "ANULACION_VENTA");
        Assert.NotNull(audit);
    }

    [Fact]
    public async Task UtilidadHistorica_NoSeAlteraCuandoCambiaElCostoFuturoDelProducto()
    {
        var tempUser = new FakeCurrentUser(Guid.NewGuid(), Guid.NewGuid());
        await using var setupDb = CreateContext(tempUser);
        var (sucursal, _, cajero, _) = await SeedBaseAsync(setupDb);

        var cajeroUser = new FakeCurrentUser(cajero.Id, sucursal.Id, RolUsuario.Cajero, cajero.Email);
        await using var db = CreateContext(cajeroUser);

        var prod = new Producto
        {
            SucursalId = sucursal.Id, TipoProducto = TipoProducto.Varios, Nombre = "Cepillo Dental",
            Categoria = "Higiene", SkuInterno = "VAR-0003", EsExentoIva = false,
            CostoUnitarioBase = 10m, PrecioVentaUnidad = 25m
        };
        db.Productos.Add(prod);
        db.Lotes.Add(new Lote
        {
            SucursalId = sucursal.Id, Producto = prod, NumeroLote = "GENERAL",
            EsLoteGenerico = true, CantidadInicial = 20, CantidadDisponible = 20, CostoUnitarioBase = 10m
        });
        await db.SaveChangesAsync();

        var service = new VentasService(db, cajeroUser, _hasher, new InventarioService(db));
        var ticket = await service.RegistrarVentaAsync(new CrearVentaRequest(
            Guid.NewGuid(), [new CrearVentaItemRequest(prod.Id, "Unidad", 2)], 0m, null, "NIO", 50m));

        // Subir el costo del producto después de la venta
        prod.CostoUnitarioBase = 22m;
        await db.SaveChangesAsync();

        // El snapshot histórico en DetalleVenta debe conservar C$10 y ganancia C$30 (50 - 20)
        var detalle = await db.DetallesVenta.AsNoTracking().FirstAsync(d => d.VentaId == ticket.Id);
        Assert.Equal(10m, detalle.CostoUnitarioBaseSnapshot);
        Assert.Equal(30m, detalle.GananciaLinea);
    }

    [Fact]
    public async Task GlobalQueryFilter_BloqueaAccesoCruzadoEntreSucursales_AntiIDOR()
    {
        var sucA = new Sucursal { Nombre = "Sucursal A", Configuracion = new ConfiguracionSucursal() };
        var sucB = new Sucursal { Nombre = "Sucursal B", Configuracion = new ConfiguracionSucursal() };

        var userA = new FakeCurrentUser(Guid.NewGuid(), sucA.Id, RolUsuario.AdminSucursal);
        await using var dbA = CreateContext(userA);
        dbA.Sucursales.AddRange(sucA, sucB);

        var prodA = new Producto
        {
            SucursalId = sucA.Id, TipoProducto = TipoProducto.Varios, Nombre = "Secreto Sucursal A",
            Categoria = "General", SkuInterno = "VAR-9001", CostoUnitarioBase = 5m, PrecioVentaUnidad = 10m
        };
        dbA.Productos.Add(prodA);
        await dbA.SaveChangesAsync();

        // Usuario de Sucursal B intenta leer prodA manipulando el ID
        var userB = new FakeCurrentUser(Guid.NewGuid(), sucB.Id, RolUsuario.AdminSucursal);
        await using var dbB = CreateContext(userB);
        var fetchedByB = await dbB.Productos.FirstOrDefaultAsync(p => p.Id == prodA.Id);

        Assert.Null(fetchedByB);
    }

    [Fact]
    public async Task ConcurrenciaOptimista_EnLotes_ImpideSobrescrituraSimultanea()
    {
        var suc = new Sucursal { Nombre = "Sucursal Conc", Configuracion = new ConfiguracionSucursal() };
        var user = new FakeCurrentUser(Guid.NewGuid(), suc.Id, RolUsuario.AdminGlobal);

        await using var db1 = CreateContext(user);
        db1.Sucursales.Add(suc);
        var prod = new Producto
        {
            SucursalId = suc.Id, TipoProducto = TipoProducto.Varios, Nombre = "Item Único",
            Categoria = "General", SkuInterno = "VAR-7777", CostoUnitarioBase = 10m, PrecioVentaUnidad = 20m
        };
        var lote = new Lote
        {
            SucursalId = suc.Id, Producto = prod, NumeroLote = "GENERAL",
            EsLoteGenerico = true, CantidadInicial = 1, CantidadDisponible = 1, CostoUnitarioBase = 10m
        };
        db1.Productos.Add(prod);
        db1.Lotes.Add(lote);
        await db1.SaveChangesAsync();

        // Dos transacciones leen el mismo lote simultáneamente
        await using var txCtx1 = CreateContext(user);
        await using var txCtx2 = CreateContext(user);

        var lote1 = await txCtx1.Lotes.FirstAsync(l => l.Id == lote.Id);
        var lote2 = await txCtx2.Lotes.FirstAsync(l => l.Id == lote.Id);

        lote1.CantidadDisponible -= 1;
        await txCtx1.SaveChangesAsync();

        lote2.CantidadDisponible -= 1;
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => txCtx2.SaveChangesAsync());
    }

    [Fact]
    public void FileSignatureValidator_ValidaMagicBytesYTamanoMaximo()
    {
        byte[] fakeJpg = "Esto es un script malicioso renombrado a factura.jpg"u8.ToArray();
        Assert.False(FileSignatureValidator.ValidateImage(fakeJpg).IsValid);

        byte[] validJpeg = [0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0x4A, 0x46, 0x49, 0x46, 0x00, 0x01];
        var jpegRes = FileSignatureValidator.ValidateImage(validJpeg);
        Assert.True(jpegRes.IsValid);
        Assert.Equal("image/jpeg", jpegRes.DetectedContentType);

        byte[] validPng = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00, 0x00, 0x0D];
        Assert.True(FileSignatureValidator.ValidateImage(validPng).IsValid);

        byte[] oversized = new byte[(2 * 1024 * 1024) + 10];
        oversized[0] = 0xFF; oversized[1] = 0xD8; oversized[2] = 0xFF;
        Assert.False(FileSignatureValidator.ValidateImage(oversized).IsValid);
    }

    public void Dispose()
    {
        _connection.Dispose();
        GC.SuppressFinalize(this);
    }
}

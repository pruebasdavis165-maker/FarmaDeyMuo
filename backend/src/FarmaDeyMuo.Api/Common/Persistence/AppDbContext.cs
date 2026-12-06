using FarmaDeyMuo.Api.Common.Auth;
using FarmaDeyMuo.Api.Common.Domain;
using Microsoft.EntityFrameworkCore;

namespace FarmaDeyMuo.Api.Common.Persistence;

public class AppDbContext(
    DbContextOptions<AppDbContext> options,
    ICurrentUserService currentUser) : DbContext(options)
{
    public Guid CurrentSucursalId => currentUser.SucursalId;

    public DbSet<Sucursal> Sucursales => Set<Sucursal>();
    public DbSet<ConfiguracionSucursal> ConfiguracionesSucursal => Set<ConfiguracionSucursal>();
    public DbSet<Usuario> Usuarios => Set<Usuario>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<Proveedor> Proveedores => Set<Proveedor>();
    public DbSet<Producto> Productos => Set<Producto>();
    public DbSet<Lote> Lotes => Set<Lote>();
    public DbSet<AjusteInventario> AjustesInventario => Set<AjusteInventario>();
    public DbSet<FacturaCompra> FacturasCompra => Set<FacturaCompra>();
    public DbSet<DetalleFacturaCompra> DetallesFacturaCompra => Set<DetalleFacturaCompra>();
    public DbSet<TurnoCaja> TurnosCaja => Set<TurnoCaja>();
    public DbSet<MovimientoCaja> MovimientosCaja => Set<MovimientoCaja>();
    public DbSet<Venta> Ventas => Set<Venta>();
    public DbSet<DetalleVenta> DetallesVenta => Set<DetalleVenta>();
    public DbSet<DetalleVentaLote> DetallesVentaLote => Set<DetalleVentaLote>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // --- Sucursal & ConfiguracionSucursal ---
        modelBuilder.Entity<Sucursal>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Nombre).HasMaxLength(150).IsRequired();
            e.HasIndex(x => x.Nombre).IsUnique();
        });

        modelBuilder.Entity<ConfiguracionSucursal>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.SucursalId).IsUnique();
            e.HasOne(x => x.Sucursal)
                .WithOne(s => s.Configuracion)
                .HasForeignKey<ConfiguracionSucursal>(x => x.SucursalId)
                .OnDelete(DeleteBehavior.Cascade);

            e.Property(x => x.NombreComercial).HasMaxLength(180).IsRequired();
            e.Property(x => x.Ruc).HasMaxLength(50);
            e.Property(x => x.Direccion).HasMaxLength(300).IsRequired();
            e.Property(x => x.Telefono).HasMaxLength(50).IsRequired();
            e.Property(x => x.MensajePieTicket).HasMaxLength(400).IsRequired();
            e.Property(x => x.MonedaBase).HasMaxLength(10).IsRequired();
            e.Property(x => x.SimboloMoneda).HasMaxLength(10).IsRequired();
            e.Property(x => x.TasaCambioUsd).HasPrecision(18, 4);
            e.Property(x => x.PorcentajeIva).HasPrecision(5, 2);
            e.Property(x => x.PorcentajeGananciaSugerido).HasPrecision(6, 2);
            e.Property(x => x.TopeDescuentoPorcentaje).HasPrecision(5, 2);

            e.HasQueryFilter(x => x.SucursalId == CurrentSucursalId);
        });

        // --- Usuario & RefreshToken ---
        modelBuilder.Entity<Usuario>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.NombreCompleto).HasMaxLength(150).IsRequired();
            e.Property(x => x.Email).HasMaxLength(200).IsRequired();
            e.HasIndex(x => x.Email).IsUnique();
            e.Property(x => x.PasswordHash).HasMaxLength(300).IsRequired();
            e.Property(x => x.PinSupervisorHash).HasMaxLength(300);
            e.HasOne(x => x.Sucursal)
                .WithMany(s => s.Usuarios)
                .HasForeignKey(x => x.SucursalId)
                .OnDelete(DeleteBehavior.Restrict);

            e.HasQueryFilter(x => x.SucursalId == CurrentSucursalId);
        });

        modelBuilder.Entity<RefreshToken>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.TokenHash).HasMaxLength(128).IsRequired();
            e.HasIndex(x => x.TokenHash).IsUnique();
            e.HasOne(x => x.Usuario)
                .WithMany(u => u.RefreshTokens)
                .HasForeignKey(x => x.UsuarioId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        // --- Proveedor ---
        modelBuilder.Entity<Proveedor>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Nombre).HasMaxLength(180).IsRequired();
            e.Property(x => x.Telefono).HasMaxLength(50);
            e.Property(x => x.Ruc).HasMaxLength(50);
            e.Property(x => x.Notas).HasMaxLength(400);
            e.HasIndex(x => new { x.SucursalId, x.Nombre });
            e.HasQueryFilter(x => x.SucursalId == CurrentSucursalId);
        });

        // --- Producto ---
        modelBuilder.Entity<Producto>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Nombre).HasMaxLength(200).IsRequired();
            e.Property(x => x.Categoria).HasMaxLength(100).IsRequired();
            e.Property(x => x.SkuInterno).HasMaxLength(40).IsRequired();
            e.Property(x => x.CodigoBarras).HasMaxLength(80);
            e.Property(x => x.PrincipioActivo).HasMaxLength(200);
            e.Property(x => x.Laboratorio).HasMaxLength(150);
            e.Property(x => x.Presentacion).HasMaxLength(150);

            e.Property(x => x.CostoUnitarioBase).HasPrecision(18, 4);
            e.Property(x => x.PrecioVentaUnidad).HasPrecision(18, 2);
            e.Property(x => x.PrecioVentaBlister).HasPrecision(18, 2);
            e.Property(x => x.PrecioVentaCaja).HasPrecision(18, 2);

            e.HasIndex(x => new { x.SucursalId, x.SkuInterno }).IsUnique();
            e.HasIndex(x => new { x.SucursalId, x.CodigoBarras })
                .IsUnique()
                .HasFilter("\"CodigoBarras\" IS NOT NULL");

            e.HasQueryFilter(x => x.SucursalId == CurrentSucursalId);
        });

        // --- Lote (FEFO + Concurrencia Optimista) ---
        modelBuilder.Entity<Lote>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.NumeroLote).HasMaxLength(80).IsRequired();
            e.Property(x => x.CostoUnitarioBase).HasPrecision(18, 4);
            e.Property(x => x.ConcurrencyStamp).IsConcurrencyToken();

            e.HasOne(x => x.Producto)
                .WithMany(p => p.Lotes)
                .HasForeignKey(x => x.ProductoId)
                .OnDelete(DeleteBehavior.Cascade);

            e.HasIndex(x => new { x.SucursalId, x.ProductoId, x.FechaVencimiento });
            e.HasQueryFilter(x => x.SucursalId == CurrentSucursalId);
        });

        // --- AjusteInventario ---
        modelBuilder.Entity<AjusteInventario>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Motivo).HasMaxLength(500).IsRequired();
            e.HasOne(x => x.Producto).WithMany().HasForeignKey(x => x.ProductoId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Lote).WithMany().HasForeignKey(x => x.LoteId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Usuario).WithMany().HasForeignKey(x => x.UsuarioId).OnDelete(DeleteBehavior.Restrict);
            e.HasQueryFilter(x => x.SucursalId == CurrentSucursalId);
        });

        // --- FacturaCompra & DetalleFacturaCompra (Control duplicados Proveedor + NumeroFactura) ---
        modelBuilder.Entity<FacturaCompra>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.NumeroFactura).HasMaxLength(80).IsRequired();
            e.Property(x => x.TotalFactura).HasPrecision(18, 2);
            e.Property(x => x.StoragePath).HasMaxLength(500);
            e.Property(x => x.Notas).HasMaxLength(500);

            e.HasOne(x => x.Proveedor).WithMany().HasForeignKey(x => x.ProveedorId).OnDelete(DeleteBehavior.Restrict);

            // RF-08: Impide duplicar Proveedor + Número de Factura dentro de la sucursal
            e.HasIndex(x => new { x.SucursalId, x.ProveedorId, x.NumeroFactura }).IsUnique();
            e.HasQueryFilter(x => x.SucursalId == CurrentSucursalId);
        });

        modelBuilder.Entity<DetalleFacturaCompra>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.CostoUnitarioCompra).HasPrecision(18, 4);
            e.Property(x => x.CostoUnitarioBaseNuevo).HasPrecision(18, 4);
            e.Property(x => x.CostoUnitarioBaseAnterior).HasPrecision(18, 4);
            e.Property(x => x.NumeroLote).HasMaxLength(80);
            e.HasOne(x => x.FacturaCompra).WithMany(f => f.Detalles).HasForeignKey(x => x.FacturaCompraId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Producto).WithMany().HasForeignKey(x => x.ProductoId).OnDelete(DeleteBehavior.Restrict);
        });

        // --- TurnoCaja & MovimientoCaja ---
        modelBuilder.Entity<TurnoCaja>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.FondoInicial).HasPrecision(18, 2);
            e.Property(x => x.EfectivoEsperado).HasPrecision(18, 2);
            e.Property(x => x.EfectivoContado).HasPrecision(18, 2);
            e.Property(x => x.Diferencia).HasPrecision(18, 2);
            e.Property(x => x.ObservacionesCierre).HasMaxLength(500);
            e.HasOne(x => x.Usuario).WithMany().HasForeignKey(x => x.UsuarioId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => new { x.SucursalId, x.UsuarioId, x.Estado });
            e.HasQueryFilter(x => x.SucursalId == CurrentSucursalId);
        });

        modelBuilder.Entity<MovimientoCaja>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Monto).HasPrecision(18, 2);
            e.Property(x => x.Concepto).HasMaxLength(300).IsRequired();
            e.HasOne(x => x.TurnoCaja).WithMany(t => t.Movimientos).HasForeignKey(x => x.TurnoCajaId).OnDelete(DeleteBehavior.Cascade);
            e.HasQueryFilter(x => x.SucursalId == CurrentSucursalId);
        });

        // --- Venta, DetalleVenta & DetalleVentaLote ---
        modelBuilder.Entity<Venta>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.NumeroTicket).HasMaxLength(40).IsRequired();
            e.Property(x => x.Subtotal).HasPrecision(18, 2);
            e.Property(x => x.Descuento).HasPrecision(18, 2);
            e.Property(x => x.IvaCalculado).HasPrecision(18, 2);
            e.Property(x => x.Total).HasPrecision(18, 2);
            e.Property(x => x.TasaCambioAplicada).HasPrecision(18, 4);
            e.Property(x => x.MontoRecibido).HasPrecision(18, 2);
            e.Property(x => x.MontoRecibidoCordobas).HasPrecision(18, 2);
            e.Property(x => x.VueltoCordobas).HasPrecision(18, 2);
            e.Property(x => x.MotivoAnulacion).HasMaxLength(400);

            e.HasOne(x => x.TurnoCaja).WithMany(t => t.Ventas).HasForeignKey(x => x.TurnoCajaId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Usuario).WithMany().HasForeignKey(x => x.UsuarioId).OnDelete(DeleteBehavior.Restrict);

            // RF-10: Idempotencia anti-doble clic y anti-cold-start
            e.HasIndex(x => new { x.SucursalId, x.IdempotencyKey }).IsUnique();
            e.HasIndex(x => new { x.SucursalId, x.FechaUtc });
            e.HasQueryFilter(x => x.SucursalId == CurrentSucursalId);
        });

        modelBuilder.Entity<DetalleVenta>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.NombreProductoSnapshot).HasMaxLength(200).IsRequired();
            e.Property(x => x.PrecioUnitarioVenta).HasPrecision(18, 2);
            e.Property(x => x.CostoUnitarioBaseSnapshot).HasPrecision(18, 4);
            e.Property(x => x.DescuentoLinea).HasPrecision(18, 2);
            e.Property(x => x.IvaLinea).HasPrecision(18, 2);
            e.Property(x => x.SubtotalLinea).HasPrecision(18, 2);
            e.Property(x => x.GananciaLinea).HasPrecision(18, 2);

            e.HasOne(x => x.Venta).WithMany(v => v.Detalles).HasForeignKey(x => x.VentaId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Producto).WithMany().HasForeignKey(x => x.ProductoId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<DetalleVentaLote>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.CostoUnitarioBaseLote).HasPrecision(18, 4);
            e.HasOne(x => x.DetalleVenta).WithMany(d => d.LotesDescontados).HasForeignKey(x => x.DetalleVentaId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Lote).WithMany().HasForeignKey(x => x.LoteId).OnDelete(DeleteBehavior.Restrict);
        });

        // --- AuditLog ---
        modelBuilder.Entity<AuditLog>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Accion).HasMaxLength(80).IsRequired();
            e.Property(x => x.Entidad).HasMaxLength(80).IsRequired();
            e.Property(x => x.EntidadId).HasMaxLength(80).IsRequired();
            e.Property(x => x.UsuarioEmail).HasMaxLength(200);
            e.Property(x => x.IpAddress).HasMaxLength(64);
            e.HasIndex(x => new { x.SucursalId, x.FechaUtc });
            e.HasQueryFilter(x => x.SucursalId == CurrentSucursalId);
        });
    }

    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        // Rota el ConcurrencyStamp de cada Lote modificado para garantizar concurrencia optimista
        foreach (var entry in ChangeTracker.Entries<Lote>().Where(e => e.State == EntityState.Modified))
        {
            entry.Property(l => l.ConcurrencyStamp).CurrentValue = Guid.NewGuid();
        }

        return base.SaveChangesAsync(cancellationToken);
    }
}

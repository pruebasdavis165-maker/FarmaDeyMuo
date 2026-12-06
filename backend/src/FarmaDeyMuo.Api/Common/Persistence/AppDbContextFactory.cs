using FarmaDeyMuo.Api.Common.Auth;
using FarmaDeyMuo.Api.Common.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace FarmaDeyMuo.Api.Common.Persistence;

/// <summary>
/// Permite generar migraciones EF Core (dotnet ef migrations add) sin necesitar conexión activa a PostgreSQL.
/// </summary>
public class AppDbContextFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext(string[] args)
    {
        var opts = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql("Host=localhost;Port=5432;Database=farmadeymuo;Username=postgres;Password=postgres")
            .Options;

        return new AppDbContext(opts, new DesignTimeCurrentUserService());
    }

    private sealed class DesignTimeCurrentUserService : ICurrentUserService
    {
        public bool IsAuthenticated => false;
        public Guid UserId => Guid.Empty;
        public string Email => "design-time";
        public RolUsuario Rol => RolUsuario.AdminGlobal;
        public Guid SucursalId => Guid.Empty;
        public string? IpAddress => null;
    }
}

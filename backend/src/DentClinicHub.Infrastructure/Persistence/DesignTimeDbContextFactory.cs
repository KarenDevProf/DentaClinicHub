using DentClinicHub.Application.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace DentClinicHub.Infrastructure.Persistence;

/// <summary>Used only by dotnet-ef to create migrations. Never connects to a real database.</summary>
internal sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer("Server=localhost;Database=DentClinicHub_Design;Trusted_Connection=False")
            .Options;
        return new AppDbContext(options, new TenantContext(), TimeProvider.System);
    }
}

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Lumos.Persistence;

/// <summary>
/// Design-time factory for EF Core migration tooling.
/// Used by: dotnet ef migrations add &lt;Name&gt; --project src/Lumos.Persistence --startup-project src/Lumos.Cloud
/// Uses SQLite in-memory for migration generation; actual provider-specific SQL is emitted via bundled migrations.
/// To generate SQL Server migrations, set env LUMOS_EF_PROVIDER=sqlserver before running migration commands.
/// </summary>
public sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<LumosDbContext>
{
    public LumosDbContext CreateDbContext(string[] args)
    {
        var provider = Environment.GetEnvironmentVariable("LUMOS_EF_PROVIDER") ?? "sqlite";
        var optionsBuilder = new DbContextOptionsBuilder<LumosDbContext>();
        if (provider == "sqlserver")
        {
            // Use a placeholder; real connection string is provided at runtime.
            optionsBuilder.UseSqlServer(
                "Server=localhost;Database=LUMOS;Integrated Security=true;",
                sql => sql.MigrationsHistoryTable("__EFMigrationsHistory", "dbo"));
        }
        else
        {
            optionsBuilder.UseSqlite("Data Source=:memory:");
        }
        return new LumosDbContext(optionsBuilder.Options);
    }
}

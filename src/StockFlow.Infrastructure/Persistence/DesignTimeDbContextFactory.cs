using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace StockFlow.Infrastructure.Persistence;

/// <summary>
/// Utilisé uniquement par l'outil <c>dotnet ef</c> pour créer une migration, sans démarrer l'API.
/// La chaîne de connexion n'est pas utilisée pour générer une migration.
/// <code>dotnet ef migrations add NomDeLaMigration --project src/StockFlow.Infrastructure --output-dir Persistence/Migrations</code>
/// </summary>
public class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<StockFlowDbContext>
{
    public StockFlowDbContext CreateDbContext(string[] args)
        => new(new DbContextOptionsBuilder<StockFlowDbContext>()
            .UseNpgsql("Host=localhost;Database=stockflow;Username=stockflow;Password=stockflow")
            .Options);
}

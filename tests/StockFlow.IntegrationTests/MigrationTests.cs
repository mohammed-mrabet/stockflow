using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.Extensions.DependencyInjection;
using StockFlow.Infrastructure.Persistence;

namespace StockFlow.IntegrationTests;

[Collection(IntegrationCollection.Name)]
public class MigrationTests(StockFlowApiFactory factory)
{
    [Fact]
    public async Task Toutes_les_migrations_sont_appliquees_au_demarrage()
    {
        _ = factory.CreateClient(); // démarre l'API, qui applique les migrations
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StockFlowDbContext>();

        Assert.Empty(await db.Database.GetPendingMigrationsAsync());
        Assert.Equal(
            ["20261124090000_InitialCreate", "20261125090000_StockLedgerAndIdempotency"],
            await db.Database.GetAppliedMigrationsAsync());
    }

    /// <summary>
    /// Équivalent de « dotnet ef migrations has-pending-model-changes » : si le modèle EF Core change
    /// sans nouvelle migration, ce test échoue et liste les différences.
    /// </summary>
    [Fact]
    public void Les_migrations_correspondent_au_modele()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<StockFlowDbContext>();

        var snapshot = db.GetService<IMigrationsAssembly>().ModelSnapshot?.Model;
        Assert.NotNull(snapshot);
        if (snapshot is IMutableModel mutable) snapshot = mutable.FinalizeModel();
        snapshot = db.GetService<IModelRuntimeInitializer>().Initialize(snapshot!);

        var differences = db.GetService<IMigrationsModelDiffer>().GetDifferences(
            snapshot.GetRelationalModel(), db.GetService<IDesignTimeModel>().Model.GetRelationalModel());

        Assert.True(differences.Count == 0,
            "Le modèle a changé sans migration :\n" + string.Join("\n", differences.Select(Describe)));
    }

    private static string Describe(MigrationOperation operation)
    {
        string? Read(string property) => operation.GetType().GetProperty(property)?.GetValue(operation)?.ToString();
        return $"- {operation.GetType().Name} table={Read("Table")} nom={Read("Name")} type={Read("ColumnType")} nullable={Read("IsNullable")}";
    }
}

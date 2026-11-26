using Microsoft.EntityFrameworkCore;
using Npgsql;
using StockFlow.Application;
using StockFlow.Application.Abstractions;
using StockFlow.Domain.Entities;

namespace StockFlow.Infrastructure.Persistence;

public class UnitOfWork(StockFlowDbContext db, ICurrentUser currentUser) : IUnitOfWork
{
    private const string UniqueViolation = "23505";

    public async Task SaveChangesAsync(CancellationToken ct = default)
    {
        // Les variations de stock faites par le domaine deviennent des lignes du journal,
        // enregistrées dans la même transaction que le stock lui-même : l'un ne va jamais sans l'autre.
        var movements = db.ChangeTracker.Entries<Product>()
            .SelectMany(e => e.Entity.DequeueMovements())
            .ToList();
        foreach (var movement in movements)
        {
            movement.AttributeTo(currentUser.Name);
            db.StockMovements.Add(movement);
        }

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new ConflictException("Le stock a été modifié par une autre opération au même moment. Veuillez réessayer.");
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: UniqueViolation } pg)
        {
            throw new ConflictException(pg.ConstraintName == "PK_idempotency_keys"
                ? "Une requête avec la même clé d'idempotence est déjà en cours de traitement. Réessayez dans un instant."
                : "Cette ressource existe déjà.");
        }

        foreach (var movement in movements)
            StockFlowTelemetry.StockMovements.Add(1, new KeyValuePair<string, object?>("type", movement.Type.ToString()));
    }
}

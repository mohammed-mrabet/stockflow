using Microsoft.EntityFrameworkCore;
using StockFlow.Application;
using StockFlow.Application.Abstractions;

namespace StockFlow.Infrastructure.Persistence;

public class UnitOfWork(StockFlowDbContext db) : IUnitOfWork
{
    public async Task SaveChangesAsync(CancellationToken ct = default)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new ConflictException("Le stock a été modifié par une autre opération au même moment. Veuillez réessayer.");
        }
    }
}

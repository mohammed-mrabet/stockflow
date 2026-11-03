namespace StockFlow.Domain.Exceptions;

/// <summary>Violation d'une règle métier (stock insuffisant, commande déjà annulée...).</summary>
public class DomainException(string message) : Exception(message);

public sealed class InsufficientStockException(string sku, int requested, int available)
    : DomainException($"Stock insuffisant pour {sku} : {requested} demandé(s), {available} disponible(s).")
{
    public string Sku { get; } = sku;
    public int Requested { get; } = requested;
    public int Available { get; } = available;
}

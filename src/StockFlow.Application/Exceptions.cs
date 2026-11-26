namespace StockFlow.Application;

public sealed class NotFoundException(string message) : Exception(message);

public sealed class ValidationException(IDictionary<string, string[]> errors)
    : Exception("Les données envoyées sont invalides.")
{
    public IDictionary<string, string[]> Errors { get; } = errors;
}

public sealed class ConflictException(string message) : Exception(message);

/// <summary>Clé d'idempotence déjà utilisée pour une requête différente : le client a probablement réutilisé une clé par erreur.</summary>
public sealed class IdempotencyKeyReuseException(string message) : Exception(message);

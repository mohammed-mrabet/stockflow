using System.Security.Cryptography;
using System.Text;
using StockFlow.Application.Dtos;

namespace StockFlow.Application.Idempotency;

/// <summary>
/// Mémorise qu'une clé d'idempotence (en-tête <c>Idempotency-Key</c>) a déjà créé une commande.
/// Si le client renvoie la même requête (double clic, réseau coupé avant la réponse, nouvel essai automatique),
/// l'API renvoie la commande existante au lieu d'en créer une seconde et de décompter le stock deux fois.
/// </summary>
public class IdempotencyRecord
{
    public const int MaxKeyLength = 100;

    /// <summary>Les clés sont propres à chaque utilisateur : deux clients peuvent choisir la même clé.</summary>
    public string Scope { get; private set; } = default!;
    public string Key { get; private set; } = default!;
    /// <summary>Empreinte SHA-256 du contenu de la requête.</summary>
    public string RequestHash { get; private set; } = default!;
    public Guid OrderId { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }

    private IdempotencyRecord() { } // pour EF Core

    public IdempotencyRecord(string scope, string key, string requestHash, Guid orderId, DateTime createdAtUtc)
    {
        Scope = scope;
        Key = key;
        RequestHash = requestHash;
        OrderId = orderId;
        CreatedAtUtc = createdAtUtc;
    }

    /// <summary>
    /// Empreinte indépendante de la forme : casse de l'e-mail, ordre des lignes et lignes en double
    /// ne changent pas l'empreinte, car ils ne changent pas la commande créée.
    /// </summary>
    public static string HashOf(PlaceOrderRequest request)
    {
        var lines = (request.Items ?? [])
            .GroupBy(i => i.ProductId)
            .Select(g => $"{g.Key:N}:{g.Sum(i => i.Quantity)}")
            .Order(StringComparer.Ordinal);
        var canonical = $"{request.CustomerEmail?.Trim().ToLowerInvariant()}|{string.Join(";", lines)}";
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
    }
}

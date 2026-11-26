using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace StockFlow.Application;

/// <summary>
/// Traces et métriques métier, avec les API standard de .NET (System.Diagnostics).
/// La couche Application ne dépend pas d'OpenTelemetry : c'est l'hôte (API) qui collecte
/// la source « StockFlow » et l'exporte vers Jaeger et Prometheus.
/// </summary>
public static class StockFlowTelemetry
{
    public const string Name = "StockFlow";

    public static readonly ActivitySource Source = new(Name);
    private static readonly Meter Meter = new(Name);

    public static readonly Counter<long> OrdersPlaced =
        Meter.CreateCounter<long>("stockflow.orders.placed", description: "Commandes enregistrées");
    public static readonly Counter<long> OrdersCancelled =
        Meter.CreateCounter<long>("stockflow.orders.cancelled", description: "Commandes annulées");
    public static readonly Counter<long> OrdersRejected =
        Meter.CreateCounter<long>("stockflow.orders.rejected", description: "Commandes refusées, par motif");
    public static readonly Histogram<double> OrderValue =
        Meter.CreateHistogram<double>("stockflow.orders.value", description: "Montant des commandes (DH)");
    public static readonly Counter<long> IdempotentReplays =
        Meter.CreateCounter<long>("stockflow.idempotency.replayed", description: "Requêtes rejouées grâce à la clé d'idempotence");
    public static readonly Counter<long> StockMovements =
        Meter.CreateCounter<long>("stockflow.stock.movements", description: "Mouvements de stock enregistrés, par type");
}

using System.Globalization;

namespace StockFlow.Web;

/// <summary>Affichage en français : montants en dirhams, dates à l'heure du Maroc, libellés métier.</summary>
public static class Format
{
    private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
    private static readonly TimeZoneInfo Zone = FindZone();

    public static string Money(decimal value) => value.ToString("N2", Fr) + " DH";
    public static string MoneyRounded(decimal value) => value.ToString("N0", Fr) + " DH";
    public static string Number(int value) => value.ToString("N0", Fr);
    public static string Signed(int value) => (value > 0 ? "+" : "") + value.ToString("N0", Fr);

    public static DateTime Local(DateTime utc) => TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), Zone);
    public static string When(DateTime utc) => Local(utc).ToString("dd/MM/yyyy HH:mm", Fr);
    public static string Day(DateOnly day) => day.ToString("ddd dd", Fr);

    public static string MovementLabel(string type) => type switch
    {
        "InitialStock" => "Stock initial",
        "Restock" => "Réception",
        "Sale" => "Vente",
        "Cancellation" => "Annulation",
        "Adjustment" => "Inventaire",
        _ => type,
    };

    public static string MovementBadge(string type) => type switch
    {
        "Sale" => "info",
        "Restock" or "InitialStock" => "ok",
        "Cancellation" => "accent",
        "Adjustment" => "warn",
        _ => "muted",
    };

    public static string OrderStatus(string status) => status == "Cancelled" ? "Annulée" : "Confirmée";

    public static string NotificationLabel(string type) => type switch
    {
        "OrderPlaced" => "Confirmation de commande",
        "OrderCancelled" => "Annulation",
        "LowStock" => "Alerte stock bas",
        _ => type,
    };

    private static TimeZoneInfo FindZone()
    {
        try { return TimeZoneInfo.FindSystemTimeZoneById("Africa/Casablanca"); }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException) { return TimeZoneInfo.Utc; }
    }
}

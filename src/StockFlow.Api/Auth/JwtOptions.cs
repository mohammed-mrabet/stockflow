namespace StockFlow.Api.Auth;

public class JwtOptions
{
    public string Issuer { get; set; } = "StockFlow";
    public string Audience { get; set; } = "StockFlow";
    /// <summary>Clé de signature HMAC (32 caractères minimum). À fournir par variable d'environnement en production.</summary>
    public string SigningKey { get; set; } = "";
    public int ExpirationMinutes { get; set; } = 60;
}

/// <summary>Comptes de démonstration (en production : base d'utilisateurs avec mots de passe hachés, ou un fournisseur d'identité).</summary>
public class DemoUser
{
    public string Username { get; set; } = "";
    public string Password { get; set; } = "";
    public string Role { get; set; } = Roles.Seller;
}

public static class Roles
{
    public const string Admin = "Admin";     // gère le catalogue et les stocks
    public const string Seller = "Vendeur";  // passe et annule des commandes
}

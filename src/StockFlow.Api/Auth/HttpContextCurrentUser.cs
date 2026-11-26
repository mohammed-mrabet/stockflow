using System.Security.Claims;
using StockFlow.Application.Abstractions;

namespace StockFlow.Api.Auth;

/// <summary>L'utilisateur du jeton JWT : son nom est enregistré comme auteur des mouvements de stock.</summary>
public class HttpContextCurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    public string? Name => accessor.HttpContext?.User.FindFirstValue(ClaimTypes.Name);
}

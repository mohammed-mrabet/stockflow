using Microsoft.AspNetCore.Components;
using StockFlow.Web.Api;

namespace StockFlow.Web.Components.Shared;

/// <summary>
/// Base des pages qui appellent l'API : affiche les erreurs ProblemDetails (400, 409, 422…)
/// et renvoie vers la connexion si le jeton a expiré.
/// </summary>
public abstract class ApiPage : ComponentBase
{
    [Inject] protected StockFlowApiClient Api { get; set; } = default!;
    [Inject] protected NavigationManager Navigation { get; set; } = default!;

    protected string? Error { get; set; }
    protected string? Success { get; set; }
    protected bool Busy { get; private set; }

    /// <summary>Exécute un appel ; retourne false (et affiche le message) en cas d'erreur.</summary>
    protected async Task<bool> RunAsync(Func<Task> action, string? successMessage = null)
    {
        Error = null;
        Success = null;
        Busy = true;
        try
        {
            await action();
            Success = successMessage;
            return true;
        }
        catch (SessionExpiredException)
        {
            Navigation.NavigateTo("/account/expired", forceLoad: true);
            return false;
        }
        catch (ApiException ex)
        {
            Error = ex.UserMessage;
            return false;
        }
        catch (HttpRequestException)
        {
            Error = "L'API StockFlow ne répond pas. Vérifiez que le service est démarré.";
            return false;
        }
        finally
        {
            Busy = false;
        }
    }
}

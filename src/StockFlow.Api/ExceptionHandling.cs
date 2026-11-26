using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using StockFlow.Application;
using StockFlow.Domain.Exceptions;

namespace StockFlow.Api;

/// <summary>Traduit les exceptions métier en réponses HTTP au format standard ProblemDetails (RFC 7807).</summary>
public class GlobalExceptionHandler(ILogger<GlobalExceptionHandler> logger, IProblemDetailsService problemDetails) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception exception, CancellationToken ct)
    {
        ProblemDetails problem = exception switch
        {
            ValidationException v => new ValidationProblemDetails(v.Errors) { Status = StatusCodes.Status400BadRequest, Title = v.Message },
            NotFoundException => new ProblemDetails { Status = StatusCodes.Status404NotFound, Title = "Ressource introuvable", Detail = exception.Message },
            ConflictException => new ProblemDetails { Status = StatusCodes.Status409Conflict, Title = "Conflit", Detail = exception.Message },
            IdempotencyKeyReuseException => new ProblemDetails
            {
                Status = StatusCodes.Status422UnprocessableEntity, Title = "Clé d'idempotence déjà utilisée", Detail = exception.Message,
            },
            // Paramètre de requête mal formé (ex. ?status=Inconnu) : erreur du client, pas du serveur.
            BadHttpRequestException bad => new ProblemDetails { Status = bad.StatusCode, Title = "Requête invalide", Detail = bad.Message },
            InsufficientStockException s => new ProblemDetails
            {
                Status = StatusCodes.Status422UnprocessableEntity, Title = "Stock insuffisant", Detail = s.Message,
                Extensions = { ["sku"] = s.Sku, ["requested"] = s.Requested, ["available"] = s.Available },
            },
            DomainException => new ProblemDetails { Status = StatusCodes.Status422UnprocessableEntity, Title = "Règle métier non respectée", Detail = exception.Message },
            _ => new ProblemDetails { Status = StatusCodes.Status500InternalServerError, Title = "Erreur interne" },
        };

        if (problem.Status == StatusCodes.Status500InternalServerError)
            logger.LogError(exception, "Erreur non gérée");

        context.Response.StatusCode = problem.Status!.Value;
        return await problemDetails.TryWriteAsync(new ProblemDetailsContext { HttpContext = context, ProblemDetails = problem, Exception = exception });
    }
}

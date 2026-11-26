using StockFlow.Domain.Entities;

namespace StockFlow.Application.Queries;

/// <summary>Une page de résultats et le nombre total d'éléments correspondant aux filtres.</summary>
public record PagedResult<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount)
{
    public int TotalPages => TotalCount == 0 ? 0 : (int)Math.Ceiling(TotalCount / (double)PageSize);

    public PagedResult<TOut> Map<TOut>(Func<T, TOut> map) => new(Items.Select(map).ToList(), Page, PageSize, TotalCount);
}

/// <summary>
/// Les filtres sont écrits en LINQ pur (<see cref="IQueryable{T}"/>) : EF Core les traduit en SQL,
/// et les tests unitaires les exécutent en mémoire. Le même code est donc testé et utilisé en production.
/// </summary>
public abstract record PagedQuery(int Page, int PageSize)
{
    public const int MaxPageSize = 100;
    public int SafePage => Math.Max(Page, 1);
    public int SafePageSize => Math.Clamp(PageSize, 1, MaxPageSize);
    public int Skip => (SafePage - 1) * SafePageSize;

    protected static string? Normalize(string? search) =>
        string.IsNullOrWhiteSpace(search) ? null : search.Trim().ToLower();
}

public record ProductQuery(string? Search = null, bool LowStockOnly = false, string? Sort = null, int Page = 1, int PageSize = 20)
    : PagedQuery(Page, PageSize)
{
    public static readonly string[] SortOptions = ["sku", "name", "stock", "-stock", "price", "-price"];

    public IQueryable<Product> Apply(IQueryable<Product> source)
    {
        var term = Normalize(Search);
        if (term is not null) source = source.Where(p => p.Sku.ToLower().Contains(term) || p.Name.ToLower().Contains(term));
        if (LowStockOnly) source = source.Where(p => p.StockQuantity <= p.ReorderThreshold);

        return Sort switch
        {
            "name" => source.OrderBy(p => p.Name).ThenBy(p => p.Sku),
            "stock" => source.OrderBy(p => p.StockQuantity).ThenBy(p => p.Sku),
            "-stock" => source.OrderByDescending(p => p.StockQuantity).ThenBy(p => p.Sku),
            "price" => source.OrderBy(p => p.UnitPrice).ThenBy(p => p.Sku),
            "-price" => source.OrderByDescending(p => p.UnitPrice).ThenBy(p => p.Sku),
            _ => source.OrderBy(p => p.Sku),
        };
    }
}

public record OrderQuery(string? Search = null, OrderStatus? Status = null, DateTime? FromUtc = null, DateTime? ToUtc = null,
    int Page = 1, int PageSize = 20) : PagedQuery(Page, PageSize)
{
    public IQueryable<Order> Apply(IQueryable<Order> source)
    {
        var term = Normalize(Search);
        if (term is not null) source = source.Where(o => o.Reference.ToLower().Contains(term) || o.CustomerEmail.Contains(term));
        if (Status is { } status) source = source.Where(o => o.Status == status);
        if (FromUtc is { } from) source = source.Where(o => o.CreatedAtUtc >= from);
        if (ToUtc is { } to) source = source.Where(o => o.CreatedAtUtc < to);
        return source.OrderByDescending(o => o.CreatedAtUtc).ThenBy(o => o.Reference);
    }
}

public record StockMovementQuery(Guid? ProductId = null, StockMovementType? Type = null, string? Search = null,
    DateTime? FromUtc = null, DateTime? ToUtc = null, int Page = 1, int PageSize = 20) : PagedQuery(Page, PageSize)
{
    public IQueryable<StockMovement> Apply(IQueryable<StockMovement> source)
    {
        var term = Normalize(Search);
        if (ProductId is { } productId) source = source.Where(m => m.ProductId == productId);
        if (Type is { } type) source = source.Where(m => m.Type == type);
        if (term is not null) source = source.Where(m => m.Sku.ToLower().Contains(term) || (m.Reference != null && m.Reference.ToLower().Contains(term)));
        if (FromUtc is { } from) source = source.Where(m => m.OccurredAtUtc >= from);
        if (ToUtc is { } to) source = source.Where(m => m.OccurredAtUtc < to);
        return source.OrderByDescending(m => m.OccurredAtUtc).ThenBy(m => m.Sku);
    }
}

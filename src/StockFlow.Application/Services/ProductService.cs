using StockFlow.Application.Abstractions;
using StockFlow.Application.Dtos;
using StockFlow.Application.Queries;
using StockFlow.Domain.Entities;

namespace StockFlow.Application.Services;

public class ProductService(IProductRepository products, IStockMovementRepository movements, IUnitOfWork unitOfWork)
{
    public async Task<ProductDto> CreateAsync(CreateProductRequest request, CancellationToken ct = default)
    {
        var errors = new Dictionary<string, string[]>();
        if (string.IsNullOrWhiteSpace(request.Sku) || request.Sku.Length > 32) errors["sku"] = ["Le SKU est obligatoire (32 caractères max)."];
        if (string.IsNullOrWhiteSpace(request.Name) || request.Name.Length > 200) errors["name"] = ["Le nom est obligatoire (200 caractères max)."];
        if (request.UnitPrice <= 0) errors["unitPrice"] = ["Le prix doit être strictement positif."];
        if (request.StockQuantity < 0) errors["stockQuantity"] = ["Le stock ne peut pas être négatif."];
        if (request.ReorderThreshold < 0) errors["reorderThreshold"] = ["Le seuil ne peut pas être négatif."];
        if (errors.Count > 0) throw new ValidationException(errors);

        if (await products.GetBySkuAsync(request.Sku.Trim().ToUpperInvariant(), ct) is not null)
            throw new ConflictException($"Un produit avec le SKU {request.Sku} existe déjà.");

        var product = new Product(request.Sku, request.Name, request.UnitPrice, request.StockQuantity, request.ReorderThreshold);
        await products.AddAsync(product, ct);
        await unitOfWork.SaveChangesAsync(ct);
        return ProductDto.From(product);
    }

    public async Task<ProductDto> GetAsync(Guid id, CancellationToken ct = default)
        => ProductDto.From(await Find(id, ct));

    public async Task<PagedResult<ProductDto>> SearchAsync(ProductQuery query, CancellationToken ct = default)
    {
        if (query.Sort is not null && !ProductQuery.SortOptions.Contains(query.Sort))
            throw new ValidationException(new Dictionary<string, string[]>
            {
                ["sort"] = [$"Tri inconnu. Valeurs possibles : {string.Join(", ", ProductQuery.SortOptions)}."],
            });
        return (await products.SearchAsync(query, ct)).Map(ProductDto.From);
    }

    public async Task<ProductDto> RestockAsync(Guid id, AdjustStockRequest request, CancellationToken ct = default)
    {
        var product = await Find(id, ct);
        product.Restock(request.Quantity, request.Reference);
        await unitOfWork.SaveChangesAsync(ct);
        return ProductDto.From(product);
    }

    public async Task<ProductDto> CountInventoryAsync(Guid id, InventoryCountRequest request, CancellationToken ct = default)
    {
        var product = await Find(id, ct);
        product.CorrectStock(request.CountedQuantity, request.Reason);
        await unitOfWork.SaveChangesAsync(ct);
        return ProductDto.From(product);
    }

    /// <summary>Journal des mouvements : d'un produit (productId) ou de tout le stock.</summary>
    public async Task<PagedResult<StockMovementDto>> SearchMovementsAsync(StockMovementQuery query, CancellationToken ct = default)
    {
        if (query.ProductId is { } productId) await Find(productId, ct); // 404 si le produit n'existe pas
        return (await movements.SearchAsync(query, ct)).Map(StockMovementDto.From);
    }

    private async Task<Product> Find(Guid id, CancellationToken ct)
        => await products.GetByIdAsync(id, ct) ?? throw new NotFoundException("Produit introuvable.");
}

using StockFlow.Application.Abstractions;
using StockFlow.Application.Dtos;
using StockFlow.Domain.Entities;

namespace StockFlow.Application.Services;

public class ProductService(IProductRepository products, IUnitOfWork unitOfWork)
{
    public async Task<ProductDto> CreateAsync(CreateProductRequest request, CancellationToken ct = default)
    {
        var errors = new Dictionary<string, string[]>();
        if (string.IsNullOrWhiteSpace(request.Sku) || request.Sku.Length > 32) errors["sku"] = ["Le SKU est obligatoire (32 caractères max)."];
        if (string.IsNullOrWhiteSpace(request.Name) || request.Name.Length > 200) errors["name"] = ["Le nom est obligatoire (200 caractères max)."];
        if (request.UnitPrice <= 0) errors["unitPrice"] = ["Le prix doit être strictement positif."];
        if (request.StockQuantity < 0) errors["stockQuantity"] = ["Le stock ne peut pas être négatif."];
        if (errors.Count > 0) throw new ValidationException(errors);

        if (await products.GetBySkuAsync(request.Sku.Trim().ToUpperInvariant(), ct) is not null)
            throw new ConflictException($"Un produit avec le SKU {request.Sku} existe déjà.");

        var product = new Product(request.Sku, request.Name, request.UnitPrice, request.StockQuantity, request.ReorderThreshold);
        await products.AddAsync(product, ct);
        await unitOfWork.SaveChangesAsync(ct);
        return ProductDto.From(product);
    }

    public async Task<ProductDto> GetAsync(Guid id, CancellationToken ct = default)
        => ProductDto.From(await products.GetByIdAsync(id, ct) ?? throw new NotFoundException("Produit introuvable."));

    public async Task<IReadOnlyList<ProductDto>> ListAsync(bool onlyLowStock, CancellationToken ct = default)
        => (await products.ListAsync(onlyLowStock, ct)).Select(ProductDto.From).ToList();

    public async Task<ProductDto> RestockAsync(Guid id, AdjustStockRequest request, CancellationToken ct = default)
    {
        var product = await products.GetByIdAsync(id, ct) ?? throw new NotFoundException("Produit introuvable.");
        product.AddStock(request.Quantity);
        await unitOfWork.SaveChangesAsync(ct);
        return ProductDto.From(product);
    }
}

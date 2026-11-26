using System.Collections.Concurrent;

namespace TrailRent.Catalog.Api.Domain;

/// <summary>Rental equipment of the TrailRent catalog ("products-api" in the lab text).</summary>
public sealed record Product(Guid Id, string Name, string Category, decimal DailyPrice, bool IsPublished);

public sealed class ProductStore
{
    private readonly ConcurrentDictionary<Guid, Product> _products = new();

    public ProductStore()
    {
        Add(new Product(Guid.Parse("aaaaaaaa-0000-0000-0000-000000000001"), "Tent Nordisk 3P", "Tents", 450m, true));
        Add(new Product(Guid.Parse("aaaaaaaa-0000-0000-0000-000000000002"), "Backpack Osprey 65L", "Backpacks", 300m, true));
        Add(new Product(Guid.Parse("aaaaaaaa-0000-0000-0000-000000000003"), "Trekking poles", "Accessories", 80m, false));
    }

    public IEnumerable<Product> All() => _products.Values.OrderBy(p => p.Name);
    public Product? Find(Guid id) => _products.GetValueOrDefault(id);
    public Product Add(Product product) => _products[product.Id] = product;
    public bool Remove(Guid id) => _products.TryRemove(id, out _);
}

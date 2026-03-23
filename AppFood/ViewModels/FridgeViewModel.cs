using AppFood.Models;
using AppFood.Services;

namespace AppFood.ViewModels
{
    public sealed class FridgeViewModel
    {
        private readonly ApiService _apiService;
        private readonly List<Product> _products = new();

        public FridgeViewModel(ApiService apiService)
        {
            _apiService = apiService;
        }

        public IReadOnlyList<Product> Products => _products;

        public async Task<FridgeLoadResult> FetchProductsAsync()
        {
            ApiResult<List<Product>> result = await _apiService.GetProductsAsync();
            if (!result.Success || result.Data is null)
            {
                return FridgeLoadResult.Fail(result.ErrorMessage);
            }

            _products.Clear();
            _products.AddRange(result.Data.Select(NormalizeProduct));
            SyncSessionProducts();

            return FridgeLoadResult.Ok(_products);
        }

        public IReadOnlyList<Product> FilterProducts(string searchQuery)
        {
            if (string.IsNullOrWhiteSpace(searchQuery))
            {
                return _products.ToList();
            }

            string query = searchQuery.Trim();
            return _products
                .Where(product =>
                    product.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                    (product.Category?.Contains(query, StringComparison.OrdinalIgnoreCase) ?? false))
                .ToList();
        }

        public async Task<FridgeMutationResult> AddProductAsync(string name, double quantity, string unit)
        {
            string normalizedName = name.Trim();
            string normalizedUnit = string.IsNullOrWhiteSpace(unit) ? "шт." : unit.Trim();
            double normalizedQuantity = NormalizeQuantity(quantity);

            AddProductRequest request = new()
            {
                Name = normalizedName,
                Quantity = normalizedQuantity,
                Unit = normalizedUnit
            };

            ApiResult<Product> result = await _apiService.AddProductAsync(request);
            if (!result.Success || result.Data is null)
            {
                return FridgeMutationResult.Fail(result.ErrorMessage);
            }

            Product created = NormalizeProduct(result.Data);
            _products.Insert(0, created);
            SyncSessionProducts();

            return FridgeMutationResult.Ok(created, "Продукт добавлен.");
        }

        public async Task<FridgeMutationResult> SetQuantityAsync(string productId, double quantity)
        {
            Product? target = _products.FirstOrDefault(product => product.Id == productId);
            if (target is null)
            {
                return FridgeMutationResult.Fail("Продукт не найден.");
            }

            double normalizedQuantity = NormalizeQuantity(quantity);
            double delta = normalizedQuantity - target.Quantity;
            if (Math.Abs(delta) < 0.001)
            {
                return FridgeMutationResult.Ok(target, string.Empty);
            }

            return await UpdateQuantityAsync(productId, delta);
        }

        public async Task<FridgeMutationResult> UpdateQuantityAsync(string productId, double delta)
        {
            Product? target = _products.FirstOrDefault(product => product.Id == productId);
            if (target is null)
            {
                return FridgeMutationResult.Fail("Продукт не найден.");
            }

            double previous = target.Quantity;
            double next = Math.Max(0, previous + delta);
            target.Quantity = next;

            ApiResult<Product> result = await _apiService.UpdateProductQuantityAsync(productId, delta);
            if (result.Success && result.Data is not null)
            {
                Product updated = NormalizeProduct(result.Data);
                int index = _products.IndexOf(target);
                if (index >= 0)
                {
                    _products[index] = updated;
                    target = updated;
                }
            }

            SyncSessionProducts();
            return FridgeMutationResult.Ok(target, string.Empty);
        }

        public async Task<FridgeMutationResult> DeleteProductAsync(string productId)
        {
            int index = _products.FindIndex(product => product.Id == productId);
            if (index < 0)
            {
                return FridgeMutationResult.Fail("Продукт не найден.");
            }

            Product removed = _products[index];
            _products.RemoveAt(index);

            ApiResult<bool> result = await _apiService.DeleteProductAsync(productId);
            if (!result.Success)
            {
                _products.Insert(index, removed);
                return FridgeMutationResult.Fail(result.ErrorMessage);
            }

            SyncSessionProducts();
            return FridgeMutationResult.Ok(removed, "Продукт удален.");
        }

        public void ClearLocalState()
        {
            _products.Clear();
            SyncSessionProducts();
        }

        private void SyncSessionProducts()
        {
            AppSession.SetFridgeProducts(_products.Select(product => product.Name));
        }

        private static Product NormalizeProduct(Product product)
        {
            return new Product
            {
                Id = string.IsNullOrWhiteSpace(product.Id) ? Guid.NewGuid().ToString("N") : product.Id.Trim(),
                Name = product.Name?.Trim() ?? string.Empty,
                Image = product.Image,
                Quantity = Math.Max(0, product.Quantity),
                Unit = string.IsNullOrWhiteSpace(product.Unit) ? "шт." : product.Unit.Trim(),
                Category = product.Category?.Trim(),
                ExpirationDate = product.ExpirationDate?.Trim(),
                IsFromPhotoAnalysis = product.IsFromPhotoAnalysis,
                CreatedAt = product.CreatedAt,
                UpdatedAt = product.UpdatedAt
            };
        }

        private static double NormalizeQuantity(double quantity)
        {
            return Math.Max(0.1, Math.Round(quantity, 2, MidpointRounding.AwayFromZero));
        }
    }

    public sealed class FridgeLoadResult
    {
        private FridgeLoadResult(bool success, string errorMessage, IReadOnlyList<Product> products)
        {
            Success = success;
            ErrorMessage = errorMessage;
            Products = products;
        }

        public bool Success { get; }
        public string ErrorMessage { get; }
        public IReadOnlyList<Product> Products { get; }

        public static FridgeLoadResult Ok(IReadOnlyList<Product> products) => new(true, string.Empty, products);
        public static FridgeLoadResult Fail(string errorMessage) => new(false, errorMessage, Array.Empty<Product>());
    }

    public sealed class FridgeMutationResult
    {
        private FridgeMutationResult(bool success, Product? product, string message)
        {
            Success = success;
            Product = product;
            Message = message;
        }

        public bool Success { get; }
        public Product? Product { get; }
        public string Message { get; }

        public static FridgeMutationResult Ok(Product product, string message) => new(true, product, message);
        public static FridgeMutationResult Fail(string message) => new(false, null, message);
    }
}

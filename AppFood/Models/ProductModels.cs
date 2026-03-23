namespace AppFood.Models
{
    public sealed class Product
    {
        public string Id { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string? Image { get; set; }
        public double Quantity { get; set; }
        public string Unit { get; set; } = "шт.";
        public string? Category { get; set; }
        public string? ExpirationDate { get; set; }
        public bool IsFromPhotoAnalysis { get; set; }
        public string? CreatedAt { get; set; }
        public string? UpdatedAt { get; set; }

        public bool HasImage => !string.IsNullOrWhiteSpace(Image);

        public string QuantityLine
        {
            get
            {
                string value = Quantity % 1 == 0
                    ? ((int)Quantity).ToString()
                    : Quantity.ToString("0.##");

                return $"{value} {Unit}";
            }
        }
    }

    public sealed class AddProductRequest
    {
        public string Name { get; set; } = string.Empty;
        public double Quantity { get; set; } = 1;
        public string Unit { get; set; } = "шт.";
        public string? Category { get; set; }
        public string? ExpirationDate { get; set; }
    }

    public sealed class UpdateProductQuantityRequest
    {
        public double Delta { get; set; }
    }
}

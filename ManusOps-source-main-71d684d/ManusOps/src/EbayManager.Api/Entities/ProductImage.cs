namespace EbayManager.Api.Entities;

public class ProductImage
{
    public Guid Id { get; set; }
    public Guid ProductId { get; set; }
    public Product Product { get; set; } = null!;
    public string Url { get; set; } = string.Empty;
    public string? OriginalUrl { get; set; }
    public string Processing { get; set; } = "Original";
    public int SortOrder { get; set; }
}

namespace EbayManager.Api.Entities;

public class ProductAspect
{
    public Guid Id { get; set; }
    public Guid ProductId { get; set; }
    public Product Product { get; set; } = null!;
    public string Name { get; set; } = string.Empty;
    public string Value { get; set; } = string.Empty;
    public string Source { get; set; } = "user";
    public int SortOrder { get; set; }
}

using System.Text.Json;

namespace EbayManager.Api.Features.SourceProducts;

public class ImportSourceProductRequest
{
    public string Source { get; set; } = string.Empty;
    public string SourceProductId { get; set; } = string.Empty;
    public string SourceUrl { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    public decimal Price { get; set; }
    public string Currency { get; set; } = "USD";
    public List<string> Images { get; set; } = [];
    public JsonElement? Variants { get; set; }
    public Dictionary<string, string> ItemSpecifics { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public JsonElement? Raw { get; set; }
    public string Channel { get; set; } = "Dropship";
    public string? PodKind { get; set; }
}

public class ImportSourceProductResponse
{
    public string Result { get; set; } = "created";
    public Guid SourceProductId { get; set; }
    public Guid? ProductId { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Channel { get; set; } = "Dropship";
    public List<string> Warnings { get; set; } = [];
    public string EnrichmentStatus { get; set; } = "Processing";
}

public class SourceProductDto
{
    public Guid Id { get; set; }
    public string Source { get; set; } = string.Empty;
    public string SourceProductId { get; set; } = string.Empty;
    public string SourceUrl { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    public decimal Price { get; set; }
    public string Currency { get; set; } = "USD";
    public List<string> Images { get; set; } = [];
    public int ImageCount { get; set; }
    public bool HasVariants { get; set; }
    public JsonElement? Variants { get; set; }
    public Dictionary<string, string> ItemSpecifics { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public JsonElement? Raw { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public Guid? ProductId { get; set; }
    public Guid ImportedByUserId { get; set; }
    public string? ImportedByName { get; set; }
    public string Channel { get; set; } = "Dropship";
    public string PodKind { get; set; } = "None";
    public string Fingerprint { get; set; } = string.Empty;
}

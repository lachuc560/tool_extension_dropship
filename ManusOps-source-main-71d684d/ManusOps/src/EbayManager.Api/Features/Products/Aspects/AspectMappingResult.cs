namespace EbayManager.Api.Features.Products.Aspects;

public record AspectInput(string Name, string Value, string Source = "crawl");
public record ExtractedIdentifier(string Name, string Value, string FromName);
public record MappedAspect(string AspectName, string Value, string FromName, double Confidence, string Source = "map");
public record UnmappedAspect(string Name, string Value, string Reason);

public class AspectMappingResult
{
    public List<MappedAspect> Mapped { get; init; } = [];
    public List<UnmappedAspect> Unmapped { get; init; } = [];
    public List<UnmappedAspect> Dropped { get; init; } = [];
    public List<string> Warnings { get; init; } = [];
}

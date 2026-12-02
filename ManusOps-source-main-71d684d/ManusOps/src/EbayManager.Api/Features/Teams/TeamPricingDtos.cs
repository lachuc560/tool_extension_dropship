namespace EbayManager.Api.Features.Teams;

public class TeamPricingDto
{
    public Guid TeamId { get; set; }
    public decimal DefaultMarkupPercent { get; set; }
    public decimal? RoundTo { get; set; }
    public Dictionary<string, decimal> SourceMarkupPercents { get; set; } = [];
    public DateTimeOffset? UpdatedAt { get; set; }
}

public class UpdateTeamPricingRequest
{
    public decimal DefaultMarkupPercent { get; set; }
    public decimal? RoundTo { get; set; }
    /// <summary>null = giữ nguyên cấu hình theo nguồn đã lưu; {} = bỏ hết, mọi nguồn dùng mức chung.</summary>
    public Dictionary<string, decimal>? SourceMarkupPercents { get; set; }
}

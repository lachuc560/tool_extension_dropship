using System.Text.Json;
using EbayManager.Api.Common.Authorization;
using EbayManager.Api.Common.Catalog;
using EbayManager.Api.Common.Errors;
using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using Microsoft.EntityFrameworkCore;

namespace EbayManager.Api.Features.ListingTemplates;

public class ListingTemplateService
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };
    private readonly AppDbContext _db;

    public ListingTemplateService(AppDbContext db)
    {
        _db = db;
    }

    public async Task<IReadOnlyList<ListingTemplateDto>> ListAsync(User actor, string? channel, string? podKind, bool includeInactive, CancellationToken cancellationToken)
    {
        var query = Visible(actor);
        if (!includeInactive)
        {
            query = query.Where(t => t.IsActive);
        }
        if (!string.IsNullOrWhiteSpace(channel))
        {
            query = query.Where(t => t.Channel == CatalogRules.ParseChannel(channel));
        }

        if (!string.IsNullOrWhiteSpace(podKind) && Enum.TryParse<PodKind>(podKind, true, out var kind))
        {
            query = query.Where(t => t.PodKind == kind);
        }

        var rows = await query.AsNoTracking().OrderBy(t => t.Name).Take(100).ToListAsync(cancellationToken);
        return rows.Select(ToDto).ToList();
    }

    public async Task<ListingTemplateDto> GetAsync(User actor, Guid id, CancellationToken cancellationToken)
    {
        var row = await Visible(actor).AsNoTracking().FirstOrDefaultAsync(t => t.Id == id, cancellationToken);
        if (row is null)
        {
            throw new AppException(404, "Không tìm thấy template.", "not_found");
        }

        return ToDto(row);
    }

    public async Task<ListingTemplateDto> CreateAsync(User actor, SaveListingTemplateRequest request, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanOperate(actor);
        var teamId = request.TeamId ?? actor.TeamId ?? throw new AppException(400, "Cần team để tạo template.", "validation_error");
        if (!AccessRules.CanAccessTeam(actor, teamId))
        {
            throw new AppException(403, "Không có quyền tạo template cho team này.", "forbidden");
        }

        var entity = new ListingTemplate { Id = Guid.NewGuid(), TeamId = teamId, CreatedByUserId = actor.Id, CreatedAt = DateTimeOffset.UtcNow };
        Apply(entity, request);
        _db.ListingTemplates.Add(entity);
        _db.AuditLogs.Add(TemplateAudit(actor.Id, "template.create", entity.Id));
        await _db.SaveChangesAsync(cancellationToken);
        return ToDto(entity);
    }

    public async Task<ListingTemplateDto> SaveAsync(User actor, Guid id, SaveListingTemplateRequest request, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanOperate(actor);
        var entity = await Visible(actor).FirstOrDefaultAsync(t => t.Id == id, cancellationToken);
        if (entity is null)
        {
            throw new AppException(404, "Không tìm thấy template.", "not_found");
        }

        Apply(entity, request);
        _db.AuditLogs.Add(TemplateAudit(actor.Id, "template.update", entity.Id));
        await _db.SaveChangesAsync(cancellationToken);
        return ToDto(entity);
    }

    private static AuditLog TemplateAudit(Guid actorId, string action, Guid templateId) => new()
    {
        Id = Guid.NewGuid(),
        ActorUserId = actorId,
        Action = action,
        EntityType = nameof(ListingTemplate),
        EntityId = templateId.ToString(),
        CreatedAt = DateTimeOffset.UtcNow
    };

    private static void Apply(ListingTemplate entity, SaveListingTemplateRequest request)
    {
        // Từ 2026-09-05 template dùng cho cả Dropship (loại None): cần category mặc định + aspects chung theo dạng hàng.
        var channel = CatalogRules.ParseChannel(request.Channel, CatalogChannel.Pod);

        var name = request.Name?.Trim() ?? string.Empty;
        if (name.Length < 3)
        {
            throw new AppException(400, "Tên template quá ngắn.", "validation_error",
                new Dictionary<string, string[]> { ["name"] = ["Tối thiểu 3 ký tự."] });
        }

        var titlePattern = request.TitlePattern?.Trim() ?? string.Empty;
        if (titlePattern.Length < 3)
        {
            throw new AppException(400, "Title pattern trống.", "validation_error",
                new Dictionary<string, string[]> { ["titlePattern"] = ["Dùng {{title}} {{kind}}."] });
        }

        entity.Channel = channel;
        entity.PodKind = CatalogRules.ParsePodKind(channel, request.PodKind);
        entity.Name = name;
        entity.TitlePattern = titlePattern;
        entity.DescriptionPattern = string.IsNullOrWhiteSpace(request.DescriptionPattern) ? "{{description}}" : request.DescriptionPattern.Trim();
        entity.MarketplaceId = string.IsNullOrWhiteSpace(request.MarketplaceId) ? "EBAY_US" : request.MarketplaceId.Trim().ToUpperInvariant();
        entity.DefaultCategoryId = string.IsNullOrWhiteSpace(request.DefaultCategoryId) ? null : request.DefaultCategoryId.Trim();
        entity.AspectsJson = JsonSerializer.Serialize(
            (request.Aspects ?? [])
                .Where(a => !string.IsNullOrWhiteSpace(a.Name) && !string.IsNullOrWhiteSpace(a.Value))
                .Select(a => new ProductAspectDraft { Name = a.Name.Trim(), Value = a.Value.Trim() }),
            Json);
        entity.IsActive = request.IsActive;
        entity.UpdatedAt = DateTimeOffset.UtcNow;
    }

    private IQueryable<ListingTemplate> Visible(User actor)
    {
        var query = _db.ListingTemplates.AsQueryable();
        if (actor.Role == UserRole.SystemAdmin)
        {
            return query;
        }

        return actor.TeamId is null ? query.Where(_ => false) : query.Where(t => t.TeamId == actor.TeamId);
    }

    private static ListingTemplateDto ToDto(ListingTemplate row)
    {
        var aspects = JsonSerializer.Deserialize<List<ProductAspectDraft>>(row.AspectsJson, Json) ?? [];
        return new ListingTemplateDto
        {
            Id = row.Id,
            TeamId = row.TeamId,
            Channel = row.Channel.ToString(),
            PodKind = row.PodKind.ToString(),
            Name = row.Name,
            TitlePattern = row.TitlePattern,
            DescriptionPattern = row.DescriptionPattern,
            MarketplaceId = row.MarketplaceId,
            DefaultCategoryId = row.DefaultCategoryId,
            Aspects = aspects,
            IsActive = row.IsActive,
            UpdatedAt = row.UpdatedAt
        };
    }
}

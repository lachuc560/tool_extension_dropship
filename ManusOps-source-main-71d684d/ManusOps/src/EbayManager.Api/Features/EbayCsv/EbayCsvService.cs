using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using EbayManager.Api.Common.Authorization;
using EbayManager.Api.Common.Errors;
using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using Microsoft.EntityFrameworkCore;

namespace EbayManager.Api.Features.EbayCsv;

public record EbayCsvWorkspaceDto(
    Guid TeamId,
    JsonElement Config,
    int ConfigVersion,
    JsonElement? Catalog,
    int CatalogVersion,
    JsonElement SiteErrors);

public class EbayCsvImportRequest
{
    public Guid? TeamId { get; set; }
    public List<JsonElement> Products { get; set; } = [];
    public List<JsonElement> SiteErrors { get; set; } = [];
}

public record EbayCsvOwnerDto(Guid Id, string DisplayName);

public record EbayCsvImportResult(int Added, int Updated);

public class EbayCsvEditItem
{
    public string Id { get; set; } = string.Empty;
    public int Version { get; set; }
    public JsonElement Edits { get; set; }
    public bool Excluded { get; set; }
    public string? ExcludeReason { get; set; }
}

public class EbayCsvEditsRequest
{
    public Guid? TeamId { get; set; }
    public List<EbayCsvEditItem> Items { get; set; } = [];
}

public record EbayCsvSavedItem(string Id, int Version);
public record EbayCsvEditsResult(List<EbayCsvSavedItem> Saved, List<string> Conflicts);

public class EbayCsvConfigRequest
{
    public Guid? TeamId { get; set; }
    public int Version { get; set; }
    public JsonElement Config { get; set; }
}

public class EbayCsvCatalogRequest
{
    public Guid? TeamId { get; set; }
    public JsonElement? Catalog { get; set; }
}

public partial class EbayCsvService
{
    public const int MaxImportBodyBytes = 40_000_000;
    public const int MaxCatalogBytes = 12_000_000;
    public const int MaxExtensionBodyBytes = 2_000_000;
    private const int MaxProductsPerImport = 500;
    private const int MaxEditsPerRequest = 500;
    private const int MaxProductsPerTeam = 20_000;
    private const int MaxProductBytes = 1_000_000;
    private const int MaxConfigBytes = 64_000;
    private const int MaxSiteErrors = 1000;

    private static readonly string[] ConfigFields =
    [
        "skuPrefix", "location", "postal", "shippingProfile", "returnProfile", "paymentProfile",
        "condition", "shippingCost", "fixedFee", "feePct", "marginPct", "rounding", "quantity", "batchSize",
    ];

    [GeneratedRegex("^[A-Za-z0-9]{1,20}$")]
    private static partial Regex IdPattern();

    private readonly AppDbContext _db;
    private readonly TimeProvider _time;

    public EbayCsvService(AppDbContext db, TimeProvider time)
    {
        _db = db;
        _time = time;
    }

    /// <summary>Quản trị hệ thống chọn team qua tham số; các vai trò khác luôn ở team của mình.</summary>
    public Guid ResolveTeam(User actor, Guid? requested)
    {
        var teamId = requested ?? actor.TeamId ?? throw new AppException(400, "Cần chọn team.", "team_required");
        if (!AccessRules.CanAccessTeam(actor, teamId))
        {
            throw new AppException(403, "Không có quyền với team này.", "forbidden");
        }

        return teamId;
    }

    public async Task<IReadOnlyList<EbayCsvOwnerDto>> OwnersAsync(User actor, Guid? teamId, CancellationToken cancellationToken)
    {
        var team = ResolveTeam(actor, teamId);
        if (actor.Role == UserRole.Employee) return [new(actor.Id, actor.DisplayName)];
        return await _db.Users.AsNoTracking().Where(u => u.TeamId == team || u.Id == actor.Id && actor.Role == UserRole.SystemAdmin)
            .OrderBy(u => u.DisplayName).ThenBy(u => u.Id).Select(u => new EbayCsvOwnerDto(u.Id, u.DisplayName)).ToListAsync(cancellationToken);
    }

    internal async Task<Guid> ResolveOwnerAsync(User actor, Guid team, Guid? selected, CancellationToken cancellationToken)
    {
        if (actor.Role == UserRole.Employee)
        {
            if (selected.HasValue && selected != actor.Id)
                throw new AppException(403, "Chỉ được mở dữ liệu cá nhân.", "forbidden");
            return actor.Id;
        }
        // Guid.Empty represents the team's historical, unassigned workspace.
        if (selected is null || selected == Guid.Empty) return Guid.Empty;
        if (actor.Role != UserRole.SystemAdmin && !await _db.Users.AnyAsync(u => u.Id == selected && u.TeamId == team, cancellationToken))
            throw new AppException(403, "Tài khoản ngoài phạm vi quản lý.", "forbidden");
        return selected.Value;
    }

    public static bool IsValidId(string? id) => id is not null && IdPattern().IsMatch(id);

    public async Task<EbayCsvWorkspaceDto> GetWorkspaceAsync(User actor, Guid? teamId, CancellationToken cancellationToken, Guid? ownerUserId = null)
    {
        var team = ResolveTeam(actor, teamId);
        var owner = await ResolveOwnerAsync(actor, team, ownerUserId, cancellationToken);
        var row = await _db.EbayCsvWorkspaces.AsNoTracking().FirstOrDefaultAsync(x => x.OwnerUserId == owner && x.TeamId == team, cancellationToken);
        return new EbayCsvWorkspaceDto(
            team,
            Parse(row?.ConfigJson ?? "{}"),
            row?.ConfigVersion ?? 0,
            row?.CatalogJson is null ? null : Parse(row.CatalogJson),
            row?.CatalogVersion ?? 0,
            Parse(row?.SiteErrorsJson ?? "[]"));
    }

    public async Task<string> ListProductsJsonAsync(User actor, Guid? teamId, CancellationToken cancellationToken, Guid? ownerUserId = null)
    {
        var team = ResolveTeam(actor, teamId);
        var owner = await ResolveOwnerAsync(actor, team, ownerUserId, cancellationToken);
        var rows = await _db.EbayCsvProducts.AsNoTracking()
            .Where(x => x.OwnerUserId == owner && x.TeamId == team)
            .OrderBy(x => x.Id)
            .Select(x => new { x.DataJson, x.Version, x.UpdatedByName })
            .ToListAsync(cancellationToken);
        var output = new StringBuilder("[");
        for (var i = 0; i < rows.Count; i++)
        {
            if (i > 0) output.Append(',');
            output.Append("{\"version\":").Append(rows[i].Version)
                .Append(",\"updatedBy\":").Append(JsonSerializer.Serialize(rows[i].UpdatedByName))
                .Append(",\"product\":").Append(rows[i].DataJson).Append('}');
        }

        return output.Append(']').ToString();
    }

    /// <summary>Nhập lại: dữ liệu nguồn mới thắng, phần seller đã sửa và lựa chọn loại khỏi file được giữ.</summary>
    public async Task<EbayCsvImportResult> ImportAsync(User actor, EbayCsvImportRequest request, CancellationToken cancellationToken, Guid? ownerUserId = null)
    {
        AccessRules.EnsureCanOperate(actor);
        var team = ResolveTeam(actor, request.TeamId);
        var owner = await ResolveOwnerAsync(actor, team, ownerUserId, cancellationToken);
        if (request.Products.Count > MaxProductsPerImport)
        {
            throw new AppException(413, $"Mỗi lần gửi tối đa {MaxProductsPerImport} sản phẩm.", "too_many_products");
        }

        var incoming = new Dictionary<string, JsonObject>();
        foreach (var element in request.Products)
        {
            var node = element.ValueKind == JsonValueKind.Object ? JsonNode.Parse(element.GetRawText()) as JsonObject : null;
            var id = node?["id"]?.GetValue<string>();
            if (node is null || !IsValidId(id) || node["variants"] is not JsonArray)
            {
                throw new AppException(400, "Có sản phẩm sai định dạng.", "invalid_product");
            }

            if (Encoding.UTF8.GetByteCount(element.GetRawText()) > MaxProductBytes)
            {
                throw new AppException(413, $"Sản phẩm {id} quá lớn.", "product_too_large");
            }

            incoming[id!] = node;
        }

        var ids = incoming.Keys.ToList();
        var existing = await _db.EbayCsvProducts
            .Where(x => x.OwnerUserId == owner && x.TeamId == team && ids.Contains(x.ExternalId))
            .ToDictionaryAsync(x => x.ExternalId, cancellationToken);
        var total = await _db.EbayCsvProducts.CountAsync(x => x.OwnerUserId == owner && x.TeamId == team, cancellationToken);
        if (total + incoming.Count - existing.Count > MaxProductsPerTeam)
        {
            throw new AppException(413, $"Mỗi team giữ tối đa {MaxProductsPerTeam} sản phẩm.", "too_many_products");
        }

        var now = _time.GetUtcNow();
        var added = 0;
        var updated = 0;
        foreach (var (id, node) in incoming)
        {
            if (existing.TryGetValue(id, out var row))
            {
                var previous = JsonNode.Parse(row.DataJson)!.AsObject();
                node["edits"] = previous["edits"]?.DeepClone() ?? new JsonObject();
                node["excluded"] = previous["excluded"]?.DeepClone();
                node["excludeReason"] = previous["excludeReason"]?.DeepClone();
                row.DataJson = node.ToJsonString();
                row.Version++;
                row.UpdatedByName = actor.DisplayName;
                row.UpdatedAt = now;
                updated++;
            }
            else
            {
                node["edits"] ??= new JsonObject();
                _db.EbayCsvProducts.Add(new EbayCsvProduct
                {
                    OwnerUserId = owner,
                    TeamId = team,
                    ExternalId = id,
                    DataJson = node.ToJsonString(),
                    UpdatedByName = actor.DisplayName,
                    UpdatedAt = now,
                });
                added++;
            }
        }

        if (request.SiteErrors.Count > 0)
        {
            var workspace = await RequireWorkspaceAsync(team, owner, cancellationToken);
            var errors = JsonNode.Parse(workspace.SiteErrorsJson)!.AsArray();
            foreach (var error in request.SiteErrors)
            {
                errors.Add(JsonNode.Parse(error.GetRawText()));
            }

            workspace.SiteErrorsJson = new JsonArray(errors.TakeLast(MaxSiteErrors).Select(x => x?.DeepClone()).ToArray()).ToJsonString();
            workspace.UpdatedAt = now;
        }

        await _db.SaveChangesAsync(cancellationToken);
        return new EbayCsvImportResult(added, updated);
    }

    /// <summary>Chỉ nhận phần seller sửa; dữ liệu nguồn không đổi từ trình duyệt. Bản đã bị người khác sửa thì báo xung đột.</summary>
    public async Task<EbayCsvEditsResult> SaveEditsAsync(User actor, EbayCsvEditsRequest request, CancellationToken cancellationToken, Guid? ownerUserId = null)
    {
        AccessRules.EnsureCanOperate(actor);
        var team = ResolveTeam(actor, request.TeamId);
        var owner = await ResolveOwnerAsync(actor, team, ownerUserId, cancellationToken);
        if (request.Items.Count > MaxEditsPerRequest)
        {
            throw new AppException(413, $"Mỗi lần lưu tối đa {MaxEditsPerRequest} sản phẩm.", "too_many_products");
        }

        var ids = request.Items.Select(x => x.Id).ToList();
        var rows = await _db.EbayCsvProducts
            .Where(x => x.OwnerUserId == owner && x.TeamId == team && ids.Contains(x.ExternalId))
            .ToDictionaryAsync(x => x.ExternalId, cancellationToken);
        var saved = new List<EbayCsvSavedItem>();
        var conflicts = new List<string>();
        var now = _time.GetUtcNow();
        foreach (var item in request.Items)
        {
            if (!rows.TryGetValue(item.Id, out var row))
            {
                throw new AppException(404, "Không tìm thấy sản phẩm.", "not_found");
            }

            if (row.Version != item.Version)
            {
                conflicts.Add(item.Id);
                continue;
            }

            if (item.Edits.ValueKind != JsonValueKind.Object)
            {
                throw new AppException(400, "Phần sửa sai định dạng.", "invalid_edits");
            }

            var node = JsonNode.Parse(row.DataJson)!.AsObject();
            node["edits"] = JsonNode.Parse(item.Edits.GetRawText());
            node["excluded"] = item.Excluded;
            node["excludeReason"] = item.ExcludeReason;
            var json = node.ToJsonString();
            if (Encoding.UTF8.GetByteCount(json) > MaxProductBytes)
            {
                throw new AppException(413, $"Sản phẩm {item.Id} quá lớn.", "product_too_large");
            }

            row.DataJson = json;
            row.Version++;
            row.UpdatedByName = actor.DisplayName;
            row.UpdatedAt = now;
            saved.Add(new EbayCsvSavedItem(item.Id, row.Version));
        }

        await _db.SaveChangesAsync(cancellationToken);
        return new EbayCsvEditsResult(saved, conflicts);
    }

    public async Task ClearProductsAsync(User actor, Guid? teamId, CancellationToken cancellationToken, Guid? ownerUserId = null)
    {
        AccessRules.EnsureCanOperate(actor);
        var team = ResolveTeam(actor, teamId);
        var owner = await ResolveOwnerAsync(actor, team, ownerUserId, cancellationToken);
        var rows = await _db.EbayCsvProducts.Where(x => x.OwnerUserId == owner && x.TeamId == team).ToListAsync(cancellationToken);
        _db.EbayCsvProducts.RemoveRange(rows);
        var workspace = await _db.EbayCsvWorkspaces.FirstOrDefaultAsync(x => x.OwnerUserId == owner && x.TeamId == team, cancellationToken);
        if (workspace is not null)
        {
            workspace.SiteErrorsJson = "[]";
        }

        await _db.SaveChangesAsync(cancellationToken);
    }

    public async Task<int> SaveConfigAsync(User actor, EbayCsvConfigRequest request, CancellationToken cancellationToken, Guid? ownerUserId = null)
    {
        AccessRules.EnsureCanOperate(actor);
        var team = ResolveTeam(actor, request.TeamId);
        var owner = await ResolveOwnerAsync(actor, team, ownerUserId, cancellationToken);
        if (request.Config.ValueKind != JsonValueKind.Object || request.Config.GetRawText().Length > MaxConfigBytes)
        {
            throw new AppException(400, "Cấu hình sai định dạng.", "invalid_config");
        }

        var clean = new JsonObject();
        foreach (var field in ConfigFields)
        {
            if (request.Config.TryGetProperty(field, out var value) && value.ValueKind is JsonValueKind.String or JsonValueKind.Number)
            {
                clean[field] = value.ToString();
            }
        }

        var workspace = await RequireWorkspaceAsync(team, owner, cancellationToken);
        if (workspace.ConfigVersion != request.Version)
        {
            throw new AppException(409, "Cấu hình vừa được người khác sửa. Tải lại trang rồi thử lại.", "version_conflict");
        }

        workspace.ConfigJson = clean.ToJsonString();
        workspace.ConfigVersion++;
        workspace.UpdatedAt = _time.GetUtcNow();
        await _db.SaveChangesAsync(cancellationToken);
        return workspace.ConfigVersion;
    }

    public async Task<int> SaveCatalogAsync(User actor, EbayCsvCatalogRequest request, CancellationToken cancellationToken, Guid? ownerUserId = null)
    {
        AccessRules.EnsureCanOperate(actor);
        var team = ResolveTeam(actor, request.TeamId);
        var owner = await ResolveOwnerAsync(actor, team, ownerUserId, cancellationToken);
        string? json = null;
        if (request.Catalog is { ValueKind: JsonValueKind.Object } catalog)
        {
            if (!catalog.TryGetProperty("categories", out var categories) || categories.ValueKind != JsonValueKind.Object)
            {
                throw new AppException(400, "Danh mục template sai định dạng.", "invalid_catalog");
            }

            json = catalog.GetRawText();
            if (Encoding.UTF8.GetByteCount(json) > MaxCatalogBytes)
            {
                throw new AppException(413, "Danh mục template quá lớn.", "catalog_too_large");
            }
        }

        var workspace = await RequireWorkspaceAsync(team, owner, cancellationToken);
        workspace.CatalogJson = json;
        workspace.CatalogVersion++;
        workspace.UpdatedAt = _time.GetUtcNow();
        await _db.SaveChangesAsync(cancellationToken);
        return workspace.CatalogVersion;
    }

    private async Task<EbayCsvWorkspace> RequireWorkspaceAsync(Guid team, Guid owner, CancellationToken cancellationToken)
    {
        var workspace = await _db.EbayCsvWorkspaces.FirstOrDefaultAsync(x => x.OwnerUserId == owner && x.TeamId == team, cancellationToken);
        if (workspace is not null) return workspace;
        workspace = new EbayCsvWorkspace { TeamId = team, OwnerUserId = owner };
        _db.EbayCsvWorkspaces.Add(workspace);
        return workspace;
    }

    private static JsonElement Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }
}

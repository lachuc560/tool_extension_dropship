using EbayManager.Api.Common.Authorization;
using EbayManager.Api.Common.Catalog;
using EbayManager.Api.Common.Errors;
using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using Microsoft.EntityFrameworkCore;
using Hangfire;
using System.Text.Json;
using BulkJobEntity = EbayManager.Api.Entities.ProductBulkJob;

namespace EbayManager.Api.Features.Products;

public record PagedResult<T>(IReadOnlyList<T> Items, int Total, int Page, int PageSize);

public class BulkAssignRequest
{
    public List<Guid> ProductIds { get; set; } = [];
    public Guid? AssigneeUserId { get; set; }
}

public class BulkTagsRequest
{
    public List<Guid> ProductIds { get; set; } = [];
    public List<string> Add { get; set; } = [];
    public List<string> Remove { get; set; } = [];
}

public class BulkPriceRequest
{
    public List<Guid> ProductIds { get; set; } = [];
    /// <summary>Percent | Delta | Set</summary>
    public string Mode { get; set; } = "Percent";
    public decimal Value { get; set; }
}

public class BulkTextRequest
{
    public List<Guid> ProductIds { get; set; } = [];
    public string Find { get; set; } = string.Empty;
    public string Replace { get; set; } = string.Empty;
    /// <summary>Title | Description</summary>
    public string Target { get; set; } = "Title";
    /// <summary>false = chỉ preview, không lưu.</summary>
    public bool Apply { get; set; }
}

public class BulkRowResult
{
    public Guid ProductId { get; set; }
    public string Sku { get; set; } = string.Empty;
    /// <summary>Changed | NoMatch | Error</summary>
    public string Outcome { get; set; } = "Changed";
    public string? Before { get; set; }
    public string? After { get; set; }
    public string? Message { get; set; }
}

public class BulkResult
{
    public int Changed { get; set; }
    public int Skipped { get; set; }
    public int Failed { get; set; }
    public bool Applied { get; set; }
    public List<BulkRowResult> Items { get; set; } = [];
}

public class ProductBulkService
{
    private readonly AppDbContext _db;
    private readonly IBackgroundJobClient _jobs;
    private static readonly SemaphoreSlim QueueGate = new(1, 1);

    public ProductBulkService(AppDbContext db, IBackgroundJobClient jobs)
    {
        _db = db;
        _jobs = jobs;
    }

    public async Task<BulkJobQueuedDto> QueueAsync(User actor, string kind, BulkJobRequest request, CancellationToken ct)
    {
        AccessRules.EnsureCanOperate(actor);
        if (kind == "Reprocess" && request.Target is not ("images" or "ai" or "both"))
            throw new AppException(400, "Chọn images, ai hoặc both.", "validation_error");
        var products = await LoadAsync(actor, request.ProductIds ?? [], ct, requireAll: true);
        var teams = products.Select(p => p.TeamId).Distinct().ToList();
        if (teams.Count != 1)
            throw new AppException(400, "Mỗi đợt chỉ xử lý sản phẩm của một team.", "validation_error");
        var teamId = teams[0];
        await QueueGate.WaitAsync(ct);
        try
        {
            await using var transaction = _db.Database.IsRelational() ? await _db.Database.BeginTransactionAsync(ct) : null;
            if (transaction is not null)
            {
                // Khoá theo team trong Postgres để nhiều API instance không vượt giới hạn ba đợt.
                var lockKey = BitConverter.ToInt64(teamId.ToByteArray(), 0);
                await _db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({lockKey})", ct);
            }
            if (await _db.ProductBulkJobs.CountAsync(j => j.TeamId == teamId && (j.Status == "Queued" || j.Status == "Running"), ct) >= 3)
                throw new AppException(409, "Đang có đợt xử lý khác, chờ xong rồi chạy tiếp.", "bulk_job_busy");
            var job = new BulkJobEntity
            {
                Id = Guid.NewGuid(), TeamId = teamId, RequestedByUserId = actor.Id, Kind = kind,
                ProductIdsJson = JsonSerializer.Serialize(products.Select(p => p.Id)),
                OptionsJson = JsonSerializer.Serialize(request), Total = products.Count
            };
            _db.ProductBulkJobs.Add(job);
            await _db.SaveChangesAsync(ct);
            if (transaction is not null) await transaction.CommitAsync(ct);
            try { _jobs.Enqueue<ProductBulkJob>(worker => worker.Execute(job.Id)); }
            catch
            {
                job.Status = "Failed";
                job.FinishedAt = DateTimeOffset.UtcNow;
                job.Error = "Chưa đưa được đợt xử lý vào hàng đợi. Hãy thử lại.";
                await _db.SaveChangesAsync(CancellationToken.None);
                throw new AppException(503, job.Error, "bulk_queue_failed");
            }
            return new(job.Id, job.Kind, job.Status, job.Total);
        }
        finally { QueueGate.Release(); }
    }

    public async Task<BulkJobDto> GetJobAsync(User actor, Guid id, CancellationToken ct)
    {
        var job = await VisibleJobs(actor).AsNoTracking().FirstOrDefaultAsync(j => j.Id == id, ct)
            ?? throw new AppException(404, "Không tìm thấy đợt xử lý.", "not_found");
        return await JobDtoAsync(job, ct);
    }

    public async Task<IReadOnlyList<BulkJobDto>> RecentJobsAsync(User actor, int limit, CancellationToken ct)
    {
        var jobs = await VisibleJobs(actor).AsNoTracking().OrderByDescending(j => j.CreatedAt).ThenBy(j => j.Id)
            .Take(Math.Clamp(limit, 1, 50)).ToListAsync(ct);
        var result = new List<BulkJobDto>();
        foreach (var job in jobs) result.Add(await JobDtoAsync(job, ct));
        return result;
    }

    private IQueryable<BulkJobEntity> VisibleJobs(User actor) => actor.Role == UserRole.SystemAdmin
        ? _db.ProductBulkJobs : _db.ProductBulkJobs.Where(j => actor.TeamId != null && j.TeamId == actor.TeamId);

    private async Task<BulkJobDto> JobDtoAsync(BulkJobEntity job, CancellationToken ct) => new(
        job.Id, job.Kind, job.Status, job.Total, job.Processed, job.Changed, job.Skipped, job.Failed, job.NeedsManual,
        await _db.Users.Where(u => u.Id == job.RequestedByUserId).Select(u => u.DisplayName).FirstOrDefaultAsync(ct) ?? "Chưa có người yêu cầu",
        job.CreatedAt, job.StartedAt, job.FinishedAt, JsonSerializer.Deserialize<List<BulkRowResult>>(job.ResultJson) ?? [], job.Error);

    public async Task<BulkResult> BulkPriceAsync(User actor, BulkPriceRequest request, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanOperate(actor);
        var mode = request.Mode?.Trim() ?? string.Empty;
        if (mode is not ("Percent" or "Delta" or "Set"))
        {
            throw new AppException(400, "Mode phải là Percent, Delta hoặc Set.", "validation_error");
        }

        var products = await LoadAsync(actor, request.ProductIds, cancellationToken);
        var result = new BulkResult { Applied = true };
        foreach (var product in products)
        {
            var row = new BulkRowResult { ProductId = product.Id, Sku = product.Sku, Before = product.SalePrice.ToString("0.##") };
            var next = mode switch
            {
                "Percent" => Math.Round(product.SalePrice * (1 + request.Value / 100m), 2),
                "Delta" => Math.Round(product.SalePrice + request.Value, 2),
                _ => Math.Round(request.Value, 2)
            };
            if (next <= 0)
            {
                row.Outcome = "Error";
                row.Message = $"Giá mới {next:0.##} không hợp lệ (phải > 0).";
                result.Failed += 1;
            }
            else
            {
                _db.AuditLogs.Add(Audit(actor.Id, "product.bulk_price", product.Id, new { from = product.SalePrice, to = next, mode, request.Value }));
                product.SalePrice = next;
                product.HasUserEdits = true;
                product.UpdatedAt = DateTimeOffset.UtcNow;
                row.After = next.ToString("0.##");
                result.Changed += 1;
            }

            result.Items.Add(row);
        }

        await _db.SaveChangesAsync(cancellationToken);
        return result;
    }

    public async Task<BulkResult> BulkTextAsync(User actor, BulkTextRequest request, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanOperate(actor);
        var target = request.Target?.Trim() ?? string.Empty;
        if (target is not ("Title" or "Description"))
        {
            throw new AppException(400, "Target phải là Title hoặc Description.", "validation_error");
        }

        if (string.IsNullOrEmpty(request.Find))
        {
            throw new AppException(400, "Chuỗi cần tìm không được rỗng.", "validation_error",
                new Dictionary<string, string[]> { ["find"] = ["Nhập chuỗi cần thay."] });
        }

        var products = await LoadAsync(actor, request.ProductIds, cancellationToken);
        var result = new BulkResult { Applied = request.Apply };
        foreach (var product in products)
        {
            var row = new BulkRowResult { ProductId = product.Id, Sku = product.Sku };
            var original = target == "Title" ? product.Title : product.Description ?? string.Empty;
            row.Before = original;
            if (!original.Contains(request.Find, StringComparison.Ordinal))
            {
                row.Outcome = "NoMatch";
                result.Skipped += 1;
                result.Items.Add(row);
                continue;
            }

            var next = original.Replace(request.Find, request.Replace, StringComparison.Ordinal);
            if (target == "Title")
            {
                next = CatalogRules.ClampTitle(next);
                if (next.Trim().Length < 3)
                {
                    row.Outcome = "Error";
                    row.Message = "Title sau khi thay ngắn hơn 3 ký tự.";
                    result.Failed += 1;
                    result.Items.Add(row);
                    continue;
                }
            }

            row.After = next;
            row.Outcome = "Changed";
            result.Changed += 1;
            if (request.Apply)
            {
                _db.AuditLogs.Add(Audit(actor.Id, "product.bulk_text", product.Id, new { target, request.Find, request.Replace }));
                if (target == "Title") product.Title = next;
                else product.Description = next;
                product.HasUserEdits = true;
                product.UpdatedAt = DateTimeOffset.UtcNow;
            }

            result.Items.Add(row);
        }

        if (request.Apply)
        {
            await _db.SaveChangesAsync(cancellationToken);
        }

        return result;
    }

    public async Task<BulkResult> BulkAssignAsync(User actor, BulkAssignRequest request, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanOperate(actor);
        var products = await LoadAsync(actor, request.ProductIds, cancellationToken, requireAll: true);
        AccessRules.EnsureCanAssign(actor, request.AssigneeUserId);
        if (request.AssigneeUserId is Guid assigneeId)
            foreach (var teamId in products.Select(p => p.TeamId).Distinct())
                await ProductService.ValidateAssigneeAsync(_db, teamId, assigneeId, cancellationToken);

        var result = new BulkResult { Applied = true };
        foreach (var product in products)
        {
            var before = product.AssigneeUserId;
            var changed = before != request.AssigneeUserId;
            if (changed)
            {
                // Phân loại không phải duyệt nội dung AI nên không đổi cờ duyệt/listing của sản phẩm.
                product.AssigneeUserId = request.AssigneeUserId;
                product.UpdatedAt = DateTimeOffset.UtcNow;
                _db.AuditLogs.Add(Audit(actor.Id, "product.bulk_assign", product.Id, new { from = before, to = request.AssigneeUserId }));
            }
            AddClassificationRow(result, product, changed, before?.ToString(), request.AssigneeUserId?.ToString());
        }
        await _db.SaveChangesAsync(cancellationToken);
        return result;
    }

    public async Task<BulkResult> BulkTagsAsync(User actor, BulkTagsRequest request, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanOperate(actor);
        var products = await LoadAsync(actor, request.ProductIds, cancellationToken, requireAll: true);
        var add = ProductService.NormalizeTags(request.Add ?? [], limitCount: false);
        var remove = ProductService.NormalizeTags(request.Remove ?? [], limitCount: false);
        // Kiểm tra cả đợt trước khi sửa để tag vượt giới hạn không khiến một phần sản phẩm đã bị đổi.
        var updates = products.Select(product =>
        {
            var before = ProductService.ParseStringList(product.TagsJson);
            var next = ProductService.NormalizeTags(before.Concat(add)
                .Where(tag => !remove.Contains(tag, StringComparer.OrdinalIgnoreCase)), before);
            return (Product: product, Before: before, Next: next);
        }).ToList();
        var result = new BulkResult { Applied = true };
        foreach (var (product, before, next) in updates)
        {
            var changed = !before.SequenceEqual(next);
            if (changed)
            {
                product.TagsJson = System.Text.Json.JsonSerializer.Serialize(next);
                product.UpdatedAt = DateTimeOffset.UtcNow;
                _db.AuditLogs.Add(Audit(actor.Id, "product.bulk_tags", product.Id, new { from = before, to = next }));
            }
            AddClassificationRow(result, product, changed, string.Join(", ", before), string.Join(", ", next));
        }
        await _db.SaveChangesAsync(cancellationToken);
        return result;
    }

    private static void AddClassificationRow(BulkResult result, Product product, bool changed, string? before, string? after)
    {
        if (changed) result.Changed++;
        else result.Skipped++;
        result.Items.Add(new BulkRowResult { ProductId = product.Id, Sku = product.Sku,
            Before = before, After = after, Outcome = changed ? "Changed" : "NoMatch" });
    }

    private async Task<List<Product>> LoadAsync(User actor, List<Guid> ids, CancellationToken cancellationToken, bool requireAll = false)
    {
        var distinct = ids.Distinct().ToList();
        if (distinct.Count == 0 || distinct.Count > 500 || (requireAll && ids.Count > 500))
        {
            throw new AppException(400, "Chọn từ 1 đến 500 sản phẩm.", "validation_error");
        }

        var query = _db.Products.Where(p => distinct.Contains(p.Id));
        if (actor.Role != UserRole.SystemAdmin)
        {
            query = actor.TeamId is null ? query.Where(_ => false) : query.Where(p => p.TeamId == actor.TeamId);
        }

        var products = await query.ToListAsync(cancellationToken);
        if (products.Count == 0 || (requireAll && products.Count != distinct.Count))
        {
            throw new AppException(404, "Không tìm thấy sản phẩm nào trong phạm vi của bạn.", "not_found");
        }

        return products;
    }

    private static AuditLog Audit(Guid actorId, string action, Guid productId, object metadata) => new()
    {
        Id = Guid.NewGuid(),
        ActorUserId = actorId,
        Action = action,
        EntityType = nameof(Product),
        EntityId = productId.ToString(),
        MetadataJson = System.Text.Json.JsonSerializer.Serialize(metadata),
        CreatedAt = DateTimeOffset.UtcNow
    };
}

[Microsoft.AspNetCore.Mvc.ApiController]
[Microsoft.AspNetCore.Mvc.Route("api/products")]
[Microsoft.AspNetCore.Authorization.Authorize]
public class ProductBulkController : Microsoft.AspNetCore.Mvc.ControllerBase
{
    private readonly ProductBulkService _bulk;
    private readonly CurrentUserService _currentUser;

    public ProductBulkController(ProductBulkService bulk, CurrentUserService currentUser)
    {
        _bulk = bulk;
        _currentUser = currentUser;
    }

    [Microsoft.AspNetCore.Mvc.HttpPost("bulk/suggest-category")]
    public async Task<Microsoft.AspNetCore.Mvc.ActionResult<BulkJobQueuedDto>> SuggestCategory([Microsoft.AspNetCore.Mvc.FromBody] BulkJobRequest request, CancellationToken ct)
        => Accepted(await _bulk.QueueAsync(await _currentUser.GetRequiredAsync(ct), "SuggestCategory", request, ct));

    [Microsoft.AspNetCore.Mvc.HttpPost("bulk/map-aspects")]
    public async Task<Microsoft.AspNetCore.Mvc.ActionResult<BulkJobQueuedDto>> MapAspects([Microsoft.AspNetCore.Mvc.FromBody] BulkJobRequest request, CancellationToken ct)
        => Accepted(await _bulk.QueueAsync(await _currentUser.GetRequiredAsync(ct), "MapAspects", request, ct));

    [Microsoft.AspNetCore.Mvc.HttpPost("bulk/reprocess")]
    public async Task<Microsoft.AspNetCore.Mvc.ActionResult<BulkJobQueuedDto>> Reprocess([Microsoft.AspNetCore.Mvc.FromBody] BulkJobRequest request, CancellationToken ct)
        => Accepted(await _bulk.QueueAsync(await _currentUser.GetRequiredAsync(ct), "Reprocess", request, ct));

    [Microsoft.AspNetCore.Mvc.HttpGet("bulk/jobs/{id:guid}")]
    public async Task<Microsoft.AspNetCore.Mvc.ActionResult<BulkJobDto>> GetJob(Guid id, CancellationToken ct)
        => Ok(await _bulk.GetJobAsync(await _currentUser.GetRequiredAsync(ct), id, ct));

    [Microsoft.AspNetCore.Mvc.HttpGet("bulk/jobs")]
    public async Task<Microsoft.AspNetCore.Mvc.ActionResult<IReadOnlyList<BulkJobDto>>> RecentJobs(CancellationToken ct, [Microsoft.AspNetCore.Mvc.FromQuery] int limit = 10)
        => Ok(await _bulk.RecentJobsAsync(await _currentUser.GetRequiredAsync(ct), limit, ct));

    [Microsoft.AspNetCore.Mvc.HttpPost("bulk/assign")]
    public async Task<Microsoft.AspNetCore.Mvc.ActionResult<BulkResult>> BulkAssign([Microsoft.AspNetCore.Mvc.FromBody] BulkAssignRequest request, CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        return Ok(await _bulk.BulkAssignAsync(actor, request, cancellationToken));
    }

    [Microsoft.AspNetCore.Mvc.HttpPost("bulk/tags")]
    public async Task<Microsoft.AspNetCore.Mvc.ActionResult<BulkResult>> BulkTags([Microsoft.AspNetCore.Mvc.FromBody] BulkTagsRequest request, CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        return Ok(await _bulk.BulkTagsAsync(actor, request, cancellationToken));
    }

    [Microsoft.AspNetCore.Mvc.HttpPost("bulk-price")]
    public async Task<Microsoft.AspNetCore.Mvc.ActionResult<BulkResult>> BulkPrice([Microsoft.AspNetCore.Mvc.FromBody] BulkPriceRequest request, CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        return Ok(await _bulk.BulkPriceAsync(actor, request, cancellationToken));
    }

    [Microsoft.AspNetCore.Mvc.HttpPost("bulk-text")]
    public async Task<Microsoft.AspNetCore.Mvc.ActionResult<BulkResult>> BulkText([Microsoft.AspNetCore.Mvc.FromBody] BulkTextRequest request, CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        return Ok(await _bulk.BulkTextAsync(actor, request, cancellationToken));
    }
}

public class BulkJobRequest
{
    public List<Guid> ProductIds { get; set; } = [];
    public string MarketplaceId { get; set; } = "EBAY_US";
    public string Target { get; set; } = "both";
    public bool Force { get; set; }
}

public record BulkJobQueuedDto(Guid JobId, string Kind, string Status, int Total);
public record BulkJobDto(Guid JobId, string Kind, string Status, int Total, int Processed, int Changed,
    int Skipped, int Failed, int NeedsManual, string RequestedByName, DateTimeOffset CreatedAt,
    DateTimeOffset? StartedAt, DateTimeOffset? FinishedAt, IReadOnlyList<BulkRowResult> Items, string? Error);

using System.Text.Json;
using EbayManager.Api.Common.Authorization;
using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using EbayManager.Api.Features.Ebay;
using EbayManager.Api.Integrations.Ebay;
using Hangfire;
using Microsoft.EntityFrameworkCore;
using BulkJobEntity = EbayManager.Api.Entities.ProductBulkJob;

namespace EbayManager.Api.Features.Products;

public static class CategoryAutoPicker
{
    public static (EbayCategorySuggestion? picked, string reason) Pick(IReadOnlyList<EbayCategorySuggestion> suggestions)
    {
        if (suggestions.Count == 0) return (null, "Chưa có gợi ý danh mục từ eBay.");
        if (suggestions[0].Leaf) return (suggestions[0], "Gợi ý đầu tiên là danh mục lá.");
        return (null, string.Join("; ", suggestions.Take(3).Select(s => $"{s.CategoryId} · {s.Path} ({(s.Leaf ? "lá" : "cha")})")));
    }
}

public static class ProductAspectAutoFill
{
    /// <summary>
    /// Chỉ sửa collection; caller nạp Product kèm Aspects có tracking rồi SaveChanges.
    /// Để Id mặc định cho aspect mới để EF nhận Added và tự cấp khoá, không cần AddRange riêng ở F2.
    /// </summary>
    public static int Apply(Product product, ProductAspectMappingDto mapping)
    {
        var changed = 0;
        var order = product.Aspects.Select(a => a.SortOrder).DefaultIfEmpty(-1).Max() + 1;
        foreach (var item in mapping.Mapped.Where(m => !string.IsNullOrWhiteSpace(m.Value)))
        {
            var existing = product.Aspects.Where(a => string.Equals(a.Name.Trim(), item.AspectName.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();
            // Một giá trị đã có luôn thắng snapshot/map, kể cả dữ liệu cũ có tên trùng.
            if (existing.Any(a => !string.IsNullOrWhiteSpace(a.Value))) continue;
            var aspect = existing.FirstOrDefault();
            if (aspect is null)
            {
                aspect = new ProductAspect { ProductId = product.Id, Name = item.AspectName, SortOrder = order++ };
                product.Aspects.Add(aspect);
            }
            aspect.Value = item.Value;
            aspect.Source = "map";
            changed++;
        }
        return changed;
    }
}

public class ProductBulkJob(AppDbContext db, IServiceScopeFactory scopes, ILogger<ProductBulkJob> logger)
{
    [AutomaticRetry(Attempts = 0)]
    [DisableConcurrentExecution("product-bulk:{0}", 60 * 30)]
    public async Task Execute(Guid jobId)
    {
        var job = await db.ProductBulkJobs.FirstOrDefaultAsync(j => j.Id == jobId);
        if (job is null) return;
        // Dưới khoá Hangfire của job, Running được giao lại là một đợt bị gián đoạn.
        // Không replay vì một số dòng đã commit có thể chưa nằm trong checkpoint tiến độ.
        if (job.Status == "Running")
        {
            job.Status = "Failed";
            job.FinishedAt = DateTimeOffset.UtcNow;
            job.Error = "Đợt xử lý bị gián đoạn; không tự chạy lại. Có thể tối đa 20 sản phẩm đã được lưu nhưng chưa có trong tiến độ. Hãy kiểm tra sản phẩm trước khi tạo đợt mới.";
            await db.SaveChangesAsync();
            return;
        }
        if (job.Status != "Queued") return;
        try
        {
            job.Status = "Running";
            job.StartedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync();
            var ids = JsonSerializer.Deserialize<List<Guid>>(job.ProductIdsJson) ?? [];
            var options = JsonSerializer.Deserialize<BulkJobRequest>(job.OptionsJson) ?? new();
            var rows = new List<BulkRowResult>();
            var actor = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == job.RequestedByUserId);
            EnsureActor(actor, job.TeamId);
            foreach (var batch in ids.Chunk(20))
            {
                foreach (var id in batch)
                {
                    BulkRowResult row;
                    try { row = await ProcessOneAsync(job, id, options); }
                    catch (Exception ex)
                    {
                        logger.LogWarning(ex, "Không xử lý được sản phẩm {ProductId} trong đợt {JobId}", id, jobId);
                        row = new() { ProductId = id, Outcome = "Failed", Message = "Chưa xử lý được sản phẩm. Kiểm tra quyền, dữ liệu và thử lại." };
                    }
                    rows.Add(row);
                    job.Processed++;
                    switch (row.Outcome)
                    {
                        case "Changed": job.Changed++; break;
                        case "Skipped": job.Skipped++; break;
                        case "NeedsManual": job.NeedsManual++; break;
                        default: job.Failed++; break;
                    }
                }
                job.ResultJson = JsonSerializer.Serialize(rows);
                await db.SaveChangesAsync();
            }
            job.Status = "Done";
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Đợt xử lý {JobId} dừng do lỗi hệ thống", jobId);
            job.Status = "Failed";
            job.Error = "Đợt xử lý đã dừng. Kiểm tra người yêu cầu, quyền team hoặc kết nối hệ thống.";
        }
        job.FinishedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync();
    }

    private static void EnsureActor(User? actor, Guid teamId)
    {
        if (actor is null || !actor.IsActive || !AccessRules.CanAccessTeam(actor, teamId))
            throw new InvalidOperationException("Người yêu cầu không còn quyền trong team.");
        AccessRules.EnsureCanOperate(actor);
    }

    private async Task<BulkRowResult> ProcessOneAsync(BulkJobEntity job, Guid id, BulkJobRequest options)
    {
        // Context riêng cô lập lỗi một dòng; cache Taxonomy SaveChanges không lưu nhầm thay đổi dòng khác.
        using var scope = scopes.CreateScope();
        var rowDb = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var actor = await rowDb.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == job.RequestedByUserId);
        EnsureActor(actor, job.TeamId);
        rowDb.RestrictToActor(actor!);
        var product = await rowDb.Products.Include(p => p.Aspects).Include(p => p.Images).FirstOrDefaultAsync(p => p.Id == id && p.TeamId == job.TeamId);
        if (product is null) return new() { ProductId = id, Outcome = "Failed", Message = "Sản phẩm không còn trong team của đợt xử lý." };
        var row = new BulkRowResult { ProductId = id, Sku = product.Sku, Outcome = "Skipped" };
        var enqueue = false;
        var resetImages = false;
        var resetAi = false;
        switch (job.Kind)
        {
            case "SuggestCategory":
                if (!string.IsNullOrWhiteSpace(product.CategoryId)) { row.Message = "Đã có danh mục"; break; }
                var taxonomy = scope.ServiceProvider.GetRequiredService<EbayTaxonomyService>();
                var suggestions = await taxonomy.SuggestCategoriesAsync(actor!, product.MarketplaceId, product.Title, CancellationToken.None);
                // Taxonomy được gọi tuần tự, luôn chừa khoảng cách trước lời gọi kế tiếp.
                await Task.Delay(200);
                var (picked, reason) = CategoryAutoPicker.Pick(suggestions.Suggestions);
                row.Message = reason;
                if (suggestions.Suggestions.Count == 0)
                {
                    row.Outcome = "Failed";
                    row.Message = string.Join(" · ", suggestions.Warnings.Prepend(reason));
                }
                else if (picked is null) row.Outcome = "NeedsManual";
                else
                {
                    product.CategoryId = picked.CategoryId;
                    row.After = $"{picked.CategoryId} · {picked.Path}";
                    row.Outcome = "Changed";
                }
                break;
            case "MapAspects":
                if (string.IsNullOrWhiteSpace(product.CategoryId)) { row.Message = "Chưa có danh mục — chạy Gợi ý danh mục trước"; break; }
                var mapping = await scope.ServiceProvider.GetRequiredService<ProductAspectMappingService>()
                    .MapAsync(actor!, id, new(), CancellationToken.None);
                // Metadata rỗng là chưa biết yêu cầu danh mục, không phải đã đủ thuộc tính.
                // Dùng trạng thái dữ liệu; cảnh báo hợp lệ khác vẫn có thể đi cùng kết quả thành công.
                if (mapping.Aspects.Count == 0)
                {
                    row.Outcome = "Failed";
                    row.Message = string.Join(" · ", mapping.Warnings.Prepend(
                        "Chưa xác định được các thuộc tính bắt buộc vì chưa tải được thông tin danh mục. Hãy thử lại sau.").Distinct());
                    break;
                }
                var count = ProductAspectAutoFill.Apply(product, mapping);
                row.Outcome = count > 0 ? "Changed" : "Skipped";
                row.After = count > 0 ? $"Điền {count} ô" : null;
                var summary = $"Điền {count} ô · còn thiếu bắt buộc: {(mapping.MissingRequired.Count > 0 ? string.Join(", ", mapping.MissingRequired) : "không")}";
                row.Message = string.Join(" · ", mapping.Warnings.Prepend(summary).Distinct());
                break;
            case "Reprocess":
                row.Before = $"Ảnh: {product.ImageProcessingStatus} · AI: {product.AiProcessingStatus}";
                if (options.Target is "images" or "both" && CanReset(product.ImageProcessingStatus, options.Force))
                {
                    resetImages = true;
                    if (options.Force)
                        foreach (var image in product.Images) image.Processing = "Pending";
                    product.ImageProcessingStatus = ProcessingStatus.Pending;
                    product.ImageProcessingError = null;
                    enqueue = true;
                }
                if (options.Target is "ai" or "both" && CanReset(product.AiProcessingStatus, options.Force))
                {
                    resetAi = true;
                    product.AiProcessingStatus = ProcessingStatus.Pending;
                    product.AiProcessingError = null;
                    enqueue = true;
                }
                row.Outcome = enqueue ? "Changed" : "Skipped";
                row.After = enqueue ? $"Ảnh: {product.ImageProcessingStatus} · AI: {product.AiProcessingStatus}" : null;
                row.Message = enqueue ? "Đã đưa vào hàng đợi xử lý; AI chỉ sinh đề xuất." : "Không có bước cần xử lý lại hoặc sản phẩm đang xử lý.";
                break;
            default: throw new InvalidOperationException("Loại đợt xử lý không hợp lệ.");
        }
        if (row.Outcome == "Changed")
        {
            product.UpdatedAt = DateTimeOffset.UtcNow;
            var audit = new AuditLog
            {
                Id = Guid.NewGuid(), ActorUserId = actor!.Id, Action = "product.bulk_" + job.Kind.ToLowerInvariant(),
                EntityType = nameof(Product), EntityId = id.ToString(),
                MetadataJson = JsonSerializer.Serialize(new { jobId = job.Id, row.Outcome, row.Before, row.After, row.Message }), CreatedAt = DateTimeOffset.UtcNow
            };
            rowDb.AuditLogs.Add(audit);
            await rowDb.SaveChangesAsync();
            // Chỉ Reprocess tạo job con; không tạo listing hay gọi Publish tại đây.
            if (enqueue)
            {
                var target = resetImages && resetAi ? "both" : resetImages ? "images" : "ai";
                try
                {
                    scope.ServiceProvider.GetRequiredService<IBackgroundJobClient>().Enqueue<ProductEnrichmentJob>(child => child.Execute(id, target));
                }
                catch (Exception ex)
                {
                    logger.LogWarning(ex, "Chưa tạo được job con cho sản phẩm {ProductId} trong đợt {JobId}", id, job.Id);
                    const string error = "Không đưa được vào hàng đợi xử lý. Có thể thử lại mà không cần bật sinh lại.";
                    // Chỉ sửa bước vừa reset; giữ nguyên bước khác và nội dung đề xuất/duyệt hiện tại.
                    if (resetImages)
                    {
                        product.ImageProcessingStatus = ProcessingStatus.Failed;
                        product.ImageProcessingError = error;
                    }
                    if (resetAi)
                    {
                        product.AiProcessingStatus = ProcessingStatus.Failed;
                        product.AiProcessingError = error;
                    }
                    row.Outcome = "Failed";
                    row.After = $"Ảnh: {product.ImageProcessingStatus} · AI: {product.AiProcessingStatus}";
                    row.Message = error;
                    audit.MetadataJson = JsonSerializer.Serialize(new { jobId = job.Id, row.Outcome, row.Before, row.After, row.Message });
                    await rowDb.SaveChangesAsync();
                }
            }
        }
        return row;
    }

    private static bool CanReset(ProcessingStatus status, bool force) => status == ProcessingStatus.Failed || (force && status != ProcessingStatus.Processing);
}

using EbayManager.Api.Common.Authorization;
using EbayManager.Api.Common.Errors;
using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using EbayManager.Api.Integrations.Ai;
using Hangfire;
using Microsoft.EntityFrameworkCore;

namespace EbayManager.Api.Features.AiStudio;

public record StartAiBatchRequest(IReadOnlyList<Guid>? ProductIds, bool Titles = true, bool Descriptions = true);

public record AiBatchItemDto(Guid ProductId, string Title, string Status, string? Error);

public record AiBatchDto(Guid Id, string Status, int Total, int Done, int Failed, bool Titles, bool Descriptions, DateTimeOffset CreatedAt,
    DateTimeOffset? FinishedAt, IReadOnlyList<AiBatchItemDto> Items);

public record BulkApplyItem(Guid ProductId, string? Title, bool Description);

public record BulkApplyRequest(IReadOnlyList<BulkApplyItem>? Items);

public record BulkApplyError(Guid ProductId, string Message);

public record BulkApplyResult(int Applied, IReadOnlyList<BulkApplyError> Errors);

/// <summary>
/// AI Studio làm hàng loạt: AI viết title + mô tả cho ≤ 50 sản phẩm (chạy nền, 1 sản phẩm / ~2 giây, tính vào hạn mức ngày) — kết quả vẫn chỉ là
/// đề xuất; "Dùng tất cả" chỉ ghi các dòng người dùng giữ lại.
/// </summary>
public class AiStudioBatchService
{
    public const int MaxProducts = 50;

    private readonly AppDbContext _db;
    private readonly AiStudioService _studio;
    private readonly IAiTextTargets _targets;
    private readonly IAiKeyStore _keys;
    private readonly IConfiguration _configuration;
    private readonly IBackgroundJobClient _jobs;
    private readonly TimeProvider _time;

    public AiStudioBatchService(AppDbContext db, AiStudioService studio, IAiTextTargets targets, IAiKeyStore keys, IConfiguration configuration,
        IBackgroundJobClient jobs, TimeProvider time)
    {
        _db = db;
        _studio = studio;
        _targets = targets;
        _keys = keys;
        _configuration = configuration;
        _jobs = jobs;
        _time = time;
    }

    public async Task<AiBatchDto> StartAsync(User actor, StartAiBatchRequest request, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanOperate(actor);
        var ids = (request.ProductIds ?? []).Distinct().ToList();
        if (ids.Count == 0) throw new AppException(400, "Chưa chọn sản phẩm nào.", "validation_error");
        if (ids.Count > MaxProducts) throw new AppException(400, $"Mỗi lô tối đa {MaxProducts} sản phẩm.", "validation_error");
        if (!request.Titles && !request.Descriptions) throw new AppException(400, "Chọn viết title, mô tả hoặc cả hai.", "validation_error");

        var visible = await Visible(actor).Where(p => ids.Contains(p.Id) && p.Channel == CatalogChannel.Dropship).Select(p => p.Id).ToListAsync(cancellationToken);
        if (visible.Count != ids.Count) throw new AppException(404, "Có sản phẩm không tìm thấy hoặc không thuộc team.", "not_found");

        var settings = await _db.GetAiStudioSettingsAsync(_configuration, cancellationToken, _keys);
        if (await _targets.ResolveAsync(cancellationToken) is null)
        {
            throw new AppException(400, $"Chưa có khóa {AiProviders.Label(settings.TextProvider)} — quản trị dán khóa ở AI Studio → Cài đặt AI.", "ai_not_configured");
        }

        var today = DateOnly.FromDateTime(_time.GetUtcNow().UtcDateTime);
        var left = settings.DailyTextLimit - (settings.TextCallsDate == today ? settings.TextCallsToday : 0);
        var needed = ids.Count * ((request.Titles ? 1 : 0) + (request.Descriptions ? 1 : 0));
        if (needed > left)
        {
            throw new AppException(429, $"Lô cần {needed} lệnh AI nhưng hôm nay chỉ còn {Math.Max(0, left)} — chọn ít sản phẩm hơn hoặc tăng hạn mức trong Cài đặt AI.", "ai_daily_limit");
        }

        var now = _time.GetUtcNow();
        var batch = new AiStudioBatch
        {
            Id = Guid.NewGuid(),
            CreatedByUserId = actor.Id,
            Titles = request.Titles,
            Descriptions = request.Descriptions,
            Total = ids.Count,
            CreatedAt = now,
            Items = ids.Select((id, index) => new AiStudioBatchItem { Id = Guid.NewGuid(), ProductId = id, Position = index }).ToList()
        };
        _db.AiStudioBatches.Add(batch);
        await _db.SaveChangesAsync(cancellationToken);
        _jobs.Enqueue<AiStudioBatchJob>(job => job.Execute(batch.Id, CancellationToken.None));
        return await ToDtoAsync(batch, cancellationToken);
    }

    /// <summary>Lô gần nhất của người dùng (để mở lại trang vẫn thấy tiến độ).</summary>
    public async Task<AiBatchDto?> LatestAsync(User actor, CancellationToken cancellationToken)
    {
        var batch = await VisibleBatches(actor).AsNoTracking().Include(b => b.Items)
            .OrderByDescending(b => b.CreatedAt).FirstOrDefaultAsync(cancellationToken);
        return batch is null ? null : await ToDtoAsync(batch, cancellationToken);
    }

    public async Task<AiBatchDto> GetAsync(User actor, Guid id, CancellationToken cancellationToken) =>
        await ToDtoAsync(await OwnAsync(actor, id, tracked: false, cancellationToken), cancellationToken);

    public async Task<AiBatchDto> CancelAsync(User actor, Guid id, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanOperate(actor);
        var batch = await OwnAsync(actor, id, tracked: true, cancellationToken);
        if (batch.Status is "Queued" or "Running")
        {
            batch.Status = "Canceled";
            batch.FinishedAt = _time.GetUtcNow();
            await _db.SaveChangesAsync(cancellationToken);
        }

        return await ToDtoAsync(batch, cancellationToken);
    }

    /// <summary>"Dùng tất cả đã chọn": ghi title (người dùng đã xem / sửa) và / hoặc mô tả nháp AI của từng sản phẩm; lỗi dòng nào báo dòng đó.</summary>
    public async Task<BulkApplyResult> ApplyAsync(User actor, BulkApplyRequest request, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanOperate(actor);
        var items = (request.Items ?? []).GroupBy(i => i.ProductId).Select(g => g.Last()).ToList();
        if (items.Count == 0) throw new AppException(400, "Chưa chọn sản phẩm nào.", "validation_error");
        if (items.Count > MaxProducts) throw new AppException(400, $"Mỗi lần tối đa {MaxProducts} sản phẩm.", "validation_error");

        var applied = 0;
        var errors = new List<BulkApplyError>();
        foreach (var item in items)
        {
            try
            {
                AiDescriptionInput? description = null;
                if (item.Description)
                {
                    var draft = (await _studio.GetAsync(actor, item.ProductId, cancellationToken)).DescriptionDraft
                        ?? throw new AppException(400, "Chưa có mô tả AI để dùng.", "validation_error");
                    description = new AiDescriptionInput(draft.Intro, draft.Features, draft.Package);
                }

                if (string.IsNullOrWhiteSpace(item.Title) && description is null) continue;
                await _studio.ApplyAsync(actor, item.ProductId, new AiStudioApplyRequest(string.IsNullOrWhiteSpace(item.Title) ? null : item.Title, description), cancellationToken);
                applied++;
            }
            catch (AppException ex)
            {
                _db.ChangeTracker.Clear();
                var details = ex.FieldErrors is { Count: > 0 } fields ? " " + string.Join(" ", fields.SelectMany(f => f.Value)) : string.Empty;
                errors.Add(new BulkApplyError(item.ProductId, ex.Message + details));
            }
        }

        return new BulkApplyResult(applied, errors);
    }

    private async Task<AiStudioBatch> OwnAsync(User actor, Guid id, bool tracked, CancellationToken cancellationToken)
    {
        var query = VisibleBatches(actor).Include(b => b.Items).AsQueryable();
        if (!tracked) query = query.AsNoTracking();
        return await query.FirstOrDefaultAsync(b => b.Id == id, cancellationToken)
            ?? throw new AppException(404, "Không tìm thấy lô.", "not_found");
    }

    private IQueryable<AiStudioBatch> VisibleBatches(User actor) =>
        _db.AiStudioBatches.Where(b => actor.Role == UserRole.SystemAdmin || b.CreatedByUserId == actor.Id ||
            (actor.Role == UserRole.TeamAdmin || actor.Role == UserRole.Accountant) && actor.TeamId != null && _db.Users.Any(u => u.Id == b.CreatedByUserId && u.TeamId == actor.TeamId));

    private IQueryable<Product> Visible(User actor)
    {
        var query = _db.Products.AsQueryable();
        if (actor.Role == UserRole.SystemAdmin) return query;
        return actor.TeamId is null ? query.Where(_ => false) : query.Where(p => p.TeamId == actor.TeamId);
    }

    private async Task<AiBatchDto> ToDtoAsync(AiStudioBatch batch, CancellationToken cancellationToken)
    {
        var ids = batch.Items.Select(i => i.ProductId).ToList();
        var titles = await _db.Products.AsNoTracking().Where(p => ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.Title, cancellationToken);
        return new AiBatchDto(batch.Id, batch.Status, batch.Total, batch.Done, batch.Failed, batch.Titles, batch.Descriptions, batch.CreatedAt, batch.FinishedAt,
            batch.Items.OrderBy(i => i.Position).Select(i => new AiBatchItemDto(i.ProductId, titles.GetValueOrDefault(i.ProductId, ""), i.Status, i.Error)).ToList());
    }
}

/// <summary>Hangfire: chạy một lô AI Studio — tuần tự, ~2 giây giữa hai sản phẩm; hết hạn mức / chưa có khóa thì dừng, phần còn lại báo lý do.</summary>
public class AiStudioBatchJob
{
    public static readonly TimeSpan Pace = TimeSpan.FromSeconds(2);

    private readonly AppDbContext _db;
    private readonly AiStudioService _studio;
    private readonly ILogger<AiStudioBatchJob> _logger;
    private readonly TimeProvider _time;

    public AiStudioBatchJob(AppDbContext db, AiStudioService studio, ILogger<AiStudioBatchJob> logger, TimeProvider time)
    {
        _db = db;
        _studio = studio;
        _logger = logger;
        _time = time;
    }

    /// <summary>Chạy trong job (test gọi thẳng với pace = 0).</summary>
    public TimeSpan Delay { get; set; } = Pace;

    [AutomaticRetry(Attempts = 0)]
    public async Task Execute(Guid batchId, CancellationToken cancellationToken)
    {
        var batch = await _db.AiStudioBatches.Include(b => b.Items).FirstOrDefaultAsync(b => b.Id == batchId, cancellationToken);
        if (batch is null || batch.Status is "Done" or "Canceled") return;
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == batch.CreatedByUserId && u.IsActive, cancellationToken);
        if (user is not null) _db.RestrictToActor(user);
        batch.Status = "Running";
        await _db.SaveChangesAsync(cancellationToken);

        string? stopReason = user is null ? "Người tạo lô không còn hoạt động." : null;
        var first = true;
        foreach (var item in batch.Items.Where(i => i.Status == "Queued").OrderBy(i => i.Position).ToList())
        {
            if (stopReason is null && await _db.AiStudioBatches.AsNoTracking().AnyAsync(b => b.Id == batchId && b.Status == "Canceled", cancellationToken))
            {
                stopReason = "Đã hủy lô.";
            }

            if (stopReason is not null)
            {
                Finish(batch, item, stopReason);
                continue;
            }

            if (!first && Delay > TimeSpan.Zero) await Task.Delay(Delay, cancellationToken);
            first = false;
            try
            {
                if (batch.Titles) await _studio.SuggestTitlesAsync(user!, item.ProductId, cancellationToken);
                if (batch.Descriptions) await _studio.SuggestDescriptionAsync(user!, item.ProductId, cancellationToken);
                item.Status = "Done";
                item.FinishedAt = _time.GetUtcNow();
                batch.Done++;
            }
            catch (AppException ex) when (ex.ErrorCode is "ai_daily_limit" or "ai_not_configured")
            {
                stopReason = ex.Message;
                Finish(batch, item, ex.Message);
            }
            catch (AppException ex)
            {
                _logger.LogInformation("Lô AI Studio {BatchId}: sản phẩm {ProductId} lỗi {Code}", batchId, item.ProductId, ex.ErrorCode);
                Finish(batch, item, ex.Message);
            }

            await _db.SaveChangesAsync(cancellationToken);
        }

        var latest = await _db.AiStudioBatches.AsNoTracking().Where(b => b.Id == batchId).Select(b => b.Status).FirstAsync(cancellationToken);
        batch.Status = latest == "Canceled" ? "Canceled" : "Done";
        batch.FinishedAt ??= _time.GetUtcNow();
        await _db.SaveChangesAsync(cancellationToken);
    }

    private void Finish(AiStudioBatch batch, AiStudioBatchItem item, string error)
    {
        item.Status = "Failed";
        item.Error = error.Length <= 500 ? error : error[..500];
        item.FinishedAt = _time.GetUtcNow();
        batch.Failed++;
    }
}

using System.Text.RegularExpressions;
using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using Microsoft.EntityFrameworkCore;

namespace EbayManager.Api.Features.Trending.Research;

public record KeywordCandidate(string Raw, string? Detail = null, string? Reason = null, int Priority = 0);

public record SellerCandidate(string Raw, string? Detail = null, string? Reason = null, int Priority = 0);

/// <summary>Ai/cái gì thêm: người (UserId), agent (ApiKeyId + tên), hay máy (cả hai null).</summary>
public record ResearchAddContext(
    DateTimeOffset Now,
    Guid? UserId = null,
    Guid? ApiKeyId = null,
    string? AgentName = null,
    ResearchStatus Status = ResearchStatus.Active,
    bool BumpExisting = false);

public record ResearchAddResult(int Added, int Existing, int Invalid, int Bumped, IReadOnlyList<Guid> Ids);

/// <summary>Thêm keyword / seller vào kho: chuẩn hóa, bỏ trùng, không đè keyword người đã Bỏ (trừ khi người thêm lại tay).</summary>
public partial class ResearchCatalog
{
    private readonly AppDbContext _db;

    public ResearchCatalog(AppDbContext db) => _db = db;

    public static string? NormalizeSeller(string? raw)
    {
        var name = raw?.Trim().TrimStart('@').ToLowerInvariant();
        return name is not null && SellerName().IsMatch(name) ? name : null;
    }

    public async Task<ResearchAddResult> AddKeywordsAsync(
        IEnumerable<KeywordCandidate> candidates, ResearchKeywordSource source, ResearchAddContext context, CancellationToken cancellationToken)
    {
        var invalid = 0;
        var batch = new Dictionary<string, KeywordCandidate>(StringComparer.Ordinal);
        foreach (var candidate in candidates)
        {
            var keyword = KeywordText.Normalize(candidate.Raw);
            if (keyword is null) invalid++;
            else batch.TryAdd(keyword, candidate);
        }

        if (batch.Count == 0) return new ResearchAddResult(0, 0, invalid, 0, []);

        for (var attempt = 0; ; attempt++)
        {
            try
            {
                return await AddKeywordBatchAsync(batch, source, context, invalid, cancellationToken);
            }
            catch (DbUpdateException) when (attempt == 0)
            {
                // Lệnh khác vừa thêm cùng keyword (khóa duy nhất) → bỏ phần dở, đọc lại và thử một lần nữa.
                foreach (var entry in _db.ChangeTracker.Entries<ResearchKeyword>().Where(e => e.State == EntityState.Added).ToList())
                {
                    entry.State = EntityState.Detached;
                }
            }
        }
    }

    private async Task<ResearchAddResult> AddKeywordBatchAsync(
        Dictionary<string, KeywordCandidate> batch, ResearchKeywordSource source, ResearchAddContext context, int invalid, CancellationToken cancellationToken)
    {
        var keys = batch.Keys.ToList();
        var existing = await _db.ResearchKeywords.Where(x => keys.Contains(x.Keyword)).ToDictionaryAsync(x => x.Keyword, StringComparer.Ordinal, cancellationToken);
        int added = 0, bumped = 0;
        var ids = new List<Guid>(batch.Count);
        foreach (var (keyword, candidate) in batch)
        {
            if (existing.TryGetValue(keyword, out var row))
            {
                ids.Add(row.Id);
                if (row.Status == ResearchStatus.Rejected && source == ResearchKeywordSource.Manual)
                {
                    row.Status = ResearchStatus.Active; // người thêm lại tay = muốn quét lại
                    row.NextRunAt = context.Now;
                    bumped++;
                }
                else if (row.Status == ResearchStatus.Active)
                {
                    row.Priority = Math.Max(row.Priority, candidate.Priority);
                    var stale = row.LastRunAt is null || row.LastRunAt < context.Now.AddDays(-1);
                    if ((context.BumpExisting || source == ResearchKeywordSource.Manual) && stale && row.NextRunAt > context.Now)
                    {
                        row.NextRunAt = context.Now;
                        bumped++;
                    }
                }

                continue;
            }

            row = new ResearchKeyword
            {
                Id = Guid.NewGuid(),
                Keyword = keyword,
                Source = source,
                SourceDetail = TrendingMapper.Trim(candidate.Detail, 200),
                Reason = TrendingMapper.Trim(candidate.Reason, 1000),
                Status = context.Status,
                Priority = candidate.Priority,
                NextRunAt = context.Now,
                CreatedAt = context.Now,
                CreatedByUserId = context.UserId,
                CreatedByApiKeyId = context.ApiKeyId,
                CreatedByAgent = TrendingMapper.Trim(context.AgentName, 100)
            };
            _db.ResearchKeywords.Add(row);
            ids.Add(row.Id);
            added++;
        }

        await _db.SaveChangesAsync(cancellationToken);
        return new ResearchAddResult(added, batch.Count - added, invalid, bumped, ids);
    }

    public async Task<ResearchAddResult> AddSellersAsync(
        IEnumerable<SellerCandidate> candidates, ResearchSellerSource source, ResearchAddContext context, CancellationToken cancellationToken)
    {
        var invalid = 0;
        var batch = new Dictionary<string, SellerCandidate>(StringComparer.Ordinal);
        foreach (var candidate in candidates)
        {
            var name = NormalizeSeller(candidate.Raw);
            if (name is null) invalid++;
            else batch.TryAdd(name, candidate);
        }

        if (batch.Count == 0) return new ResearchAddResult(0, 0, invalid, 0, []);
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                var names = batch.Keys.ToList();
                var existing = await _db.ResearchSellers.Where(x => names.Contains(x.SellerName)).ToDictionaryAsync(x => x.SellerName, StringComparer.Ordinal, cancellationToken);
                int added = 0, bumped = 0;
                var ids = new List<Guid>();
                foreach (var (name, candidate) in batch)
                {
                    if (existing.TryGetValue(name, out var row))
                    {
                        ids.Add(row.Id);
                        if (row.Status == ResearchStatus.Rejected && source == ResearchSellerSource.Manual)
                        {
                            row.Status = ResearchStatus.Active;
                            row.NextRunAt = context.Now;
                            bumped++;
                        }
                        else if (row.Status == ResearchStatus.Active)
                        {
                            row.Priority = Math.Max(row.Priority, candidate.Priority);
                        }

                        continue;
                    }

                    row = new ResearchSeller
                    {
                        Id = Guid.NewGuid(),
                        SellerName = name,
                        Source = source,
                        SourceDetail = TrendingMapper.Trim(candidate.Detail, 200),
                        Reason = TrendingMapper.Trim(candidate.Reason, 1000),
                        Status = context.Status,
                        Priority = candidate.Priority,
                        NextRunAt = context.Now,
                        CreatedAt = context.Now,
                        CreatedByUserId = context.UserId,
                        CreatedByApiKeyId = context.ApiKeyId,
                        CreatedByAgent = TrendingMapper.Trim(context.AgentName, 100)
                    };
                    _db.ResearchSellers.Add(row);
                    ids.Add(row.Id);
                    added++;
                }

                await _db.SaveChangesAsync(cancellationToken);
                return new ResearchAddResult(added, batch.Count - added, invalid, bumped, ids);
            }
            catch (DbUpdateException) when (attempt == 0)
            {
                foreach (var entry in _db.ChangeTracker.Entries<ResearchSeller>().Where(e => e.State == EntityState.Added).ToList())
                {
                    entry.State = EntityState.Detached;
                }
            }
        }
    }

    /// <summary>Số keyword nguồn <paramref name="source"/> đã thêm từ đầu ngày UTC — để giữ trần tự mở rộng.</summary>
    public Task<int> CountAddedTodayAsync(ResearchKeywordSource source, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var dayStart = new DateTimeOffset(now.UtcDateTime.Date, TimeSpan.Zero);
        return _db.ResearchKeywords.CountAsync(x => x.Source == source && x.CreatedAt >= dayStart, cancellationToken);
    }

    public Task<int> CountSellersAddedTodayAsync(ResearchSellerSource source, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var dayStart = new DateTimeOffset(now.UtcDateTime.Date, TimeSpan.Zero);
        return _db.ResearchSellers.CountAsync(x => x.Source == source && x.CreatedAt >= dayStart, cancellationToken);
    }

    // Tên shop eBay: chữ/số và . _ - * (2–64 ký tự).
    [GeneratedRegex(@"^[a-z0-9][a-z0-9._\-*]{1,63}$")]
    private static partial Regex SellerName();
}

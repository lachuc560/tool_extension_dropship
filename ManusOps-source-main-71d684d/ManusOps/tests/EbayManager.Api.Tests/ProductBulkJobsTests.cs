using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.EntityFrameworkCore;
using System.Net.Http.Json;
using System.Text.Json;
namespace EbayManager.Api.Tests;

public class ProductBulkJobsTests : IClassFixture<CustomWebAppFactory>
{
    private readonly CustomWebAppFactory _factory;
    public ProductBulkJobsTests(CustomWebAppFactory factory) => _factory = factory;
    [Fact]
    public async Task Queue_validates_limits_and_returns_job_contract()
    {
        var (client, _, id, _) = await TestAuth.SeedListingContextAsync(_factory);
        var tooMany = await client.PostAsJsonAsync("/api/products/bulk/map-aspects", new { productIds = Enumerable.Range(0,501).Select(_ => Guid.NewGuid()) });
        Assert.Equal(HttpStatusCode.BadRequest, tooMany.StatusCode);
        var response = await client.PostAsJsonAsync("/api/products/bulk/map-aspects", new { productIds = new[] { id } });
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        var queued = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Queued", queued.GetProperty("status").GetString());
        var job = await client.GetFromJsonAsync<JsonElement>("/api/products/bulk/jobs/" + queued.GetProperty("jobId").GetString());
        Assert.Equal(1, job.GetProperty("total").GetInt32());
    }
}

public class ProductBulkExecutionTests
{
    [Theory]
    [InlineData("leaf", "one")]
    [InlineData("parent,leaf", null)]
    [InlineData("leaf,leaf", "one")]
    [InlineData("", null)]
    public void Picker_only_chooses_first_leaf(string flags, string? expected)
    {
        var list = flags.Length == 0 ? [] : flags.Split(',').Select((v, i) => new EbayManager.Api.Integrations.Ebay.EbayCategorySuggestion { CategoryId = i == 0 ? "one" : "two", Leaf = v == "leaf", Path = "Path" }).ToList();
        var (picked, _) = EbayManager.Api.Features.Products.CategoryAutoPicker.Pick(list);
        Assert.Equal(expected, picked?.CategoryId);
    }

    [Fact]
    public async Task Suggest_and_map_preserve_user_aspects_and_review_state()
    {
        await using var factory = new CustomWebAppFactory();
        await factory.InitializeAsync();
        var (client, team, first, _) = await TestAuth.SeedListingContextAsync(factory);
        var second = Guid.NewGuid(); var third = Guid.NewGuid();
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<EbayManager.Api.Data.AppDbContext>();
            var p = db.Products.Single(x => x.Id == first); p.CategoryId = "1234";
            db.Products.Add(new() { Id = second, TeamId = team, Sku = "BULK-LEAF", Title = "bulk-one-leaf" });
            db.Products.Add(new() { Id = third, TeamId = team, Sku = "BULK-PARENT", Title = "bulk-parent-first" });
            await db.SaveChangesAsync();
        }
        var queued = await Queue(client, "suggest-category", new { productIds = new[] { first, second, third } });
        var result = await Run(factory, client, queued);
        Assert.Equal(3, result.GetProperty("processed").GetInt32());
        Assert.Equal(1, result.GetProperty("changed").GetInt32());
        Assert.Equal(1, result.GetProperty("skipped").GetInt32());
        Assert.Equal(1, result.GetProperty("needsManual").GetInt32());
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<EbayManager.Api.Data.AppDbContext>();
            Assert.Null(db.Products.Single(x => x.Id == third).CategoryId);
        }
        var calls = factory.FakeAi.AspectCalls;
        DateTimeOffset reviewed = DateTimeOffset.UtcNow.AddDays(-1);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<EbayManager.Api.Data.AppDbContext>();
            var source = new EbayManager.Api.Entities.SourceProduct { Id = Guid.NewGuid(), TeamId = team, ItemSpecificsJson = "{\"Brand\":\"Y\",\"Type\":\"Widget\",\"Color\":\"Blue\"}" };
            db.SourceProducts.Add(source);
            var p = db.Products.Single(x => x.Id == first); p.SourceProductId = source.Id; p.ContentReviewedAt = reviewed;
            var aspects = db.ProductAspects.Where(a => a.ProductId == first).ToList();
            aspects.Single(a => a.Name == "Brand").Value = "X";
            aspects.Single(a => a.Name == "Type").Value = "";
            await db.SaveChangesAsync();
        }
        var mapped = await Run(factory, client, await Queue(client, "map-aspects", new { productIds = new[] { first, third } }));
        Assert.Equal(1, mapped.GetProperty("changed").GetInt32());
        Assert.Equal(1, mapped.GetProperty("skipped").GetInt32());
        Assert.Equal(calls, factory.FakeAi.AspectCalls);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<EbayManager.Api.Data.AppDbContext>();
            Assert.Equal("X", db.ProductAspects.Single(a => a.ProductId == first && a.Name == "Brand").Value);
            Assert.Equal("map", db.ProductAspects.Single(a => a.ProductId == first && a.Name == "Type").Source);
            Assert.Equal("Blue", db.ProductAspects.Single(a => a.ProductId == first && a.Name == "Color").Value);
            var p = db.Products.Single(x => x.Id == first);
            Assert.True(p.HasUserEdits); Assert.Equal(reviewed, p.ContentReviewedAt);
            Assert.Empty(db.Listings);
        }
    }

    [Fact]
    public async Task Batches_record_45_rows_and_duplicate_execution_is_noop()
    {
        await using var factory = new CustomWebAppFactory(); await factory.InitializeAsync();
        var (client, team, _, _) = await TestAuth.SeedListingContextAsync(factory);
        var ids = Enumerable.Range(0,45).Select(_ => Guid.NewGuid()).ToList();
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<EbayManager.Api.Data.AppDbContext>();
            db.Products.AddRange(ids.Select(id => new EbayManager.Api.Entities.Product { Id = id, TeamId = team, Sku = id.ToString(), Title = "Missing category" }));
            await db.SaveChangesAsync();
        }
        var job = await Queue(client, "map-aspects", new { productIds = ids });
        var result = await Run(factory, client, job);
        Assert.Equal("Done", result.GetProperty("status").GetString());
        Assert.Equal(45, result.GetProperty("processed").GetInt32());
        Assert.Equal(45, result.GetProperty("items").GetArrayLength());
        Assert.Equal(45, (await Run(factory, client, job)).GetProperty("processed").GetInt32());
    }

    [Fact]
    public async Task Three_active_jobs_block_fourth_and_revoked_actor_cannot_execute()
    {
        await using var factory = new CustomWebAppFactory(); await factory.InitializeAsync();
        var (client, _, id, _) = await TestAuth.SeedListingContextAsync(factory);
        var first = await Queue(client, "map-aspects", new { productIds = new[] { id } });
        await Queue(client, "map-aspects", new { productIds = new[] { id } });
        await Queue(client, "map-aspects", new { productIds = new[] { id } });
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync("/api/products/bulk/map-aspects", new { productIds = new[] { id } })).StatusCode);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<EbayManager.Api.Data.AppDbContext>();
            db.Users.Single(u => u.Email == CustomWebAppFactory.AdminEmail).IsActive = false;
            await db.SaveChangesAsync();
            await scope.ServiceProvider.GetRequiredService<EbayManager.Api.Features.Products.ProductBulkJob>().Execute(first);
        }
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<EbayManager.Api.Data.AppDbContext>();
            Assert.Equal("Failed", db.ProductBulkJobs.Single(j => j.Id == first).Status);
        }
    }


    [Fact]
    public async Task Foreign_team_cannot_read_or_queue_products_and_changed_ownership_is_checked_at_execution()
    {
        await using var factory = new CustomWebAppFactory(); await factory.InitializeAsync();
        var (client, team, id, _) = await TestAuth.SeedListingContextAsync(factory);
        var job = await Queue(client, "map-aspects", new { productIds = new[] { id } });
        using (var scope = factory.Services.CreateScope())
        {
            var bulk = scope.ServiceProvider.GetRequiredService<EbayManager.Api.Features.Products.ProductBulkService>();
            var outsider = new EbayManager.Api.Entities.User { Id = Guid.NewGuid(), TeamId = Guid.NewGuid(), Role = EbayManager.Api.Entities.UserRole.Employee };
            var hidden = await Assert.ThrowsAsync<EbayManager.Api.Common.Errors.AppException>(() => bulk.GetJobAsync(outsider, job, default));
            Assert.Equal(404, hidden.StatusCode);
            Assert.Empty(await bulk.RecentJobsAsync(outsider, 10, default));
            var denied = await Assert.ThrowsAsync<EbayManager.Api.Common.Errors.AppException>(() => bulk.QueueAsync(outsider, "MapAspects", new() { ProductIds = [id] }, default));
            Assert.Equal(404, denied.StatusCode);
            var db = scope.ServiceProvider.GetRequiredService<EbayManager.Api.Data.AppDbContext>();
            db.Products.Single(p => p.Id == id).TeamId = Guid.NewGuid();
            await db.SaveChangesAsync();
        }
        var result = await Run(factory, client, job);
        Assert.Equal(1, result.GetProperty("failed").GetInt32());
        Assert.Equal(0, result.GetProperty("changed").GetInt32());
    }


    [Fact]
    public async Task Pure_aspect_helper_persists_new_rows_with_ordinary_SaveChanges_for_F2_callers()
    {
        await using var factory = new CustomWebAppFactory(); await factory.InitializeAsync();
        var (_, _, id, _) = await TestAuth.SeedListingContextAsync(factory);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<EbayManager.Api.Data.AppDbContext>();
            var product = await db.Products.Include(p => p.Aspects).SingleAsync(p => p.Id == id);
            var mapped = new EbayManager.Api.Features.Products.ProductAspectMappingDto { Mapped = [
                new("Color", "Blue", "Color", 1), new("Size", "Large", "Size", 1)] };
            Assert.Equal(2, EbayManager.Api.Features.Products.ProductAspectAutoFill.Apply(product, mapped));
            await db.SaveChangesAsync();
            Assert.Equal(0, EbayManager.Api.Features.Products.ProductAspectAutoFill.Apply(product, mapped));
        }
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<EbayManager.Api.Data.AppDbContext>();
            var added = await db.ProductAspects.Where(a => a.ProductId == id && a.Source == "map").ToListAsync();
            Assert.Collection(added, _ => { }, _ => { }); Assert.All(added, a => Assert.NotEqual(Guid.Empty, a.Id));
        }
    }

    internal static async Task<Guid> Queue(HttpClient client, string kind, object body)
    {
        var response = await client.PostAsJsonAsync("/api/products/bulk/" + kind, body);
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("jobId").GetGuid();
    }
    internal static async Task<JsonElement> Run(CustomWebAppFactory factory, HttpClient client, Guid id)
    {
        using var scope = factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<EbayManager.Api.Features.Products.ProductBulkJob>().Execute(id);
        return await client.GetFromJsonAsync<JsonElement>("/api/products/bulk/jobs/" + id);
    }
}

public class ProductBulkTargetTests
{
    [Theory]
    [InlineData("images")]
    [InlineData("ai")]
    public async Task Reprocess_child_honors_target_when_both_steps_failed(string target)
    {
        await using var factory = new RecordingBulkFactory(); await factory.InitializeAsync();
        var (client, _, id, _) = await TestAuth.SeedListingContextAsync(factory);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<EbayManager.Api.Data.AppDbContext>();
            var p = db.Products.Single(p => p.Id == id);
            p.ImageProcessingStatus = p.AiProcessingStatus = EbayManager.Api.Entities.ProcessingStatus.Failed;
            await db.SaveChangesAsync();
        }
        var job = await ProductBulkExecutionTests.Queue(client, "reprocess", new { productIds = new[] { id }, target });
        await ProductBulkExecutionTests.Run(factory, client, job);
        var child = Assert.Single(factory.Jobs.Created, j => j.Type == typeof(EbayManager.Api.Features.Products.ProductEnrichmentJob));
        using (var scope = factory.Services.CreateScope())
            await (Task)child.Method.Invoke(scope.ServiceProvider.GetRequiredService<EbayManager.Api.Features.Products.ProductEnrichmentJob>(), child.Args.ToArray())!;
        if (target == "images") { Assert.NotEmpty(factory.FakeImages.Downloaded); Assert.Equal(0, factory.FakeAi.AspectCalls); }
        else { Assert.Empty(factory.FakeImages.Downloaded); Assert.Equal(1, factory.FakeAi.AspectCalls); }
    }

    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 2)]
    public async Task Reprocess_resets_only_eligible_products_and_force_rehosts_ready_images(bool force, int expected)
    {
        await using var factory = new RecordingBulkFactory(); await factory.InitializeAsync();
        var (client, team, first, _) = await TestAuth.SeedListingContextAsync(factory);
        var ready = Guid.NewGuid();
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<EbayManager.Api.Data.AppDbContext>();
            db.Products.Single(p => p.Id == first).ImageProcessingStatus = EbayManager.Api.Entities.ProcessingStatus.Failed;
            var p = new EbayManager.Api.Entities.Product { Id = ready, TeamId = team, Sku = "READY", Title = "Ready", ImageProcessingStatus = EbayManager.Api.Entities.ProcessingStatus.Ready, AiProcessingStatus = EbayManager.Api.Entities.ProcessingStatus.Ready };
            p.Images.Add(new() { Id = Guid.NewGuid(), ProductId = ready, Url = "https://imagedelivery.net/test/old/public", OriginalUrl = "https://example.com/original.jpg", Processing = "Cloudflare" });
            db.Products.Add(p); await db.SaveChangesAsync();
        }
        var job = await ProductBulkExecutionTests.Queue(client, "reprocess", new { productIds = new[] { first, ready }, target = "images", force });
        var result = await ProductBulkExecutionTests.Run(factory, client, job);
        Assert.Equal(expected, result.GetProperty("changed").GetInt32());
        var children = factory.Jobs.Created.Where(j => j.Type == typeof(EbayManager.Api.Features.Products.ProductEnrichmentJob)).ToList();
        Assert.Equal(expected, children.Count);
        if (force)
        {
            var child = children.Single(j => (Guid)j.Args[0] == ready);
            using var scope = factory.Services.CreateScope();
            await (Task)child.Method.Invoke(scope.ServiceProvider.GetRequiredService<EbayManager.Api.Features.Products.ProductEnrichmentJob>(), child.Args.ToArray())!;
            Assert.Contains("https://example.com/original.jpg", factory.FakeImages.Downloaded);
        }
    }
}

internal class RecordingBulkFactory : CustomWebAppFactory
{
    public RecordingJobs Jobs { get; } = new();
    protected override void ConfigureWebHost(Microsoft.AspNetCore.Hosting.IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        Microsoft.AspNetCore.TestHost.WebHostBuilderExtensions.ConfigureTestServices(builder, services => services.AddSingleton<Hangfire.IBackgroundJobClient>(Jobs));
    }
}
internal class RecordingJobs : Hangfire.IBackgroundJobClient
{
    public List<Hangfire.Common.Job> Created { get; } = [];
    public bool FailEnrichmentCreate { get; set; }
    public string Create(Hangfire.Common.Job job, Hangfire.States.IState state)
    {
        if (FailEnrichmentCreate && job.Type == typeof(EbayManager.Api.Features.Products.ProductEnrichmentJob))
            throw new InvalidOperationException("fake Hangfire storage Create failure");
        Created.Add(job); return Guid.NewGuid().ToString();
    }
    public bool ChangeState(string jobId, Hangfire.States.IState state, string? expectedState) => true;
}

public class ProductBulkRecoveryTests
{
    [Theory]
    [InlineData("images", false)]
    [InlineData("ai", false)]
    [InlineData("both", true)]
    public async Task Failed_child_enqueue_leaves_retryable_steps_and_failure_audit_then_no_force_retry_succeeds(string target, bool force)
    {
        await using var factory = new RecordingBulkFactory(); await factory.InitializeAsync();
        var (client, _, id, _) = await TestAuth.SeedListingContextAsync(factory);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<EbayManager.Api.Data.AppDbContext>();
            var product = db.Products.Single(p => p.Id == id);
            product.ImageProcessingStatus = product.AiProcessingStatus = force ? EbayManager.Api.Entities.ProcessingStatus.Ready : EbayManager.Api.Entities.ProcessingStatus.Failed;
            product.ImageProcessingError = "original image error";
            product.AiProcessingError = "original ai error";
            await db.SaveChangesAsync();
        }
        factory.Jobs.FailEnrichmentCreate = true;
        var failedJob = await ProductBulkExecutionTests.Queue(client, "reprocess", new { productIds = new[] { id }, target, force });
        var failed = await ProductBulkExecutionTests.Run(factory, client, failedJob);
        Assert.Equal(1, failed.GetProperty("failed").GetInt32());
        Assert.Equal(0, failed.GetProperty("changed").GetInt32());
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<EbayManager.Api.Data.AppDbContext>();
            var product = db.Products.Single(p => p.Id == id);
            Assert.Equal(EbayManager.Api.Entities.ProcessingStatus.Failed, product.ImageProcessingStatus);
            Assert.Equal(EbayManager.Api.Entities.ProcessingStatus.Failed, product.AiProcessingStatus);
            if (target != "ai") Assert.Contains("hàng đợi", product.ImageProcessingError);
            else Assert.Equal("original image error", product.ImageProcessingError);
            if (target != "images") Assert.Contains("hàng đợi", product.AiProcessingError);
            else Assert.Equal("original ai error", product.AiProcessingError);
            var audit = Assert.Single(db.AuditLogs.Where(a => a.Action == "product.bulk_reprocess").ToList());
            using var metadata = JsonDocument.Parse(audit.MetadataJson!);
            Assert.Equal("Failed", metadata.RootElement.GetProperty("Outcome").GetString());
            Assert.DoesNotContain("Đã đưa vào hàng đợi", audit.MetadataJson);
        }
        factory.Jobs.FailEnrichmentCreate = false;
        var retry = await ProductBulkExecutionTests.Queue(client, "reprocess", new { productIds = new[] { id }, target, force = false });
        var result = await ProductBulkExecutionTests.Run(factory, client, retry);
        Assert.Equal(1, result.GetProperty("changed").GetInt32());
        var child = Assert.Single(factory.Jobs.Created, j => j.Type == typeof(EbayManager.Api.Features.Products.ProductEnrichmentJob));
        Assert.Equal(target, child.Args[1]);
        using (var scope = factory.Services.CreateScope())
            await (Task)child.Method.Invoke(scope.ServiceProvider.GetRequiredService<EbayManager.Api.Features.Products.ProductEnrichmentJob>(), child.Args.ToArray())!;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<EbayManager.Api.Data.AppDbContext>();
            var product = db.Products.Single(p => p.Id == id);
            Assert.Equal(target == "ai" ? EbayManager.Api.Entities.ProcessingStatus.Failed : EbayManager.Api.Entities.ProcessingStatus.Ready, product.ImageProcessingStatus);
            Assert.Equal(target == "images" ? EbayManager.Api.Entities.ProcessingStatus.Failed : EbayManager.Api.Entities.ProcessingStatus.Ready, product.AiProcessingStatus);
        }
    }

    [Fact]
    public async Task Force_both_enqueue_failure_does_not_change_a_step_already_Processing()
    {
        await using var factory = new RecordingBulkFactory(); await factory.InitializeAsync();
        var (client, _, id, _) = await TestAuth.SeedListingContextAsync(factory);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<EbayManager.Api.Data.AppDbContext>();
            var product = db.Products.Single(p => p.Id == id);
            product.ImageProcessingStatus = EbayManager.Api.Entities.ProcessingStatus.Ready;
            product.AiProcessingStatus = EbayManager.Api.Entities.ProcessingStatus.Processing;
            product.AiProcessingError = "unchanged running step";
            await db.SaveChangesAsync();
        }
        factory.Jobs.FailEnrichmentCreate = true;
        await ProductBulkExecutionTests.Run(factory, client, await ProductBulkExecutionTests.Queue(client, "reprocess", new { productIds = new[] { id }, target = "both", force = true }));
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<EbayManager.Api.Data.AppDbContext>();
            var product = db.Products.Single(p => p.Id == id);
            Assert.Equal(EbayManager.Api.Entities.ProcessingStatus.Failed, product.ImageProcessingStatus);
            Assert.Equal(EbayManager.Api.Entities.ProcessingStatus.Processing, product.AiProcessingStatus);
            Assert.Equal("unchanged running step", product.AiProcessingError);
        }
        factory.Jobs.FailEnrichmentCreate = false;
        await ProductBulkExecutionTests.Run(factory, client, await ProductBulkExecutionTests.Queue(client, "reprocess", new { productIds = new[] { id }, target = "both", force = false }));
        var child = Assert.Single(factory.Jobs.Created, j => j.Type == typeof(EbayManager.Api.Features.Products.ProductEnrichmentJob));
        Assert.Equal("images", child.Args[1]);
    }

    [Fact]
    public async Task Redelivered_running_job_finishes_failed_preserves_checkpoint_and_releases_slot_without_reapplying()
    {
        await using var factory = new RecordingBulkFactory(); await factory.InitializeAsync();
        var (client, _, id, _) = await TestAuth.SeedListingContextAsync(factory);
        var interrupted = await ProductBulkExecutionTests.Queue(client, "reprocess", new { productIds = new[] { id }, target = "both", force = true });
        await ProductBulkExecutionTests.Queue(client, "map-aspects", new { productIds = new[] { id } });
        await ProductBulkExecutionTests.Queue(client, "map-aspects", new { productIds = new[] { id } });
        var checkpoint = JsonSerializer.Serialize(new[] { new { ProductId = id, Sku = "checkpoint", Outcome = "Changed" } });
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<EbayManager.Api.Data.AppDbContext>();
            var job = db.ProductBulkJobs.Single(j => j.Id == interrupted);
            job.Status = "Running"; job.Total = 40; job.Processed = 20; job.Changed = 20; job.ResultJson = checkpoint; job.StartedAt = DateTimeOffset.UtcNow.AddHours(-1);
            var product = db.Products.Single(p => p.Id == id);
            product.ImageProcessingStatus = product.AiProcessingStatus = EbayManager.Api.Entities.ProcessingStatus.Ready;
            await db.SaveChangesAsync();
        }
        await ProductBulkExecutionTests.Run(factory, client, interrupted);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<EbayManager.Api.Data.AppDbContext>();
            var job = db.ProductBulkJobs.Single(j => j.Id == interrupted);
            Assert.Equal("Failed", job.Status); Assert.NotNull(job.FinishedAt);
            Assert.Equal(20, job.Processed); Assert.Equal(20, job.Changed); Assert.Equal(checkpoint, job.ResultJson);
            Assert.Contains("gián đoạn", job.Error); Assert.Contains("20", job.Error);
            var product = db.Products.Single(p => p.Id == id);
            Assert.Equal(EbayManager.Api.Entities.ProcessingStatus.Ready, product.ImageProcessingStatus);
            Assert.Equal(EbayManager.Api.Entities.ProcessingStatus.Ready, product.AiProcessingStatus);
            Assert.Empty(db.AuditLogs.Where(a => a.Action == "product.bulk_reprocess"));
        }
        Assert.DoesNotContain(factory.Jobs.Created, j => j.Type == typeof(EbayManager.Api.Features.Products.ProductEnrichmentJob));
        await ProductBulkExecutionTests.Queue(client, "map-aspects", new { productIds = new[] { id } });
    }
}

public class ProductBulkMetadataTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Missing_metadata_fails_without_claiming_required_fields_complete_or_mutating_product(bool providerOutage)
    {
        await using var factory = new CustomWebAppFactory(); await factory.InitializeAsync();
        var (client, _, id, _) = await TestAuth.SeedListingContextAsync(factory);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<EbayManager.Api.Data.AppDbContext>();
            var product = db.Products.Single(p => p.Id == id);
            product.CategoryId = "1234";
            product.ContentReviewedAt = DateTimeOffset.UtcNow.AddDays(-1);
            await db.SaveChangesAsync();
        }
        if (providerOutage) factory.FakeSell.TaxonomyFailure = 503;
        else factory.FakeSell.AspectMetadata = [];
        var before = await ProductSnapshot(factory, id);
        var result = await ProductBulkExecutionTests.Run(factory, client,
            await ProductBulkExecutionTests.Queue(client, "map-aspects", new { productIds = new[] { id } }));
        Assert.Equal(1, result.GetProperty("failed").GetInt32());
        Assert.Equal(0, result.GetProperty("skipped").GetInt32());
        Assert.Equal(0, result.GetProperty("changed").GetInt32());
        var row = result.GetProperty("items")[0];
        Assert.Equal("Failed", row.GetProperty("outcome").GetString());
        var message = row.GetProperty("message").GetString();
        Assert.Contains("Chưa xác định", message);
        Assert.Contains("Chưa lấy được aspect", message);
        Assert.Contains("Hãy thử lại", message);
        Assert.DoesNotContain("còn thiếu bắt buộc: không", message);
        Assert.Equal(before, await ProductSnapshot(factory, id));
        Assert.Equal(0, factory.FakeAi.AspectCalls);
        Assert.Equal(0, factory.FakeAi.DescriptionCalls);
        Assert.Equal(0, factory.FakeAi.SeoCalls);
        using var finalScope = factory.Services.CreateScope();
        var finalDb = finalScope.ServiceProvider.GetRequiredService<EbayManager.Api.Data.AppDbContext>();
        Assert.Empty(finalDb.AuditLogs.Where(a => a.Action == "product.bulk_mapaspects"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Valid_complete_metadata_with_no_empty_cells_stays_skipped_and_keeps_nonfatal_warnings(bool malformedSnapshot)
    {
        await using var factory = new CustomWebAppFactory(); await factory.InitializeAsync();
        var (client, team, id, _) = await TestAuth.SeedListingContextAsync(factory);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<EbayManager.Api.Data.AppDbContext>();
            var product = db.Products.Single(p => p.Id == id);
            product.CategoryId = "1234";
            if (malformedSnapshot)
            {
                var source = new EbayManager.Api.Entities.SourceProduct { Id = Guid.NewGuid(), TeamId = team, ItemSpecificsJson = "not-valid-json" };
                db.SourceProducts.Add(source);
                product.SourceProductId = source.Id;
            }
            await db.SaveChangesAsync();
        }
        var before = await ProductSnapshot(factory, id);
        var result = await ProductBulkExecutionTests.Run(factory, client,
            await ProductBulkExecutionTests.Queue(client, "map-aspects", new { productIds = new[] { id } }));
        Assert.Equal(1, result.GetProperty("skipped").GetInt32());
        Assert.Equal(0, result.GetProperty("failed").GetInt32());
        var row = result.GetProperty("items")[0];
        Assert.Equal("Skipped", row.GetProperty("outcome").GetString());
        Assert.Contains("còn thiếu bắt buộc: không", row.GetProperty("message").GetString());
        if (malformedSnapshot) Assert.Contains("Chưa đọc được thuộc tính snapshot nguồn", row.GetProperty("message").GetString());
        Assert.Equal(before, await ProductSnapshot(factory, id));
        Assert.Equal(0, factory.FakeAi.AspectCalls);
    }

    private static async Task<string> ProductSnapshot(CustomWebAppFactory factory, Guid id)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<EbayManager.Api.Data.AppDbContext>();
        var product = await db.Products.AsNoTracking().Include(p => p.Aspects).SingleAsync(p => p.Id == id);
        return JsonSerializer.Serialize(new
        {
            Product = db.Entry(product).CurrentValues.ToObject(),
            Aspects = product.Aspects.OrderBy(a => a.Id).Select(a => new { a.Id, a.Name, a.Value, a.Source, a.SortOrder }).ToList()
        });
    }
}

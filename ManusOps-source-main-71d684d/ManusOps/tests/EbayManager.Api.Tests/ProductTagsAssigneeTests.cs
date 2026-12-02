using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EbayManager.Api.Tests;

public class ProductTagsAssigneeTests(CustomWebAppFactory factory) : IClassFixture<CustomWebAppFactory>
{
    private async Task<(HttpClient Client, Guid TeamId, Guid UserId, Guid OtherUserId, Guid InactiveId, Guid[] Products, Guid ForeignId)> SeedAsync()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<User>>();
        var team = new Team { Id = Guid.NewGuid(), Name = "L1 Team A" };
        var otherTeam = new Team { Id = Guid.NewGuid(), Name = "L1 Team B" };
        db.Teams.AddRange(team, otherTeam);
        User MakeUser(Guid teamId, bool active = true)
        {
            var u = new User { Id = Guid.NewGuid(), TeamId = teamId, Email = $"l1-{Guid.NewGuid():N}@example.com", DisplayName = "Người phụ trách", Role = UserRole.Employee, IsActive = active };
            u.PasswordHash = hasher.HashPassword(u, CustomWebAppFactory.AdminPassword);
            db.Users.Add(u);
            return u;
        }
        var actor = MakeUser(team.Id);
        var colleague = MakeUser(team.Id);
        var inactive = MakeUser(team.Id, false);
        var foreign = MakeUser(otherTeam.Id);
        Product MakeProduct(Guid teamId)
        {
            var p = new Product { Id = Guid.NewGuid(), TeamId = teamId, Sku = $"L1-{Guid.NewGuid():N}", Title = "Sản phẩm kiểm thử", SalePrice = 10, Status = ProductStatus.Draft };
            p.Images.Add(new ProductImage { Id = Guid.NewGuid(), Url = "https://example.com/l1.jpg" });
            db.Products.Add(p);
            return p;
        }
        var products = Enumerable.Range(0, 3).Select(_ => MakeProduct(team.Id).Id).ToArray();
        var foreignProduct = MakeProduct(otherTeam.Id);
        await db.SaveChangesAsync();
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", await TestAuth.LoginAsync(client, actor.Email, CustomWebAppFactory.AdminPassword));
        return (client, team.Id, actor.Id, colleague.Id, inactive.Id, products, foreignProduct.Id);
    }

    private static async Task<HttpResponseMessage> SaveAsync(HttpClient client, Guid id, Guid? assignee = null, string[]? tags = null)
    {
        var before = await client.GetFromJsonAsync<JsonElement>($"/api/products/{id}");
        return await client.PutAsJsonAsync($"/api/products/{id}", new { title = before.GetProperty("title").GetString(), sku = before.GetProperty("sku").GetString(), salePrice = 10, imageUrls = new[] { "https://example.com/l1.jpg" }, assigneeUserId = assignee, tags });
    }

    private static async Task<JsonElement> ReadAsync(HttpResponseMessage response)
    {
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    [Fact]
    public async Task Save_rejects_assignee_from_another_team_with_field_error()
    {
        var s = await SeedAsync();
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var foreignTeam = (await db.Products.FindAsync(s.ForeignId))!.TeamId;
        var foreignUser = await db.Users.FirstAsync(u => u.TeamId == foreignTeam);
        var response = await SaveAsync(s.Client, s.Products[0], foreignUser.Id);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("validation_error", body);
        Assert.Contains("assigneeUserId", body);
    }

    [Fact]
    public async Task Save_accepts_system_admin_without_team_as_assignee()
    {
        // Extension của SystemAdmin (không team) tự gán họ làm người phụ trách; lưu lại sản phẩm không được báo lỗi.
        var s = await SeedAsync();
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var admin = await db.Users.FirstAsync(u => u.Email == CustomWebAppFactory.AdminEmail);
        Assert.Null(admin.TeamId);
        var saved = await ReadAsync(await SaveAsync(s.Client, s.Products[0], admin.Id));
        Assert.Equal(admin.Id, saved.GetProperty("assigneeUserId").GetGuid());
        Assert.Equal(admin.DisplayName, saved.GetProperty("assigneeName").GetString());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Save_rejects_inactive_or_missing_assignee(bool inactive)
    {
        var s = await SeedAsync();
        var response = await SaveAsync(s.Client, s.Products[0], inactive ? s.InactiveId : Guid.NewGuid());
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("assigneeUserId", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Save_normalizes_tags_preserves_first_spelling_and_null_keeps_classification()
    {
        var s = await SeedAsync();
        var saved = await ReadAsync(await SaveAsync(s.Client, s.Products[0], s.OtherUserId, [" Áo  Tết ", "áo tết", "  ", "Quà"]));
        Assert.Equal(new[] { "Áo Tết", "Quà" }, saved.GetProperty("tags").EnumerateArray().Select(t => t.GetString()));
        Assert.Equal(s.OtherUserId, saved.GetProperty("assigneeUserId").GetGuid());
        Assert.Equal("Người phụ trách", saved.GetProperty("assigneeName").GetString());
        var kept = await ReadAsync(await SaveAsync(s.Client, s.Products[0]));
        Assert.Equal(saved.GetProperty("tags").ToString(), kept.GetProperty("tags").ToString());
        Assert.Equal(s.OtherUserId, kept.GetProperty("assigneeUserId").GetGuid());
        var cleared = await ReadAsync(await SaveAsync(s.Client, s.Products[0], tags: []));
        Assert.Empty(cleared.GetProperty("tags").EnumerateArray());
    }

    [Theory]
    [InlineData(21, 4)]
    [InlineData(1, 41)]
    public async Task Save_rejects_excess_tags_or_length(int count, int length)
    {
        var s = await SeedAsync();
        var tags = Enumerable.Range(0, count).Select(i => new string('x', length) + i).ToArray();
        var response = await SaveAsync(s.Client, s.Products[0], tags: tags);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("tags", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Filters_tags_with_AND_and_searches_title_sku_and_unicode_tags_before_limit()
    {
        var s = await SeedAsync();
        (await SaveAsync(s.Client, s.Products[0], tags: ["a", "b", "Áo Tết", "100%", "a_b", "a,b", "a\"b", "a\\b"])).EnsureSuccessStatusCode();
        (await SaveAsync(s.Client, s.Products[1], tags: ["a", "ab"])).EnsureSuccessStatusCode();
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.Products.AddRange(Enumerable.Range(0, 205).Select(i => new Product { Id = Guid.NewGuid(), TeamId = s.TeamId, Sku = $"FILL-{i}", Title = "Không khớp", SalePrice = 10, UpdatedAt = DateTimeOffset.UtcNow.AddMinutes(1) }));
            await db.SaveChangesAsync();
        }
        var both = await s.Client.GetFromJsonAsync<JsonElement>("/api/products?tag=A&tag=b&channel=Dropship&status=Draft");
        Assert.Equal(s.Products[0], Assert.Single(both.EnumerateArray()).GetProperty("id").GetGuid());
        foreach (var tag in new[] { "áo tết", "100%", "a_b", "a,b", "a\"b", "a\\b" })
        {
            var rows = await s.Client.GetFromJsonAsync<JsonElement>($"/api/products?tag={Uri.EscapeDataString(tag)}");
            Assert.Equal(s.Products[0], Assert.Single(rows.EnumerateArray()).GetProperty("id").GetGuid());
        }
        var search = await s.Client.GetFromJsonAsync<JsonElement>("/api/products?search=" + Uri.EscapeDataString("áo tết"));
        Assert.Equal(s.Products[0], Assert.Single(search.EnumerateArray()).GetProperty("id").GetGuid());
        var product = await s.Client.GetFromJsonAsync<JsonElement>($"/api/products/{s.Products[0]}");
        var skuSearch = await s.Client.GetFromJsonAsync<JsonElement>("/api/products?search=" + product.GetProperty("sku").GetString()!.ToLowerInvariant());
        Assert.Single(skuSearch.EnumerateArray());
        var titleSearch = await s.Client.GetFromJsonAsync<JsonElement>("/api/products?search=" + Uri.EscapeDataString("SẢN PHẨM"));
        Assert.Equal(3, titleSearch.GetArrayLength());
    }

    [Fact]
    public async Task Filters_assignee_me_none_and_id_without_foreign_products()
    {
        var s = await SeedAsync();
        (await SaveAsync(s.Client, s.Products[0], s.UserId)).EnsureSuccessStatusCode();
        (await SaveAsync(s.Client, s.Products[1], s.OtherUserId)).EnsureSuccessStatusCode();
        foreach (var (filter, expected) in new[] { ("me", s.Products[0]), ("none", s.Products[2]), (s.OtherUserId.ToString(), s.Products[1]) })
        {
            var rows = await s.Client.GetFromJsonAsync<JsonElement>($"/api/products?assignee={filter}");
            Assert.Equal(expected, Assert.Single(rows.EnumerateArray()).GetProperty("id").GetGuid());
        }
        Assert.Equal(HttpStatusCode.BadRequest, (await s.Client.GetAsync("/api/products?assignee=invalid")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await s.Client.GetAsync($"/api/products/{s.ForeignId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await s.Client.PutAsJsonAsync($"/api/products/{s.ForeignId}", new { assigneeUserId = s.UserId })).StatusCode);
    }

    [Fact]
    public async Task Tag_suggestions_count_all_products_in_channel_and_hide_other_teams()
    {
        var s = await SeedAsync();
        (await SaveAsync(s.Client, s.Products[0], tags: ["Áo Tết"])).EnsureSuccessStatusCode();
        (await SaveAsync(s.Client, s.Products[1], tags: ["áo tết"])).EnsureSuccessStatusCode();
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            (await db.Products.FindAsync(s.Products[2]))!.Channel = CatalogChannel.Pod;
            await db.SaveChangesAsync();
        }
        var tags = await s.Client.GetFromJsonAsync<JsonElement>("/api/products/tags?channel=Dropship");
        var row = Assert.Single(tags.EnumerateArray());
        Assert.Equal(2, row.GetProperty("count").GetInt32());
        Assert.Equal("Áo Tết", row.GetProperty("tag").GetString());
        var pod = await s.Client.GetFromJsonAsync<JsonElement>("/api/products/tags?channel=Pod");
        Assert.Empty(pod.EnumerateArray());
    }

    [Theory]
    [InlineData("assign")]
    [InlineData("tags")]
    public async Task Bulk_rejects_501_ids_and_foreign_or_mixed_team_selection(string mode)
    {
        var s = await SeedAsync();
        foreach (var (ids, status) in new[] {
            (Enumerable.Range(0, 501).Select(_ => Guid.NewGuid()).ToArray(), HttpStatusCode.BadRequest),
            (new[] { s.ForeignId }, HttpStatusCode.NotFound),
            (new[] { s.Products[0], s.ForeignId }, HttpStatusCode.NotFound) })
        {
            var response = await s.Client.PostAsJsonAsync($"/api/products/bulk/{mode}", new { productIds = ids, assigneeUserId = s.UserId, add = new[] { "Tag" }, remove = Array.Empty<string>() });
            Assert.Equal(status, response.StatusCode);
        }
    }

    [Fact]
    public async Task Bulk_assign_tags_remove_and_unassign_audit_only_changed_rows()
    {
        var s = await SeedAsync();
        var assign = await ReadAsync(await s.Client.PostAsJsonAsync("/api/products/bulk/assign", new { productIds = s.Products, assigneeUserId = s.OtherUserId }));
        Assert.Equal(3, assign.GetProperty("changed").GetInt32());
        var same = await ReadAsync(await s.Client.PostAsJsonAsync("/api/products/bulk/assign", new { productIds = s.Products, assigneeUserId = s.OtherUserId }));
        Assert.Equal(3, same.GetProperty("skipped").GetInt32());
        await ReadAsync(await s.Client.PostAsJsonAsync("/api/products/bulk/tags", new { productIds = s.Products, add = new[] { " Áo  Tết ", "áo tết", "Bỏ" }, remove = Array.Empty<string>() }));
        await ReadAsync(await s.Client.PostAsJsonAsync("/api/products/bulk/tags", new { productIds = s.Products, add = new[] { "áo tết" }, remove = new[] { "bỏ" } }));
        await ReadAsync(await s.Client.PostAsJsonAsync("/api/products/bulk/assign", new { productIds = s.Products, assigneeUserId = (Guid?)null }));
        var saved = await s.Client.GetFromJsonAsync<JsonElement>($"/api/products/{s.Products[0]}");
        Assert.Equal(JsonValueKind.Null, saved.GetProperty("assigneeUserId").ValueKind);
        Assert.Equal("Áo Tết", Assert.Single(saved.GetProperty("tags").EnumerateArray()).GetString());
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.Equal(6, await db.AuditLogs.CountAsync(a => a.ActorUserId == s.UserId && a.Action == "product.bulk_assign"));
        Assert.Equal(6, await db.AuditLogs.CountAsync(a => a.ActorUserId == s.UserId && a.Action == "product.bulk_tags"));
    }

    [Fact]
    public async Task Bulk_rejects_invalid_assignee_and_tag_overflow_without_partial_write()
    {
        var s = await SeedAsync();
        Assert.Equal(HttpStatusCode.BadRequest, (await s.Client.PostAsJsonAsync("/api/products/bulk/assign", new { productIds = s.Products, assigneeUserId = s.InactiveId })).StatusCode);
        (await SaveAsync(s.Client, s.Products[1], tags: Enumerable.Range(0, 20).Select(i => $"tag{i}").ToArray())).EnsureSuccessStatusCode();
        var response = await s.Client.PostAsJsonAsync("/api/products/bulk/tags", new { productIds = s.Products, add = new[] { "vượt giới hạn" }, remove = Array.Empty<string>() });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var saved = await s.Client.GetFromJsonAsync<JsonElement>($"/api/products/{s.Products[0]}");
        Assert.Empty(saved.GetProperty("tags").EnumerateArray());
    }

    [Fact]
    public async Task Bulk_can_remove_more_than_twenty_distinct_tags_across_products()
    {
        var s = await SeedAsync();
        var tags = Enumerable.Range(0, 30).Select(i => $"tag{i}").ToArray();
        (await SaveAsync(s.Client, s.Products[0], tags: tags[..15])).EnsureSuccessStatusCode();
        (await SaveAsync(s.Client, s.Products[1], tags: tags[15..])).EnsureSuccessStatusCode();
        var response = await s.Client.PostAsJsonAsync("/api/products/bulk/tags", new { productIds = s.Products, add = Array.Empty<string>(), remove = tags });
        var result = await ReadAsync(response);
        Assert.Equal(2, result.GetProperty("changed").GetInt32());
        Assert.Equal(1, result.GetProperty("skipped").GetInt32());
    }

    [Fact]
    public async Task Bulk_can_replace_one_tag_when_product_already_has_twenty()
    {
        var s = await SeedAsync();
        (await SaveAsync(s.Client, s.Products[0], tags: Enumerable.Range(0, 20).Select(i => $"tag{i}").ToArray())).EnsureSuccessStatusCode();
        var response = await s.Client.PostAsJsonAsync("/api/products/bulk/tags", new { productIds = new[] { s.Products[0] }, add = new[] { "Mới" }, remove = new[] { "TAG0" } });
        var result = await ReadAsync(response);
        Assert.Equal(1, result.GetProperty("changed").GetInt32());
        var product = await s.Client.GetFromJsonAsync<JsonElement>($"/api/products/{s.Products[0]}");
        Assert.Equal(20, product.GetProperty("tags").GetArrayLength());
        Assert.Contains(product.GetProperty("tags").EnumerateArray(), tag => tag.GetString() == "Mới");
    }

    [Fact]
    public async Task User_moved_to_other_team_is_hidden_and_product_matches_unassigned_filter()
    {
        var s = await SeedAsync();
        (await SaveAsync(s.Client, s.Products[0], s.OtherUserId)).EnsureSuccessStatusCode();
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var member = (await db.Users.FindAsync(s.OtherUserId))!;
            member.TeamId = (await db.Products.FindAsync(s.ForeignId))!.TeamId;
            await db.SaveChangesAsync();
        }
        var product = await s.Client.GetFromJsonAsync<JsonElement>($"/api/products/{s.Products[0]}");
        Assert.Equal(JsonValueKind.Null, product.GetProperty("assigneeUserId").ValueKind);
        Assert.Equal(JsonValueKind.Null, product.GetProperty("assigneeName").ValueKind);
        var rows = await s.Client.GetFromJsonAsync<JsonElement>("/api/products?assignee=none");
        Assert.Equal(3, rows.GetArrayLength());
        var oldAssignee = await s.Client.GetFromJsonAsync<JsonElement>($"/api/products?assignee={s.OtherUserId}");
        Assert.Empty(oldAssignee.EnumerateArray());
    }

    [Fact]
    public async Task System_admin_import_keeps_importer_visible_and_can_assign_within_any_product_team()
    {
        var s = await SeedAsync();
        using var admin = factory.CreateClient();
        admin.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", await TestAuth.LoginAsync(admin, CustomWebAppFactory.AdminEmail, CustomWebAppFactory.AdminPassword));
        var key = await ReadAsync(await admin.PostAsJsonAsync("/api/api-keys", new { teamId = s.TeamId, name = "L1 admin" }));
        using var importer = factory.CreateClient();
        importer.DefaultRequestHeaders.Add("X-Api-Key", key.GetProperty("apiKey").GetString());
        var imported = await ReadAsync(await importer.PostAsJsonAsync("/api/source-products/import", new { source = "Walmart", sourceProductId = Guid.NewGuid().ToString(), sourceUrl = "https://www.walmart.com/ip/test/123456789", title = "L1 admin import", price = 10, currency = "USD", images = new[] { "https://example.com/import.jpg" }, channel = "Dropship" }));
        var product = await s.Client.GetFromJsonAsync<JsonElement>($"/api/products/{imported.GetProperty("productId").GetGuid()}");
        Assert.Equal(product.GetProperty("importedByUserId").GetGuid(), product.GetProperty("assigneeUserId").GetGuid());
        var saved = await ReadAsync(await SaveAsync(admin, s.Products[0], s.OtherUserId, ["Nội bộ A"]));
        Assert.Equal(s.OtherUserId, saved.GetProperty("assigneeUserId").GetGuid());
        (await SaveAsync(admin, s.ForeignId, tags: ["Riêng team B"])).EnsureSuccessStatusCode();
        var tags = await s.Client.GetFromJsonAsync<JsonElement>("/api/products/tags");
        Assert.DoesNotContain(tags.EnumerateArray(), item => item.GetProperty("tag").GetString() == "Riêng team B");
        Assert.Equal(HttpStatusCode.BadRequest, (await SaveAsync(admin, s.ForeignId, s.OtherUserId)).StatusCode);
    }

    [Fact]
    public async Task Extension_import_assigns_importer_and_empty_tags()
    {
        var s = await SeedAsync();
        var key = await ReadAsync(await s.Client.PostAsJsonAsync("/api/api-keys", new { teamId = s.TeamId, name = "L1 test" }));
        using var importer = factory.CreateClient();
        importer.DefaultRequestHeaders.Add("X-Api-Key", key.GetProperty("apiKey").GetString());
        var imported = await ReadAsync(await importer.PostAsJsonAsync("/api/source-products/import", new { source = "Walmart", sourceProductId = Guid.NewGuid().ToString(), sourceUrl = "https://www.walmart.com/ip/test/123456789", title = "L1 import test", price = 10, currency = "USD", images = new[] { "https://example.com/import.jpg" }, channel = "Dropship" }));
        var product = await s.Client.GetFromJsonAsync<JsonElement>($"/api/products/{imported.GetProperty("productId").GetGuid()}");
        Assert.Equal(s.UserId, product.GetProperty("assigneeUserId").GetGuid());
        Assert.Equal(s.UserId, product.GetProperty("importedByUserId").GetGuid());
        Assert.Empty(product.GetProperty("tags").EnumerateArray());
    }
}

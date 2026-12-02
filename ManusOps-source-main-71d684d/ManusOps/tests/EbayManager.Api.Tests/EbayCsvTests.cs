using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using EbayManager.Api.Common.Security;
using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace EbayManager.Api.Tests;

public class EbayCsvTests : IClassFixture<CustomWebAppFactory>
{
    private readonly CustomWebAppFactory _factory;

    public EbayCsvTests(CustomWebAppFactory factory)
    {
        _factory = factory;
    }

    private static object Item(string id, string title = "Soft Top", object? edits = null) => new
    {
        id,
        site = "example.com",
        title,
        description = "Soft.",
        breadcrumb = Array.Empty<string>(),
        attributes = new { material = "Cotton" },
        variants = new[] { new { size = "S", color = "Black", price = 50 } },
        edits = edits ?? new { },
        excluded = false,
    };

    private async Task<(HttpClient Client, Guid TeamId)> AsUserAsync(UserRole role, Guid? existingTeam = null)
    {
        var email = $"{Guid.NewGuid():N}@test.local";
        const string password = "UserTestPassword123!";
        Guid teamId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var team = new Team { Id = Guid.NewGuid(), Name = $"Team {Guid.NewGuid():N}" };
            if (existingTeam is Guid existingId) team = db.Teams.Single(t => t.Id == existingId);
            else db.Teams.Add(team);
            var user = new User { Id = Guid.NewGuid(), Email = email, DisplayName = "Seller", Role = role, TeamId = team.Id, IsActive = true };
            user.PasswordHash = new PasswordHasher<User>().HashPassword(user, password);
            db.Users.Add(user);
            await db.SaveChangesAsync();
            teamId = team.Id;
        }

        var client = _factory.CreateClient();
        var token = await TestAuth.LoginAsync(client, email, password);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return (client, teamId);
    }

    private static async Task<JsonElement> ProductsAsync(HttpClient client)
    {
        var response = await client.GetAsync("/api/ebay-csv/products");
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    [Fact]
    public async Task Reimport_refreshes_source_data_but_keeps_seller_edits()
    {
        var (client, _) = await AsUserAsync(UserRole.TeamAdmin);
        var first = await client.PostAsJsonAsync("/api/ebay-csv/products/import", new { products = new[] { Item("ABC1") } });
        first.EnsureSuccessStatusCode();
        Assert.Equal(1, (await first.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("added").GetInt32());

        var edit = await client.PostAsJsonAsync("/api/ebay-csv/products/edits", new
        {
            items = new[] { new { id = "ABC1", version = 1, edits = new { title = "Seller Title" }, excluded = true, excludeReason = "Tay" } },
        });
        edit.EnsureSuccessStatusCode();

        var again = await client.PostAsJsonAsync("/api/ebay-csv/products/import", new { products = new[] { Item("ABC1", "New Source Title") } });
        Assert.Equal(1, (await again.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("updated").GetInt32());

        var row = (await ProductsAsync(client))[0];
        var product = row.GetProperty("product");
        Assert.Equal(3, row.GetProperty("version").GetInt32());
        Assert.Equal("New Source Title", product.GetProperty("title").GetString());
        Assert.Equal("Seller Title", product.GetProperty("edits").GetProperty("title").GetString());
        Assert.True(product.GetProperty("excluded").GetBoolean());
    }

    [Fact]
    public async Task Stale_edit_is_reported_and_not_saved()
    {
        var (client, _) = await AsUserAsync(UserRole.Employee);
        await client.PostAsJsonAsync("/api/ebay-csv/products/import", new { products = new[] { Item("ABC2") } });
        await client.PostAsJsonAsync("/api/ebay-csv/products/edits", new { items = new[] { new { id = "ABC2", version = 1, edits = new { title = "First" }, excluded = false } } });

        var stale = await client.PostAsJsonAsync("/api/ebay-csv/products/edits", new { items = new[] { new { id = "ABC2", version = 1, edits = new { title = "Second" }, excluded = false } } });
        stale.EnsureSuccessStatusCode();
        var body = await stale.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("ABC2", body.GetProperty("conflicts")[0].GetString());
        Assert.Empty(body.GetProperty("saved").EnumerateArray());
        Assert.Equal("First", (await ProductsAsync(client))[0].GetProperty("product").GetProperty("edits").GetProperty("title").GetString());
    }

    [Fact]
    public async Task Edits_cannot_change_source_data()
    {
        var (client, _) = await AsUserAsync(UserRole.TeamAdmin);
        await client.PostAsJsonAsync("/api/ebay-csv/products/import", new { products = new[] { Item("ABC3") } });
        await client.PostAsJsonAsync("/api/ebay-csv/products/edits", new { items = new[] { new { id = "ABC3", version = 1, edits = new { title = "X" }, excluded = false, title = "Hacked" } } });
        Assert.Equal("Soft Top", (await ProductsAsync(client))[0].GetProperty("product").GetProperty("title").GetString());
    }

    [Fact]
    public async Task Teams_cannot_see_or_write_each_other()
    {
        var (owner, ownerTeam) = await AsUserAsync(UserRole.TeamAdmin);
        var (other, _) = await AsUserAsync(UserRole.TeamAdmin);
        await owner.PostAsJsonAsync("/api/ebay-csv/products/import", new { products = new[] { Item("ABC4") } });

        Assert.Empty((await ProductsAsync(other)).EnumerateArray());
        Assert.Equal(HttpStatusCode.Forbidden, (await other.GetAsync($"/api/ebay-csv/products?teamId={ownerTeam}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await other.PostAsJsonAsync("/api/ebay-csv/products/import", new { teamId = ownerTeam, products = new[] { Item("ABC5") } })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.PostAsJsonAsync("/api/ebay-csv/products/edits", new { items = new[] { new { id = "ABC4", version = 1, edits = new { }, excluded = false } } })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.PostAsync("/api/ebay-csv/products/ABC4/ai", null)).StatusCode);
    }

    [Fact]
    public async Task Sellers_keep_independent_workspaces_and_supervisors_can_select_them()
    {
        var (first, team) = await AsUserAsync(UserRole.Employee);
        var (second, _) = await AsUserAsync(UserRole.Employee, team);
        var (lead, _) = await AsUserAsync(UserRole.TeamAdmin, team);
        var (accountant, _) = await AsUserAsync(UserRole.Accountant, team);
        var owner = (await first.GetFromJsonAsync<JsonElement>("/api/auth/me")).GetProperty("id").GetGuid();
        var target = $"?ownerUserId={owner}";
        (await first.PostAsJsonAsync("/api/ebay-csv/products/import", new { products = new[] { Item("SAME", "First") } })).EnsureSuccessStatusCode();
        Assert.Empty((await ProductsAsync(second)).EnumerateArray());
        Assert.Equal(HttpStatusCode.Forbidden, (await second.GetAsync("/api/ebay-csv/products" + target)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await second.PostAsJsonAsync("/api/ebay-csv/products/edits",
            new { items = new[] { new { id = "SAME", version = 1, edits = new { title = "Other" } } } })).StatusCode);
        (await second.PostAsJsonAsync("/api/ebay-csv/products/import", new { products = new[] { Item("SAME", "Second") } })).EnsureSuccessStatusCode();
        foreach (var reader in new[] { lead, accountant })
            Assert.Equal("First", (await reader.GetFromJsonAsync<JsonElement>("/api/ebay-csv/products" + target))[0].GetProperty("product").GetProperty("title").GetString());
        Assert.Equal(HttpStatusCode.Forbidden, (await accountant.DeleteAsync("/api/ebay-csv/products" + target)).StatusCode);
        (await second.DeleteAsync("/api/ebay-csv/products")).EnsureSuccessStatusCode();
        Assert.Single((await ProductsAsync(first)).EnumerateArray());
    }

    [Fact]
    public async Task Accountant_can_read_but_not_change()
    {
        var (client, _) = await AsUserAsync(UserRole.Accountant);
        (await client.GetAsync("/api/ebay-csv/workspace")).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync("/api/ebay-csv/products/import", new { products = new[] { Item("ABC6") } })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.DeleteAsync("/api/ebay-csv/products")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PutAsJsonAsync("/api/ebay-csv/catalog", new { catalog = new { categories = new { } } })).StatusCode);
    }

    [Fact]
    public async Task Extension_imports_into_the_team_of_its_api_key()
    {
        var (owner, ownerTeam) = await AsUserAsync(UserRole.Employee);
        var (other, otherTeam) = await AsUserAsync(UserRole.TeamAdmin);
        var created = await owner.PostAsJsonAsync("/api/api-keys", new { teamId = ownerTeam, name = "Chrome" });
        created.EnsureSuccessStatusCode();
        var body = await created.Content.ReadFromJsonAsync<JsonElement>();
        var key = body.GetProperty("apiKey").GetString();

        var anonymous = _factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsJsonAsync("/api/ebay-csv/extension/import", new { products = new[] { Item("EXT1") } })).StatusCode);

        anonymous.DefaultRequestHeaders.Add("X-Api-Key", key);
        // Gửi kèm team khác cũng không có tác dụng: team luôn theo API key.
        (await anonymous.PostAsJsonAsync("/api/ebay-csv/extension/import", new { teamId = otherTeam, products = new[] { Item("EXT1") } })).EnsureSuccessStatusCode();
        Assert.Equal("EXT1", (await ProductsAsync(owner))[0].GetProperty("product").GetProperty("id").GetString());
        Assert.Empty((await ProductsAsync(other)).EnumerateArray());
        Assert.NotEqual(ownerTeam, otherTeam);
    }

    [Fact]
    public async Task Requires_login()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await _factory.CreateClient().GetAsync("/api/ebay-csv/products")).StatusCode);
    }

    [Fact]
    public async Task Rejects_malformed_products()
    {
        var (client, _) = await AsUserAsync(UserRole.TeamAdmin);
        var bad = await client.PostAsJsonAsync("/api/ebay-csv/products/import", new { products = new object[] { new { id = "bad id!", variants = Array.Empty<object>() } } });
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
    }

    [Fact]
    public async Task Config_keeps_known_fields_and_detects_conflict()
    {
        var (client, _) = await AsUserAsync(UserRole.TeamAdmin);
        var saved = await client.PutAsJsonAsync("/api/ebay-csv/config", new { version = 0, config = new { location = "Dallas, TX", evil = "x" } });
        saved.EnsureSuccessStatusCode();
        var workspace = await (await client.GetAsync("/api/ebay-csv/workspace")).Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Dallas, TX", workspace.GetProperty("config").GetProperty("location").GetString());
        Assert.False(workspace.GetProperty("config").TryGetProperty("evil", out _));
        Assert.Equal(HttpStatusCode.Conflict, (await client.PutAsJsonAsync("/api/ebay-csv/config", new { version = 0, config = new { location = "Other" } })).StatusCode);
    }

    [Fact]
    public async Task Ai_suggestion_is_checked_and_does_not_change_the_product()
    {
        var (client, _) = await AsUserAsync(UserRole.TeamAdmin);
        (await client.PutAsJsonAsync("/api/ebay-csv/catalog", new
        {
            catalog = new
            {
                categories = new Dictionary<string, object>
                {
                    ["63861"] = new
                    {
                        id = "63861",
                        path = "/C/Women/Dresses",
                        aspects = new object[]
                        {
                            new { name = "Style", required = true, mode = "FREE_TEXT", values = Array.Empty<string>() },
                            new { name = "Size Type", required = true, mode = "SELECTION_ONLY", values = new[] { "Regular", "Plus" } },
                            new { name = "Size", required = true, mode = "SELECTION_ONLY", values = new[] { "S" } },
                        },
                    },
                },
            },
        })).EnsureSuccessStatusCode();
        await client.PostAsJsonAsync("/api/ebay-csv/products/import", new { products = new[] { Item("ABC7", "Linen Dress", new { categoryId = "63861" }) } });

        _factory.FakeAi.JsonHandler = (_, _) => JsonDocument.Parse("""
            {"titles":["Acme Linen Midi Dress for Women Summer Casual","Acme Linen Midi Dress for Women Summer Casual","x"],
             "description":"A linen dress. See https://source.example/p for more.",
             "aspects":[{"name":"Style","value":"Casual","source":"inferred"},
                        {"name":"Size Type","value":"regular","source":"stated"},
                        {"name":"Size Type","value":"Giant","source":"stated"},
                        {"name":"Size","value":"S","source":"stated"},
                        {"name":"Made Up","value":"x","source":"stated"}]}
            """).RootElement.Clone();
        var response = await client.PostAsync("/api/ebay-csv/products/ABC7/ai", null);
        response.EnsureSuccessStatusCode();
        var suggestions = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("suggestions");
        _factory.FakeAi.JsonHandler = null;

        Assert.Single(suggestions.GetProperty("titles").EnumerateArray());
        Assert.DoesNotContain("source.example", suggestions.GetProperty("description").GetString());
        var aspects = suggestions.GetProperty("aspects").EnumerateArray().Select(x => $"{x.GetProperty("name").GetString()}={x.GetProperty("value").GetString()}").ToList();
        Assert.Equal(["Style=Casual", "Size Type=Regular"], aspects);
        Assert.Equal(1, (await ProductsAsync(client))[0].GetProperty("version").GetInt32());
    }
}

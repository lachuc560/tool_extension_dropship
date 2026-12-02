using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using EbayManager.Api.Integrations.Ebay;
using Microsoft.Extensions.DependencyInjection;

namespace EbayManager.Api.Tests;

public class ListingAspectGateTests
{
    private static void Required(CustomWebAppFactory factory, string category, params string[] names) =>
        factory.FakeSell.CategoryAspects[("EBAY_US", category)] = names
            .Select(name => new CategoryAspect { Name = name, Required = true }).ToArray();

    private static async Task MutateAsync(CustomWebAppFactory factory, Action<AppDbContext> mutate)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        mutate(db);
        await db.SaveChangesAsync();
    }

    private static async Task<JsonElement[]> PrecheckAsync(HttpClient client, Guid[] products, Guid[] shops,
        string categoryId = "", object[]? targets = null)
    {
        var response = await client.PostAsJsonAsync("/api/listings/precheck", new
        {
            productIds = products, ebayAccountIds = shops, categoryId, targets = targets ?? []
        });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).EnumerateArray().ToArray();
    }

    private static string[] Missing(JsonElement item) => item.GetProperty("missingAspects")
        .EnumerateArray().Select(x => x.GetString()!).ToArray();

    [Theory]
    [InlineData(null, "MissingAspects")]
    [InlineData("   ", "MissingAspects")]
    [InlineData("Gregory Maguire", "Ok")]
    public async Task Precheck_requires_a_nonempty_author_in_the_product_category(string? author, string outcome)
    {
        await using var factory = new CustomWebAppFactory();
        await factory.InitializeAsync();
        var (client, _, product, shop) = await TestAuth.SeedListingContextAsync(factory);
        Required(factory, "267", "Author");
        await MutateAsync(factory, db =>
        {
            db.Products.Single(p => p.Id == product).CategoryId = "267";
            if (author is not null)
                db.ProductAspects.Add(new ProductAspect { Id = Guid.NewGuid(), ProductId = product, Name = "author", Value = author });
        });

        var item = Assert.Single(await PrecheckAsync(client, [product], [shop]));

        Assert.Equal(outcome, item.GetProperty("outcome").GetString());
        Assert.Equal(outcome == "Ok" ? Array.Empty<string>() : ["Author"], Missing(item));
        Assert.Equal(1, factory.FakeSell.CategoryAspectCalls);
        Assert.Equal(0, factory.FakeSell.PublishCalls);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Precheck_without_any_category_warns_even_when_template_is_empty(bool hasTemplate)
    {
        await using var factory = new CustomWebAppFactory();
        await factory.InitializeAsync();
        var (client, team, product, shop) = await TestAuth.SeedListingContextAsync(factory);
        if (hasTemplate)
            await MutateAsync(factory, db =>
            {
                var template = new ListingTemplate { Id = Guid.NewGuid(), TeamId = team, DefaultCategoryId = "  " };
                db.ListingTemplates.Add(template);
                db.Products.Single(p => p.Id == product).ListingTemplateId = template.Id;
            });

        var item = Assert.Single(await PrecheckAsync(client, [product], [shop]));

        Assert.Equal("NoCategory", item.GetProperty("outcome").GetString());
        Assert.Empty(Missing(item));
        Assert.Equal(0, factory.FakeSell.CategoryAspectCalls);
    }

    [Fact]
    public async Task Precheck_groups_three_products_and_two_shops_before_reading_cached_taxonomy()
    {
        await using var factory = new CustomWebAppFactory();
        await factory.InitializeAsync();
        var (client, _, p1, s1) = await TestAuth.SeedListingContextAsync(factory);
        var (_, _, p2, s2) = await TestAuth.SeedListingContextAsync(factory);
        var (_, _, p3, _) = await TestAuth.SeedListingContextAsync(factory);
        Guid[] products = [p1, p2, p3];
        Required(factory, "267", "Author");
        await MutateAsync(factory, db =>
        {
            foreach (var product in db.Products.Where(p => products.Contains(p.Id))) product.CategoryId = "267";
        });

        var items = await PrecheckAsync(client, products, [s1, s2]);

        Assert.Equal(6, items.Length);
        Assert.All(items, item =>
        {
            Assert.Equal("MissingAspects", item.GetProperty("outcome").GetString());
            Assert.Equal(new[] { "Author" }, Missing(item));
        });
        Assert.Equal(1, factory.FakeSell.CategoryAspectCalls);
        Assert.Equal(1, factory.FakeSell.CategoryTreeVersionCalls);
        Assert.Equal(1, factory.FakeSell.CategoryCalls);
        await PrecheckAsync(client, products, [s1, s2]);
        Assert.Equal(1, factory.FakeSell.CategoryAspectCalls);
        Assert.Equal(2, factory.FakeSell.CategoryTreeVersionCalls);
    }

    [Theory]
    [InlineData("100", "200", "300", "400", "100")]
    [InlineData("", "200", "300", "400", "200")]
    [InlineData("", "", "300", "400", "300")]
    [InlineData("", "", "", "400", "400")]
    public async Task Precheck_and_bulk_use_the_same_category_priority(string target, string request,
        string productCategory, string templateCategory, string expected)
    {
        await using var factory = new CustomWebAppFactory();
        await factory.InitializeAsync();
        var (client, team, product, shop) = await TestAuth.SeedListingContextAsync(factory);
        foreach (var category in new[] { "100", "200", "300", "400" }) Required(factory, category, $"Author {category}");
        await MutateAsync(factory, db =>
        {
            var template = new ListingTemplate { Id = Guid.NewGuid(), TeamId = team, DefaultCategoryId = templateCategory };
            db.ListingTemplates.Add(template);
            var p = db.Products.Single(p => p.Id == product);
            p.CategoryId = productCategory;
            p.ListingTemplateId = template.Id;
        });
        object[] targets = [new { ebayAccountId = shop, categoryId = target }];

        var item = Assert.Single(await PrecheckAsync(client, [product], [shop], request, targets));

        Assert.Equal("MissingAspects", item.GetProperty("outcome").GetString());
        Assert.Equal(new[] { $"Author {expected}" }, Missing(item));
        var bulk = await client.PostAsJsonAsync("/api/listings/bulk", new { productIds = new[] { product }, targets, categoryId = request });
        Assert.Equal(HttpStatusCode.OK, bulk.StatusCode);
        var result = await bulk.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(1, result.GetProperty("created").GetInt32());
        var created = Assert.Single(result.GetProperty("items").EnumerateArray());
        Assert.Equal("Created", created.GetProperty("outcome").GetString());
        Assert.Equal(expected, created.GetProperty("categoryId").GetString());
        using var scope = factory.Services.CreateScope();
        var listing = scope.ServiceProvider.GetRequiredService<AppDbContext>().Listings.Single(l => l.ProductId == product);
        Assert.Equal(ListingStatus.Draft, listing.Status);
        Assert.Equal(expected, listing.CategoryId);
        Assert.Equal(0, factory.FakeSell.UpsertCalls);
        Assert.Equal(0, factory.FakeSell.CreateOfferCalls);
        Assert.Equal(0, factory.FakeSell.PublishCalls);
    }

    [Fact]
    public async Task Precheck_limits_missing_names_to_five_in_ebay_order()
    {
        await using var factory = new CustomWebAppFactory();
        await factory.InitializeAsync();
        var (client, _, product, shop) = await TestAuth.SeedListingContextAsync(factory);
        Required(factory, "1234", "Language", "Author", "Book Title", "ISBN", "Format", "Publisher", "Edition");
        var item = Assert.Single(await PrecheckAsync(client, [product], [shop], "1234"));
        Assert.Equal("MissingAspects", item.GetProperty("outcome").GetString());
        Assert.Equal(new[] { "Language", "Author", "Book Title", "ISBN", "Format" }, Missing(item));
    }

    [Fact]
    public async Task Check_lists_all_missing_names_in_ebay_order_and_directs_user_to_item_specifics()
    {
        await using var factory = new CustomWebAppFactory();
        await factory.InitializeAsync();
        var (client, _, product, shop) = await TestAuth.SeedListingContextAsync(factory);
        Required(factory, "1234", "Language", "Author", "Book Title", "ISBN", "Format", "Publisher", "Edition");
        var draft = await TestAuth.CreateDraftAsync(client, product, shop);
        var check = await client.PostAsJsonAsync("/api/listings/check", new { listingIds = new[] { draft } });
        Assert.Equal(HttpStatusCode.OK, check.StatusCode);
        var checkedItem = Assert.Single((await check.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("items").EnumerateArray());
        Assert.False(checkedItem.GetProperty("ready").GetBoolean());
        Assert.Equal("Draft", checkedItem.GetProperty("status").GetString());
        var error = Assert.Single(checkedItem.GetProperty("errors").GetProperty("aspects").EnumerateArray()).GetString();
        Assert.Contains("Language, Author, Book Title, ISBN, Format, Publisher, Edition", error);
        Assert.Contains("Mở sản phẩm → khối Item specifics", error);
        Assert.Equal(0, factory.FakeSell.PublishCalls);
    }

    [Fact]
    public async Task Precheck_groups_by_marketplace_and_keeps_other_pairs_when_category_is_missing()
    {
        await using var factory = new CustomWebAppFactory();
        await factory.InitializeAsync();
        var (client, _, product, s1) = await TestAuth.SeedListingContextAsync(factory);
        var (_, _, noCategory, s2) = await TestAuth.SeedListingContextAsync(factory);
        Required(factory, "267", "Author US");
        factory.FakeSell.CategoryAspects[("EBAY_MOTORS_US", "267")] = [new() { Name = "Author Motors", Required = true }];
        await MutateAsync(factory, db => db.Products.Single(p => p.Id == product).CategoryId = "267");

        var items = await PrecheckAsync(client, [product, noCategory], [s1, s2], targets:
            [new { ebayAccountId = s2, marketplaceId = "ebay_motors_us" }]);

        Assert.Equal(4, items.Length);
        Assert.All(items.Where(i => i.GetProperty("productId").GetGuid() == noCategory),
            i => Assert.Equal("NoCategory", i.GetProperty("outcome").GetString()));
        Assert.Equal(new[] { "Author US" }, Missing(items.Single(i => i.GetProperty("productId").GetGuid() == product && i.GetProperty("ebayAccountId").GetGuid() == s1)));
        Assert.Equal(new[] { "Author Motors" }, Missing(items.Single(i => i.GetProperty("productId").GetGuid() == product && i.GetProperty("ebayAccountId").GetGuid() == s2)));
        Assert.Equal(2, factory.FakeSell.CategoryAspectCalls);
        Assert.Equal(2, factory.FakeSell.CategoryTreeVersionCalls);
    }

    [Theory]
    [InlineData("9999")]
    [InlineData("0000")]
    [InlineData("books")]
    public async Task Invalid_category_only_warns_its_group_and_keeps_valid_pairs(string invalidCategory)
    {
        await using var factory = new CustomWebAppFactory();
        await factory.InitializeAsync();
        var (client, _, invalid, s1) = await TestAuth.SeedListingContextAsync(factory);
        var (_, _, valid, s2) = await TestAuth.SeedListingContextAsync(factory);
        Required(factory, "267", "Author");
        await MutateAsync(factory, db =>
        {
            db.Products.Single(p => p.Id == invalid).CategoryId = invalidCategory;
            db.Products.Single(p => p.Id == valid).CategoryId = "267";
        });

        var items = await PrecheckAsync(client, [invalid, valid], [s1, s2]);

        Assert.Equal(4, items.Length);
        Assert.All(items.Where(i => i.GetProperty("productId").GetGuid() == invalid), item =>
        {
            Assert.Equal("NoCategory", item.GetProperty("outcome").GetString());
            Assert.Empty(Missing(item));
            Assert.NotEmpty(item.GetProperty("warnings").EnumerateArray());
        });
        Assert.All(items.Where(i => i.GetProperty("productId").GetGuid() == valid), item =>
        {
            Assert.Equal("MissingAspects", item.GetProperty("outcome").GetString());
            Assert.Equal(new[] { "Author" }, Missing(item));
        });
        Assert.Equal(1, factory.FakeSell.CategoryAspectCalls);
        Assert.Equal(invalidCategory == "books" ? 1 : 2, factory.FakeSell.CategoryCalls);
    }

    [Fact]
    public async Task Unavailable_taxonomy_preserves_warning_without_inventing_missing_names_or_blocking_drafts()
    {
        await using var factory = new CustomWebAppFactory();
        await factory.InitializeAsync();
        var (client, _, product, s1) = await TestAuth.SeedListingContextAsync(factory);
        var (_, _, _, s2) = await TestAuth.SeedListingContextAsync(factory);
        factory.FakeSell.TaxonomyFailure = 503;
        await MutateAsync(factory, db => db.Products.Single(p => p.Id == product).CategoryId = "267");

        var items = await PrecheckAsync(client, [product], [s1, s2]);

        Assert.Equal(2, items.Length);
        Assert.All(items, item =>
        {
            Assert.Empty(Missing(item));
            Assert.Contains("Chưa lấy được aspect từ eBay", item.GetProperty("warnings")[0].GetString());
        });
        Assert.Equal(1, factory.FakeSell.CategoryTreeVersionCalls);
        Assert.Equal(1, factory.FakeSell.CategoryCalls);
        var bulk = await client.PostAsJsonAsync("/api/listings/bulk", new
        {
            productIds = new[] { product }, targets = new[] { new { ebayAccountId = s1 }, new { ebayAccountId = s2 } }
        });
        Assert.Equal(2, (await bulk.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("created").GetInt32());
        Assert.Equal(0, factory.FakeSell.PublishCalls);
    }
}

using System.Net;
using System.Net.Http.Json;
using System.Net.Http.Headers;
using System.Text.Json;
using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using EbayManager.Api.Features.Products.Aspects;
using EbayManager.Api.Integrations.Ebay;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace EbayManager.Api.Tests;

public class AspectMapperTests
{
    private const string BookTitle = "The Wicked Series Box Set (Hardcover)";
    private const string BookUrl = "https://www.walmart.com/ip/The-Wicked-Series-Box-Set-Hardcover-9780063399785/5383863898";

    // Các cặp dưới đây được chép từ đề bài; không đoán các thuộc tính snapshot chưa được cung cấp.
    private static List<AspectInput> WalmartBook() =>
    [
        new("Brand", "Gregory Maguire"), new("Book format", "Hardcover"),
        new("Publication date", "October, 2024"), new("Series title", "Wicked Years"),
        new("Publisher", "HarperCollins Publishers"), new("Language", "English"),
        new("Genre", "Literature & Fiction"), new("Recording time", "0 min"),
        new("Number in series", "0"), new("Is collectible", "N"),
        new("Assembled product weight", "0.65 oz")
    ];

    private static CategoryAspect[] Books() =>
    [
        new() { Name = "Author", Required = true, Usage = "REQUIRED" },
        new() { Name = "Book Title", Required = true, Usage = "REQUIRED" },
        new() { Name = "Language", Required = true, Usage = "REQUIRED" },
        new() { Name = "ISBN", Required = true, Usage = "REQUIRED" },
        new() { Name = "Format", Mode = "SELECTION_ONLY", Values = ["Hardcover", "Paperback"] },
        new() { Name = "Publication Year", MaxLength = 4 },
        new() { Name = "Book Series" }, new() { Name = "Publisher" },
        new() { Name = "Topic", Cardinality = "MULTI" }
    ];

    [Fact]
    public void Walmart_book_maps_only_supported_evidence_and_separates_noise()
    {
        var input = WalmartBook();
        var identifiers = IdentifierExtractor.Extract(input, BookUrl, BookTitle, null);
        var result = AspectMapper.Map("Walmart", input, Books(), identifiers);
        var values = result.Mapped.ToDictionary(x => x.AspectName, x => x.Value);
        Assert.Equal("Gregory Maguire", values["Author"]);
        Assert.Equal("Hardcover", values["Format"]);
        Assert.Equal("2024", values["Publication Year"]);
        Assert.Equal("Wicked Years", values["Book Series"]);
        Assert.Equal("English", values["Language"]);
        Assert.Equal("HarperCollins Publishers", values["Publisher"]);
        Assert.Equal("9780063399785", values["ISBN"]);
        Assert.Equal("The Wicked Series Box Set", values["Book Title"]);
        Assert.Equal(new[] { "Recording time", "Number in series", "Is collectible" }, result.Dropped.Select(x => x.Name));
        Assert.Contains(result.Unmapped, x => x.Name == "Assembled product weight" && x.Value == "0.65 oz" && x.Reason.Length > 0);
        Assert.All(result.Mapped, x => Assert.False(string.IsNullOrWhiteSpace(x.FromName)));
        Assert.All(result.Dropped, x => Assert.False(string.IsNullOrWhiteSpace(x.Reason)));
    }

    [Theory]
    [InlineData("Board book", false)]
    [InlineData(" hard COVER ", true)]
    [InlineData("Hardback", true)]
    public void Selection_only_requires_a_real_ebay_value(string value, bool accepted)
    {
        var result = AspectMapper.Map("Walmart", [new("Book format", value)], Books(), []);
        Assert.Equal(accepted, result.Mapped.Any());
        if (accepted) Assert.Equal("Hardcover", Assert.Single(result.Mapped).Value);
        else Assert.Equal("Giá trị không nằm trong danh sách eBay", Assert.Single(result.Unmapped).Reason);
    }

    [Fact]
    public void Selection_only_keeps_a_compound_canonical_value_before_splitting()
    {
        var result = AspectMapper.Map("Amazon", [new("Color", "Red, White")],
            [new() { Name = "Color", Mode = "SELECTION_ONLY", Values = ["Red,White"] }], []);
        Assert.Equal("Red,White", Assert.Single(result.Mapped).Value);
    }

    [Fact]
    public void User_synonym_keeps_original_value_and_source()
    {
        var result = AspectMapper.Map("Walmart", [new("Book format", "Hardback", "user")], Books(), [],
            [new("Book format", "Hardback", "user")]);
        var value = Assert.Single(result.Mapped);
        Assert.Equal("Format", value.AspectName);
        Assert.Equal("Hardback", value.Value);
        Assert.Equal("user", value.Source);
    }

    [Fact]
    public void Multi_keeps_two_values_but_single_reports_discarded_values()
    {
        var input = new[] { new AspectInput("Genre", "Literature & Fiction, Fantasy") };
        var multi = AspectMapper.Map("Walmart", input, Books(), []);
        Assert.Equal(new[] { "Literature & Fiction", "Fantasy" }, multi.Mapped.Select(x => x.Value));
        var single = AspectMapper.Map("Walmart", input, [new() { Name = "Topic" }], []);
        Assert.Equal("Literature & Fiction", Assert.Single(single.Mapped).Value);
        Assert.NotEmpty(single.Warnings);
        Assert.Contains(single.Unmapped, x => x.Value == "Fantasy");
    }

    [Fact]
    public void Multi_material_supports_explicit_lists_while_single_publisher_preserves_commas()
    {
        var result = AspectMapper.Map("Etsy", [new("Materials", "Cotton; Linen"), new("Publisher", "Company, Inc.")],
            [new() { Name = "Material", Cardinality = "MULTI" }, new() { Name = "Publisher" }], []);
        Assert.Equal(new[] { "Cotton", "Linen" }, result.Mapped.Where(x => x.AspectName == "Material").Select(x => x.Value));
        Assert.Contains(result.Mapped, x => x.AspectName == "Publisher" && x.Value == "Company, Inc.");
    }

    [Theory]
    [InlineData("MULTI", 2)]
    [InlineData("SINGLE", 1)]
    public void Newline_separated_values_keep_their_cardinality(string cardinality, int count)
    {
        var result = AspectMapper.Map("Amazon", [new("Color", "Red\nBlue")],
            [new() { Name = "Color", Cardinality = cardinality, Mode = "SELECTION_ONLY", Values = ["Red", "Blue"] }], []);
        Assert.Equal(count, result.Mapped.Count);
        Assert.Equal("Red", result.Mapped[0].Value);
        if (count == 1) Assert.NotEmpty(result.Warnings);
    }

    [Fact]
    public void Mixed_list_separators_keep_every_multi_value()
    {
        var result = AspectMapper.Map("Amazon", [new("Color", "Red, Blue; Green")],
            [new() { Name = "Color", Cardinality = "MULTI", Mode = "SELECTION_ONLY", Values = ["Red", "Blue", "Green"] }], []);
        Assert.Equal(new[] { "Red", "Blue", "Green" }, result.Mapped.Select(x => x.Value));
    }

    [Theory]
    [InlineData("0")]
    [InlineData("0.0")]
    [InlineData("N")]
    [InlineData("No")]
    [InlineData("None")]
    [InlineData("N/A")]
    [InlineData("Does not apply")]
    [InlineData("Unknown")]
    [InlineData("0 min")]
    [InlineData("0 oz")]
    [InlineData("0 lb")]
    [InlineData("0 in")]
    [InlineData("  ")]
    public void Garbage_is_dropped_before_name_matching(string value)
    {
        var result = AspectMapper.Map("Walmart", [new("Unrecognized", value)], Books(), []);
        Assert.Empty(result.Mapped);
        Assert.Empty(result.Unmapped);
        Assert.Single(result.Dropped);
    }

    [Fact]
    public void Normalized_names_dates_and_length_limits_are_applied_without_silent_truncation()
    {
        var result = AspectMapper.Map("Amazon", [new(" Fábric\u200e TYPE : ", "  100%   Cotton "), new("Publication date", "2024-10-15")],
            [new() { Name = "Material", MaxLength = 6 }, new() { Name = "Publication Year", MaxLength = 4 }], []);
        Assert.Contains(result.Mapped, x => x.AspectName == "Material" && x.Value == "100% C");
        Assert.Contains(result.Mapped, x => x.AspectName == "Publication Year" && x.Value == "2024");
        Assert.NotEmpty(result.Warnings);
    }

    [Fact]
    public void Amazon_shirt_does_not_treat_asin_as_mpn()
    {
        var input = new[] { new AspectInput("Item model number", "SHIRT-01"), new("Fabric type", "100% Cotton"),
            new("Department", "Men"), new("ASIN", "B0DR9Q1Q6L") };
        var result = AspectMapper.Map("Amazon", input,
            [new() { Name = "MPN" }, new() { Name = "Material" }, new() { Name = "Department" }],
            IdentifierExtractor.Extract(input, "https://www.amazon.com/dp/B0DR9Q1Q6L", "Cotton Shirt", null));
        Assert.Contains(result.Mapped, x => x.AspectName == "MPN" && x.Value == "SHIRT-01");
        Assert.Contains(result.Mapped, x => x.AspectName == "Material" && x.Value == "100% Cotton");
        Assert.Contains(result.Mapped, x => x.AspectName == "Department" && x.Value == "Men");
        Assert.Equal("ASIN", Assert.Single(result.Unmapped).Name);
    }

    [Theory]
    [InlineData("AliExpress", "Brand Name", "Brand")]
    [InlineData("Zoro", "Mfr. Model #", "MPN")]
    [InlineData("Staples", "Manufacturer Part Number", "MPN")]
    [InlineData("Etsy", "Materials", "Material")]
    [InlineData("Other", "Colour", "Color")]
    public void Source_synonyms_only_target_available_aspects(string source, string from, string target)
    {
        var result = AspectMapper.Map(source, [new(from, "Example")], [new() { Name = target }], []);
        Assert.Equal(target, Assert.Single(result.Mapped).AspectName);
        Assert.Empty(AspectMapper.Map(source, [new(from, "Example")], [], []).Mapped);
    }

    [Fact]
    public void Walmart_brand_is_not_an_author_outside_unambiguous_book_schema()
    {
        var result = AspectMapper.Map("Walmart", [new("Brand", "Acme")], [new() { Name = "Author" }, new() { Name = "Brand" }], []);
        Assert.Equal("Brand", Assert.Single(result.Mapped).AspectName);
    }

    [Theory]
    [InlineData("9780063399786")]
    [InlineData("978-0-06-339978-6")]
    public void Invalid_isbn_checksum_cannot_enter_via_specifics_url_title_or_description(string invalid)
    {
        var input = new[] { new AspectInput("ISBN", invalid) };
        var ids = IdentifierExtractor.Extract(input, $"https://www.walmart.com/ip/book-{invalid}/5383863898", $"Book ISBN {invalid}", $"ISBN: {invalid}");
        var result = AspectMapper.Map("Walmart", input, Books(), ids);
        Assert.DoesNotContain(result.Mapped, x => x.AspectName == "ISBN");
        Assert.DoesNotContain(ids, x => x.Name == "ISBN");
        Assert.Contains(result.Unmapped, x => x.Name == "ISBN");
    }

    [Fact]
    public void Identifiers_keep_explicit_priority_and_do_not_guess_brand_or_mpn_from_title()
    {
        var input = new[] { new AspectInput("ISBN-13", "978-0-06-339978-5"), new("UPC", "012345678905"),
            new("EAN", "4006381333931"), new("Item model number", "SHIRT-01"), new("Brand name", "Acme") };
        var ids = IdentifierExtractor.Extract(input, "https://example.com/9780306406157", "Unrelated name", "MPN: DIFFERENT");
        Assert.Contains(ids, x => x.Name == "ISBN" && x.Value == "9780063399785" && x.FromName == "ISBN-13");
        Assert.Contains(ids, x => x.Name == "UPC" && x.Value == "012345678905");
        Assert.Contains(ids, x => x.Name == "EAN" && x.Value == "4006381333931");
        Assert.Contains(ids, x => x.Name == "MPN" && x.Value == "SHIRT-01");
        Assert.Contains(ids, x => x.Name == "Brand" && x.Value == "Acme");
        Assert.DoesNotContain(ids, x => x.Value == "DIFFERENT");
        Assert.DoesNotContain(IdentifierExtractor.Extract([], "https://www.amazon.com/dp/B0DR9Q1Q6L", "Acme Shirt", null),
            x => x.Name is "MPN" or "Brand" or "ISBN");
    }

    [Theory]
    [InlineData(null, "Book ISBN 978-0-06-339978-5", null, "9780063399785", "Title")]
    [InlineData(null, "Book", "ISBN: 0-306-40615-2", "0306406152", "Description")]
    [InlineData("https://example.com/book-9780063399785", "Book", null, "9780063399785", "SourceUrl")]
    public void Identifiers_read_each_evidence_location(string? url, string title, string? description, string expected, string from)
    {
        Assert.Contains(IdentifierExtractor.Extract([], url, title, description), x => x.Name == "ISBN" && x.Value == expected && x.FromName == from);
    }

    [Fact]
    public void User_value_wins_without_mutating_inputs()
    {
        var existing = new[] { new AspectInput("Author", "Tên đã duyệt", "user") };
        var input = WalmartBook();
        var before = JsonSerializer.Serialize(input);
        var result = AspectMapper.Map("Walmart", input, Books(), [], existing);
        Assert.Equal("Tên đã duyệt", Assert.Single(result.Mapped, x => x.AspectName == "Author").Value);
        Assert.Equal("user", result.Mapped.Single(x => x.AspectName == "Author").Source);
        Assert.Equal(before, JsonSerializer.Serialize(input));
        Assert.Contains(result.Unmapped, x => x.Name == "Brand");
    }

    [Fact]
    public async Task Map_endpoint_uses_product_defaults_cache_and_leaves_all_product_data_unchanged()
    {
        await using var factory = new CustomWebAppFactory();
        await factory.InitializeAsync();
        var (client, _, id, _) = await TestAuth.SeedListingContextAsync(factory);
        await SetBookAsync(factory, id);
        factory.FakeSell.AspectMetadata = Books();
        var before = await SnapshotAsync(factory, id);
        var body = await MapAsync(client, id);
        Assert.Equal("1234", body.GetProperty("categoryId").GetString());
        Assert.Equal("EBAY_GB", body.GetProperty("marketplaceId").GetString());
        Assert.Equal("Đề xuất — chưa lưu", body.GetProperty("label").GetString());
        Assert.Equal(9, body.GetProperty("aspects").GetArrayLength());
        Assert.Contains(body.GetProperty("mapped").EnumerateArray(), x => x.GetProperty("aspectName").GetString() == "Author" && x.GetProperty("value").GetString() == "Người dùng đã duyệt");
        Assert.Empty(body.GetProperty("missingRequired").EnumerateArray());
        Assert.NotEmpty(body.GetProperty("dropped").EnumerateArray());
        Assert.NotEmpty(body.GetProperty("unmapped").EnumerateArray());
        await MapAsync(client, id);
        Assert.Equal(1, factory.FakeSell.CategoryAspectCalls);
        Assert.All(factory.FakeSell.TaxonomyTokens, t => Assert.Equal("fake-application-token", t));
        Assert.Equal(before, await SnapshotAsync(factory, id));
        Assert.Equal(0, factory.FakeAi.AspectCalls);
    }

    [Fact]
    public async Task Map_endpoint_overrides_are_preview_only_and_validates_category()
    {
        await using var factory = new CustomWebAppFactory();
        await factory.InitializeAsync();
        var (client, _, id, _) = await TestAuth.SeedListingContextAsync(factory);
        await SetBookAsync(factory, id);
        var before = await SnapshotAsync(factory, id);
        var response = await client.PostAsJsonAsync($"/api/products/{id}/aspects/map", new { categoryId = "5678", marketplaceId = "EBAY_US" });
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("5678", body.GetProperty("categoryId").GetString());
        Assert.Equal("EBAY_US", body.GetProperty("marketplaceId").GetString());
        Assert.Equal(before, await SnapshotAsync(factory, id));
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync($"/api/products/{id}/aspects/map", new { categoryId = "9999" })).StatusCode);
    }

    [Theory]
    [InlineData("aspects/map")]
    [InlineData("ai/aspects")]
    public async Task Taxonomy_denial_never_borrows_a_shop_token(string route)
    {
        await using var factory = new CustomWebAppFactory();
        await factory.InitializeAsync();
        var (client, _, id, _) = await TestAuth.SeedListingContextAsync(factory);
        factory.FakeSell.ApplicationTaxonomyFailure = 403;
        var response = await client.PostAsJsonAsync($"/api/products/{id}/{route}", new { categoryId = "1234" });
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.NotEmpty(body.GetProperty("warnings").EnumerateArray());
        Assert.All(factory.FakeSell.TaxonomyTokens, t => Assert.Equal("fake-application-token", t));
        Assert.Equal(0, factory.FakeAi.AspectCalls);
    }

    [Fact]
    public async Task Ai_only_receives_empty_required_recommended_and_cannot_replace_user_or_mapped_values()
    {
        await using var factory = new CustomWebAppFactory();
        await factory.InitializeAsync();
        var (client, _, id, _) = await TestAuth.SeedListingContextAsync(factory);
        await SetBookAsync(factory, id);
        factory.FakeSell.AspectMetadata = [.. Books(), new() { Name = "Edition", Usage = "REQUIRED" },
            new() { Name = "Features", Usage = "RECOMMENDED" }, new() { Name = "Country of Origin" }];
        factory.FakeAi.Aspects = new() { ["Author"] = "Overwrite", ["Language"] = "French", ["Edition"] = "First Edition", ["Features"] = "Illustrated", ["Country of Origin"] = "USA" };
        var before = await SnapshotAsync(factory, id);
        var response = await client.PostAsJsonAsync($"/api/products/{id}/ai/aspects", new { });
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(new[] { "Edition" }, factory.FakeAi.LastAspectContext!.RequiredAspects);
        Assert.Equal(new[] { "Features" }, factory.FakeAi.LastAspectContext.RecommendedAspects);
        var suggestions = body.GetProperty("suggestions");
        Assert.False(suggestions.TryGetProperty("Author", out _));
        Assert.False(suggestions.TryGetProperty("Language", out _));
        Assert.False(suggestions.TryGetProperty("Country of Origin", out _));
        Assert.Equal("First Edition", suggestions.GetProperty("Edition").GetString());
        Assert.Equal("ai", body.GetProperty("source").GetString());
        Assert.Equal("Đề xuất AI — chưa lưu", body.GetProperty("label").GetString());
        Assert.Empty(body.GetProperty("missingRequiredAspects").EnumerateArray());
        Assert.Equal(before, await SnapshotAsync(factory, id));
    }

    [Fact]
    public async Task Ai_rejects_unsupported_values_and_skips_call_when_every_requested_aspect_is_filled()
    {
        await using var factory = new CustomWebAppFactory();
        await factory.InitializeAsync();
        var (client, _, id, _) = await TestAuth.SeedListingContextAsync(factory);
        await SetBookAsync(factory, id);
        factory.FakeSell.AspectMetadata = [.. Books(), new() { Name = "Edition", Usage = "REQUIRED" },
            new() { Name = "Features", Usage = "RECOMMENDED", Mode = "SELECTION_ONLY", Values = ["Illustrated"] }];
        factory.FakeAi.Aspects = new() { ["Edition"] = "Collector's Edition", ["Features"] = "Unrecognized" };
        var response = await client.PostAsJsonAsync($"/api/products/{id}/ai/aspects", new { });
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Empty(body.GetProperty("suggestions").EnumerateObject());
        Assert.Contains("Edition", body.GetProperty("missingRequiredAspects").EnumerateArray().Select(x => x.GetString()));
        Assert.NotEmpty(body.GetProperty("warnings").EnumerateArray());
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.ProductAspects.AddRange(new ProductAspect { Id = Guid.NewGuid(), ProductId = id, Name = "Edition", Value = "First Edition", Source = "user" },
                new ProductAspect { Id = Guid.NewGuid(), ProductId = id, Name = "Features", Value = "Illustrated", Source = "map" });
            await db.SaveChangesAsync();
        }
        (await client.PostAsJsonAsync($"/api/products/{id}/ai/aspects", new { })).EnsureSuccessStatusCode();
        Assert.Equal(1, factory.FakeAi.AspectCalls);
    }

    [Fact]
    public async Task Ai_cannot_infer_brand_or_mpn_from_unlabelled_title_words()
    {
        await using var factory = new CustomWebAppFactory();
        await factory.InitializeAsync();
        var (client, _, id, _) = await TestAuth.SeedListingContextAsync(factory);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.ProductAspects.RemoveRange(db.ProductAspects.Where(x => x.ProductId == id));
            await db.SaveChangesAsync();
        }
        factory.FakeSell.AspectMetadata = [new() { Name = "Brand", Required = true }, new() { Name = "MPN", Required = true }];
        factory.FakeAi.Aspects = new() { ["Brand"] = "Acme", ["MPN"] = "Widget" };
        var response = await client.PostAsJsonAsync($"/api/products/{id}/ai/aspects", new { categoryId = "1234" });
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Empty(body.GetProperty("suggestions").EnumerateObject());
        Assert.Equal(2, body.GetProperty("missingRequiredAspects").GetArrayLength());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Ai_author_and_publisher_need_explicit_labels_not_title_keywords(bool labelled)
    {
        await using var factory = new CustomWebAppFactory();
        await factory.InitializeAsync();
        var (client, _, id, _) = await TestAuth.SeedListingContextAsync(factory);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var product = await db.Products.SingleAsync(x => x.Id == id);
            product.Title = BookTitle;
            product.Description = labelled ? "Author: Gregory Maguire; Publisher: HarperCollins Publishers." : "A box set of novels.";
            db.ProductAspects.RemoveRange(db.ProductAspects.Where(x => x.ProductId == id));
            await db.SaveChangesAsync();
        }
        factory.FakeSell.AspectMetadata = [new() { Name = "Author", Required = true }, new() { Name = "Publisher", Required = true }];
        factory.FakeAi.Aspects = labelled ? new() { ["Author"] = "Gregory Maguire", ["Publisher"] = "HarperCollins Publishers" }
            : new() { ["Author"] = "Wicked", ["Publisher"] = "Series" };
        var response = await client.PostAsJsonAsync($"/api/products/{id}/ai/aspects", new { categoryId = "1234" });
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(labelled ? 2 : 0, body.GetProperty("suggestions").EnumerateObject().Count());
        Assert.Equal(labelled ? 0 : 2, body.GetProperty("missingRequiredAspects").GetArrayLength());
    }

    [Fact]
    public async Task Map_endpoint_requires_auth_and_hides_other_teams_before_reading_taxonomy()
    {
        await using var factory = new CustomWebAppFactory();
        await factory.InitializeAsync();
        var (_, _, id, _) = await TestAuth.SeedListingContextAsync(factory);
        var client = factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync($"/api/products/{id}/aspects/map", new { })).StatusCode);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var team = new Team { Id = Guid.NewGuid(), Name = "Other team", IsActive = true };
            var actor = new User { Id = Guid.NewGuid(), TeamId = team.Id, Email = "mapper-employee@example.com", DisplayName = "Mapper", Role = UserRole.Employee, IsActive = true };
            actor.PasswordHash = scope.ServiceProvider.GetRequiredService<IPasswordHasher<User>>().HashPassword(actor, "MapperTest123!");
            db.Teams.Add(team);
            db.Users.Add(actor);
            await db.SaveChangesAsync();
        }
        var token = await TestAuth.LoginAsync(client, "mapper-employee@example.com", "MapperTest123!");
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsJsonAsync($"/api/products/{id}/aspects/map", new { categoryId = "1234" })).StatusCode);
        Assert.Equal(0, factory.FakeSell.CategoryAspectCalls);
    }

    [Fact]
    public async Task Map_endpoint_without_shop_uses_snapshot_and_survives_malformed_snapshot()
    {
        await using var factory = new CustomWebAppFactory();
        await factory.InitializeAsync();
        var (client, _, id, _) = await TestAuth.SeedListingContextAsync(factory);
        await SetBookAsync(factory, id);
        factory.FakeSell.AspectMetadata = Books();
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.EbayAccounts.RemoveRange(db.EbayAccounts);
            db.ProductAspects.RemoveRange(db.ProductAspects.Where(x => x.ProductId == id && x.Source == "crawl"));
            await db.SaveChangesAsync();
        }
        var body = await MapAsync(client, id);
        Assert.Contains(body.GetProperty("mapped").EnumerateArray(), x => x.GetProperty("aspectName").GetString() == "Format" && x.GetProperty("value").GetString() == "Hardcover");
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            (await db.SourceProducts.SingleAsync()).ItemSpecificsJson = "{broken";
            await db.SaveChangesAsync();
        }
        body = await MapAsync(client, id);
        Assert.NotEmpty(body.GetProperty("warnings").EnumerateArray());
        Assert.Contains("Language", body.GetProperty("missingRequired").EnumerateArray().Select(x => x.GetString()));
    }

    private static async Task SetBookAsync(CustomWebAppFactory factory, Guid id)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var product = await db.Products.Include(p => p.Aspects).SingleAsync(p => p.Id == id);
        db.ProductAspects.RemoveRange(product.Aspects);
        product.Aspects = WalmartBook().Select(x => new ProductAspect { Id = Guid.NewGuid(), ProductId = id, Name = x.Name, Value = x.Value, Source = "crawl" }).ToList();
        product.Aspects.Add(new() { Id = Guid.NewGuid(), ProductId = id, Name = "Author", Value = "Người dùng đã duyệt", Source = "user" });
        product.Title = BookTitle;
        // Mô tả này chỉ là dữ liệu giả lập cho guard AI, không phải phần snapshot Walmart đã được xác minh.
        product.Description = "Edition: First Edition. Features: Illustrated.";
        product.CategoryId = "1234";
        product.MarketplaceId = "EBAY_GB";
        product.SourceProduct = new SourceProduct { Id = Guid.NewGuid(), TeamId = product.TeamId, Source = "Walmart", SourceUrl = BookUrl,
            Title = BookTitle, Description = product.Description, SourceProductId = "5383863898", Fingerprint = Guid.NewGuid().ToString(),
            ItemSpecificsJson = JsonSerializer.Serialize(WalmartBook().ToDictionary(x => x.Name, x => x.Value)) };
        db.ProductAspects.AddRange(product.Aspects);
        db.SourceProducts.Add(product.SourceProduct);
        await db.SaveChangesAsync();
    }

    private static async Task<string> SnapshotAsync(CustomWebAppFactory factory, Guid id)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var product = await db.Products.AsNoTracking().SingleAsync(p => p.Id == id);
        var aspects = await db.ProductAspects.AsNoTracking().Where(x => x.ProductId == id).OrderBy(x => x.Id).ToListAsync();
        var source = await db.SourceProducts.AsNoTracking().SingleOrDefaultAsync(x => x.Id == product.SourceProductId);
        return JsonSerializer.Serialize(new { product, aspects, source });
    }

    private static async Task<JsonElement> MapAsync(HttpClient client, Guid id)
    {
        var response = await client.PostAsJsonAsync($"/api/products/{id}/aspects/map", new { });
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }
}

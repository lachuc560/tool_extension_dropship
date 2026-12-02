using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace EbayManager.Api.Tests;

/// UI-10: tên hiển thị tùy chỉnh + số đếm listing/đơn 30 ngày cho bảng Stores
public class EbayAccountStoreTableTests : IClassFixture<CustomWebAppFactory>
{
    private readonly CustomWebAppFactory _factory;
    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    public EbayAccountStoreTableTests(CustomWebAppFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Rename_sets_trims_clears_and_validates_display_name()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        const string password = "EmployeePassword123";
        Guid storeId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<User>>();
            var team = new Team { Id = Guid.NewGuid(), Name = $"Rename {suffix}", IsActive = true };
            db.Teams.Add(team);
            var employee = new User
            {
                Id = Guid.NewGuid(),
                TeamId = team.Id,
                Email = $"rn-emp-{suffix}@example.com",
                DisplayName = "Nhân viên",
                Role = UserRole.Employee,
                IsActive = true
            };
            employee.PasswordHash = hasher.HashPassword(employee, password);
            db.Users.Add(employee);
            var store = new EbayAccount
            {
                Id = Guid.NewGuid(),
                TeamId = team.Id,
                Environment = "Sandbox",
                EbayUserId = $"rn-seller-{suffix}",
                StoreName = "Store gốc",
                Status = EbayAccountStatus.Active,
                ConnectedByUserId = employee.Id
            };
            db.EbayAccounts.Add(store);
            db.EbayAccountAssignments.Add(new EbayAccountAssignment
            {
                Id = Guid.NewGuid(),
                EbayAccountId = store.Id,
                UserId = employee.Id,
                AssignedByUserId = employee.Id
            });
            await db.SaveChangesAsync();
            storeId = store.Id;
        }

        var admin = await LoginClient(CustomWebAppFactory.AdminEmail, CustomWebAppFactory.AdminPassword);

        var renamed = await admin.PutAsJsonAsync($"/api/ebay-accounts/{storeId}/display-name", new { displayName = "  Shop US chính  " });
        Assert.Equal(HttpStatusCode.OK, renamed.StatusCode);
        var dto = await renamed.Content.ReadFromJsonAsync<JsonElement>(Json);
        Assert.Equal("Shop US chính", dto.GetProperty("displayName").GetString());

        // Quá 120 ký tự → 400
        var tooLong = await admin.PutAsJsonAsync($"/api/ebay-accounts/{storeId}/display-name", new { displayName = new string('a', 121) });
        Assert.Equal(HttpStatusCode.BadRequest, tooLong.StatusCode);

        // Chuỗi rỗng = xóa tên tùy chỉnh, quay về StoreName
        var cleared = await admin.PutAsJsonAsync($"/api/ebay-accounts/{storeId}/display-name", new { displayName = "   " });
        Assert.Equal(HttpStatusCode.OK, cleared.StatusCode);
        var clearedDto = await cleared.Content.ReadFromJsonAsync<JsonElement>(Json);
        Assert.Equal(JsonValueKind.Null, clearedDto.GetProperty("displayName").ValueKind);

        // Employee được gán store vẫn KHÔNG được đổi tên (quyền quản lý team)
        var employeeClient = await LoginClient($"rn-emp-{suffix}@example.com", password);
        var forbidden = await employeeClient.PutAsJsonAsync($"/api/ebay-accounts/{storeId}/display-name", new { displayName = "Hack" });
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
    }

    [Fact]
    public async Task List_returns_listing_count_and_order_count_30d()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        Guid storeId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var team = new Team { Id = Guid.NewGuid(), Name = $"Counts {suffix}", IsActive = true };
            db.Teams.Add(team);
            var store = new EbayAccount
            {
                Id = Guid.NewGuid(),
                TeamId = team.Id,
                Environment = "Sandbox",
                EbayUserId = $"ct-seller-{suffix}",
                StoreName = "Store đếm",
                Status = EbayAccountStatus.Active,
                ConnectedByUserId = Guid.NewGuid()
            };
            db.EbayAccounts.Add(store);
            var product = new Product
            {
                Id = Guid.NewGuid(),
                TeamId = team.Id,
                Sku = $"CT-{suffix}",
                Title = "SP đếm",
                SalePrice = 10m,
                Currency = "USD",
                Quantity = 1,
                Status = ProductStatus.Ready
            };
            db.Products.Add(product);
            for (var i = 0; i < 2; i++)
            {
                db.Listings.Add(new Listing
                {
                    Id = Guid.NewGuid(),
                    TeamId = team.Id,
                    ProductId = product.Id,
                    EbayAccountId = store.Id,
                    CreatedByUserId = Guid.NewGuid(),
                    Sku = $"CT-{suffix}-{i}",
                    Price = 10m
                });
            }

            db.EbayOrders.Add(new EbayOrder
            {
                Id = Guid.NewGuid(),
                TeamId = team.Id,
                EbayAccountId = store.Id,
                EbayOrderId = $"ct-new-{suffix}",
                Total = 20m,
                OrderDate = DateTimeOffset.UtcNow.AddDays(-2)
            });
            db.EbayOrders.Add(new EbayOrder
            {
                Id = Guid.NewGuid(),
                TeamId = team.Id,
                EbayAccountId = store.Id,
                EbayOrderId = $"ct-old-{suffix}",
                Total = 20m,
                OrderDate = DateTimeOffset.UtcNow.AddDays(-45)
            });
            await db.SaveChangesAsync();
            storeId = store.Id;
        }

        var admin = await LoginClient(CustomWebAppFactory.AdminEmail, CustomWebAppFactory.AdminPassword);
        var listed = await admin.GetFromJsonAsync<JsonElement>("/api/ebay-accounts", Json);
        var row = listed.EnumerateArray().Single(item => item.GetProperty("id").GetGuid() == storeId);
        Assert.Equal(2, row.GetProperty("listingCount").GetInt32());
        Assert.Equal(1, row.GetProperty("orderCount30d").GetInt32());
    }

    private async Task<HttpClient> LoginClient(string email, string password)
    {
        var client = _factory.CreateClient();
        var response = await client.PostAsJsonAsync("/api/auth/login", new { email, password });
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(Json);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", body.GetProperty("accessToken").GetString());
        return client;
    }
}

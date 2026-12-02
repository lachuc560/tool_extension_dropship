using EbayManager.Api.Common.Security;
using EbayManager.Api.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace EbayManager.Api.Data;

public static class SeedData
{
    public static async Task EnsureSeededAsync(
        AppDbContext db,
        IConfiguration configuration,
        IPasswordHasher<User> passwordHasher,
        CancellationToken cancellationToken = default)
    {
        var email = configuration["SEED_ADMIN_EMAIL"]
            ?? configuration["Seed:AdminEmail"]
            ?? "admin@ebaymanager.local";
        email = email.Trim().ToLowerInvariant();

        var password = configuration["SEED_ADMIN_PASSWORD"]
            ?? configuration["Seed:AdminPassword"];
        if (string.IsNullOrWhiteSpace(password))
        {
            throw new InvalidOperationException(
                "SEED_ADMIN_PASSWORD is missing. Set it in .env before starting the API.");
        }

        var environment = configuration["ASPNETCORE_ENVIRONMENT"] ?? configuration["DOTNET_ENVIRONMENT"];
        if (string.Equals(environment, "Production", StringComparison.OrdinalIgnoreCase)
            && DefaultPasswords.IsForbidden(password))
        {
            throw new InvalidOperationException(
                "SEED_ADMIN_PASSWORD must not be a default/placeholder password in Production.");
        }

        var name = configuration["SEED_ADMIN_NAME"]
            ?? configuration["Seed:AdminName"]
            ?? "System Admin";

        var existing = await db.Users.FirstOrDefaultAsync(u => u.Email == email, cancellationToken);
        if (existing is null)
        {
            var admin = new User
            {
                Id = Guid.NewGuid(),
                Email = email,
                DisplayName = name,
                Role = UserRole.SystemAdmin,
                TeamId = null,
                IsActive = true,
                CreatedAt = DateTimeOffset.UtcNow
            };
            admin.PasswordHash = passwordHasher.HashPassword(admin, password);
            db.Users.Add(admin);
            db.AuditLogs.Add(new AuditLog
            {
                Id = Guid.NewGuid(),
                ActorUserId = admin.Id,
                Action = "seed.admin",
                EntityType = nameof(User),
                EntityId = admin.Id.ToString(),
                CreatedAt = DateTimeOffset.UtcNow
            });
            await db.SaveChangesAsync(cancellationToken);
        }
        else if (string.Equals(configuration["ASPNETCORE_ENVIRONMENT"], "Testing", StringComparison.OrdinalIgnoreCase)
                 && !string.Equals(existing.DisplayName, name, StringComparison.Ordinal))
        {
            existing.DisplayName = name;
            await db.SaveChangesAsync(cancellationToken);
        }

        if (!await db.Teams.AnyAsync(cancellationToken))
        {
            db.Teams.Add(new Team
            {
                Id = Guid.NewGuid(),
                Name = "Cửa hàng chính",
                IsActive = true,
                CreatedAt = DateTimeOffset.UtcNow
            });
            await db.SaveChangesAsync(cancellationToken);
        }
    }
}

using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using EbayManager.Api.Integrations.Ai;
using EbayManager.Api.Integrations.Ebay;
using EbayManager.Api.Integrations.Images;
using EbayManager.Api.Integrations.Zik;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace EbayManager.Api.Tests;

public class CustomWebAppFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string AdminEmail = "admin@ebaymanager.local";
    public const string AdminPassword = "AdminTestPassword123!";

    public FakeEbayAuthClient FakeEbay { get; } = new();
    public bool UseRealEbayAuth { get; init; }
    public FakeEbaySellClient FakeSell { get; } = new();
    public FakeAiTextClient FakeAi { get; } = new();
    public FakeAiTextTargets FakeAiTargets { get; } = new();
    public FakeAiKeyVerifier FakeAiKeyCheck { get; } = new();
    /// <summary>Tệp khóa AI của test (tạm, mã hóa bằng khóa test) — không ghi vào keys/ của repo.</summary>
    public string AiKeysPath { get; } = Path.Combine(Path.GetTempPath(), $"ebay-manager-ai-keys-{Guid.NewGuid():N}.json");
    /// <summary>Thư mục media của test (tạm) — không ghi ảnh vào repo.</summary>
    public string MediaRoot { get; } = Path.Combine(Path.GetTempPath(), $"ebay-manager-media-{Guid.NewGuid():N}");
    public FakeImageDownloader FakeImages { get; } = new();
    public FakeImageHost FakeHost { get; } = new();
    public FakeMainPhotoAiProcessor FakeAiPhotos { get; } = new();
    public FakeNotificationPublicKeyClient FakePublicKeys { get; } = new();
    public FakeZikClient FakeZik { get; } = new();
    // Chỉ code ZIK/Trending đọc TimeProvider; để giờ thật làm mốc, test nào cần thì dịch Clock.Now.
    internal FakeTime Clock { get; } = new() { Now = DateTimeOffset.UtcNow };
    public TestLogSink Logs { get; } = new();

    public CustomWebAppFactory()
    {
        Environment.SetEnvironmentVariable("ASPNETCORE_ENVIRONMENT", "Testing");
        Environment.SetEnvironmentVariable("JWT_SECRET", "TEST_ONLY_SECRET_MUST_BE_AT_LEAST_32_CHARS!!");
        Environment.SetEnvironmentVariable("SEED_ADMIN_EMAIL", AdminEmail);
        Environment.SetEnvironmentVariable("SEED_ADMIN_PASSWORD", AdminPassword);
        Environment.SetEnvironmentVariable("FRONTEND_ORIGIN", "http://localhost:5173");
        Environment.SetEnvironmentVariable("TOKEN_ENCRYPTION_KEY", "TEST_TOKEN_ENCRYPTION_KEY_32B!!!");
        Environment.SetEnvironmentVariable("EBAY_CLIENT_ID", "test-client-id");
        Environment.SetEnvironmentVariable("EBAY_CLIENT_SECRET", "test-client-secret-do-not-log");
        Environment.SetEnvironmentVariable("EBAY_RU_NAME", "TestRuName-Sandbox");
        Environment.SetEnvironmentVariable("EBAY_ENVIRONMENT", "Sandbox");
        Environment.SetEnvironmentVariable("EBAY_NOTIFICATION_VERIFICATION_TOKEN", "test-webhook-token");
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("TEST_DB_NAME", $"EbayManagerTests-{Guid.NewGuid():N}");
        builder.UseSetting("JWT_SECRET", "TEST_ONLY_SECRET_MUST_BE_AT_LEAST_32_CHARS!!");
        builder.UseSetting("JWT_ISSUER", "EbayManager");
        builder.UseSetting("JWT_AUDIENCE", "EbayManager");
        builder.UseSetting("SEED_ADMIN_EMAIL", AdminEmail);
        builder.UseSetting("SEED_ADMIN_PASSWORD", AdminPassword);
        builder.UseSetting("FRONTEND_ORIGIN", "http://localhost:5173");
        builder.UseSetting("TOKEN_ENCRYPTION_KEY", "TEST_TOKEN_ENCRYPTION_KEY_32B!!!");
        builder.UseSetting("MEDIA_ROOT", MediaRoot);
        builder.UseSetting("EBAY_CLIENT_ID", "test-client-id");
        builder.UseSetting("EBAY_CLIENT_SECRET", "test-client-secret-do-not-log");
        builder.UseSetting("EBAY_RU_NAME", "TestRuName-Sandbox");
        builder.UseSetting("EBAY_ENVIRONMENT", "Sandbox");
        builder.UseSetting("EBAY_NOTIFICATION_VERIFICATION_TOKEN", "test-webhook-token");
        builder.ConfigureTestServices(services =>
        {
            if (!UseRealEbayAuth) services.RemoveAll<IEbayAuthClient>();
            services.RemoveAll<IEbaySellClient>();
            services.RemoveAll<IEbayNotificationPublicKeyClient>();
            services.RemoveAll<IAiTextClient>();
            services.RemoveAll<IImageDownloader>();
            services.RemoveAll<IImageHost>();
            services.RemoveAll<IMainPhotoAiProcessor>();
            services.AddSingleton(FakeEbay);
            if (!UseRealEbayAuth) services.AddSingleton<IEbayAuthClient>(FakeEbay);
            services.AddSingleton(FakeSell);
            services.AddSingleton<IEbaySellClient>(FakeSell);
            services.AddSingleton(FakePublicKeys);
            services.AddSingleton<IEbayNotificationPublicKeyClient>(FakePublicKeys);
            services.AddSingleton(FakeAi);
            services.AddSingleton<IAiTextClient>(FakeAi);
            services.RemoveAll<IAiKeyStore>();
            services.AddSingleton<IAiKeyStore>(sp => new FileAiKeyStore(sp.GetRequiredService<EbayManager.Api.Common.Security.ITokenProtector>(), AiKeysPath,
                sp.GetRequiredService<ILogger<FileAiKeyStore>>()));
            services.RemoveAll<IAiKeyVerifier>();
            services.AddSingleton<IAiKeyVerifier>(FakeAiKeyCheck);
            services.RemoveAll<IAiTextTargets>();
            services.AddSingleton(FakeAiTargets);
            services.AddSingleton<IAiTextTargets>(FakeAiTargets);
            services.AddSingleton(FakeImages);
            services.AddSingleton<IImageDownloader>(FakeImages);
            services.AddSingleton(FakeHost);
            services.AddSingleton<IImageHost>(FakeHost);
            services.AddSingleton(FakeAiPhotos);
            services.AddSingleton<IMainPhotoAiProcessor>(FakeAiPhotos);
            services.RemoveAll<IZikClient>();
            services.AddSingleton(FakeZik);
            services.AddSingleton<IZikClient>(FakeZik);
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(Clock);
            FakeZik.Clock = () => Clock.GetUtcNow();
            services.AddSingleton(Logs);
            services.AddSingleton<ILoggerProvider>(new TestLoggerProvider(Logs));
        });
    }

    public async Task InitializeAsync()
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<User>>();
        var config = scope.ServiceProvider.GetRequiredService<Microsoft.Extensions.Configuration.IConfiguration>();
        await db.Database.EnsureCreatedAsync();
        await SeedData.EnsureSeededAsync(db, config, hasher);
    }

    async Task IAsyncLifetime.DisposeAsync()
    {
        await DisposeAsync();
    }
}

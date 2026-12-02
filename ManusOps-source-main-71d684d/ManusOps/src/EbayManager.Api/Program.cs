using System.Text;
using System.Threading.RateLimiting;
using EbayManager.Api.BackgroundJobs;
using EbayManager.Api.Common.Authorization;
using EbayManager.Api.Common.Cache;
using EbayManager.Api.Common.Configuration;
using EbayManager.Api.Common.Errors;
using EbayManager.Api.Common.Health;
using EbayManager.Api.Common.Jwt;
using EbayManager.Api.Common.Security;
using EbayManager.Api.Data;
using EbayManager.Api.Entities;
using EbayManager.Api.Features.Ai;
using EbayManager.Api.Features.AlertRules;
using EbayManager.Api.Features.Auth;
using EbayManager.Api.Features.ApiKeys;
using EbayManager.Api.Features.EbayAccounts;
using EbayManager.Api.Features.Inbox;
using EbayManager.Api.Features.ListingTemplates;
using EbayManager.Api.Features.Listings;
using EbayManager.Api.Features.Orders;
using EbayManager.Api.Features.Products;
using EbayManager.Api.Features.SourceProducts;
using EbayManager.Api.Features.Trending;
using EbayManager.Api.Hubs;
using EbayManager.Api.Integrations.Ai;
using EbayManager.Api.Integrations.Ebay;
using EbayManager.Api.Integrations.Images;
using EbayManager.Api.Integrations.Zik;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Hangfire;
using Hangfire.MemoryStorage;
using Hangfire.PostgreSql;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.IdentityModel.Tokens;
using StackExchange.Redis;

EnvFile.LoadNearest();
var builder = WebApplication.CreateBuilder(args);
builder.Configuration.AddEnvironmentVariables();

var isTesting = builder.Environment.IsEnvironment("Testing");
var frontendOrigin = builder.Configuration["FRONTEND_ORIGIN"]
    ?? builder.Configuration["Frontend:Origin"]
    ?? "http://localhost:5173";

builder.Services.AddControllers()
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase;
        options.JsonSerializerOptions.Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping;
    });
builder.Services.AddHttpContextAccessor();
builder.Services.AddOpenApi();

var jwtSecret = builder.Configuration["JWT_SECRET"] ?? builder.Configuration["Jwt:Secret"] ?? string.Empty;
if (isTesting && string.IsNullOrWhiteSpace(jwtSecret))
{
    jwtSecret = "TEST_ONLY_SECRET_MUST_BE_AT_LEAST_32_CHARS!!";
}

if (!isTesting && jwtSecret.Length < 32)
{
    throw new InvalidOperationException("JWT_SECRET must be at least 32 characters. Set it in .env.");
}

builder.Services.Configure<JwtOptions>(options =>
{
    options.Issuer = builder.Configuration["JWT_ISSUER"] ?? builder.Configuration["Jwt:Issuer"] ?? "EbayManager";
    options.Audience = builder.Configuration["JWT_AUDIENCE"] ?? builder.Configuration["Jwt:Audience"] ?? "EbayManager";
    options.Secret = jwtSecret;
    options.ExpiryMinutes = int.TryParse(builder.Configuration["JWT_EXPIRY_MINUTES"], out var minutes)
        ? minutes
        : builder.Configuration.GetValue("Jwt:ExpiryMinutes", 480);
});

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateIssuerSigningKey = true,
            ValidateLifetime = true,
            ValidIssuer = builder.Configuration["JWT_ISSUER"] ?? builder.Configuration["Jwt:Issuer"] ?? "EbayManager",
            ValidAudience = builder.Configuration["JWT_AUDIENCE"] ?? builder.Configuration["Jwt:Audience"] ?? "EbayManager",
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSecret)),
            ClockSkew = TimeSpan.FromMinutes(1)
        };
        options.Events = new JwtBearerEvents
        {
            OnTokenValidated = async context =>
            {
                var current = context.HttpContext.RequestServices.GetRequiredService<CurrentUserService>();
                try { await current.ValidateAsync(context.Principal, context.HttpContext.RequestAborted); }
                catch (AppException exception) { context.Fail(exception.Message); }
            },
            OnMessageReceived = context =>
            {
                var accessToken = context.Request.Query["access_token"];
                if (!string.IsNullOrEmpty(accessToken) && context.HttpContext.Request.Path.StartsWithSegments("/hubs"))
                {
                    context.Token = accessToken;
                }

                if (context.Request.Path.StartsWithSegments("/media") && !context.Request.Headers.ContainsKey("Authorization")
                    && context.Request.Cookies.TryGetValue(AuthController.MediaCookieName, out var mediaToken))
                    context.Token = mediaToken;

                return Task.CompletedTask;
            }
        };
    });
builder.Services.AddAuthorization();
builder.Services.AddSignalR();

builder.Services.AddDbContext<AppDbContext>(options =>
{
    if (isTesting)
    {
        var testDbName = builder.Configuration["TEST_DB_NAME"] ?? $"EbayManagerTests-{Guid.NewGuid():N}";
        options.UseInMemoryDatabase(testDbName);
        return;
    }

    var connectionString = BuildPostgresConnectionString(builder.Configuration);
    options.UseNpgsql(connectionString);
    options.ConfigureWarnings(warnings => warnings.Ignore(RelationalEventId.PendingModelChangesWarning));
});

if (!isTesting)
{
    var redisConnection = builder.Configuration["REDIS_CONNECTION"] ?? "localhost:6379";
    builder.Services.AddSingleton<IConnectionMultiplexer>(_ => ConnectionMultiplexer.Connect(redisConnection));
}

builder.Services.AddScoped<IPasswordHasher<User>, PasswordHasher<User>>();
builder.Services.AddSingleton<JwtTokenService>();
builder.Services.AddScoped<AuthService>();
builder.Services.AddScoped<CurrentUserService>();
builder.Services.AddScoped<EbayAccountService>();
builder.Services.AddScoped<EbayManager.Api.Features.Ebay.EbayTaxonomyService>();
builder.Services.AddScoped<ApiKeyService>();
builder.Services.AddScoped<SourceProductService>();
builder.Services.AddScoped<ProductService>();
builder.Services.AddScoped<ProductBulkService>();
builder.Services.AddScoped<ProductVariantsService>();
builder.Services.AddScoped<AiSuggestionService>();
builder.Services.AddScoped<ProductAspectMappingService>();
builder.Services.AddScoped<AlertRuleService>();
builder.Services.AddScoped<AlertEvaluationService>();
builder.Services.AddScoped<AlertEvaluationJob>();
builder.Services.AddScoped<InAppAlertService>();
builder.Services.AddScoped<ListingTemplateService>();
builder.Services.AddScoped<EbayManager.Api.Features.EbayCsv.EbayCsvService>();
builder.Services.AddScoped<EbayManager.Api.Features.EbayCsv.EbayCsvAiService>();
builder.Services.Configure<EbayManager.Api.Features.CsvStudio.CsvStudioOptions>(options =>
{
    var baseUrl = builder.Configuration["CSV_STUDIO_URL"];
    if (!string.IsNullOrWhiteSpace(baseUrl)) options.BaseUrl = baseUrl.Trim();
    var explicitSecret = builder.Configuration["CSV_STUDIO_INTERNAL_SECRET"];
    options.InternalSecret = !string.IsNullOrWhiteSpace(explicitSecret)
        ? explicitSecret.Trim()
        : EbayManager.Api.Features.CsvStudio.CsvStudioOptions.DeriveInternalSecret(jwtSecret);
});
builder.Services.AddHttpClient(EbayManager.Api.Features.CsvStudio.CsvStudioOptions.HttpClientName, client =>
{
    client.Timeout = TimeSpan.FromSeconds(125);
});
builder.Services.AddScoped<EbayManager.Api.Features.CsvStudio.CsvStudioDropshipSyncService>();
builder.Services.AddScoped<ListingService>();
builder.Services.AddScoped<ListingPublishJob>();
builder.Services.AddScoped<ListingSyncJob>();
builder.Services.AddScoped<OrderService>();
builder.Services.AddScoped<OrderSyncJob>();
builder.Services.AddScoped<EbayManager.Api.Features.EbayAccounts.AccountSyncNowService>();
builder.Services.AddScoped<EbayManager.Api.Features.EbayAccounts.AccountSyncNowJob>();
builder.Services.AddScoped<EbayManager.Api.Features.Finance.CogsService>();
builder.Services.AddScoped<EbayManager.Api.Features.Finance.FinanceSyncService>();
builder.Services.AddScoped<EbayManager.Api.Features.Finance.FinanceSyncJob>();
builder.Services.AddScoped<EbayManager.Api.Features.Finance.FinanceReportService>();
builder.Services.AddScoped<EbayManager.Api.Features.Analytics.AnalyticsService>();
builder.Services.AddScoped<EbayManager.Api.Features.Tasks.WorkTaskService>();
builder.Services.AddScoped<InboxService>();
builder.Services.AddScoped<MacroService>();
builder.Services.AddScoped<InboxPollJob>();
builder.Services.AddSingleton<IRealtimeNotifier, SignalRRealtimeNotifier>();
builder.Services.AddHttpClient<IEbayNotificationPublicKeyClient, EbayNotificationPublicKeyClient>();
builder.Services.AddScoped<IEbayWebhookVerifier, EbayWebhookVerifier>();
builder.Services.AddSingleton<IAiKeyStore>(sp => new FileAiKeyStore(sp.GetRequiredService<ITokenProtector>(),
    FileAiKeyStore.ResolvePath(builder.Configuration, builder.Environment), sp.GetRequiredService<ILogger<FileAiKeyStore>>()));
builder.Services.AddHttpClient<IAiKeyVerifier, HttpAiKeyVerifier>(client => client.Timeout = TimeSpan.FromSeconds(15));
builder.Services.AddScoped<IAiTextTargets, DbAiTextTargets>();
builder.Services.AddScoped<EbayManager.Api.Features.AiStudio.AiStudioService>();
builder.Services.AddSingleton<EbayManager.Api.Integrations.Media.IMediaStore>(
    new EbayManager.Api.Integrations.Media.FileMediaStore(EbayManager.Api.Integrations.Media.FileMediaStore.ResolveRoot(builder.Configuration, builder.Environment)));
builder.Services.AddScoped<EbayManager.Api.Features.AiStudio.MockupService>();
builder.Services.AddScoped<EbayManager.Api.Features.AiStudio.AiStudioBatchService>();
builder.Services.AddScoped<EbayManager.Api.Features.AiStudio.AiStudioBatchJob>();
builder.Services.AddHttpClient<IAiTextClient, HttpAiTextClient>();
builder.Services.AddHttpClient<IEbaySellClient, EbaySellClient>();
builder.Services.AddSingleton<ImageNormalizer>();
builder.Services.AddScoped<ImageProcessingService>();
builder.Services.AddScoped<ProductEnrichmentService>();
builder.Services.AddScoped<ProductEnrichmentJob>();
builder.Services.AddScoped<EbayManager.Api.Features.Products.ProductBulkJob>();
builder.Services.Configure<ImageProcessingOptions>(options =>
{
    options.CloudflareAccountId = builder.Configuration["CLOUDFLARE_ACCOUNT_ID"] ?? string.Empty;
    options.CloudflareApiToken = builder.Configuration["CLOUDFLARE_IMAGES_TOKEN"] ?? string.Empty;
    options.CloudflareDeliveryBase = builder.Configuration["CLOUDFLARE_IMAGES_DELIVERY_BASE"] ?? string.Empty;
    options.AiEndpoint = builder.Configuration["AI_IMAGE_ENDPOINT"] ?? string.Empty;
    options.AiApiKey = builder.Configuration["AI_API_KEY"] ?? string.Empty;
    options.AiModel = builder.Configuration["AI_IMAGE_MODEL"] ?? options.AiModel;
    if (!string.IsNullOrWhiteSpace(builder.Configuration["AI_IMAGE_PROMPT"]))
    {
        options.AiPrompt = builder.Configuration["AI_IMAGE_PROMPT"]!;
    }
});
builder.Services.AddHttpClient<IImageDownloader, ImageDownloader>()
    .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
    {
        AllowAutoRedirect = false,
        ConnectTimeout = TimeSpan.FromSeconds(10),
        // Kiểm lại IP ngay lúc mở socket — chặn DNS rebinding (AUDIT-BAO-MAT-20261104).
        ConnectCallback = EbayManager.Api.Common.Http.UrlSafety.ConnectToPublicAddressAsync
    });
builder.Services.AddHttpClient<IImageHost, CloudflareImagesClient>();
builder.Services.AddHttpClient<IMainPhotoAiProcessor, HttpMainPhotoAiProcessor>();

var encryptionKey = TokenEncryptionKey.LoadAndPersist(builder.Configuration, builder.Environment);
builder.Services.AddSingleton<ITokenProtector>(_ => new TokenProtector(encryptionKey));

// ZIK Analytics (nguồn trending, tài khoản trả phí của Minsu — spec 2026-10-10-zik-trending-design.md).
builder.Services.TryAddSingleton(TimeProvider.System);
builder.Services.Configure<ZikOptions>(options =>
{
    options.Email = builder.Configuration["ZIK_EMAIL"] ?? string.Empty;
    options.Password = builder.Configuration["ZIK_PASSWORD"] ?? string.Empty;
    if (!string.IsNullOrWhiteSpace(builder.Configuration["ZIK_BASE_URL"])) options.BaseUrl = builder.Configuration["ZIK_BASE_URL"]!;
});
builder.Services.AddScoped<IZikSessionStore, DbZikSessionStore>();
builder.Services.AddSingleton<ZikPacer>();
// Cookie tự quản trong ZikClient (lưu DB được) → handler không giữ cookie chung.
builder.Services.AddHttpClient<IZikClient, ZikClient>()
    .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { UseCookies = false, AutomaticDecompression = System.Net.DecompressionMethods.All });
builder.Services.AddScoped<ZikService>();
builder.Services.AddScoped<TrendingItemStore>();
builder.Services.AddScoped<EbayManager.Api.Features.Trending.Research.ResearchCatalog>();
builder.Services.AddScoped<EbayManager.Api.Features.Trending.Research.AgentTaskService>();
builder.Services.AddScoped<EbayManager.Api.Features.Trending.Research.ResearchRunner>();
builder.Services.AddScoped<EbayManager.Api.Features.Trending.Research.ResearchSources>();
builder.Services.AddScoped<EbayManager.Api.Features.Trending.Research.ResearchTickJob>();
builder.Services.AddScoped<EbayManager.Api.Features.Trending.Research.CatalogRunner>();
builder.Services.AddScoped<EbayManager.Api.Features.Trending.Research.CatalogTickJob>();
builder.Services.AddScoped<EbayManager.Api.Features.Trending.WalmartZikImporter>();
builder.Services.AddScoped<EbayManager.Api.Features.Trending.Research.ResearchRescoreJob>();
builder.Services.AddScoped<EbayManager.Api.Features.Trending.Research.ResearchNightlyJob>();
builder.Services.AddScoped<EbayManager.Api.Features.Trending.Research.ResearchQueryService>();
builder.Services.AddScoped<EbayManager.Api.Features.Trending.Agent.AgentApiService>();
builder.Services.AddScoped<TrendingImportLinker>();
builder.Services.AddScoped<TrendingQueryService>();
builder.Services.AddScoped<ZikSyncJob>();
builder.Services.AddScoped<ZikAutoScanJob>();

builder.Services.Configure<EbayAuthOptions>(options =>
{
    options.Environment = builder.Configuration["EBAY_ENVIRONMENT"] ?? "Sandbox";
    options.ClientId = builder.Configuration["EBAY_CLIENT_ID"] ?? string.Empty;
    options.ClientSecret = builder.Configuration["EBAY_CLIENT_SECRET"] ?? string.Empty;
    options.RuName = builder.Configuration["EBAY_RU_NAME"] ?? string.Empty;
    options.Scopes = builder.Configuration["EBAY_SCOPES"] ?? EbayAuthOptions.DefaultScopes;
    options.AllowProduction = builder.Configuration.GetValue("ALLOW_EBAY_PRODUCTION", false);
});
// Cache application token/semaphore nằm trong auth client nên phải sống qua các request.
// Client dùng lâu dài vẫn đổi kết nối định kỳ để nhận DNS mới của eBay.
builder.Services.AddHttpClient<EbayAuthClient>()
    .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(5) })
    .SetHandlerLifetime(Timeout.InfiniteTimeSpan);
builder.Services.AddSingleton<IEbayAuthClient>(sp => sp.GetRequiredService<EbayAuthClient>());

var hangfireConnection = isTesting ? null : BuildPostgresConnectionString(builder.Configuration);
builder.Services.AddHangfire(config =>
{
    config.SetDataCompatibilityLevel(CompatibilityLevel.Version_180);
    config.UseSimpleAssemblyNameTypeSerializer();
    config.UseRecommendedSerializerSettings();
    if (isTesting || string.IsNullOrWhiteSpace(hangfireConnection))
    {
        config.UseMemoryStorage();
    }
    else
    {
        config.UsePostgreSqlStorage(options => options.UseNpgsqlConnection(hangfireConnection));
    }
});
if (!isTesting)
{
    builder.Services.AddHangfireServer();
    builder.Services.AddHostedService<HangfireRecurringJobs>();
}

if (isTesting)
{
    builder.Services.AddSingleton<IOauthStateStore, MemoryOAuthStateStore>();
}
else
{
    builder.Services.AddSingleton<IOauthStateStore, RedisOAuthStateStore>();
}
builder.Services.AddHealthChecks()
    .AddCheck<DatabaseHealthCheck>("database")
    .AddCheck<RedisHealthCheck>("redis");

var allowedOrigins = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
foreach (var origin in (frontendOrigin ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
{
    allowedOrigins.Add(origin.TrimEnd('/'));
}

var publicUrl = builder.Configuration["PUBLIC_URL"];
if (!string.IsNullOrWhiteSpace(publicUrl))
{
    allowedOrigins.Add(publicUrl.Trim().TrimEnd('/'));
}

builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor
        | ForwardedHeaders.XForwardedProto
        | ForwardedHeaders.XForwardedHost;
    // Production chạy sau hai lớp proxy: Caddy → nginx → API. Caddy ghi X-Forwarded-For = IP client,
    // nginx nối thêm IP của Caddy nên header tới API là "client, caddy". ForwardLimit mặc định = 1 chỉ
    // đọc phần tử ngoài cùng bên phải (IP Caddy) → mọi rate limit theo IP gộp thành một bucket chung.
    options.ForwardLimit = 2;
    options.KnownIPNetworks.Clear();
    options.KnownProxies.Clear();
});

builder.Services.AddCors(options =>
{
    options.AddPolicy("frontend", policy =>
    {
        policy.SetIsOriginAllowed(origin =>
                allowedOrigins.Contains(origin.TrimEnd('/'))
                || origin.StartsWith("chrome-extension://", StringComparison.OrdinalIgnoreCase))
            .AllowAnyHeader()
            .AllowAnyMethod();
    });
});

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("login", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = isTesting ? 1000 : 10,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0
            }));
    options.AddPolicy("oauth-callback", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = isTesting ? 1000 : 30,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0
            }));
    options.AddPolicy("import", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = isTesting ? 1000 : 30,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0
            }));
    // Ảnh AI Studio (cắt viền, tải lên, dựng mockup — mỗi lệnh giải mã ảnh): đủ cho dựng hàng loạt 50 sản phẩm, chặn dồn lệnh làm hết RAM.
    options.AddPolicy("media", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = isTesting ? 1000 : 150,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0
            }));
    options.AddPolicy("webhook", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = isTesting ? 1000 : 60,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0
            }));
});

if (!isTesting && builder.Environment.IsProduction())
{
    if (string.IsNullOrWhiteSpace(publicUrl) || !publicUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
    {
        throw new InvalidOperationException("Production requires PUBLIC_URL starting with https://. Do not expose the app over HTTP.");
    }

    if (DefaultPasswords.IsForbidden(builder.Configuration["SEED_ADMIN_PASSWORD"]))
    {
        throw new InvalidOperationException("SEED_ADMIN_PASSWORD must not be a default/placeholder password in Production.");
    }
}

var app = builder.Build();

if (!isTesting)
{
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<User>>();
    await db.Database.MigrateAsync();
    await SeedData.EnsureSeededAsync(db, app.Configuration, hasher);
    await EbayManager.Api.Features.AiStudio.MockupSeed.EnsureAsync(db, CancellationToken.None);
}

app.UseForwardedHeaders();
// Ảnh của app trên VPS (mockup ảnh chính, template, thư viện ảnh): công khai ở /media — tên tệp GUID; eBay tải ảnh chính từ đây.
app.UseMiddleware<ExceptionHandlingMiddleware>();
app.UseCors("frontend");
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
if (app.Environment.IsDevelopment())
{
    app.UseHangfireDashboard("/hangfire", new DashboardOptions
    {
        Authorization = [new HangfireDevOnlyFilter()]
    });
}
app.MapControllers();
app.MapHub<AppHub>(AppHub.Path);
app.MapHealthChecks("/health");
app.MapGet("/", (HttpContext context, IConfiguration configuration) =>
{
    var frontend = configuration["FRONTEND_ORIGIN"] ?? "http://localhost:5173";
    if (AcceptsHtml(context.Request))
    {
        return Results.Content(
            $$"""
            <!doctype html>
            <html lang="vi">
            <head>
              <meta charset="utf-8" />
              <meta name="viewport" content="width=device-width, initial-scale=1" />
              <title>eBay Manager API</title>
              <style>
                body { font-family: sans-serif; max-width: 40rem; margin: 4rem auto; color: #1c1915; background: #f4efe6; }
                a { display: inline-block; margin-top: 1rem; background: #1f4f46; color: white; padding: 0.8rem 1.2rem; border-radius: 999px; text-decoration: none; }
              </style>
            </head>
            <body>
              <h1>Đây là API, không phải trang đăng nhập</h1>
              <p>Trang đăng nhập nằm ở frontend.</p>
              <a href="{{frontend}}/login">Mở trang đăng nhập</a>
            </body>
            </html>
            """,
            "text/html; charset=utf-8");
    }

    return Results.Json(new
    {
        name = "eBay Manager API",
        status = "ok",
        login = $"{frontend}/login",
        docs = "/openapi/v1.json"
    });
});
app.MapGet("/login", (IConfiguration configuration) =>
{
    var frontend = configuration["FRONTEND_ORIGIN"] ?? "http://localhost:5173";
    return Results.Redirect($"{frontend}/login");
});

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

await app.RunAsync();

static bool AcceptsHtml(HttpRequest request) =>
    request.Headers.Accept.ToString().Contains("text/html", StringComparison.OrdinalIgnoreCase);

static string BuildPostgresConnectionString(IConfiguration configuration)
{
    var existing = configuration.GetConnectionString("Default");
    if (!string.IsNullOrWhiteSpace(existing))
    {
        return existing;
    }

    var host = configuration["POSTGRES_HOST"] ?? "localhost";
    var port = configuration["POSTGRES_PORT"] ?? "5432";
    var database = configuration["POSTGRES_DB"] ?? "ebay_manager";
    var username = configuration["POSTGRES_USER"] ?? "ebay";
    var password = configuration["POSTGRES_PASSWORD"]
        ?? throw new InvalidOperationException("POSTGRES_PASSWORD is missing. Copy .env.example to .env.");

    return $"Host={host};Port={port};Database={database};Username={username};Password={password}";
}

public partial class Program;

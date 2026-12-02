using System.Net;
using System.Text;
using System.Text.Json;
using EbayManager.Api.Integrations.Zik;
using Microsoft.Extensions.Logging;

namespace EbayManager.Api.Tests;

/// <summary>Đồ nghề test ZIK: handler HTTP giả, kho phiên trong bộ nhớ, đồng hồ giả, JWT giả, đọc fixture.</summary>
internal static class ZikTestKit
{
    public const string Email = "ops@example.com";
    public const string Password = "zik-test-password-do-not-log";

    public static string Fixture(string name) =>
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Zik", name));

    /// <summary>JWT không chữ ký đủ dùng cho ZikJson.JwtExpiry.</summary>
    public static string Jwt(DateTimeOffset expiresAt, string marker = "a")
    {
        static string B64(string json) => Convert.ToBase64String(Encoding.UTF8.GetBytes(json)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        return $"{B64("{\"alg\":\"HS256\",\"typ\":\"JWT\"}")}.{B64($"{{\"exp\":{expiresAt.ToUnixTimeSeconds()},\"m\":\"{marker}\"}}")}.sig{marker}";
    }

    public static HttpResponseMessage Json(string json, HttpStatusCode status = HttpStatusCode.OK, params string[] setCookies)
    {
        var response = new HttpResponseMessage(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
        foreach (var cookie in setCookies) response.Headers.TryAddWithoutValidation("Set-Cookie", cookie);
        return response;
    }

    public static string LoginOk(string token) =>
        JsonSerializer.Serialize(new { result = new { accessToken = token, refreshToken = "body-refresh", user = new { userId = 0 } }, success = true });

    public static string RefreshOk(string token) => JsonSerializer.Serialize(new { message = token, success = true });

    public static ZikClient Client(FakeZikHandler handler, InMemoryZikSessionStore store, FakeTime time, ListLogger<ZikClient>? logger = null, bool configured = true,
        ZikPacer? pacer = null, TimeSpan? minRequestInterval = null) =>
        new(new HttpClient(handler),
            Microsoft.Extensions.Options.Options.Create(new ZikOptions
            {
                Email = configured ? Email : string.Empty,
                Password = configured ? Password : string.Empty,
                MinRequestInterval = minRequestInterval ?? TimeSpan.Zero
            }),
            store,
            pacer ?? new ZikPacer(time),
            (ILogger<ZikClient>?)logger ?? Microsoft.Extensions.Logging.Abstractions.NullLogger<ZikClient>.Instance,
            time);
}

internal sealed record RecordedRequest(HttpMethod Method, string Path, string? Authorization, string? Cookie, string? Origin, string? Body);

internal sealed class FakeZikHandler : HttpMessageHandler
{
    private readonly Func<RecordedRequest, HttpResponseMessage> _route;
    public List<RecordedRequest> Requests { get; } = [];

    public FakeZikHandler(Func<RecordedRequest, HttpResponseMessage> route) => _route = route;

    public int Count(string pathPrefix) => Requests.Count(r => r.Path.StartsWith(pathPrefix, StringComparison.OrdinalIgnoreCase));

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var recorded = new RecordedRequest(
            request.Method,
            request.RequestUri!.PathAndQuery.TrimStart('/'),
            request.Headers.Authorization?.ToString(),
            request.Headers.TryGetValues("Cookie", out var cookies) ? string.Join("; ", cookies) : null,
            request.Headers.TryGetValues("Origin", out var origins) ? origins.First() : null,
            request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken));
        Requests.Add(recorded);
        return _route(recorded);
    }
}

internal sealed class InMemoryZikSessionStore : IZikSessionStore
{
    public ZikSession Session { get; set; } = ZikSession.Empty;
    public string? LastLoginError { get; private set; }
    public int Saves { get; private set; }

    public Task<ZikSession> LoadAsync(CancellationToken cancellationToken) => Task.FromResult(Session);

    public Task<ZikSession> LoadFreshAsync(CancellationToken cancellationToken) => Task.FromResult(Session);

    public Task SaveAsync(ZikSession session, bool loggedIn, CancellationToken cancellationToken)
    {
        Session = session;
        Saves++;
        if (loggedIn) LastLoginError = null;
        return Task.CompletedTask;
    }

    public Task RecordLoginErrorAsync(string error, bool block, DateTimeOffset attemptedAt, CancellationToken cancellationToken)
    {
        LastLoginError = error;
        Session = Session with { LoginBlocked = block || Session.LoginBlocked, LastLoginAt = attemptedAt };
        return Task.CompletedTask;
    }

    public DateTimeOffset? TakenAt { get; private set; }

    public Task SaveCookiesAsync(IReadOnlyDictionary<string, string> cookies, CancellationToken cancellationToken)
    {
        Session = Session with { Cookies = new Dictionary<string, string>(cookies) };
        return Task.CompletedTask;
    }

    public Task RecordSessionTakenAsync(DateTimeOffset takenAt, DateTimeOffset yieldUntil, CancellationToken cancellationToken)
    {
        TakenAt = takenAt;
        Session = Session with { AccessToken = null, AccessTokenExpiresAt = null, YieldUntil = yieldUntil };
        return Task.CompletedTask;
    }
}

internal sealed class FakeTime : TimeProvider
{
    public DateTimeOffset Now { get; set; } = new(2026, 10, 10, 8, 0, 0, TimeSpan.Zero);
    public override DateTimeOffset GetUtcNow() => Now;
}

internal sealed class ListLogger<T> : ILogger<T>
{
    public List<string> Messages { get; } = [];
    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
    public bool IsEnabled(LogLevel logLevel) => true;
    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
        Messages.Add(formatter(state, exception) + (exception is null ? string.Empty : " " + exception.Message));
}

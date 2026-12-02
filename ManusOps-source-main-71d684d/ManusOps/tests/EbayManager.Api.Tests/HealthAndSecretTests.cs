using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace EbayManager.Api.Tests;

public class HealthAndSecretTests : IClassFixture<CustomWebAppFactory>
{
    private readonly HttpClient _client;

    public HealthAndSecretTests(CustomWebAppFactory factory)
    {
        _client = factory.CreateClient();
    }

    [Fact]
    public async Task Health_endpoint_returns_success()
    {
        var response = await _client.GetAsync("/health");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Source_files_do_not_hardcode_live_secrets()
    {
        var root = FindRepoRoot();
        var forbidden = new[]
        {
            "sk_live_",
            "ClientSecret=",
            "BEGIN RSA PRIVATE KEY"
        };

        var files = Directory.GetFiles(root, "*.cs", SearchOption.AllDirectories)
            .Concat(Directory.GetFiles(root, "*.json", SearchOption.AllDirectories))
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")
                           && !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                           && !path.Contains($"{Path.DirectorySeparatorChar}node_modules{Path.DirectorySeparatorChar}")
                           && !path.Contains($"{Path.DirectorySeparatorChar}tests{Path.DirectorySeparatorChar}"));

        foreach (var file in files)
        {
            var text = await File.ReadAllTextAsync(file);
            foreach (var needle in forbidden)
            {
                Assert.DoesNotContain(needle, text);
            }
        }
    }

    [Fact]
    public async Task Unhandled_style_errors_do_not_include_stack_trace()
    {
        var response = await _client.PostAsJsonAsync("/api/auth/login", new { email = "", password = "" });
        var body = await response.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(body);
        Assert.False(doc.RootElement.TryGetProperty("stackTrace", out _));
        Assert.DoesNotContain("at EbayManager", body);
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "EbayManager.sln"))
                || File.Exists(Path.Combine(dir.FullName, "docker-compose.yml")))
            {
                return dir.FullName;
            }

            dir = dir.Parent;
        }

        throw new DirectoryNotFoundException("Could not locate repository root.");
    }
}

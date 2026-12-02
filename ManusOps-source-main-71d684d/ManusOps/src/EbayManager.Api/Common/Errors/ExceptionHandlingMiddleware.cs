using System.Text.Encodings.Web;
using System.Text.Json;

namespace EbayManager.Api.Common.Errors;

public class ExceptionHandlingMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<ExceptionHandlingMiddleware> _logger;
    private readonly IHostEnvironment _environment;

    public ExceptionHandlingMiddleware(
        RequestDelegate next,
        ILogger<ExceptionHandlingMiddleware> logger,
        IHostEnvironment environment)
    {
        _next = next;
        _logger = logger;
        _environment = environment;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await _next(context);
        }
        catch (AppException ex)
        {
            _logger.LogWarning("Handled application error {ErrorCode} {StatusCode}", ex.ErrorCode, ex.StatusCode);
            await WriteAsync(context, ex.StatusCode, ex.Message, ex.ErrorCode, ex.FieldErrors);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unhandled error");
            var message = _environment.IsDevelopment()
                ? "Có lỗi hệ thống. Kiểm tra log trên máy chủ. Không gửi mật khẩu hay API key vào chat."
                : "Có lỗi hệ thống. Thử lại sau hoặc liên hệ quản trị viên.";
            await WriteAsync(context, StatusCodes.Status500InternalServerError, message, "server_error");
        }
    }

    private static async Task WriteAsync(
        HttpContext context,
        int statusCode,
        string message,
        string errorCode,
        IReadOnlyDictionary<string, string[]>? fieldErrors = null)
    {
        if (context.Response.HasStarted)
        {
            return;
        }

        context.Response.StatusCode = statusCode;
        context.Response.ContentType = "application/json";
        var payload = new
        {
            error = errorCode,
            message,
            fieldErrors
        };
        await context.Response.WriteAsync(JsonSerializer.Serialize(payload, JsonOptions.Default));
    }
}

public static class JsonOptions
{
    public static readonly JsonSerializerOptions Default = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };
}

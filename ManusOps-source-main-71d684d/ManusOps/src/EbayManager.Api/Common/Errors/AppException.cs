namespace EbayManager.Api.Common.Errors;

public class AppException : Exception
{
    public int StatusCode { get; }
    public string ErrorCode { get; }
    public IReadOnlyDictionary<string, string[]>? FieldErrors { get; }

    public AppException(
        int statusCode,
        string message,
        string errorCode = "error",
        IReadOnlyDictionary<string, string[]>? fieldErrors = null)
        : base(message)
    {
        StatusCode = statusCode;
        ErrorCode = errorCode;
        FieldErrors = fieldErrors;
    }
}

namespace EbayManager.Api.Integrations.Images;

public class ImageProcessingOptions
{
    public string CloudflareAccountId { get; set; } = string.Empty;
    public string CloudflareApiToken { get; set; } = string.Empty;
    public string CloudflareDeliveryBase { get; set; } = string.Empty;
    public string AiEndpoint { get; set; } = string.Empty;
    public string AiApiKey { get; set; } = string.Empty;
    public string AiModel { get; set; } = "gpt-image-1";
    public string AiPrompt { get; set; } =
        "Professional e-commerce main product photo on a clean white studio background. Keep the product true to the original. Remove marketplace watermarks, badges, UI chrome, and extra logos. Do not add new text or branding.";

    public bool CloudflareConfigured =>
        !string.IsNullOrWhiteSpace(CloudflareAccountId) && !string.IsNullOrWhiteSpace(CloudflareApiToken);

    public bool AiConfigured =>
        !string.IsNullOrWhiteSpace(AiEndpoint) && !string.IsNullOrWhiteSpace(AiApiKey);
}

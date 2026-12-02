using EbayManager.Api.Entities;

namespace EbayManager.Api.Features.Products;

public static class ProductEnrichmentState
{
    public static string Status(Product product)
    {
        if (product.ImageProcessingStatus == ProcessingStatus.Failed || product.AiProcessingStatus == ProcessingStatus.Failed)
        {
            return "NeedsAttention";
        }

        if (product.ImageProcessingStatus is ProcessingStatus.Pending or ProcessingStatus.Processing
            || product.AiProcessingStatus is ProcessingStatus.Pending or ProcessingStatus.Processing)
        {
            return "Processing";
        }

        return product.ContentReviewedAt is null ? "NeedsReview" : "ReadyToList";
    }

    public static bool CanCreateListing(Product product) =>
        product.ImageProcessingStatus == ProcessingStatus.Ready
        && product.AiProcessingStatus == ProcessingStatus.Ready
        && product.ContentReviewedAt is not null;
}

using Hangfire;

namespace EbayManager.Api.Features.Products;

public class ProductEnrichmentJob
{
    private readonly ProductEnrichmentService _enrichment;

    public ProductEnrichmentJob(ProductEnrichmentService enrichment)
    {
        _enrichment = enrichment;
    }

    [AutomaticRetry(Attempts = 3, DelaysInSeconds = [30, 120, 600])]
    [DisableConcurrentExecution("product-enrichment:{0}", 60 * 10)]
    public Task Execute(Guid productId) => _enrichment.ProcessAsync(productId, CancellationToken.None);
    // Bulk truyền đích rõ ràng; dùng cùng khoá sản phẩm để không chạy đồng thời với luồng nhập cũ.
    [AutomaticRetry(Attempts = 3, DelaysInSeconds = [30, 120, 600])]
    [DisableConcurrentExecution("product-enrichment:{0}", 60 * 10)]
    public Task Execute(Guid productId, string target) => _enrichment.ProcessAsync(productId, CancellationToken.None, target);
}

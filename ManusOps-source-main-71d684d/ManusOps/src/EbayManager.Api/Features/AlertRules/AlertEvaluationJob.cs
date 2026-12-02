namespace EbayManager.Api.Features.AlertRules;

public class AlertEvaluationJob
{
    private readonly AlertEvaluationService _alerts;
    private readonly ILogger<AlertEvaluationJob> _logger;

    public AlertEvaluationJob(AlertEvaluationService alerts, ILogger<AlertEvaluationJob> logger)
    {
        _alerts = alerts;
        _logger = logger;
    }

    public async Task Execute()
    {
        var result = await _alerts.EvaluateAsync(null, CancellationToken.None);
        _logger.LogInformation(
            "Alert evaluation complete: {Rules} rules, {Matched} signals, {Created} new deliveries, {Unsupported} unsupported rules.",
            result.RulesEvaluated,
            result.SignalsMatched,
            result.DeliveriesCreated,
            result.UnsupportedRules);
    }
}

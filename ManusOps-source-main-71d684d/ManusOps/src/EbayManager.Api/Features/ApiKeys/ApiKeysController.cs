using EbayManager.Api.Common.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EbayManager.Api.Features.ApiKeys;

public class CreateApiKeyRequest
{
    public Guid TeamId { get; set; }
    public Guid? OwnerUserId { get; set; }
    public string Name { get; set; } = "Extension key";
}

public class ApiKeyDto
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string KeyPrefix { get; set; } = string.Empty;
    public Guid TeamId { get; set; }
    public string? TeamName { get; set; }
    public Guid UserId { get; set; }
    public string? OwnerName { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? LastUsedAt { get; set; }
}

public class CreatedApiKeyDto : ApiKeyDto
{
    public string ApiKey { get; set; } = string.Empty;
}

[ApiController]
[Route("api/api-keys")]
[Authorize(Roles = nameof(Entities.UserRole.SystemAdmin))]
public class ApiKeysController : ControllerBase
{
    private readonly ApiKeyService _keys;
    private readonly CurrentUserService _currentUser;

    public ApiKeysController(ApiKeyService keys, CurrentUserService currentUser)
    {
        _keys = keys;
        _currentUser = currentUser;
    }

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<ApiKeyDto>>> List(CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        var keys = await _keys.ListAsync(actor, cancellationToken);
        return Ok(keys.Select(k => new ApiKeyDto
        {
            Id = k.Id,
            Name = k.Name,
            KeyPrefix = k.KeyPrefix,
            TeamId = k.TeamId,
            TeamName = k.Team?.Name,
            UserId = k.UserId,
            OwnerName = k.User?.DisplayName,
            CreatedAt = k.CreatedAt,
            LastUsedAt = k.LastUsedAt
        }));
    }

    [HttpPost]
    public async Task<ActionResult<CreatedApiKeyDto>> Create([FromBody] CreateApiKeyRequest request, CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        var (plaintext, record) = await _keys.CreateAsync(actor, request.TeamId, request.Name, cancellationToken, ownerUserId: request.OwnerUserId);
        return Ok(new CreatedApiKeyDto
        {
            Id = record.Id,
            Name = record.Name,
            KeyPrefix = record.KeyPrefix,
            TeamId = record.TeamId,
            UserId = record.UserId,
            ApiKey = plaintext,
            CreatedAt = record.CreatedAt
        });
    }

    [HttpPost("{id:guid}/revoke")]
    public async Task<IActionResult> Revoke(Guid id, CancellationToken cancellationToken)
    {
        var actor = await _currentUser.GetRequiredAsync(cancellationToken);
        await _keys.RevokeAsync(actor, id, cancellationToken);
        return NoContent();
    }
}

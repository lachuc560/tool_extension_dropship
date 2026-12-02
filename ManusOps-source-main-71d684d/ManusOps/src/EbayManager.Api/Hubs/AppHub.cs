using EbayManager.Api.Common.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace EbayManager.Api.Hubs;

[Authorize]
public class AppHub : Hub
{
    public const string Path = "/hubs/app";

    private readonly CurrentUserService _currentUser;

    public AppHub(CurrentUserService currentUser)
    {
        _currentUser = currentUser;
    }

    public override async Task OnConnectedAsync()
    {
        var user = await _currentUser.GetRequiredAsync(Context.ConnectionAborted);
        if (user.Role == Entities.UserRole.SystemAdmin)
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, "admin");
        }
        else if (user.TeamId is Guid teamId)
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, $"team:{teamId}");
        }

        await base.OnConnectedAsync();
    }
}

public interface IRealtimeNotifier
{
    Task ListingUpdated(Guid teamId, object payload, CancellationToken cancellationToken);
    Task OrderUpdated(Guid teamId, object payload, CancellationToken cancellationToken);
    Task InboxUpdated(Guid teamId, object payload, CancellationToken cancellationToken);
    Task AlertUpdated(Guid teamId, object payload, CancellationToken cancellationToken);
    Task TaskUpdated(Guid teamId, object payload, CancellationToken cancellationToken);
}

public class SignalRRealtimeNotifier : IRealtimeNotifier
{
    private readonly IHubContext<AppHub> _hub;

    public SignalRRealtimeNotifier(IHubContext<AppHub> hub)
    {
        _hub = hub;
    }

    public Task ListingUpdated(Guid teamId, object payload, CancellationToken cancellationToken) =>
        Send("listingUpdated", teamId, payload, cancellationToken);

    public Task OrderUpdated(Guid teamId, object payload, CancellationToken cancellationToken) =>
        Send("orderUpdated", teamId, payload, cancellationToken);

    public Task InboxUpdated(Guid teamId, object payload, CancellationToken cancellationToken) =>
        Send("inboxUpdated", teamId, payload, cancellationToken);

    public Task AlertUpdated(Guid teamId, object payload, CancellationToken cancellationToken) =>
        Send("alertUpdated", teamId, payload, cancellationToken);

    public Task TaskUpdated(Guid teamId, object payload, CancellationToken cancellationToken) =>
        Send("taskUpdated", teamId, payload, cancellationToken);

    private async Task Send(string eventName, Guid teamId, object payload, CancellationToken cancellationToken)
    {
        // Clients refetch through the scoped API when a record changes.
        await _hub.Clients.Groups($"team:{teamId}", "admin").SendAsync(eventName, cancellationToken);
    }
}

using Microsoft.AspNetCore.SignalR;

namespace TheSRJProject.Hubs;

public class PrintJobHub : Hub
{
    public const string AgentGroup = "PrintAgents";

    public override async Task OnConnectedAsync()
    {
        await Groups.AddToGroupAsync(Context.ConnectionId, AgentGroup);

        await base.OnConnectedAsync();
    }
}
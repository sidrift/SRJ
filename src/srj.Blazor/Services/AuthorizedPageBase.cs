
using Microsoft.AspNetCore.Components;

namespace srj.Blazor.Services;

public abstract class AuthorizedPageBase : ComponentBase
{
    [Inject]
    protected TokenService TokenService { get; set; } = default!;

    [Inject]
    protected NavigationManager NavigationManager { get; set; } = default!;

    protected bool IsAuthorized { get; private set; }

    protected override async Task OnInitializedAsync()
    {
        await TokenService.InitializeAsync();

        if (await TokenService.IsExpiredAsync())
        {
            await TokenService.ClearAsync();

            NavigationManager.NavigateTo("/login", forceLoad: true);
            return;
        }

        IsAuthorized = true;

        await base.OnInitializedAsync();
    }
}

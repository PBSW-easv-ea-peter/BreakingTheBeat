using Frontend.Auth;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor.Services;

namespace Frontend;

public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers the services the shared pages and components need, independent of the hosting model.
    /// </summary>
    public static IServiceCollection AddFrontend(this IServiceCollection services, string apiBaseUrl)
    {
        // MudBlazor
        services.AddMudServices();

        // Auth (Blazor UI)
        services.AddAuthorizationCore();
        services.AddCascadingAuthenticationState();

        // Custom auth provider
        services.AddScoped<CustomAuthStateProvider>();
        services.AddScoped<AuthenticationStateProvider>(provider =>
            provider.GetRequiredService<CustomAuthStateProvider>());

        // HttpClient (API calls)
        services.AddScoped(_ => new HttpClient
        {
            BaseAddress = new Uri(apiBaseUrl)
        });

        return services;
    }
}

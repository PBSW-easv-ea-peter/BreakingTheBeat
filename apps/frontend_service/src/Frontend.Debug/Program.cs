using Frontend;
using Frontend.Components;
using Frontend.Debug.Components;

var builder = WebApplication.CreateBuilder(args);

Console.WriteLine("=== Application starting ===");

// API base URL
var apiBaseUrl = builder.Configuration["API_BASE_URL"]
                 ?? "http://localhost:8080/";

Console.WriteLine($"Frontend Base URL: {apiBaseUrl}");
// Razor Components (Blazor Server)
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

// Shared pages and components (MudBlazor, auth, HttpClient)
builder.Services.AddFrontend(apiBaseUrl);

try
{
    var app = builder.Build();

    Console.WriteLine("=== App built successfully ===");
    // Error handling
    if (!app.Environment.IsDevelopment())
    {
        Console.WriteLine("Running Production");

        app.UseExceptionHandler("/Error");
    }
    else
    {
        Console.WriteLine("Running Development");

        app.UseDeveloperExceptionPage();
    }

    app.UseAntiforgery();

    // Static assets + Blazor app
    app.MapStaticAssets();
    app.MapRazorComponents<App>()
        .AddInteractiveServerRenderMode()
        .AddAdditionalAssemblies(typeof(Routes).Assembly);

    Console.WriteLine("=== Starting Kestrel ===");
    app.Lifetime.ApplicationStarted.Register(() =>
    {
        Console.WriteLine("=== Application Started ===");
    });

    app.Run();
}
catch (Exception ex)
{
    // Log the exception (you can use a logging framework here)
    Console.Error.WriteLine($"An error occurred: {ex.Message}");
    Console.Error.WriteLine(ex.StackTrace);
}

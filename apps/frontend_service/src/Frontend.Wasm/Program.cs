using Frontend;
using Frontend.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;

var builder = WebAssemblyHostBuilder.CreateDefault(args);

builder.RootComponents.Add<Routes>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

// API base URL (from wwwroot/appsettings*.json)
var apiBaseUrl = builder.Configuration["API_BASE_URL"]
                 ?? "http://localhost:8080/";

// Shared pages and components (MudBlazor, auth, HttpClient)
builder.Services.AddFrontend(apiBaseUrl);

await builder.Build().RunAsync();

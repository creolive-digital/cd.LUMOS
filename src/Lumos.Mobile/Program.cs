using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using Lumos.Mobile;
using Lumos.Mobile.Preferences;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

// Deliberately no HttpClient, authentication, backend configuration or API services.
builder.Services.AddScoped<PreferenceStore>();

await builder.Build().RunAsync();

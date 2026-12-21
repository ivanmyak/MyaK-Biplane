using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using Microsoft.Extensions.Configuration;
using MyaKBiplane.Client;
using MyaKBiplane.Client.Services;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

var configuredServerUrl = builder.Configuration["Server:BaseUrl"];
var resolvedServerUrl = ServerEndpoint.Resolve(
    configuredServerUrl,
    builder.HostEnvironment.BaseAddress);

if (!string.Equals(configuredServerUrl, resolvedServerUrl, StringComparison.Ordinal))
{
    builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
    {
        ["Server:BaseUrl"] = resolvedServerUrl
    });
}

builder.Services.AddLocalization();
builder.Services.AddScoped(sp => new HttpClient { BaseAddress = new Uri(builder.HostEnvironment.BaseAddress) });
builder.Services.AddSingleton<LanguageService>();
builder.Services.AddSingleton<AppLocalizer>();

await builder.Build().RunAsync();

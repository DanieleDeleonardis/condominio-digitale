using CondominioDigitale;
using CondominioDigitale.Servizi;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

// URL e chiave PUBBLICA di Supabase, da wwwroot/appsettings.json.
var opzioni = new SupabaseOpzioni();
builder.Configuration.GetSection("Supabase").Bind(opzioni);
builder.Services.AddSingleton(opzioni);

builder.Services.AddScoped(_ => new HttpClient());
builder.Services.AddScoped<SupabaseClient>();
builder.Services.AddScoped<Sessione>();
builder.Services.AddScoped<Toast>();
builder.Services.AddScoped<UltimiVisti>();
builder.Services.AddScoped<Contatori>();

await builder.Build().RunAsync();

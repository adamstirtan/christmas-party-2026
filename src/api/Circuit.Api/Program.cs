using Circuit.Api;
using Microsoft.Azure.Functions.Worker.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

var builder = FunctionsApplication.CreateBuilder(args);
builder.ConfigureFunctionsWebApplication();
builder.Services.AddHttpClient("airtable", http => http.Timeout = TimeSpan.FromSeconds(15));
builder.Services.AddSingleton<Airtable>();
builder.Services.AddSingleton<Game>();
builder.Build().Run();

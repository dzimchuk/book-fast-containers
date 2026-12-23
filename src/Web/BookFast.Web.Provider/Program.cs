using BookFast.Web.Common.Authentication;
using BookFast.Web.Common.Circuits;
using BookFast.Web.Common.Http;
using BookFast.Web.Provider.Authentication;
using BookFast.Web.Provider.Booking;
using BookFast.Web.Provider.Components;
using BookFast.Web.Provider.Photos;
using BookFast.Web.Provider.PropertyManagement;
using Microsoft.AspNetCore.Components;
using Microsoft.FluentUI.AspNetCore.Components;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();
builder.Services.AddFluentUIComponents();

builder.Services.AddProviderAuthentication(builder.Configuration);

builder.Services.AddCircuitsPauseOnShutdown();

builder.Services.AddServiceClient<PropertyManagementClient>("PropertyManagement", builder.Configuration);
builder.Services.AddServiceClient<BookingClient>("Booking", builder.Configuration);
builder.Services.AddServiceClient<CatalogueNamesClient>("PropertyManagement", builder.Configuration);

builder.Services.AddHttpClient<PhotoStorageClient>(client => client.Timeout = TimeSpan.FromMinutes(2));
builder.Services.AddScoped<PhotoUploader>();

var app = builder.Build();

await app.InitializeSessionStorageAsync();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
}

app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);

app.UseAuthentication();
app.UseAuthorization();

app.MapStaticAssets();

app.MapProviderAuthenticationEndpoints();

app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode(options =>
    {
        options.ConfigureConnection = connection => connection.CloseOnAuthenticationExpiration = true;
    })
    .WithBrowserOptions(options => options.AddAutoPause(pause =>
        pause.HiddenDelay = app.Configuration.GetValue("Circuits:AutoPauseAfterHidden", TimeSpan.FromMinutes(2))));

app.Run();

public partial class Program { }

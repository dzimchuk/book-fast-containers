using BookFast.Web.Common.Authentication;
using BookFast.Web.Guest.Authentication;
using BookFast.Web.Guest.Booking;
using BookFast.Web.Guest.Components;
using BookFast.Web.Guest.Search;
using Microsoft.AspNetCore.Components;
using Microsoft.FluentUI.AspNetCore.Components;
using BookFast.Web.Common.Circuits;
using BookFast.Web.Common.Http;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();
builder.Services.AddFluentUIComponents();

builder.Services.AddGuestAuthentication(builder.Configuration);

builder.Services.AddCircuitsPauseOnShutdown();

builder.Services.AddAnonymousServiceClient<SearchClient>("Search", builder.Configuration);
builder.Services.AddScoped<AccommodationNames>();

builder.Services.AddServiceClient<BookingClient>("Booking", builder.Configuration);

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

app.MapGuestAuthenticationEndpoints();

app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode(options =>
    {
        options.ConfigureConnection = connection => connection.CloseOnAuthenticationExpiration = true;
    })
    .WithBrowserOptions(options => options.AddAutoPause(pause =>
        pause.HiddenDelay = app.Configuration.GetValue("Circuits:AutoPauseAfterHidden", TimeSpan.FromMinutes(2))));

app.Run();

public partial class Program { }

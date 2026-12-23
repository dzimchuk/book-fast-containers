using BookFast.Web.Common.Authentication;
using Bunit;
using BookFast.Web.Provider.Components.Pages;
using BookFast.Web.Provider.Photos;
using BookFast.Web.Provider.PropertyManagement;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.FluentUI.AspNetCore.Components;

namespace BookFast.Web.Provider.Tests;

public abstract class ProviderComponentTests : BunitContext
{
    protected FakeServiceHandler PropertyManagement { get; } = new();

    protected FakeBlobHandler BlobStorage { get; } = new();

    protected ProviderComponentTests()
    {
        Configure(this, PropertyManagement, BlobStorage);
        AddBunitPersistentComponentState();
    }

    internal static void Configure(BunitContext context, FakeServiceHandler propertyManagement, FakeBlobHandler? blobStorage = null)
    {
        context.JSInterop.Mode = JSRuntimeMode.Loose;

        context.Services.AddFluentUIComponents();
        context.Services.AddComponentSession();
        context.Services.AddHttpClient<PropertyManagementClient>(client => client.BaseAddress = new Uri("http://property-management.test/api/")).AddHttpMessageHandler<AccessTokenHandler>()
            .ConfigurePrimaryHttpMessageHandler(() => propertyManagement);
        context.Services.AddHttpClient<PhotoStorageClient>()
            .ConfigurePrimaryHttpMessageHandler(() => blobStorage ?? new FakeBlobHandler());
        context.Services.AddScoped<PhotoUploader>();
    }

    protected IRenderedComponent<Properties> RenderPropertiesPage(string? listJson = null)
    {
        if (listJson is not null)
        {
            PropertyManagement.RespondWithJson(listJson);
        }

        return Render<Properties>();
    }
}

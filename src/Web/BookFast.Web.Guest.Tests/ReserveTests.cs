using System.Net;
using AngleSharp.Dom;
using BookFast.Web.Common.Authentication;
using BookFast.Web.Guest.Booking;
using BookFast.Web.Guest.Components.Pages;
using BookFast.Web.Guest.Search;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.FluentUI.AspNetCore.Components;

namespace BookFast.Web.Guest.Tests;

public class ReserveTests : BunitContext
{
    private static readonly Guid AccommodationId = Guid.Parse("0f8b5c1e-2a43-4d7e-9a61-6b0d3c2e8f11");

    private readonly FakeServiceHandler search = new();
    private readonly FakeServiceHandler booking = new();

    public ReserveTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddFluentUIComponents();
        Services.AddComponentSession();
        Services.AddHttpClient<SearchClient>(client => client.BaseAddress = new Uri("http://search.test/api/"))
            .ConfigurePrimaryHttpMessageHandler(() => search);
        Services.AddHttpClient<BookingClient>(client => client.BaseAddress = new Uri("http://booking.test/api/")).AddHttpMessageHandler<AccessTokenHandler>()
            .ConfigurePrimaryHttpMessageHandler(() => booking);
        AddBunitPersistentComponentState();
        search.RespondWithJson(SearchJson.Accommodation(id: AccommodationId, price: "100").ToJsonString());
    }

    [Fact]
    public void Reserving_asks_Booking_for_the_chosen_Stay_and_opens_the_new_Reservation()
    {
        var reservationId = Guid.NewGuid();
        booking.Responder = _ => BookingJson.Json(HttpStatusCode.Created, BookingJson.Reservation(id: reservationId, accommodationId: AccommodationId));
        var page = RenderReview();

        page.Button("Reserve").Click();

        Assert.Equal(HttpMethod.Post, booking.LastRequest.Method);
        Assert.Equal("/api/reservations", booking.LastRequest.RequestUri!.AbsolutePath);
        var sent = System.Text.Json.JsonDocument.Parse(booking.LastBody!).RootElement;
        Assert.Equal(AccommodationId, sent.GetProperty("accommodationId").GetGuid());
        Assert.Equal("2030-03-01", sent.GetProperty("checkIn").GetString());
        Assert.Equal("2030-03-04", sent.GetProperty("checkOut").GetString());
        Assert.Equal(2, sent.GetProperty("units").GetInt32());
        Assert.EndsWith($"/reservations/{reservationId}", Services.GetRequiredService<NavigationManager>().Uri);
    }

    [Fact]
    public void Dates_that_Booking_cannot_serve_are_shown_beside_the_dates_without_leaving_the_page()
    {
        booking.Responder = _ => BookingJson.Problem(HttpStatusCode.BadRequest, "Reservations.InsufficientAvailability");
        var page = RenderReview();
        var url = Services.GetRequiredService<NavigationManager>().Uri;

        page.Button("Reserve").Click();

        Assert.Contains("isn't available for those dates", page.Alert().TextContent);
        Assert.Equal(url, Services.GetRequiredService<NavigationManager>().Uri);
        Assert.Equal("2030-03-01", page.Input("Check-in").GetAttribute("value"));
    }

    [Fact]
    public void Choosing_other_dates_clears_the_message_and_Reserve_can_be_tried_again()
    {
        var reservationId = Guid.NewGuid();
        booking.Responder = _ => BookingJson.Problem(HttpStatusCode.BadRequest, "Reservations.InsufficientAvailability");
        var page = RenderReview();
        page.Button("Reserve").Click();

        page.Input("Check-out").Change("2030-03-06");

        Assert.Empty(page.Alerts());
        Assert.False(page.Button("Reserve").AppearsDisabled());

        booking.Responder = _ => BookingJson.Json(HttpStatusCode.Created, BookingJson.Reservation(id: reservationId));
        page.Button("Reserve").Click();

        Assert.EndsWith($"/reservations/{reservationId}", Services.GetRequiredService<NavigationManager>().Uri);
    }

    [Fact]
    public void An_accommodation_that_is_no_longer_Bookable_is_reported_as_no_longer_available()
    {
        booking.Responder = _ => BookingJson.Problem(HttpStatusCode.BadRequest, "Reservations.AccommodationNotBookable");
        var page = RenderReview();

        page.Button("Reserve").Click();

        Assert.Contains("no longer available", page.Alert().TextContent);
        Assert.Contains("/book", Services.GetRequiredService<NavigationManager>().Uri);
    }

    [Fact]
    public void Booking_being_down_says_so_and_keeps_the_page()
    {
        booking.RespondWith(HttpStatusCode.InternalServerError);
        var page = RenderReview();

        page.Button("Reserve").Click();

        Assert.Contains("try again", page.Alert().TextContent);
    }

    [Fact]
    public void A_Stay_that_is_not_valid_cannot_be_reserved()
    {
        var page = RenderReview(checkOut: "2030-03-01");

        Assert.True(page.Button("Reserve").AppearsDisabled());
        Assert.Empty(booking.Requests);
    }

    [Fact]
    public void Reserve_does_not_ask_Booking_about_availability_beforehand()
    {
        RenderReview();

        Assert.Empty(booking.Requests);
    }

    [Fact]
    public void A_Guest_whose_session_has_ended_is_sent_to_sign_in_and_back_to_this_page()
    {
        booking.Responder = _ => new HttpResponseMessage(HttpStatusCode.Unauthorized);
        var page = RenderReview();
        var returnUrl = Services.GetRequiredService<NavigationManager>().Uri;

        page.Button("Reserve").Click();

        Assert.Contains("/authentication/login?returnUrl=", Services.GetRequiredService<NavigationManager>().Uri);
        Assert.Contains(Uri.EscapeDataString(new Uri(returnUrl).PathAndQuery), Services.GetRequiredService<NavigationManager>().Uri);
    }

    private IRenderedComponent<Review> RenderReview(string checkOut = "2030-03-04")
    {
        Services.GetRequiredService<NavigationManager>()
            .NavigateTo($"/book?accommodation={AccommodationId}&checkIn=2030-03-01&checkOut={checkOut}&units=2");
        return Render<Review>();
    }
}

using System.Net;
using BookFast.Web.Common.Authentication;
using BookFast.Web.Guest.Booking;
using BookFast.Web.Guest.Components.Pages;
using BookFast.Web.Guest.Search;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Microsoft.FluentUI.AspNetCore.Components;

namespace BookFast.Web.Guest.Tests;

public class ReservationPageTests : BunitContext
{
    private static readonly DateTimeOffset Start = DateTimeOffset.Parse("2030-01-01T10:00:00+00:00");
    private static readonly DateTimeOffset ExpiresAt = Start.AddMinutes(15);

    private readonly Guid reservationId = Guid.NewGuid();
    private readonly FakeServiceHandler booking = new();
    private readonly FakeServiceHandler search = new();
    private readonly FakeTimeProvider time = new(Start);
    private string status = ReservationStatus.Pending;

    public ReservationPageTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddFluentUIComponents();
        Services.AddComponentSession();
        Services.AddHttpClient<BookingClient>(client => client.BaseAddress = new Uri("http://booking.test/api/")).AddHttpMessageHandler<AccessTokenHandler>()
            .ConfigurePrimaryHttpMessageHandler(() => booking);
        Services.AddSingleton<TimeProvider>(time);
        Services.AddHttpClient<SearchClient>(client => client.BaseAddress = new Uri("http://search.test/api/"))
            .ConfigurePrimaryHttpMessageHandler(() => search);
        Services.AddScoped<AccommodationNames>();
        Services.AddSingleton<IHostEnvironment>(new TestEnvironment(Environments.Development));
        AddBunitPersistentComponentState();

        booking.Responder = request => request.Method == HttpMethod.Get ? Current() : new HttpResponseMessage(HttpStatusCode.NotFound);
    }

    [Fact]
    public void A_Pending_Reservation_shows_its_frozen_Price_and_a_countdown_to_ExpiresAt()
    {
        var page = RenderPage();

        Assert.NotNull(page.GetByText("Pending"));
        Assert.Equal("$600", Price(page));
        Assert.Equal("15:00", Countdown(page));
        Assert.NotNull(page.Button(PayButton));
    }

    [Fact]
    public void The_countdown_follows_the_clock_towards_ExpiresAt()
    {
        var page = RenderPage();

        time.Advance(TimeSpan.FromMinutes(4) + TimeSpan.FromSeconds(30));

        page.WaitForAssertion(() => Assert.Equal("10:30", Countdown(page)));
    }

    [Fact]
    public void The_countdown_runs_even_when_Booking_was_slow_to_answer_the_first_request()
    {
        var answer = new TaskCompletionSource();
        booking.Pause = answer.Task;
        var page = RenderPage();
        Assert.Equal("", page.VisibleText());
        Assert.Null(QueryCountdown(page));

        answer.SetResult();
        page.WaitForAssertion(() => Assert.Equal("15:00", Countdown(page)));

        page.WaitForAssertion(() =>
        {
            time.Advance(TimeSpan.FromSeconds(1));
            Assert.NotEqual("15:00", Countdown(page));
        });
    }

    [Fact]
    public void Pay_settles_the_payment_and_shows_processing_until_Booking_says_Confirmed_without_a_refresh()
    {
        var page = RenderPage();
        booking.Responder = request => request.Method == HttpMethod.Post ? Accepted() : Current();

        page.Button(PayButton).Click();

        Assert.Equal($"/api/reservations/{reservationId}/pay", booking.Requests.Last(r => r.Method == HttpMethod.Post).RequestUri!.AbsolutePath);
        Assert.Equal("?outcome=Settle", booking.Requests.Last(r => r.Method == HttpMethod.Post).RequestUri!.Query);
        Assert.Contains("Processing your payment", Note(page));
        Assert.Null(page.QueryButton(PayButton));

        status = ReservationStatus.Confirmed;
        time.Advance(TimeSpan.FromSeconds(2));

        page.WaitForAssertion(() => Assert.Contains("Your reservation is confirmed", Note(page)));
        Assert.Null(page.QueryByText("Processing your payment", exact: false));
        Assert.Null(page.QueryButton(PayButton));
    }

    [Fact]
    public void A_failed_poll_shows_an_error_without_losing_processing_and_recovers_on_the_next_poll()
    {
        var page = RenderPage();
        booking.Responder = request => request.Method == HttpMethod.Post ? Accepted() : Current();
        page.Button(PayButton).Click();
        booking.RespondWith(HttpStatusCode.InternalServerError);

        time.Advance(TimeSpan.FromSeconds(2));

        page.WaitForAssertion(() => Assert.Contains("couldn't update", page.Alert().TextContent));
        Assert.Contains("Processing your payment", Note(page));
        Assert.Null(page.QueryButton(PayButton));

        booking.Responder = _ => Current();
        time.Advance(TimeSpan.FromSeconds(2));

        page.WaitForAssertion(() => Assert.Empty(page.Alerts()));
        Assert.Contains("Processing your payment", Note(page));
    }

    [Fact]
    public void Processing_polls_about_every_two_seconds_and_stops_once_Confirmed()
    {
        var page = RenderPage();
        booking.Responder = request => request.Method == HttpMethod.Post ? Accepted() : Current();
        page.Button(PayButton).Click();
        var before = booking.Requests.Count;

        for (var poll = 1; poll <= 3; poll++)
        {
            time.Advance(TimeSpan.FromSeconds(2));
            var expected = before + poll;
            page.WaitForAssertion(() => Assert.Equal(expected, booking.Requests.Count));
        }

        status = ReservationStatus.Confirmed;
        time.Advance(TimeSpan.FromSeconds(2));
        page.WaitForAssertion(() => Assert.Contains("Your reservation is confirmed", Note(page)));
        var settled = booking.Requests.Count;

        time.Advance(TimeSpan.FromSeconds(20));
        Assert.Equal(settled, booking.Requests.Count);
    }

    [Fact]
    public void After_about_thirty_seconds_without_confirmation_the_page_keeps_processing_and_links_to_My_reservations()
    {
        var page = RenderPage();
        booking.Responder = request => request.Method == HttpMethod.Post ? Accepted() : Current();
        page.Button(PayButton).Click();

        time.Advance(TimeSpan.FromSeconds(20));
        page.WaitForAssertion(() => Assert.Contains("Processing your payment", Note(page)));
        Assert.Null(page.QueryLink("see it in My reservations"));

        time.Advance(TimeSpan.FromSeconds(10));

        page.WaitForAssertion(() => Assert.Equal(GuestRoutes.MyReservations, page.Link("see it in My reservations").GetAttribute("href")));
        Assert.Contains("Processing your payment", Note(page));

        status = ReservationStatus.Confirmed;
        time.Advance(TimeSpan.FromSeconds(2));
        page.WaitForAssertion(() => Assert.Contains("Your reservation is confirmed", Note(page)));
    }

    [Fact]
    public void In_Development_a_toggle_beside_Pay_sends_Decline_and_the_page_says_payment_was_declined()
    {
        var page = RenderPage();
        booking.Responder = request => request.Method == HttpMethod.Post ? Accepted() : Current();

        page.Input(DeclineToggle).Change(true);
        page.Button(PayButton).Click();

        Assert.Equal("?outcome=Decline", booking.Requests.Last(r => r.Method == HttpMethod.Post).RequestUri!.Query);
        Assert.Contains("declined", page.Alert().TextContent, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("try again", page.Alert().TextContent, StringComparison.OrdinalIgnoreCase);
        Assert.Null(page.QueryByText("Processing your payment", exact: false));
        Assert.NotNull(page.Button(PayButton));
        Assert.Equal("15:00", Countdown(page));
    }

    [Fact]
    public void Pay_can_be_retried_after_a_decline()
    {
        var page = RenderPage();
        booking.Responder = request => request.Method == HttpMethod.Post ? Accepted() : Current();
        page.Input(DeclineToggle).Change(true);
        page.Button(PayButton).Click();

        page.Input(DeclineToggle).Change(false);
        page.Button(PayButton).Click();

        Assert.Equal("?outcome=Settle", booking.Requests.Last(r => r.Method == HttpMethod.Post).RequestUri!.Query);
        Assert.Contains("Processing your payment", Note(page));
        Assert.Empty(page.Alerts());
    }

    [Fact]
    public void Outside_Development_the_Decline_toggle_is_not_rendered()
    {
        Services.AddSingleton<IHostEnvironment>(new TestEnvironment(Environments.Production));

        var page = RenderPage();

        Assert.NotNull(page.Button(PayButton));
        Assert.Null(page.QueryInput(DeclineToggle));
    }

    [Theory]
    [InlineData(true, "Development", PaymentOutcome.Decline)]
    [InlineData(false, "Development", PaymentOutcome.Settle)]
    [InlineData(true, "Production", PaymentOutcome.Settle)]
    [InlineData(true, "Staging", PaymentOutcome.Settle)]
    public void Decline_is_only_ever_sent_in_Development(bool declineRequested, string environment, PaymentOutcome expected) =>
        Assert.Equal(expected, PaymentChoice.Outcome(declineRequested, new TestEnvironment(environment)));

    [Fact]
    public void A_Hold_that_has_expired_says_so_and_offers_to_search_again()
    {
        status = ReservationStatus.Expired;

        var page = RenderPage();

        Assert.Contains("This hold expired", Note(page));
        Assert.Equal(GuestRoutes.Search, page.Link("Search again").GetAttribute("href"));
        Assert.Null(page.QueryButton(PayButton));
        Assert.Null(QueryCountdown(page));
    }

    [Fact]
    public void When_the_countdown_reaches_ExpiresAt_the_Reservation_is_loaded_again()
    {
        var page = RenderPage();
        var before = booking.Requests.Count;
        status = ReservationStatus.Expired;

        time.Advance(TimeSpan.FromMinutes(15));

        page.WaitForAssertion(() => Assert.Contains("This hold expired", Note(page)));
        Assert.Equal(before + 1, booking.Requests.Count);
        Assert.Null(page.QueryButton(PayButton));
    }

    [Fact]
    public void A_Pending_Reservation_past_ExpiresAt_that_Booking_has_not_swept_yet_is_shown_as_expired()
    {
        time.SetUtcNow(ExpiresAt.AddSeconds(5));

        var page = RenderPage();

        Assert.Contains("This hold expired", Note(page));
        Assert.Null(page.QueryButton(PayButton));
    }

    [Theory]
    [InlineData("Confirmed", "Your reservation is confirmed. We'll see you there!")]
    [InlineData("Completed", "This stay is completed.")]
    [InlineData("Cancelled", "This reservation was cancelled.")]
    public void A_Reservation_that_is_past_Pending_is_shown_read_only(string reservationStatus, string outcome)
    {
        status = reservationStatus;

        var page = RenderPage();

        Assert.NotNull(page.GetByText(reservationStatus));
        Assert.NotNull(page.GetByText(outcome));
        Assert.Equal("$600", Price(page));
        Assert.Null(page.QueryButton(PayButton));
        Assert.Null(QueryCountdown(page));
    }

    [Fact]
    public void A_payment_that_is_already_in_progress_reloads_and_shows_processing_not_an_error()
    {
        var page = RenderPage();
        booking.Responder = request => request.Method == HttpMethod.Post
            ? BookingJson.Problem(HttpStatusCode.Conflict, BookingErrors.PaymentAlreadyInProgress)
            : Current();

        page.Button(PayButton).Click();

        Assert.Contains("Processing your payment", Note(page));
        Assert.Empty(page.Alerts());
        Assert.Null(page.QueryButton(PayButton));
    }

    [Fact]
    public void A_Reservation_that_is_no_longer_Pending_reloads_and_shows_its_current_state_not_an_error()
    {
        var page = RenderPage();
        status = ReservationStatus.Confirmed;
        booking.Responder = request => request.Method == HttpMethod.Post
            ? BookingJson.Problem(HttpStatusCode.Conflict, BookingErrors.ReservationNotPending)
            : Current();

        page.Button(PayButton).Click();

        Assert.Contains("Your reservation is confirmed", Note(page));
        Assert.Empty(page.Alerts());
        Assert.Null(page.QueryButton(PayButton));
    }

    [Fact]
    public void A_Confirmed_Reservation_can_be_cancelled_from_its_page_after_confirming()
    {
        status = ReservationStatus.Confirmed;
        var page = RenderPage();
        booking.Responder = request => request.Method == HttpMethod.Post ? CancelledNow() : Current();

        page.Button("Cancel reservation").Click();
        Assert.DoesNotContain(booking.Requests, r => r.Method == HttpMethod.Post);
        page.Dialog().Button("Cancel reservation").Click();

        Assert.Equal($"/api/reservations/{reservationId}/cancel", booking.Requests.Single(r => r.Method == HttpMethod.Post).RequestUri!.AbsolutePath);
        Assert.NotNull(page.GetByText("Cancelled"));
        Assert.NotNull(page.GetByText("This reservation was cancelled."));
        Assert.Null(page.QueryButton("Cancel reservation"));
    }

    [Fact]
    public void A_Reservation_that_can_no_longer_be_cancelled_reloads_its_page_with_the_current_state_not_an_error()
    {
        status = ReservationStatus.Confirmed;
        var page = RenderPage();
        status = ReservationStatus.Cancelled;
        booking.Responder = request => request.Method == HttpMethod.Post
            ? BookingJson.Problem(HttpStatusCode.Conflict, BookingErrors.ReservationNotCancellable)
            : Current();

        page.Button("Cancel reservation").Click();
        page.Dialog().Button("Cancel reservation").Click();

        Assert.NotNull(page.GetByText("This reservation was cancelled."));
        Assert.Empty(page.Alerts());
    }

    [Theory]
    [InlineData("Pending")]
    [InlineData("Cancelled")]
    [InlineData("Completed")]
    public void Cancel_is_not_offered_on_the_page_of_a_Reservation_that_is_not_Confirmed(string reservationStatus)
    {
        status = reservationStatus;

        var page = RenderPage();

        Assert.NotNull(page.GetByText(reservationStatus));
        Assert.Null(page.QueryButton("Cancel reservation"));
    }

    [Fact]
    public void The_page_shows_the_accommodation_name_property_and_city_from_Search_or_says_it_is_no_longer_listed()
    {
        var accommodationId = Guid.NewGuid();
        booking.Responder = _ => BookingJson.Json(HttpStatusCode.OK, BookingJson.Reservation(id: reservationId, accommodationId: accommodationId, expiresAt: ExpiresAt));
        search.Responder = _ => SearchHttp.Found(SearchJson.Accommodation(id: accommodationId, name: "Sea View Suite", propertyName: "Harbour Hotel", city: "Lisbon"));

        var page = RenderPage();

        Assert.NotNull(page.GetByText("Sea View Suite"));
        Assert.NotNull(page.GetByText("Harbour Hotel"));
        Assert.NotNull(page.GetByText("Lisbon"));

        search.RespondWith(HttpStatusCode.NotFound);
        var unlisted = RenderPage();

        Assert.NotNull(unlisted.GetByText("Accommodation no longer listed"));
        Assert.Equal("$600", Price(unlisted));
    }

    [Fact]
    public void Another_Guests_Reservation_looks_like_it_does_not_exist()
    {
        booking.Responder = _ => BookingJson.Problem(HttpStatusCode.NotFound, BookingErrors.ReservationNotFound);

        var page = RenderPage();

        Assert.NotNull(page.Heading("We couldn't find that reservation"));
        Assert.Null(page.QueryRegion("Reservation summary"));
    }

    [Fact]
    public void Booking_being_down_shows_an_unavailable_message_with_a_way_to_retry()
    {
        booking.RespondWith(HttpStatusCode.InternalServerError);

        var page = RenderPage();

        Assert.NotNull(page.Heading("This reservation is temporarily unavailable"));
        Assert.Equal(GuestRoutes.Reservation(reservationId), page.Link("Try again").GetAttribute("href"));
    }

    [Fact]
    public void Pay_failing_because_Booking_is_down_says_so_and_Pay_stays_available()
    {
        var page = RenderPage();
        booking.Responder = request => request.Method == HttpMethod.Post ? new HttpResponseMessage(HttpStatusCode.InternalServerError) : Current();

        page.Button(PayButton).Click();

        Assert.Contains("try again", page.Alert().TextContent);
        Assert.Null(page.QueryByText("Processing your payment", exact: false));
        Assert.NotNull(page.Button(PayButton));
    }

    [Fact]
    public void A_Guest_whose_session_has_ended_is_sent_to_sign_in_and_back_to_the_Reservation()
    {
        booking.Responder = _ => new HttpResponseMessage(HttpStatusCode.Unauthorized);

        RenderPage();

        var uri = Services.GetRequiredService<NavigationManager>().Uri;
        Assert.Contains("/authentication/login?returnUrl=", uri);
        Assert.Contains(Uri.EscapeDataString(GuestRoutes.Reservation(reservationId)), uri);
    }

    [Fact]
    public async Task A_paused_page_resumes_processing_after_Pay_was_accepted_instead_of_offering_Pay_again()
    {
        var store = new BrowserStateStore();
        await using (var before = new PausedPage(this))
        {
            var page = before.Render();
            booking.Responder = request => request.Method == HttpMethod.Post ? Accepted() : Current();
            page.Button(PayButton).Click();
            await before.PauseAsync(store);
        }

        time.Advance(TimeSpan.FromMinutes(3));
        var requestsBeforeResume = booking.Requests.Count;
        await using var resumed = new PausedPage(this);
        await resumed.ResumeAsync(store);
        var resumedPage = resumed.Render();

        Assert.Contains("Processing your payment", Note(resumedPage));
        Assert.Null(resumedPage.QueryButton(PayButton));
        resumedPage.WaitForAssertion(() => Assert.True(booking.Requests.Count > requestsBeforeResume));

        status = ReservationStatus.Confirmed;
        time.Advance(TimeSpan.FromSeconds(2));
        resumedPage.WaitForAssertion(() => Assert.Contains("Your reservation is confirmed", Note(resumedPage)));
    }

    [Fact]
    public async Task A_paused_page_reloads_the_Reservation_and_counts_down_from_ExpiresAt_not_from_how_long_it_was_open()
    {
        var store = new BrowserStateStore();
        await using (var before = new PausedPage(this))
        {
            before.Render();
            await before.PauseAsync(store);
        }

        status = ReservationStatus.Confirmed;
        time.Advance(TimeSpan.FromMinutes(5));
        await using var resumed = new PausedPage(this);
        await resumed.ResumeAsync(store);
        var resumedPage = resumed.Render();

        resumedPage.WaitForAssertion(() => Assert.Contains("Your reservation is confirmed", Note(resumedPage)));
        Assert.Null(resumedPage.QueryButton(PayButton));
    }

    [Fact]
    public async Task A_paused_Pending_page_shows_the_time_left_until_ExpiresAt_when_it_resumes()
    {
        var store = new BrowserStateStore();
        await using (var before = new PausedPage(this))
        {
            before.Render();
            await before.PauseAsync(store);
        }

        time.Advance(TimeSpan.FromMinutes(6));
        await using var resumed = new PausedPage(this);
        await resumed.ResumeAsync(store);
        var resumedPage = resumed.Render();

        Assert.Equal("9:00", Countdown(resumedPage));
    }

    private const string PayButton = "Pay $600";
    private const string DeclineToggle = "Make the payment decline (Development only)";

    private static string Countdown(IRenderedComponent<Reservation> page) => page.GetByRole("timer", "Time left to pay").TextContent.Trim();

    private static AngleSharp.Dom.IElement? QueryCountdown(IRenderedComponent<Reservation> page) => page.QueryByRole("timer", "Time left to pay");

    private static string Price(IRenderedComponent<Reservation> page) => page.Region("Reservation summary").DefinitionOf("Price").TextContent.Trim();

    private static string Note(IRenderedComponent<Reservation> page) => page.Status().TextContent;

    private IRenderedComponent<Reservation> RenderPage()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo(GuestRoutes.Reservation(reservationId));
        return Render<Reservation>(parameters => parameters.Add(p => p.ReservationId, reservationId));
    }

    private HttpResponseMessage Current() =>
        BookingJson.Json(HttpStatusCode.OK, BookingJson.Reservation(id: reservationId, status: status, expiresAt: ExpiresAt));

    private HttpResponseMessage Accepted() =>
        BookingJson.Json(HttpStatusCode.Accepted, BookingJson.Reservation(id: reservationId, status: ReservationStatus.Pending, expiresAt: ExpiresAt));

    private HttpResponseMessage CancelledNow() =>
        BookingJson.Json(HttpStatusCode.OK, BookingJson.Reservation(id: reservationId, status: ReservationStatus.Cancelled, expiresAt: ExpiresAt));

    private sealed class PausedPage : BunitContext
    {
        private readonly ReservationPageTests owner;

        public PausedPage(ReservationPageTests owner)
        {
            this.owner = owner;
            JSInterop.Mode = JSRuntimeMode.Loose;
            Services.AddComponentSession();
            Services.AddHttpClient<BookingClient>(client => client.BaseAddress = new Uri("http://booking.test/api/")).AddHttpMessageHandler<AccessTokenHandler>()
                .ConfigurePrimaryHttpMessageHandler(() => owner.booking);
            Services.AddSingleton<TimeProvider>(owner.time);
            Services.AddHttpClient<SearchClient>(client => client.BaseAddress = new Uri("http://search.test/api/"))
                .ConfigurePrimaryHttpMessageHandler(() => owner.search);
            Services.AddScoped<AccommodationNames>();
            Services.AddSingleton<IHostEnvironment>(new TestEnvironment(Environments.Development));
            Services.AddSingleton<ComponentStatePersistenceManager>(_ =>
                new(NullLogger<ComponentStatePersistenceManager>.Instance));
            Services.AddSingleton(provider => provider.GetRequiredService<ComponentStatePersistenceManager>().State);
            Services.AddSupplyValueFromPersistentComponentStateProvider();
            Services.GetRequiredService<NavigationManager>().NavigateTo(GuestRoutes.Reservation(owner.reservationId));
        }

        public IRenderedComponent<Reservation> Render() =>
            Render<Reservation>(parameters => parameters.Add(p => p.ReservationId, owner.reservationId));

        public Task PauseAsync(IPersistentComponentStateStore store) =>
            Services.GetRequiredService<ComponentStatePersistenceManager>().PersistStateAsync(store, Renderer);

        public Task ResumeAsync(IPersistentComponentStateStore store) =>
            Services.GetRequiredService<ComponentStatePersistenceManager>().RestoreStateAsync(store, RestoreContext.InitialValue);
    }

    private sealed class BrowserStateStore : IPersistentComponentStateStore
    {
        private IDictionary<string, byte[]> state = new Dictionary<string, byte[]>();

        public Task<IDictionary<string, byte[]>> GetPersistedStateAsync() => Task.FromResult(state);

        public Task PersistStateAsync(IReadOnlyDictionary<string, byte[]> state)
        {
            this.state = state.ToDictionary(pair => pair.Key, pair => pair.Value);
            return Task.CompletedTask;
        }

        public bool SupportsRenderMode(IComponentRenderMode? renderMode) => true;
    }

    private sealed class TestEnvironment(string name) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = name;

        public string ApplicationName { get; set; } = "BookFast.Web.Guest";

        public string ContentRootPath { get; set; } = "";

        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}

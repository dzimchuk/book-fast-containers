using System.Net;
using System.Text;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using System.Security.Claims;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Caching.Distributed;

namespace BookFast.Web.Common.Tests;

public class SessionsAcrossReplicasTests(SharedStoreFixture store) : IClassFixture<SharedStoreFixture>
{
    [Fact]
    public async Task A_session_started_on_one_replica_is_used_on_another_after_the_first_has_gone()
    {
        var service = new FakeHandler();
        var first = await StartReplicaAsync(FakeHandler.Identity(), service);
        var (cookie, _) = await first.SignInAsync(TimeSpan.FromHours(1));
        await first.DisposeAsync();

        await using var second = await StartReplicaAsync(FakeHandler.Identity(), service);
        using var response = await second.CallServiceAsync(cookie);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal($"Bearer {Replica.AccessToken}", service.Requests.Single().Request.Headers.Authorization!.ToString());
    }

    [Fact]
    public async Task A_token_refreshed_on_one_replica_is_used_by_the_other_so_the_refresh_token_is_redeemed_once()
    {
        var identity = FakeHandler.Identity(
            """{"access_token":"new-access-token","refresh_token":"new-refresh-token","expires_in":3600}""", HttpStatusCode.OK);
        var service = new FakeHandler();
        await using var first = await StartReplicaAsync(identity, service);
        await using var second = await StartReplicaAsync(identity, service);
        var (cookie, _) = await first.SignInAsync(TimeSpan.FromSeconds(10));

        using var onSecond = await second.CallServiceAsync(cookie);
        using var onFirst = await first.CallServiceAsync(cookie);

        Assert.Equal(HttpStatusCode.OK, onSecond.StatusCode);
        Assert.Equal(HttpStatusCode.OK, onFirst.StatusCode);
        Assert.All(service.Requests, call => Assert.Equal("Bearer new-access-token", call.Request.Headers.Authorization!.ToString()));
        var refresh = Assert.Single(identity.Requests, call => call.Request.RequestUri!.AbsolutePath == "/connect/token");
        Assert.Contains($"refresh_token={Replica.RefreshToken}", refresh.Body);
    }

    [Fact]
    public async Task Stored_tokens_are_encrypted_and_expire_with_the_sign_in_session()
    {
        await using var replica = await StartReplicaAsync(FakeHandler.Identity(), new FakeHandler());
        var (_, sessionId) = await replica.SignInAsync(TimeSpan.FromHours(1));

        await using var connection = new SqlConnection(store.SessionsConnectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = new SqlCommand("SELECT [Value], [ExpiresAtTime] FROM [web].[GuestAppCache] WHERE [Id] = @id", connection);
        command.Parameters.AddWithValue("@id", "bf:tokens:" + sessionId);
        await using var row = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        Assert.True(await row.ReadAsync(TestContext.Current.CancellationToken));

        var stored = Encoding.UTF8.GetString((byte[])row["Value"]);
        Assert.DoesNotContain(Replica.AccessToken, stored);
        Assert.DoesNotContain(Replica.RefreshToken, stored);
        var expiresAt = (DateTimeOffset)row["ExpiresAtTime"];
        Assert.InRange(expiresAt, DateTimeOffset.UtcNow.AddHours(12).AddMinutes(-5), DateTimeOffset.UtcNow.AddHours(12).AddMinutes(5));
    }

    [Fact]
    public async Task The_session_store_being_down_fails_the_service_call_without_signing_the_user_out()
    {
        var service = new FakeHandler();
        await using var healthy = await StartReplicaAsync(FakeHandler.Identity(), service);
        var (cookie, _) = await healthy.SignInAsync(TimeSpan.FromHours(1));
        await using var cutOff = await Replica.StartAsync(
            "Server=tcp:127.0.0.1,1;Initial Catalog=bookfast;User ID=sa;Password=unused;Connect Timeout=2;ConnectRetryCount=0;TrustServerCertificate=true",
            store.KeysPath, FakeHandler.Identity(), service, createTables: false);

        using var response = await cutOff.CallServiceAsync(cookie);

        // Still signed in (no challenge, the cookie is kept), but the call could not be made.
        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.False(response.Headers.Contains("Set-Cookie"));
        Assert.Empty(service.Requests);
    }

    [Fact]
    public async Task Discovery_failure_preserves_the_cookie_and_does_not_call_the_backend()
    {
        var service = new FakeHandler();
        var identity = new FakeHandler { Responder = _ => throw new HttpRequestException("private-discovery-details") };
        await using var replica = await StartReplicaAsync(identity, service);
        var (cookie, _) = await replica.SignInAsync(TimeSpan.FromSeconds(10));

        using var response = await replica.CallServiceAsync(cookie);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.False(response.Headers.Contains("Set-Cookie"));
        Assert.Empty(service.Requests);
        Assert.DoesNotContain("private-discovery", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_missing_cache_table_is_an_operation_failure_not_a_sign_out()
    {
        var service = new FakeHandler();
        await using var healthy = await StartReplicaAsync(FakeHandler.Identity(), service);
        var (cookie, _) = await healthy.SignInAsync(TimeSpan.FromHours(1));
        await using var missingTable = await Replica.StartAsync(store.SessionsConnectionString, store.KeysPath,
            FakeHandler.Identity(), service, createTables: false, tableName: "AbsentCache_" + Guid.NewGuid().ToString("N"));

        using var response = await missingTable.CallServiceAsync(cookie);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.False(response.Headers.Contains("Set-Cookie"));
        Assert.Empty(service.Requests);
    }

    [Fact]
    public async Task Malformed_stored_tokens_do_not_invalidate_the_cookie()
    {
        var service = new FakeHandler();
        await using var replica = await StartReplicaAsync(FakeHandler.Identity(), service);
        var (cookie, session) = await replica.SignInAsync(TimeSpan.FromHours(1));
        var protector = replica.Services.GetRequiredService<IDataProtectionProvider>()
            .CreateProtector("BookFast.Web.Authentication.UserTokens");
        var cache = replica.Services.GetRequiredService<IDistributedCache>();

        foreach (var json in new[] { "null", "{}", "not json", """{"AccessToken":"private-access"}""" })
        {
            await cache.SetAsync("bf:tokens:" + session, protector.Protect(Encoding.UTF8.GetBytes(json)),
                new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = TimeSpan.FromHours(1) },
                TestContext.Current.CancellationToken);

            using var response = await replica.CallServiceAsync(cookie);

            Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
            Assert.False(response.Headers.Contains("Set-Cookie"));
            Assert.Empty(service.Requests);
        }
    }

    [Fact]
    public async Task A_paused_circuits_state_stored_by_one_replica_is_found_by_another()
    {
        await using var first = await StartReplicaAsync(FakeHandler.Identity(), new FakeHandler());
        await using var second = await StartReplicaAsync(FakeHandler.Identity(), new FakeHandler());
        var key = "circuit-" + Guid.NewGuid().ToString("N");

        await first.Services.GetRequiredService<HybridCache>().SetAsync(key, "persisted state", cancellationToken: TestContext.Current.CancellationToken);
        var found = await second.Services.GetRequiredService<HybridCache>().GetOrCreateAsync(
            key, _ => ValueTask.FromResult("nothing"), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal("persisted state", found);
    }

    [Fact]
    public async Task A_cookie_works_again_after_a_session_store_fault_without_another_sign_in()
    {
        var service = new FakeHandler();
        await using var healthy = await StartReplicaAsync(FakeHandler.Identity(), service);
        var (cookie, _) = await healthy.SignInAsync(TimeSpan.FromHours(1));
        var fault = new FaultingStore(healthy.Services.GetRequiredService<IUserTokenStore>()) { FailRead = true };
        await using var replica = await Replica.StartAsync(store.SessionsConnectionString, store.KeysPath, FakeHandler.Identity(), service,
            createTables: false, configureServices: services => services.AddSingleton<IUserTokenStore>(fault));

        using var failed = await replica.CallServiceAsync(cookie);
        Assert.Equal(HttpStatusCode.InternalServerError, failed.StatusCode);
        Assert.False(failed.Headers.Contains("Set-Cookie"));
        Assert.Empty(service.Requests);

        fault.FailRead = false;
        using var recovered = await replica.CallServiceAsync(cookie);
        Assert.Equal(HttpStatusCode.OK, recovered.StatusCode);
    }

    [Fact]
    public async Task Refreshed_tokens_must_be_saved_before_a_service_call_can_succeed()
    {
        var service = new FakeHandler();
        await using var healthy = await StartReplicaAsync(FakeHandler.Identity(), service);
        var (cookie, session) = await healthy.SignInAsync(TimeSpan.FromSeconds(10));
        var fault = new FaultingStore(healthy.Services.GetRequiredService<IUserTokenStore>()) { FailWrite = true };
        await using var replica = await Replica.StartAsync(store.SessionsConnectionString, store.KeysPath,
            FakeHandler.Identity("""{"access_token":"new-access","refresh_token":"new-refresh","expires_in":3600}""", HttpStatusCode.OK), service,
            createTables: false, configureServices: services => services.AddSingleton<IUserTokenStore>(fault));

        using var failed = await replica.CallServiceAsync(cookie);

        Assert.Equal(HttpStatusCode.InternalServerError, failed.StatusCode);
        Assert.False(failed.Headers.Contains("Set-Cookie"));
        Assert.Empty(service.Requests);
        Assert.Equal(Replica.RefreshToken, (await fault.FindAsync(session, TestContext.Current.CancellationToken))!.RefreshToken);
    }

    [Fact]
    public async Task Failed_initial_token_persistence_handles_the_callback_without_issuing_a_cookie()
    {
        await using var healthy = await StartReplicaAsync(FakeHandler.Identity(), new FakeHandler());
        var fault = new FaultingStore(healthy.Services.GetRequiredService<IUserTokenStore>()) { FailWrite = true };
        await using var replica = await Replica.StartAsync(store.SessionsConnectionString, store.KeysPath, FakeHandler.Identity(), new FakeHandler(),
            createTables: false, configureServices: services => services.AddSingleton<IUserTokenStore>(fault));
        var options = replica.Services.GetRequiredService<IOptionsMonitor<OpenIdConnectOptions>>().Get(OpenIdConnectDefaults.AuthenticationScheme);
        var http = new DefaultHttpContext { RequestServices = replica.Services };
        await using var body = new MemoryStream();
        http.Response.Body = body;
        var context = new TokenValidatedContext(http,
            new AuthenticationScheme(OpenIdConnectDefaults.AuthenticationScheme, null, typeof(OpenIdConnectHandler)),
            options, new ClaimsPrincipal(new ClaimsIdentity("test")), new AuthenticationProperties())
        {
            TokenEndpointResponse = new OpenIdConnectMessage { AccessToken = "private-access", RefreshToken = "private-refresh", ExpiresIn = "3600" },
        };

        await options.Events.TokenValidated(context);

        Assert.True(context.Result?.Handled);
        Assert.Equal(500, http.Response.StatusCode);
        Assert.False(http.Response.Headers.ContainsKey("Set-Cookie"));
        Assert.DoesNotContain("private", Encoding.UTF8.GetString(body.ToArray()));
    }

    [Fact]
    public async Task Failed_cleanup_does_not_override_an_explicitly_invalid_refresh_grant()
    {
        await using var healthy = await StartReplicaAsync(FakeHandler.Identity(), new FakeHandler());
        var (_, session) = await healthy.SignInAsync(TimeSpan.FromSeconds(10));
        var fault = new FaultingStore(healthy.Services.GetRequiredService<IUserTokenStore>()) { FailRemove = true };
        await using var replica = await Replica.StartAsync(store.SessionsConnectionString, store.KeysPath, FakeHandler.Identity(), new FakeHandler(),
            createTables: false, configureServices: services => services.AddSingleton<IUserTokenStore>(fault));
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim(SessionClaim.Type, session)], "test"));

        var token = await replica.Services.GetRequiredService<UserTokenManager>().GetAccessTokenAsync(user, TestContext.Current.CancellationToken);

        Assert.Null(token);
        Assert.NotNull(await fault.FindAsync(session, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Logout_clears_the_cookie_even_if_the_token_entry_cannot_be_removed()
    {
        await using var healthy = await StartReplicaAsync(FakeHandler.Identity(), new FakeHandler());
        var (cookie, _) = await healthy.SignInAsync(TimeSpan.FromHours(1));
        var fault = new FaultingStore(healthy.Services.GetRequiredService<IUserTokenStore>()) { FailRemove = true };
        await using var replica = await Replica.StartAsync(store.SessionsConnectionString, store.KeysPath, FakeHandler.Identity(), new FakeHandler(),
            createTables: false, configureServices: services => services.AddSingleton<IUserTokenStore>(fault));
        using var request = new HttpRequestMessage(HttpMethod.Post, AuthenticationExtensions.LogoutPath);
        request.Headers.Add("Cookie", cookie);

        using var response = await replica.Client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains(response.Headers.GetValues("Set-Cookie"), value => value.StartsWith(".BookFast.Test=;", StringComparison.Ordinal));
    }

    private sealed class FaultingStore(IUserTokenStore inner) : IUserTokenStore
    {
        public bool FailRead { get; set; }
        public bool FailWrite { get; init; }
        public bool FailRemove { get; init; }
        public Task<UserTokens?> FindAsync(string sessionId, CancellationToken cancellationToken = default) =>
            FailRead ? Task.FromException<UserTokens?>(new IOException("private-store-details")) : inner.FindAsync(sessionId, cancellationToken);
        public Task SaveAsync(string sessionId, UserTokens tokens, CancellationToken cancellationToken = default) =>
            FailWrite ? Task.FromException(new IOException("private-store-details")) : inner.SaveAsync(sessionId, tokens, cancellationToken);
        public Task RemoveAsync(string sessionId, CancellationToken cancellationToken = default) =>
            FailRemove ? Task.FromException(new IOException("private-store-details")) : inner.RemoveAsync(sessionId, cancellationToken);
    }

    private Task<Replica> StartReplicaAsync(FakeHandler identity, FakeHandler service) =>
        Replica.StartAsync(store.SessionsConnectionString, store.KeysPath, identity, service);
}

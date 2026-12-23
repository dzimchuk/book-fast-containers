using System.Net;
using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace BookFast.Web.Common.Authentication;

internal sealed class UserTokenManager(
    IUserTokenStore store,
    IOptionsMonitor<OpenIdConnectOptions> oidcOptions,
    TimeProvider clock,
    ILogger<UserTokenManager> logger)
{
    private static readonly TimeSpan ExpiryMargin = TimeSpan.FromSeconds(60);

    // Lock striping bounds memory; rereading under the gate avoids redundant refreshes within this replica.
    private readonly SemaphoreSlim[] refreshGates = Enumerable.Range(0, 64).Select(_ => new SemaphoreSlim(1, 1)).ToArray();

    public async Task<string> GetAccessTokenAsync(ClaimsPrincipal user, CancellationToken cancellationToken = default)
    {
        var sessionId = user.FindFirstValue(SessionClaim.Type);
        if (sessionId is null || await store.FindAsync(sessionId, cancellationToken) is not { } tokens)
        {
            return null;
        }

        if (IsFresh(tokens))
        {
            return tokens.AccessToken;
        }

        var gate = refreshGates[(StringComparer.Ordinal.GetHashCode(sessionId) & int.MaxValue) % refreshGates.Length];
        await gate.WaitAsync(cancellationToken);
        try
        {
            if (await store.FindAsync(sessionId, cancellationToken) is not { } current)
            {
                return null;
            }

            if (IsFresh(current))
            {
                return current.AccessToken;
            }

            var refreshed = await RefreshAsync(current, cancellationToken);
            if (refreshed is null)
            {
                try
                {
                    await store.RemoveAsync(sessionId, cancellationToken);
                }
                catch (Exception exception) when (AuthenticationFailures.IsOperational(exception, cancellationToken))
                {
                    AuthenticationFailures.Log(logger, exception);
                }

                return null;
            }

            await store.SaveAsync(sessionId, refreshed, cancellationToken);
            return refreshed.AccessToken;
        }
        finally
        {
            gate.Release();
        }
    }

    private bool IsFresh(UserTokens tokens) => tokens.AccessTokenExpiresAt - clock.GetUtcNow() > ExpiryMargin;

    private async Task<UserTokens> RefreshAsync(UserTokens current, CancellationToken cancellationToken)
    {
        if (current.RefreshToken is null)
        {
            return null;
        }

        var options = oidcOptions.Get(OpenIdConnectDefaults.AuthenticationScheme);
        var configuration = await options.ConfigurationManager!.GetConfigurationAsync(cancellationToken);
        
        using var content = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "refresh_token",
            ["refresh_token"] = current.RefreshToken,
            ["client_id"] = options.ClientId!,
            ["client_secret"] = options.ClientSecret!,
        });
        
        using var response = await options.Backchannel.PostAsync(configuration.TokenEndpoint, content, cancellationToken);
        
        if (!response.IsSuccessStatusCode)
        {
            if (response.StatusCode == HttpStatusCode.BadRequest)
            {
                var failure = await response.Content.ReadFromJsonAsync<TokenResponse>(cancellationToken);
                if (failure?.Error == "invalid_grant")
                {
                    logger.LogInformation("Identity rejected a session's refresh grant; signing the user out.");
                    return null;
                }
            }

            throw new AuthenticationException(statusCode:
                (int)response.StatusCode >= 500 || (int)response.StatusCode == 429 ? (int)response.StatusCode : 500);
        }

        var body = await response.Content.ReadFromJsonAsync<TokenResponse>(cancellationToken);
        if (string.IsNullOrWhiteSpace(body?.AccessToken))
        {
            throw new JsonException("Identity returned a refresh response without an access token.");
        }

        // Identity's reuse leeway permits concurrent refreshes on other replicas; the last persisted pair wins.
        return new UserTokens(body.AccessToken, body.RefreshToken ?? current.RefreshToken,
            clock.GetUtcNow().AddSeconds(body.ExpiresIn ?? 300));
    }

    private sealed record TokenResponse(
        [property: JsonPropertyName("access_token")] string AccessToken,
        [property: JsonPropertyName("refresh_token")] string RefreshToken,
        [property: JsonPropertyName("expires_in")] int? ExpiresIn,
        [property: JsonPropertyName("error")] string Error);
}

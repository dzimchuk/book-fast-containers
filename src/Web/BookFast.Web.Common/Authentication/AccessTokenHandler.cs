using System.Net.Http.Headers;
using Microsoft.Extensions.Logging;

namespace BookFast.Web.Common.Authentication;

public sealed class AccessTokenHandler : DelegatingHandler
{
    private readonly CurrentUser currentUser;
    private readonly UserTokenManager tokens;
    private readonly ILogger<AccessTokenHandler> logger;

    internal AccessTokenHandler(CurrentUser currentUser, UserTokenManager tokens, ILogger<AccessTokenHandler> logger)
    {
        this.currentUser = currentUser;
        this.tokens = tokens;
        this.logger = logger;
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        string token;
        try
        {
            var user = await currentUser.GetAsync();
            token = user is null ? null : await tokens.GetAccessTokenAsync(user, cancellationToken);
        }
        catch (AuthenticationException exception)
        {
            AuthenticationFailures.Log(logger, exception);
            throw;
        }
        catch (Exception exception) when (AuthenticationFailures.IsOperational(exception, cancellationToken))
        {
            AuthenticationFailures.Log(logger, exception);
            throw new AuthenticationException(innerException: exception);
        }

        if (token is null)
        {
            throw new AuthenticationException(requiresSignIn: true);
        }

        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return await base.SendAsync(request, cancellationToken);
    }
}

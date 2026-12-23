namespace BookFast.Web.Common.Authentication;

public sealed record UserTokens(string AccessToken, string RefreshToken, DateTimeOffset AccessTokenExpiresAt);

/// <summary>The claim that links a cookie session to its <see cref="UserTokens"/>.</summary>
public static class SessionClaim
{
    public const string Type = "bf_session";
}

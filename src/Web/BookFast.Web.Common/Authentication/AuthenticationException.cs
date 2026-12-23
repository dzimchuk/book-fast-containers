namespace BookFast.Web.Common.Authentication;

public sealed class AuthenticationException : Exception
{
    internal AuthenticationException(bool requiresSignIn = false, int statusCode = 500, Exception innerException = null)
        : base(requiresSignIn ? "Your session has expired." : "Authentication could not be completed.", innerException)
    {
        RequiresSignIn = requiresSignIn;
        StatusCode = requiresSignIn ? 401 : statusCode;
    }

    public bool RequiresSignIn { get; }
    public int StatusCode { get; }
}

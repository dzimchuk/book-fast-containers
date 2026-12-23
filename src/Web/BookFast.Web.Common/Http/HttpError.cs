using BookFast.Common.SeedWork;

namespace BookFast.Web.Common.Http;

public record HttpError : Error
{
    public HttpError(string code, string description, int status = 500)
        : base(code, description, ErrorType.Failure) => Status = status;

    public int Status { get; }
}

public static class HttpErrors
{
    public static readonly Error AuthenticationRequired = new HttpError("Bff.AuthenticationRequired", "Your session has expired.", 401);
    public static readonly Error OperationFailed = new HttpError("Bff.OperationFailed", "The operation could not be completed. Please try again.");

    public static HttpError Upstream(int status) =>
        new("Bff.UpstreamFailure", "The operation could not be completed. Please try again.", status);

    public static bool RequiresSignIn(this Error error) => error.Code == AuthenticationRequired.Code;
    public static int StatusCode(this Error error) => error is HttpError http ? http.Status : 500;
}

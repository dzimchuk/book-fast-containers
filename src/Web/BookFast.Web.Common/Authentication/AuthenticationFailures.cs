using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;

namespace BookFast.Web.Common.Authentication;

internal static class AuthenticationFailures
{
    public static bool IsOperational(Exception exception, CancellationToken cancellationToken) =>
        exception is AuthenticationException or SqlException or HttpRequestException or IOException or JsonException or CryptographicException
        || exception is OperationCanceledException && !cancellationToken.IsCancellationRequested
        || exception is InvalidOperationException { InnerException: { } inner } && IsOperational(inner, cancellationToken);

    public static void Log(ILogger logger, Exception exception)
    {
        // Exception messages can contain tokens, SAS URLs or connection details.
        logger.LogError("An authentication operation failed ({ExceptionType}, HResult {HResult}, SQL error {SqlError}, status {StatusCode}). {StackTrace}",
            exception.GetType().FullName, exception.HResult, (exception as SqlException)?.Number,
            (exception as AuthenticationException)?.StatusCode, exception.StackTrace);
    }
}

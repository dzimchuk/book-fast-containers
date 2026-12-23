using System.Text.Json;
using BookFast.Web.Common.Http;

namespace BookFast.Web.Provider.PropertyManagement;

/// <summary>
/// A service's problem response (RFC 7807): <see cref="Code"/> is the error code
/// (<c>Properties.PropertyNotFound</c>, <c>General.Validation</c>, ...). Validation failures are extra members of the
/// body, one per FluentValidation error code, whose value is the message.
/// </summary>
public sealed record ServiceProblem : HttpError
{
    public ServiceProblem(int status, string code, string? detail, IReadOnlyList<ValidationFailure> failures)
        : base(code, detail ?? "The request was rejected.", status)
    {
        Detail = detail;
        Failures = failures;
    }

    public string? Detail { get; }
    public IReadOnlyList<ValidationFailure> Failures { get; }
    public const string ValidationCode = "General.Validation";

    private static readonly HashSet<string> StandardMembers = new(StringComparer.OrdinalIgnoreCase)
    {
        "type", "title", "status", "detail", "instance", "traceId",
    };

    public bool IsValidation => Code == ValidationCode;

    public static async Task<ServiceProblem> ReadAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var status = (int)response.StatusCode;

        try
        {
            using var body = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
            if (body.RootElement.ValueKind != JsonValueKind.Object)
            {
                return new ServiceProblem(status, "Unknown", null, []);
            }

            var root = body.RootElement;
            var failures = root.EnumerateObject()
                .Where(member => !StandardMembers.Contains(member.Name) && member.Value.ValueKind == JsonValueKind.String)
                .Select(member => new ValidationFailure(member.Name, member.Value.GetString()!))
                .ToList();

            return new ServiceProblem(
                status,
                root.TryGetProperty("title", out var title) && title.ValueKind == JsonValueKind.String ? title.GetString()! : "Unknown",
                root.TryGetProperty("detail", out var detail) && detail.ValueKind == JsonValueKind.String ? detail.GetString() : null,
                failures);
        }
        catch (JsonException)
        {
            return new ServiceProblem(status, "Unknown", null, []);
        }
    }
}

/// <param name="Code">The validator that failed, e.g. <c>NotEmptyValidator</c>, or a custom code such as <c>FacilityNotPropertyScoped</c>.</param>
/// <param name="Message">What PropertyManagement says, e.g. <c>'Name' must not be empty.</c>.</param>
public sealed record ValidationFailure(string Code, string Message);

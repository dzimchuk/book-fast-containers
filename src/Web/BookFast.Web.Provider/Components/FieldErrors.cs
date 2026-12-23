using System.Text.RegularExpressions;
using BookFast.Web.Provider.PropertyManagement;

namespace BookFast.Web.Provider.Components;

/// <summary>
/// A service's validation problem laid out per form field. PropertyManagement reports a failure by validator code with
/// a message that names the property (<c>'Zip Code' must not be empty.</c>), not by field path, so a failure is matched to a
/// field by the quoted name in its message, or by its own code when the message quotes a value instead
/// (<c>FacilityNotPropertyScoped</c>). Anything that matches no field is kept as a general message for the top of the form.
/// </summary>
public sealed partial class FieldErrors
{
    public static FieldErrors None { get; } = new([], []);

    private readonly Dictionary<string, string> fields;

    private FieldErrors(Dictionary<string, string> fields, List<string> general)
    {
        this.fields = fields;
        General = general;
    }

    /// <summary>Messages that belong to no single field (an unknown error, or a failure that is not a validation problem).</summary>
    public IReadOnlyList<string> General { get; }

    public bool Any => fields.Count > 0 || General.Count > 0;

    public string? For(string field) => fields.GetValueOrDefault(field);

    /// <param name="problem">The rejection.</param>
    /// <param name="fieldByName">Form field per property name as it appears in messages (spaces ignored, case ignored).</param>
    /// <param name="fieldByCode">Form field per error code, for failures whose message does not name the property.</param>
    public static FieldErrors From(
        ServiceProblem problem,
        IReadOnlyDictionary<string, string> fieldByName,
        IReadOnlyDictionary<string, string>? fieldByCode = null)
    {
        var fields = new Dictionary<string, string>();
        var general = new List<string>();

        if (!problem.IsValidation)
        {
            general.Add(problem.Detail ?? problem.Code);
            return new FieldErrors(fields, general);
        }

        var byName = fieldByName.ToDictionary(pair => Normalise(pair.Key), pair => pair.Value);

        foreach (var failure in problem.Failures)
        {
            string? field = null;
            if (fieldByCode?.TryGetValue(failure.Code, out var coded) == true)
            {
                field = coded;
            }
            else if (QuotedName().Match(failure.Message) is { Success: true } match)
            {
                byName.TryGetValue(Normalise(match.Groups["name"].Value), out field);
            }

            if (field is null)
            {
                general.Add(failure.Message);
            }
            else
            {
                fields.TryAdd(field, failure.Message);
            }
        }

        return new FieldErrors(fields, general);
    }

    private static string Normalise(string name) => name.Replace(" ", "").ToLowerInvariant();

    [GeneratedRegex("'(?<name>[^']+)'")]
    private static partial Regex QuotedName();
}

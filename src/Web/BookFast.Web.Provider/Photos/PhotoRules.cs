namespace BookFast.Web.Provider.Photos;

public static class PhotoRules
{
    public const long MaxBytes = 10 * 1024 * 1024;

    public const string Accept = "image/jpeg,image/png,image/webp";

    private static readonly HashSet<string> ContentTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "image/jpeg", "image/png", "image/webp",
    };

    public static string? Reject(string fileName, string? contentType, long size)
    {
        if (contentType is null || !ContentTypes.Contains(contentType))
        {
            return $"{fileName} isn't a JPEG, PNG or WebP image.";
        }

        if (size > MaxBytes)
        {
            return $"{fileName} is larger than 10 MB.";
        }

        return null;
    }
}

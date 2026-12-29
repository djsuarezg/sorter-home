using SorterHome.Domain.Items;

namespace SorterHome.Api.Items;

/// <summary>
/// The search keys of the items (<see cref="TextKey"/>) split the accents with Unicode
/// normalization, which needs ICU. In .NET's invariant globalization mode (the environment variable
/// DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1, set by Alpine and chiseled images, or the build setting
/// InvariantGlobalization=true) the accents are kept: "Jardín" would get the key "jardín", the
/// search would silently miss it, and the wrong keys would be saved with the current
/// <c>search_keys_version</c>, so the backfill would never repair them. Program.cs calls
/// <see cref="EnsureAvailable()"/> before anything else, so the API does not start then. It does
/// not use the database: the API still starts while the database is down.
/// </summary>
public static class TextNormalizationCheck
{
    /// <summary>The message of the exception that stops the API.</summary>
    public const string Message =
        "Text normalization does not work: .NET did not split U+00E9 (e with acute accent) into \"e\" and U+0301, "
        + "so the search keys (TextKey) would keep the accents and the search would silently break. "
        + ".NET is running in invariant globalization mode or without ICU. "
        + "Do not set DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 or InvariantGlobalization=true, and install ICU "
        + "(for example the icu-libs package on Alpine, or use a container image that includes ICU). "
        + "See backend/CLAUDE.md.";

    private const string Composed = "é";
    private const string Decomposed = "é";

    /// <summary>Throws <see cref="InvalidOperationException"/> when the accents are not split.</summary>
    public static void EnsureAvailable() => EnsureAvailable(JsText.NormalizeNfd);

    /// <summary>
    /// The same check with the normalization given, so the tests can simulate the invariant mode
    /// (the mode of a process is fixed when it starts).
    /// </summary>
    public static void EnsureAvailable(Func<string, string> normalizeNfd)
    {
        ArgumentNullException.ThrowIfNull(normalizeNfd);
        if (normalizeNfd(Composed) != Decomposed)
        {
            throw new InvalidOperationException(Message);
        }
    }
}

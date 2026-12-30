using System.Text.RegularExpressions;

namespace DeskFlow.Core;

/// <summary>
/// Scores how likely a live window is the same window a snapshot describes.
/// Handles are meaningless after an app restarts, so identity is inferred
/// from executable, window class, title and captured context.
/// Same-exe + same-class alone is deliberately below the threshold: two
/// Explorer windows showing different folders must not match each other.
/// </summary>
public static partial class WindowMatching
{
    public const int MatchThreshold = 60;

    public static int Score(WindowSnapshot snapshot, string exePath, string className, string title,
        string contextValue = "")
    {
        var score = 0;

        if (!string.IsNullOrEmpty(snapshot.ExePath) &&
            string.Equals(snapshot.ExePath, exePath, StringComparison.OrdinalIgnoreCase))
            score += 40;
        else if (!string.IsNullOrEmpty(snapshot.ExeName) &&
                 string.Equals(snapshot.ExeName, Path.GetFileName(exePath), StringComparison.OrdinalIgnoreCase))
            score += 25;

        if (!string.IsNullOrEmpty(snapshot.ClassName) &&
            string.Equals(NormalizeClass(snapshot.ClassName), NormalizeClass(className), StringComparison.Ordinal))
            score += 15;

        if (string.Equals(snapshot.Title, title, StringComparison.Ordinal))
            score += 35;
        else
            score += TitleSimilarity(snapshot.Title, title);

        if (!string.IsNullOrEmpty(snapshot.ContextValue) &&
            string.Equals(snapshot.ContextValue, contextValue, StringComparison.OrdinalIgnoreCase))
            score += 20;

        return score;
    }

    /// <summary>WPF and similar frameworks embed a per-run GUID in the class
    /// name (HwndWrapper[DefaultDomain;;&lt;guid&gt;]); strip volatile parts.</summary>
    public static string NormalizeClass(string className)
    {
        var bracket = className.IndexOf('[');
        if (bracket > 0) className = className[..bracket];
        return GuidRegex().Replace(className, string.Empty);
    }

    /// <summary>0–25 points from shared title tokens after removing volatile digits.</summary>
    public static int TitleSimilarity(string a, string b)
    {
        var tokensA = Tokens(a);
        var tokensB = Tokens(b);
        if (tokensA.Count == 0 || tokensB.Count == 0) return 0;
        var shared = tokensA.Intersect(tokensB, StringComparer.OrdinalIgnoreCase).Count();
        var union = tokensA.Union(tokensB, StringComparer.OrdinalIgnoreCase).Count();
        return (int)Math.Round(25.0 * shared / union);
    }

    /// <summary>Exact class + title identity, used as a fallback for old
    /// scenes saved before the executable path could be read (32-bit apps).</summary>
    public static bool ExactClassAndTitle(WindowSnapshot snapshot, string className, string title) =>
        !string.IsNullOrEmpty(snapshot.ClassName)
        && string.Equals(NormalizeClass(snapshot.ClassName), NormalizeClass(className), StringComparison.Ordinal)
        && string.Equals(snapshot.Title, title, StringComparison.Ordinal);

    public static string NormalizeTitle(string title) =>
        DigitsRegex().Replace(title, "#").Trim();

    private static HashSet<string> Tokens(string title) =>
        NormalizeTitle(title)
            .Split(new[] { ' ', '-', '–', '—', '|', '·', '/', '\\', '(', ')', '[', ']' },
                StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

    [GeneratedRegex(@"\d+")]
    private static partial Regex DigitsRegex();

    [GeneratedRegex(@"[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}")]
    private static partial Regex GuidRegex();
}

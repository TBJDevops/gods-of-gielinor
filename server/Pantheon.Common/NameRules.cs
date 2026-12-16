using System.Text;

namespace Pantheon.Common;

/// <summary>
/// Player names: letters and digits of any alphabet, single spaces, and - _ ' . between them, up to 20 characters.
/// Everything else is dropped, notably control and direction characters, markup (&lt;b&gt;) and the brackets of "(bot)".
/// </summary>
public static class NameRules
{
    public const int MaxLength = 20;

    /// <summary>The cleaned name, or "" if nothing is left.</summary>
    public static string Clean(string? name)
    {
        var sb = new StringBuilder();
        foreach (char c in (name ?? "").Trim())
        {
            if (sb.Length == MaxLength) break;
            if (char.IsLetterOrDigit(c) || c is '-' or '_' or '\'' or '.') sb.Append(c);
            else if (char.IsWhiteSpace(c) && sb.Length > 0 && sb[^1] != ' ') sb.Append(' ');
        }
        return sb.ToString().TrimEnd();
    }

    /// <summary>A name for a registered account: 3 to 20 plain letters and digits, with single spaces, - or _ between them.
    /// No other alphabets, so that nobody can look like somebody else.</summary>
    public static bool IsUsername(string name) =>
        name.Length is >= 3 and <= MaxLength && char.IsAsciiLetterOrDigit(name[0]) && char.IsAsciiLetterOrDigit(name[^1])
        && name.All(c => char.IsAsciiLetterOrDigit(c) || c is ' ' or '-' or '_') && Login(name).Length >= 3;

    /// <summary>What makes a name the same as another: "Iron Man", "iron_man" and "IRONMAN" are one.</summary>
    public static string Login(string name) => new(name.Normalize(NormalizationForm.FormKC).ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());
}

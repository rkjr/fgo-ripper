using System.Text;
using System.Text.RegularExpressions;

namespace FgoRipper.Core.Manifest;

/// <summary>Wildcard matching over manifest paths: <c>*</c> is any run, <c>?</c> is one character.</summary>
internal static class GlobPattern
{
    /// <summary>Wildcards translate to nested quantifiers, so a match gets a hard budget.</summary>
    private static readonly TimeSpan RegexTimeout = TimeSpan.FromSeconds(1);

    public static Regex ToRegex(string pattern)
    {
        var builder = new StringBuilder("^");
        foreach (var character in pattern)
        {
            builder.Append(character switch
            {
                '*' => ".*",
                '?' => ".",
                _ => Regex.Escape(character.ToString()),
            });
        }

        builder.Append('$');
        return new Regex(
            builder.ToString(),
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
            RegexTimeout);
    }
}

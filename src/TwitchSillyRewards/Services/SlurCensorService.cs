using System.Text;
using System.Text.RegularExpressions;

namespace TwitchSillyRewards.Services;

public sealed partial class SlurCensorService
{
    private static readonly string[] BuiltInBlockedTerms =
    [
        "nigger", "niggers", "nigga", "niggas", "nigg",
        "faggot", "faggots", "fag", "fags",
        "retard", "retarded", "retards",
        "tranny", "trannies",
        "chink", "chinks",
        "spic", "spics",
        "kike", "kikes",
        "wetback", "wetbacks",
        "coon", "coons",
        "dyke", "dykes",
        "kys"
    ];

    private readonly HashSet<string> _normalizedTerms = new(StringComparer.OrdinalIgnoreCase);

    public SlurCensorService(IEnumerable<string>? customBlockedWords = null)
    {
        UpdateCustomWords(customBlockedWords);
    }

    public void UpdateCustomWords(IEnumerable<string>? customBlockedWords)
    {
        _normalizedTerms.Clear();
        foreach (var term in BuiltInBlockedTerms)
        {
            var norm = NormalizeToken(term);
            if (!string.IsNullOrEmpty(norm))
            {
                _normalizedTerms.Add(norm);
            }
        }

        if (customBlockedWords == null)
        {
            return;
        }

        foreach (var word in customBlockedWords)
        {
            var norm = NormalizeToken(word);
            if (!string.IsNullOrEmpty(norm))
            {
                _normalizedTerms.Add(norm);
            }
        }
    }

    public string Censor(string? input)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return input ?? string.Empty;
        }

        // First catch spaced-out obfuscations like "f a g" or "n i g g e r"
        var result = SpacedLetterTokenRegex().Replace(input, match =>
        {
            var collapsed = NormalizeToken(match.Value);
            return IsBlockedNormalized(collapsed) ? "###" : match.Value;
        });

        // Then check individual word-like tokens
        result = WordTokenRegex().Replace(result, match =>
        {
            var norm = NormalizeToken(match.Value);
            return IsBlockedNormalized(norm) ? "###" : match.Value;
        });

        return result;
    }

    private bool IsBlockedNormalized(string normalized)
    {
        if (string.IsNullOrEmpty(normalized))
        {
            return false;
        }

        if (_normalizedTerms.Contains(normalized))
        {
            return true;
        }

        // Also check deduplicated repeated characters (e.g. "niiigggaaa" -> "niga" or "nigga")
        var deduped = CollapseRepeats(normalized);
        return _normalizedTerms.Contains(deduped);
    }

    public static string NormalizeToken(string token)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            return string.Empty;
        }

        var sb = new StringBuilder(token.Length);
        foreach (var ch in token.ToLowerInvariant())
        {
            var mapped = ch switch
            {
                '0' => 'o',
                '1' or '!' or '|' => 'i',
                '3' => 'e',
                '4' or '@' => 'a',
                '5' or '$' => 's',
                '7' or '+' => 't',
                '9' => 'g',
                _ => ch
            };

            if (mapped is >= 'a' and <= 'z')
            {
                sb.Append(mapped);
            }
        }

        return sb.ToString();
    }

    private static string CollapseRepeats(string s)
    {
        if (s.Length <= 1)
        {
            return s;
        }

        var sb = new StringBuilder(s.Length);
        char prev = '\0';
        foreach (var c in s)
        {
            if (c != prev)
            {
                sb.Append(c);
                prev = c;
            }
        }
        return sb.ToString();
    }

    [GeneratedRegex(@"[^\s]+", RegexOptions.Compiled)]
    private static partial Regex WordTokenRegex();

    [GeneratedRegex(@"(?<!\S)(?:[A-Za-z0-9@$!|+]\s+){2,}[A-Za-z0-9@$!|+](?!\S)", RegexOptions.Compiled)]
    private static partial Regex SpacedLetterTokenRegex();
}

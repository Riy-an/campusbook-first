using System.Text.RegularExpressions;

namespace CampusBook.Facade.Services;

public static partial class SemanticTextMatcher
{
    private static readonly HashSet<string> Stopwords = new(StringComparer.OrdinalIgnoreCase)
    {
        "a", "an", "the", "i", "need", "want", "book", "books", "for", "to", "of", "in",
        "under", "with", "please", "find", "show", "me", "related", "about", "where", "is", "how", "can"
    };

    private static readonly string[][] SynonymGroups =
    [
        ["suspend", "ban", "block", "restrict", "deactivate", "lock"],
        ["student", "user", "account", "member", "people"],
        ["book", "listing", "title", "textbook"],
        ["payment", "money", "transaction", "receipt", "sslcommerz", "bkash", "nagad", "card", "revenue"],
        ["role", "permission", "access", "privilege", "right", "policy", "grant"],
        ["report", "complaint", "flag", "abuse"],
        ["appeal", "restore", "unban", "review request"],
        ["log", "audit", "history", "trail", "security"],
        ["category", "subject", "genre", "classification"],
        ["department", "faculty", "dept"],
        ["course", "class", "subject code"],
        ["chart", "graph", "stat", "statistic", "analytics", "insight", "trend", "ai"],
        ["request", "trade", "exchange", "handover"],
        ["verify", "verification", "id card", "approve"],
        ["review", "rating", "feedback", "star"],
        ["database", "dbms", "sql"],
        ["programming", "coding", "software", "algorithm", "computer"],
        ["math", "mathematics", "calculus", "algebra", "statistics"],
        ["economics", "business", "finance", "accounting", "marketing"],
        ["physics", "chemistry", "biology", "science"],
        ["english", "literature", "language"],
        ["engineering", "electrical", "mechanical", "civil", "circuit"]
    ];

    private static readonly Dictionary<string, HashSet<string>> SynonymLookup = BuildSynonymLookup();

    private static Dictionary<string, HashSet<string>> BuildSynonymLookup()
    {
        var map = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var group in SynonymGroups)
        {
            var expandedGroup = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in group)
            {
                foreach (var tok in TokenizeRaw(entry, removeStopwords: false))
                {
                    expandedGroup.Add(tok);
                }
            }

            foreach (var tok in expandedGroup)
            {
                if (!map.TryGetValue(tok, out var set))
                {
                    set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    map[tok] = set;
                }
                foreach (var sibling in expandedGroup)
                {
                    set.Add(sibling);
                }
            }
        }
        return map;
    }

    [GeneratedRegex("([a-z0-9])([A-Z])")]
    private static partial Regex CamelSplitRegex();

    [GeneratedRegex("[^a-zA-Z0-9]+")]
    private static partial Regex NonAlphaNumRegex();

    public static IReadOnlyList<string> Tokenize(string? text)
    {
        return TokenizeRaw(text, removeStopwords: true);
    }

    private static List<string> TokenizeRaw(string? text, bool removeStopwords)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return new List<string>();
        }

        var splitCamel = CamelSplitRegex().Replace(text, "$1 $2");
        var parts = NonAlphaNumRegex().Split(splitCamel.ToLowerInvariant());
        var result = new List<string>();

        foreach (var raw in parts)
        {
            if (string.IsNullOrWhiteSpace(raw) || raw.Length < 2)
            {
                continue;
            }

            if (removeStopwords && Stopwords.Contains(raw))
            {
                continue;
            }

            var stemmed = Stem(raw);
            if (removeStopwords && Stopwords.Contains(stemmed))
            {
                continue;
            }

            result.Add(stemmed);
        }

        return result;
    }

    public static string Stem(string token)
    {
        if (token.Length <= 4)
        {
            return token;
        }

        if (token.EndsWith("ies", StringComparison.Ordinal) && token.Length > 5)
        {
            return token[..^3] + "y";
        }
        if (token.EndsWith("ing", StringComparison.Ordinal) && token.Length > 5)
        {
            return token[..^3];
        }
        if (token.EndsWith("ed", StringComparison.Ordinal) && token.Length > 4)
        {
            return token[..^2];
        }
        if (token.EndsWith("es", StringComparison.Ordinal) && token.Length > 4)
        {
            return token[..^2];
        }
        if (token.EndsWith('s') && !token.EndsWith("ss", StringComparison.Ordinal) && token.Length > 4)
        {
            return token[..^1];
        }

        return token;
    }

    public static double Score(string query, string title, IEnumerable<string>? keywords, string? description)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return 0;
        }

        var queryTokens = Tokenize(query);
        if (queryTokens.Count == 0)
        {
            // Fall back to raw tokens if query consisted only of stopwords
            queryTokens = TokenizeRaw(query, removeStopwords: false);
        }
        if (queryTokens.Count == 0)
        {
            return 0;
        }

        var titleTokens = TokenizeRaw(title, removeStopwords: false);
        var keywordTokens = new List<string>();
        var keywordList = keywords?.ToList() ?? new List<string>();
        foreach (var kw in keywordList)
        {
            keywordTokens.AddRange(TokenizeRaw(kw, removeStopwords: false));
        }
        var descTokens = TokenizeRaw(description, removeStopwords: false);

        double total = 0;

        // Whole normalized query substring bonus
        var normQuery = query.Trim().ToLowerInvariant();
        if (normQuery.Length >= 2)
        {
            if (!string.IsNullOrWhiteSpace(title) && title.Contains(normQuery, StringComparison.OrdinalIgnoreCase))
            {
                total += 2.0;
            }
            else if (keywordList.Any(k => !string.IsNullOrWhiteSpace(k) && k.Contains(normQuery, StringComparison.OrdinalIgnoreCase)))
            {
                total += 2.0;
            }
        }

        foreach (var qt in queryTokens)
        {
            var expanded = ExpandSynonyms(qt);
            double bestForToken = 0;

            bestForToken = Math.Max(bestForToken, MatchBucket(qt, expanded, titleTokens, weight: 3.0));
            bestForToken = Math.Max(bestForToken, MatchBucket(qt, expanded, keywordTokens, weight: 2.0));
            bestForToken = Math.Max(bestForToken, MatchBucket(qt, expanded, descTokens, weight: 1.0));

            total += bestForToken;
        }

        return total / queryTokens.Count;
    }

    private static HashSet<string> ExpandSynonyms(string token)
    {
        if (SynonymLookup.TryGetValue(token, out var set))
        {
            return set;
        }
        return new HashSet<string>(StringComparer.OrdinalIgnoreCase) { token };
    }

    private static double MatchBucket(string queryToken, HashSet<string> expanded, List<string> targetTokens, double weight)
    {
        if (targetTokens.Count == 0) return 0;

        double best = 0;
        foreach (var tt in targetTokens)
        {
            if (string.Equals(queryToken, tt, StringComparison.OrdinalIgnoreCase))
            {
                return weight + 1.0; // exact + prefix
            }
            if (expanded.Contains(tt))
            {
                best = Math.Max(best, weight * 0.9);
            }
            else if (tt.StartsWith(queryToken, StringComparison.OrdinalIgnoreCase) ||
                     (tt.Length >= 3 && queryToken.StartsWith(tt, StringComparison.OrdinalIgnoreCase)))
            {
                best = Math.Max(best, weight * 0.75 + 1.0);
            }
            else if (queryToken.Length >= 5 && tt.Length >= 5 && Levenshtein(queryToken, tt) <= 1)
            {
                best = Math.Max(best, weight * 0.7);
            }
        }
        return best;
    }

    public static int Levenshtein(string a, string b)
    {
        if (Math.Abs(a.Length - b.Length) > 2) return 99;
        var prev = new int[b.Length + 1];
        var curr = new int[b.Length + 1];
        for (int j = 0; j <= b.Length; j++) prev[j] = j;

        for (int i = 1; i <= a.Length; i++)
        {
            curr[0] = i;
            for (int j = 1; j <= b.Length; j++)
            {
                var cost = a[i - 1] == b[j - 1] ? 0 : 1;
                curr[j] = Math.Min(Math.Min(curr[j - 1] + 1, prev[j] + 1), prev[j - 1] + cost);
            }
            (prev, curr) = (curr, prev);
        }
        return prev[b.Length];
    }
}

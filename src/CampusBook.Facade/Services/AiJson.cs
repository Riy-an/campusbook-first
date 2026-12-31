using System.Text.Json;

namespace CampusBook.Facade.Services;

public static class AiJson
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public static string StripCodeFences(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return string.Empty;
        var trimmed = text.Trim();
        if (trimmed.StartsWith("```", StringComparison.Ordinal))
        {
            var firstNewLine = trimmed.IndexOf('\n');
            if (firstNewLine >= 0)
            {
                trimmed = trimmed[(firstNewLine + 1)..];
            }
            if (trimmed.EndsWith("```", StringComparison.Ordinal))
            {
                trimmed = trimmed[..^3];
            }
        }
        return trimmed.Trim();
    }

    public static T? TryParseJson<T>(string? text)
    {
        var cleaned = StripCodeFences(text);
        if (string.IsNullOrWhiteSpace(cleaned)) return default;

        try
        {
            return JsonSerializer.Deserialize<T>(cleaned, SerializerOptions);
        }
        catch
        {
            // Attempt to extract first JSON object if model wrapped it in prose
            var start = cleaned.IndexOf('{');
            var end = cleaned.LastIndexOf('}');
            if (start >= 0 && end > start)
            {
                try
                {
                    return JsonSerializer.Deserialize<T>(cleaned[start..(end + 1)], SerializerOptions);
                }
                catch
                {
                    return default;
                }
            }
            return default;
        }
    }
}

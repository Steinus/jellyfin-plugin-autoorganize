using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace Jellyfin.Plugin.AutoOrganize.Core;

/// <summary>
/// Pure, conservative TMDB movie identity checks. A translated title may differ
/// completely from the original title, but matching an original title + release
/// year establishes identity without trusting the first or the only search hit.
/// </summary>
public static class TmdbMovieMatching
{
    /// <summary>
    /// Returns an ID only when exactly one search result has a matching original
    /// or English display title, and its release year matches when provided.
    /// </summary>
    public static int? FindUniqueMovieId(JsonElement response, MovieInfo parsed)
    {
        if (!response.TryGetProperty("results", out var results) ||
            results.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        var ids = new HashSet<int>();
        foreach (var result in results.EnumerateArray())
        {
            if (!TryMovieId(result, out var id))
            {
                continue;
            }

            var releaseYear = GetReleaseYear(result);
            if (parsed.Year.HasValue && parsed.Year != releaseYear)
            {
                continue;
            }

            if (SameName(parsed.Title, GetString(result, "original_title")) ||
                SameName(parsed.Title, GetString(result, "title")))
            {
                ids.Add(id);
            }
        }

        return ids.Count == 1 ? ids.Single() : null;
    }

    /// <summary>
    /// Accept localized details only when both the movie ID and original title
    /// still match the selected result (plus the release year, when known).
    /// </summary>
    public static string? ReadLocalizedTitle(JsonElement details, MovieInfo parsed, int expectedMovieId)
    {
        if (!TryMovieId(details, out var id) || id != expectedMovieId)
        {
            return null;
        }

        if (parsed.Year.HasValue && GetReleaseYear(details) != parsed.Year)
        {
            return null;
        }

        // For English-language source files, compare with the ORIGINAL movie
        // title, not the localized 'title' that may be completely different.
        if (!SameName(parsed.Title, GetString(details, "original_title")))
        {
            return null;
        }

        var localized = GetString(details, "title");
        return string.IsNullOrWhiteSpace(localized) ? null : localized.Trim();
    }

    private static bool TryMovieId(JsonElement entry, out int id)
    {
        id = 0;
        return entry.ValueKind == JsonValueKind.Object &&
            entry.TryGetProperty("id", out var element) &&
            element.ValueKind == JsonValueKind.Number &&
            element.TryGetInt32(out id) && id > 0;
    }

    private static int? GetReleaseYear(JsonElement entry)
    {
        var date = GetString(entry, "release_date");
        return date is { Length: >= 4 } &&
            int.TryParse(date.AsSpan(0, 4), NumberStyles.None, CultureInfo.InvariantCulture, out var year)
            ? year : null;
    }

    private static string? GetString(JsonElement entry, string property)
    {
        return entry.ValueKind == JsonValueKind.Object &&
            entry.TryGetProperty(property, out var element) &&
            element.ValueKind == JsonValueKind.String
            ? element.GetString() : null;
    }

    private static bool SameName(string? first, string? second)
    {
        if (string.IsNullOrWhiteSpace(first) || string.IsNullOrWhiteSpace(second))
        {
            return false;
        }

        static string Normalize(string title)
        {
            var chars = title.Normalize(NormalizationForm.FormKC).Where(char.IsLetterOrDigit)
                .Select(char.ToUpperInvariant).ToArray();
            return new string(chars);
        }

        var normalized = Normalize(first);
        return normalized.Length >= 3 &&
            string.Equals(normalized, Normalize(second), StringComparison.Ordinal);
    }
}

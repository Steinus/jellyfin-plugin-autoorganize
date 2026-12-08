using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Jellyfin.Plugin.AutoOrganize.Core;

/// <summary>
/// Conservative filename parser used before metadata matching is added.
/// </summary>
public static partial class MediaFileParser
{
    private const int MinimumYear = 1900;

    private static readonly int MaximumYear = DateTime.UtcNow.Year + 1;

    /// <summary>
    /// Attempts to parse a movie title and optional year.
    /// </summary>
    /// <param name="filePath">Full path to the movie file.</param>
    /// <returns>Parsed title, optional release year and the original stem.</returns>
    public static MovieInfo ParseMovie(string filePath)
    {
        var name = Path.GetFileNameWithoutExtension(filePath);
        if (TryFindReleaseYear(name, out var year, out var yearIndex) && yearIndex > 0)
        {
            var title = CleanTitle(name[..yearIndex]);
            if (title.Length > 0)
            {
                return new MovieInfo(title, year, name);
            }
        }

        return new MovieInfo(CleanTitle(name), null, name);
    }

    /// <summary>
    /// Attempts to parse a series title, season and episode.
    /// </summary>
    /// <param name="filePath">Full path to the episode file.</param>
    /// <returns>Parsed episode information, or <c>null</c> when no episode number is present.</returns>
    public static EpisodeInfo? ParseEpisode(string filePath)
    {
        var name = Path.GetFileNameWithoutExtension(filePath);
        var match = EpisodeRegex().Match(name);
        if (!match.Success)
        {
            match = AlternateEpisodeRegex().Match(name);
        }

        if (!match.Success)
        {
            return null;
        }

        var series = CleanTitle(match.Groups["title"].Value);
        int? year = null;
        var yearMatch = YearSuffixRegex().Match(series);
        if (yearMatch.Success &&
            int.TryParse(yearMatch.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var parsedYear) &&
            IsPlausibleYear(parsedYear))
        {
            var stripped = series[..yearMatch.Index].Trim(' ', '-', '.', '_', '(', ')');
            // A show can be named after a year ("1923"). Only strip the year when
            // a real title remains.
            if (stripped.Length > 0)
            {
                series = stripped;
                year = parsedYear;
            }
        }

        int? endingEpisode = match.Groups["ending"].Success
            ? int.Parse(match.Groups["ending"].Value, CultureInfo.InvariantCulture)
            : null;
        return new EpisodeInfo(
            series,
            int.Parse(match.Groups["season"].Value, CultureInfo.InvariantCulture),
            int.Parse(match.Groups["episode"].Value, CultureInfo.InvariantCulture),
            SeriesYear: year,
            EndingEpisode: endingEpisode,
            SourceStem: name,
            SourceDirectory: Path.GetFileName(Path.GetDirectoryName(filePath)),
            OriginalSeriesTitle: series);
    }

    private static string CleanTitle(string value)
    {
        value = SeparatorRegex().Replace(value, " ");
        return WhitespaceRegex().Replace(value, " ").Trim(' ', '-', '.', '_');
    }

    /// <summary>
    /// Finds the last year-like token that can be a release year. Taking the
    /// first token misreads titles such as "Blade Runner 2049" as year 2049.
    /// </summary>
    private static bool TryFindReleaseYear(string name, out int year, out int yearIndex)
    {
        year = 0;
        yearIndex = -1;
        foreach (Match match in YearTokenRegex().Matches(name))
        {
            if (!int.TryParse(match.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var candidate) ||
                !IsPlausibleYear(candidate))
            {
                continue;
            }

            var end = match.Index + match.Length;
            if (!IsYearBoundary(name, match.Index, end))
            {
                continue;
            }

            year = candidate;
            yearIndex = match.Index;
        }

        return yearIndex >= 0;
    }

    private static bool IsYearBoundary(string name, int start, int end)
    {
        var before = start == 0 || IsDelimiter(name[start - 1]);
        var after = end == name.Length || IsDelimiter(name[end]);
        return before && after;
    }

    private static bool IsDelimiter(char value) => value is ' ' or '.' or '_' or '-' or '(' or '[' or ')' or ']';

    private static bool IsPlausibleYear(int value) => value >= MinimumYear && value <= MaximumYear;

    [GeneratedRegex(@"(?<!\d)(?:19|20)\d{2}(?!\d)", RegexOptions.IgnoreCase)]
    private static partial Regex YearTokenRegex();

    [GeneratedRegex(@"(?<!\d)(?:19|20)\d{2}$", RegexOptions.IgnoreCase)]
    private static partial Regex YearSuffixRegex();

    [GeneratedRegex(@"^(?<title>.+?)[\s._-]+S(?<season>\d{1,2})[ ._-]?E(?<episode>\d{1,3})(?:[\s._-]*(?:E|x)(?<ending>\d{1,3}))?(?:\b|[\s._-]|$)", RegexOptions.IgnoreCase)]
    private static partial Regex EpisodeRegex();

    [GeneratedRegex(@"^(?<title>.+?)[\s._-]+(?<season>\d{1,2})[xX](?<episode>\d{1,3})(?:[\s._-]*(?:-|x|E)(?<ending>\d{1,3}))?(?=$|[\s._-])", RegexOptions.IgnoreCase)]
    private static partial Regex AlternateEpisodeRegex();

    [GeneratedRegex(@"[._]+")]
    private static partial Regex SeparatorRegex();

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespaceRegex();
}

/// <summary>Parsed movie information.</summary>
public sealed record MovieInfo(string Title, int? Year, string? SourceStem = null);

/// <summary>Parsed episode information.</summary>
public sealed record EpisodeInfo(
    string Series,
    int Season,
    int Episode,
    string? EpisodeTitle = null,
    int? SeriesYear = null,
    int? EndingEpisode = null,
    string? SourceStem = null,
    string? SourceDirectory = null,
    int? TmdbSeriesId = null,
    string? TmdbLookupMessage = null,
    string? OriginalSeriesTitle = null);

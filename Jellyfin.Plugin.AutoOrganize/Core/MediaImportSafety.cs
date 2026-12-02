using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Jellyfin.Plugin.AutoOrganize.Core;

/// <summary>
/// Guardrails for imports from download folders. Disc structures must be handled
/// as complete discs, never as independent .m2ts stream files.
/// </summary>
public static class MediaImportSafety
{
    private static readonly HashSet<string> NonMovieNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "BDMV", "STREAM", "VIDEO_TS", "INDEX", "MOVIEOBJECT", "SAMPLE",
        "TRAILER", "PREVIEW", "TEASER", "CLIP", "EXTRAS"
    };

    /// <summary>
    /// Returns the enclosing disc folder if a path contains a BDMV or VIDEO_TS directory.
    /// Supports forward and backward slashes and matches complete directory names only.
    /// </summary>
    public static string? FindDiscRoot(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        var normalized = path.Replace('\\', '/');
        var marker = Regex.Match(normalized, @"(^|/)(?:BDMV|VIDEO_TS)(?=/|$)",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        if (!marker.Success)
        {
            return null;
        }

        var root = normalized[..marker.Index];
        return root.Length == 0 ? "." : root;
    }

    /// <summary>
    /// Does this filename have an identifiable movie title?
    /// Generic Blu-ray stream numbers and sample/trailer filenames are unsafe.
    /// </summary>
    public static bool IsDescriptiveMovieFile(string path)
    {
        if (FindDiscRoot(path) is not null)
        {
            return false;
        }

        var stem = Path.GetFileNameWithoutExtension(path);
        if (string.IsNullOrWhiteSpace(stem) || !stem.Any(char.IsLetter))
        {
            return false;
        }

        var parsed = MediaFileParser.ParseMovie(path);
        if (string.IsNullOrWhiteSpace(parsed.Title) || !parsed.Title.Any(char.IsLetter))
        {
            return false;
        }

        if (NonMovieNames.Contains(parsed.Title.Trim()))
        {
            return false;
        }

        // Torrent releases frequently ship a sample movie as an extra file.
        return !Regex.IsMatch(stem, @"(?:^|[. _-])(?:sample|trailer|teaser|preview)(?:[. _-]?\d+)?$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }

    /// <summary>
    /// Only accept a provider match when title identity and known release year agree.
    /// A remote provider's first search result is not proof of identity.
    /// </summary>
    public static bool IsConfidentMovieMatch(
        string sourceTitle, int? sourceYear, string? candidateTitle, int? candidateYear)
    {
        if (string.IsNullOrWhiteSpace(candidateTitle) || string.IsNullOrWhiteSpace(sourceTitle))
        {
            return false;
        }

        if (sourceYear.HasValue && candidateYear != sourceYear)
        {
            return false;
        }

        var source = NormalizeTitle(sourceTitle);
        var candidate = NormalizeTitle(candidateTitle);
        return source.Length >= 3 && string.Equals(source, candidate, StringComparison.Ordinal);
    }

    private static string NormalizeTitle(string title)
    {
        return new string(title.Normalize(System.Text.NormalizationForm.FormKC)
            .Where(char.IsLetterOrDigit)
            .Select(char.ToUpperInvariant).ToArray());
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Jellyfin.Plugin.AutoOrganize.Core;

/// <summary>
/// Produces path segments that are safe to expose through Windows/SMB.
/// </summary>
public static partial class FilenameSanitizer
{
    /// <summary>
    /// Maximum length of one path segment. Leaves room for the destination
    /// root and season folder inside the classic 260-character Windows limit.
    /// </summary>
    private const int MaxSegmentLength = 120;

    private const int ShortHashLength = 8;

    private static readonly HashSet<string> ReservedNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"
    };

    /// <summary>
    /// Removes characters that cannot appear inside a file-name segment from a
    /// user-supplied colon replacement. Without this a replacement such as
    /// <c>/</c> or <c>..\</c> would introduce a path separator and let the
    /// generated name escape the configured destination folder.
    /// </summary>
    /// <param name="colonReplacement">Configured replacement for <c>:</c>.</param>
    /// <returns>A replacement that is safe to concatenate into a single segment.</returns>
    public static string SanitizeReplacement(string? colonReplacement)
    {
        if (string.IsNullOrEmpty(colonReplacement))
        {
            return string.Empty;
        }

        var builder = new StringBuilder(colonReplacement.Length);
        foreach (var ch in colonReplacement)
        {
            if (ch < ' ' || ch == ':' || ch is '<' or '>' or '"' or '/' or '\\' or '|' or '?' or '*')
            {
                continue;
            }

            builder.Append(ch);
        }

        return WhitespaceRegex().Replace(builder.ToString(), " ").Trim();
    }

    /// <summary>
    /// Sanitizes a single directory or file-name segment.
    /// </summary>
    /// <param name="value">Raw segment.</param>
    /// <param name="colonReplacement">Configured replacement for <c>:</c>.</param>
    /// <returns>A safe segment with a bounded length.</returns>
    public static string Sanitize(string value, string colonReplacement)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return "_";
        }

        var replacement = SanitizeReplacement(colonReplacement);
        var builder = new StringBuilder(value.Length);
        foreach (var ch in NormalizeUnicode(value))
        {
            switch (ch)
            {
                case ':':
                    builder.Append(replacement);
                    break;
                case '<':
                case '>':
                case '"':
                case '/':
                case '\\':
                case '|':
                case '?':
                case '*':
                    builder.Append(' ');
                    break;
                default:
                    builder.Append(char.IsControl(ch) ? ' ' : ch);
                    break;
            }
        }

        var result = WhitespaceRegex().Replace(builder.ToString(), " ").Trim().TrimEnd('.', ' ');
        if (result.Length == 0)
        {
            result = "_";
        }

        var stem = result.Split('.')[0];
        if (ReservedNames.Contains(stem))
        {
            result += "_";
        }

        return TruncatePreservingExtension(result);
    }

    private static string NormalizeUnicode(string value)
    {
        try
        {
            // macOS clients produce decomposed names; normalize them so the same
            // title does not create two visually identical folders on SMB.
            return value.Normalize(NormalizationForm.FormC);
        }
        catch (ArgumentException)
        {
            return value;
        }
    }

    private static string TruncatePreservingExtension(string value)
    {
        if (value.Length <= MaxSegmentLength)
        {
            return value;
        }

        var extension = Path.GetExtension(value);
        if (extension.Length > 10 || extension.Any(char.IsWhiteSpace))
        {
            extension = string.Empty;
        }

        var stem = extension.Length > 0 ? value[..^extension.Length] : value;
        var maxStem = MaxSegmentLength - extension.Length - ShortHashLength - 1;
        if (maxStem < 1)
        {
            extension = string.Empty;
            maxStem = MaxSegmentLength - ShortHashLength - 1;
        }

        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)))
            .ToLowerInvariant()[..ShortHashLength];
        var truncated = stem[..Math.Min(stem.Length, maxStem)].TrimEnd(' ', '.');
        return truncated + "~" + hash + extension;
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespaceRegex();
}

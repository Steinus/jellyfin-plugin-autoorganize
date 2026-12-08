using System;
using System.Collections.Generic;

namespace Jellyfin.Plugin.AutoOrganize.Core;

/// <summary>
/// Pure rules shared by the organizer and the smoke tests: minimum file size
/// and the leftover-extension list.
/// </summary>
public static class MediaFileRules
{
    /// <summary>
    /// Parses a semicolon/comma/space separated extension list such as
    /// <c>.srt;.nfo</c> or <c>srt, nfo</c>.
    /// </summary>
    /// <param name="raw">Configured value.</param>
    /// <returns>Normalized extensions, each starting with a dot.</returns>
    public static HashSet<string> ParseExtensions(string? raw)
    {
        var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(raw))
        {
            return result;
        }

        foreach (var part in raw.Split(new[] { ';', ',', ' ' }, StringSplitOptions.RemoveEmptyEntries))
        {
            var value = part.Trim();
            if (value.Length == 0)
            {
                continue;
            }

            result.Add(value.StartsWith('.') ? value : "." + value);
        }

        return result;
    }

    /// <summary>
    /// Returns <c>true</c> when the file is smaller than the configured limit.
    /// A limit of zero or less disables the check.
    /// </summary>
    /// <param name="length">File length in bytes.</param>
    /// <param name="minimumMegabytes">Configured minimum in megabytes.</param>
    /// <returns><c>true</c> when the file must be skipped.</returns>
    public static bool IsBelowMinimumSize(long length, int minimumMegabytes)
    {
        return minimumMegabytes > 0 && length < minimumMegabytes * 1024L * 1024L;
    }
}

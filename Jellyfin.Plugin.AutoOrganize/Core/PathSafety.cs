using System;
using System.IO;

namespace Jellyfin.Plugin.AutoOrganize.Core;

/// <summary>
/// Validates source/destination pairs so an import can never write into the
/// folder it is scanning (which would cause recursive imports), and so a
/// junction or symbol link cannot hide that overlap.
/// </summary>
public static class PathSafety
{
    /// <summary>
    /// Throws when the source and destination folders are the same folder,
    /// nested into each other, or reachable through a link.
    /// </summary>
    /// <param name="source">Watch folder.</param>
    /// <param name="destination">Library destination folder.</param>
    public static void ValidatePair(string source, string destination)
    {
        if (string.IsNullOrWhiteSpace(source) || string.IsNullOrWhiteSpace(destination))
        {
            throw new ArgumentException("Source and destination must both be configured.");
        }

        var comparison = OperatingSystem.IsWindows()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;

        var sourcePath = Normalize(source);
        var destinationPath = Normalize(destination);

        if (string.Equals(sourcePath, destinationPath, comparison))
        {
            throw new InvalidOperationException("Source and destination folders must be different.");
        }

        if (IsInside(destinationPath, sourcePath, comparison))
        {
            throw new InvalidOperationException("Destination must not be inside its source watch folder.");
        }

        if (IsInside(sourcePath, destinationPath, comparison))
        {
            throw new InvalidOperationException("Source watch folder must not be inside the destination library folder.");
        }
    }

    /// <summary>
    /// Returns <c>true</c> when <paramref name="child"/> is a strict descendant
    /// of <paramref name="parent"/>. Sibling names that only share a prefix
    /// ("Movies" and "Movies2") are not considered nested.
    /// </summary>
    /// <param name="child">Candidate child path.</param>
    /// <param name="parent">Candidate parent path.</param>
    /// <param name="comparison">Path comparison mode.</param>
    /// <returns><c>true</c> when the child is inside the parent.</returns>
    public static bool IsInside(string child, string parent, StringComparison comparison)
    {
        child = child.Replace(Path.AltDirectorySeparatorChar, Path.DirectorySeparatorChar);
        parent = parent.Replace(Path.AltDirectorySeparatorChar, Path.DirectorySeparatorChar);
        var prefix = parent.EndsWith(Path.DirectorySeparatorChar)
            ? parent
            : parent + Path.DirectorySeparatorChar;
        return child.StartsWith(prefix, comparison);
    }

    private static string Normalize(string path)
    {
        var full = Path.GetFullPath(path)
            .Replace(Path.AltDirectorySeparatorChar, Path.DirectorySeparatorChar);
        var root = Path.GetPathRoot(full) ?? string.Empty;
        var current = root;
        foreach (var part in full[root.Length..].Split(
                     Path.DirectorySeparatorChar,
                     StringSplitOptions.RemoveEmptyEntries))
        {
            current = ResolveLink(Path.Combine(current, part));
        }

        return Path.TrimEndingDirectorySeparator(current);
    }

    private static string ResolveLink(string path)
    {
        try
        {
            var info = new DirectoryInfo(path);
            if (!info.Exists || info.LinkTarget is null)
            {
                return path;
            }

            var target = info.ResolveLinkTarget(returnFinalTarget: true);
            return target is null ? path : Path.GetFullPath(target.FullName);
        }
        catch (IOException)
        {
            return path;
        }
        catch (UnauthorizedAccessException)
        {
            return path;
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Plugin.AutoOrganize.Configuration;
using MediaBrowser.Controller.Providers;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.AutoOrganize.Core;

/// <summary>
/// Scans configured watch folders and applies deterministic file operations.
/// </summary>
public sealed class OrganizeService
{
    private static readonly HashSet<string> VideoExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mkv", ".mp4", ".avi", ".mov", ".m4v", ".ts", ".m2ts", ".wmv", ".webm"
    };

    private static readonly HashSet<string> AssociatedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".srt", ".ass", ".ssa", ".sub", ".idx", ".nfo", ".jpg", ".jpeg", ".png", ".webp"
    };

    private static readonly EnumerationOptions ScanOptions = new()
    {
        RecurseSubdirectories = true,
        IgnoreInaccessible = true,
        AttributesToSkip = FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReparsePoint
    };

    private readonly ILogger _logger;
    private readonly MetadataResolver _metadataResolver;
    private readonly Plugin _plugin;
    private readonly TmdbEpisodeResolver _tmdb;
    private readonly TmdbMovieResolver _tmdbMovies;

    public OrganizeService(ILogger logger, IProviderManager providerManager, Plugin plugin)
    {
        _logger = logger;
        _metadataResolver = new MetadataResolver(providerManager, logger);
        _plugin = plugin;
        _tmdb = new TmdbEpisodeResolver(logger);
        _tmdbMovies = new TmdbMovieResolver(logger);
    }

    public int CountCandidates(PluginConfiguration config)
    {
        var movies = config.MoviesEnabled ? EnumerateVideoFiles(config.MoviesSource).Count() : 0;
        var series = config.SeriesEnabled ? EnumerateVideoFiles(config.SeriesSource).Count() : 0;
        return movies + series;
    }

    public async Task ProcessMoviesAsync(PluginConfiguration config, Action itemCompleted, CancellationToken cancellationToken)
    {
        if (!config.MoviesEnabled || !IsPairConfigured(config.MoviesSource, config.MoviesDestination))
        {
            return;
        }

        PathSafety.ValidatePair(config.MoviesSource, config.MoviesDestination);
        var skippedMovieDiscs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var source in EnumerateVideoFiles(config.MoviesSource))
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                // A Blu-ray BDMV/STREAM folder is NOT a set of independent movies.
                // Skipping individual .m2ts prevents damage to the disc structure.
                var discRoot = MediaImportSafety.FindDiscRoot(source);
                if (discRoot is not null)
                {
                    if (skippedMovieDiscs.Add(discRoot))
                    {
                        _logger.LogWarning("Auto Organize is skipping Blu-ray/DVD folder {DiscRoot}; disc imports are not yet supported.", discRoot);
                        _plugin.AddActivity("Movie", "Skipped", discRoot, null,
                            "Обнаружена структура Blu-ray/DVD (BDMV/VIDEO_TS). Файлы внутри диска не перемещаются и не переименовываются.");
                    }

                    continue;
                }

                if (!MediaImportSafety.IsDescriptiveMovieFile(source))
                {
                    _plugin.AddActivity("Movie", "Skipped", source, null,
                        "Имя файла не похоже на название фильма (цифровой клип, sample или trailer). Автораспознавание запрещено.");
                    continue;
                }

                if (MediaFileRules.IsBelowMinimumSize(new FileInfo(source).Length, config.MoviesMinimumFileSizeMb))
                {
                    _plugin.AddActivity("Movie", "Skipped", source, null, "Файл меньше минимального размера.");
                    continue;
                }

                if (!IsStable(source, config.MoviesMinimumFileAgeMinutes))
                {
                    _plugin.AddActivity("Movie", "Skipped", source, null, "Файл ещё слишком новый и может продолжать записываться.");
                    continue;
                }

                var info = MediaFileParser.ParseMovie(source);
                var matchedViaTmdb = false;
                if (config.UseTmdbMovieTitles)
                {
                    if (string.IsNullOrWhiteSpace(config.TmdbApiKey))
                    {
                        _plugin.AddActivity("Movie", "Info", source, null,
                            "TMDB: API-ключ не задан; используем провайдеры Jellyfin.");
                    }
                    else
                    {
                        var lookup = await _tmdbMovies.ResolveAsync(
                            info, config.TmdbApiKey, config.Language, cancellationToken).ConfigureAwait(false);
                        matchedViaTmdb = lookup.Verified;
                        info = lookup.Movie;
                        _plugin.AddActivity("Movie", "Info", source, null, lookup.Message);
                    }
                }

                // Preserve existing Jellyfin provider fallback, but do not
                // overwrite a title whose identity was verified by TMDB.
                if (!matchedViaTmdb && config.UseJellyfinMetadataProviders)
                {
                    info = await _metadataResolver.ResolveMovieAsync(info, config.Language, cancellationToken).ConfigureAwait(false);
                }

                var ext = Path.GetExtension(source);
                var folder = FilenameSanitizer.Sanitize(
                    TemplateRenderer.Movie(config.MovieFolderTemplate, info, string.Empty, config.ReplaceColonWith),
                    config.ReplaceColonWith);
                var fileName = FilenameSanitizer.Sanitize(
                    TemplateRenderer.Movie(config.MovieFileTemplate, info, ext, config.ReplaceColonWith),
                    config.ReplaceColonWith);
                var destination = config.MoviesCreateSubdirectory
                    ? Path.Combine(config.MoviesDestination, folder, fileName)
                    : Path.Combine(config.MoviesDestination, fileName);

                Execute(
                    "Movie",
                    source,
                    destination,
                    config.MoviesOperation,
                    config.MoviesDryRun,
                    config.MoviesMoveAssociatedFiles,
                    config.MoviesDeleteEmptyFolders,
                    config.MoviesSource,
                    config.SeriesSource,
                    config.MoviesOverwriteExisting,
                    config.MoviesDeleteLeftoverExtensions);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Auto Organize failed for movie {Source}", source);
                _plugin.AddActivity("Movie", "Error", source, null, ex.Message);
            }
            finally
            {
                itemCompleted();
            }
        }

        if (config.MoviesExtendedClean && !config.MoviesDryRun)
        {
            var removed = DeleteEmptyDirectories(config.MoviesSource);
            if (removed > 0)
            {
                _plugin.AddActivity("Movie", "Info", config.MoviesSource, null, $"Очищены пустые папки: {removed}.");
            }
        }
    }

    public async Task ProcessSeriesAsync(PluginConfiguration config, Action itemCompleted, CancellationToken cancellationToken)
    {
        if (!config.SeriesEnabled || !IsPairConfigured(config.SeriesSource, config.SeriesDestination))
        {
            return;
        }

        PathSafety.ValidatePair(config.SeriesSource, config.SeriesDestination);
        var skippedSeriesDiscs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var source in EnumerateVideoFiles(config.SeriesSource))
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                var discRoot = MediaImportSafety.FindDiscRoot(source);
                if (discRoot is not null)
                {
                    if (skippedSeriesDiscs.Add(discRoot))
                    {
                        _logger.LogWarning("Auto Organize is skipping Blu-ray/DVD folder {DiscRoot}; disc imports are not yet supported.", discRoot);
                        _plugin.AddActivity("TV", "Skipped", discRoot, null,
                            "Обнаружена структура Blu-ray/DVD (BDMV/VIDEO_TS). Файлы внутри диска не перемещаются и не переименовываются.");
                    }

                    continue;
                }

                if (MediaFileRules.IsBelowMinimumSize(new FileInfo(source).Length, config.SeriesMinimumFileSizeMb))
                {
                    _plugin.AddActivity("TV", "Skipped", source, null, "Файл меньше минимального размера.");
                    continue;
                }

                if (!IsStable(source, config.SeriesMinimumFileAgeMinutes))
                {
                    _plugin.AddActivity("TV", "Skipped", source, null, "Файл ещё слишком новый и может продолжать записываться.");
                    continue;
                }

                var info = MediaFileParser.ParseEpisode(source);
                if (info is null)
                {
                    _logger.LogWarning("Auto Organize could not parse an episode number from {Source}; skipping", source);
                    _plugin.AddActivity("TV", "Skipped", source, null, "Не удалось определить номер сезона/серии из имени файла.");
                    continue;
                }

                if (config.UseJellyfinMetadataProviders)
                {
                    info = await _metadataResolver.ResolveSeriesAsync(info, config.Language, cancellationToken).ConfigureAwait(false);
                }

                if (config.UseTmdbEpisodeTitles)
                {
                    if (string.IsNullOrWhiteSpace(config.TmdbApiKey))
                    {
                        _plugin.AddActivity("TV", "Info", source, null, "TMDB: API-ключ не задан, название эпизода будет пропущено.");
                    }
                    else
                    {
                        info = await _tmdb.ResolveAsync(info, config.TmdbApiKey, config.Language, cancellationToken).ConfigureAwait(false);
                        if (string.IsNullOrWhiteSpace(info.EpisodeTitle))
                        {
                            _plugin.AddActivity("TV", "Info", source, null,
                                info.TmdbLookupMessage ?? "TMDB: название эпизода не найдено. Проверьте год, номер серии и доступность данных.");
                        }
                        else
                        {
                            _plugin.AddActivity("TV", "Info", source, null,
                                "TMDB: найдено название серии: " + info.EpisodeTitle);
                        }
                    }
                }

                var ext = Path.GetExtension(source);
                var seriesFolder = FilenameSanitizer.Sanitize(
                    TemplateRenderer.Episode(config.SeriesFolderTemplate, info, string.Empty, config.ReplaceColonWith, sourceDirectoryPattern: true),
                    config.ReplaceColonWith);
                // Season zero (specials) has its own explicit directory label.
                var seasonPattern = info.Season == 0
                    ? (string.IsNullOrWhiteSpace(config.SeasonZeroFolderName) ? "Season 00" : config.SeasonZeroFolderName)
                    : (string.IsNullOrWhiteSpace(config.SeasonFolderTemplate) ? "Season %s" : config.SeasonFolderTemplate);
                var seasonFolder = FilenameSanitizer.Sanitize(
                    TemplateRenderer.Episode(seasonPattern, info, string.Empty, config.ReplaceColonWith),
                    config.ReplaceColonWith);
                var fileName = FilenameSanitizer.Sanitize(
                    TemplateRenderer.Episode(info.EndingEpisode.HasValue ? config.MultiEpisodeFileTemplate : config.EpisodeFileTemplate, info, ext, config.ReplaceColonWith),
                    config.ReplaceColonWith);
                var destination = Path.Combine(config.SeriesDestination, seriesFolder, seasonFolder, fileName);

                Execute(
                    "TV",
                    source,
                    destination,
                    config.SeriesOperation,
                    config.SeriesDryRun,
                    config.SeriesMoveAssociatedFiles,
                    config.SeriesDeleteEmptyFolders,
                    config.MoviesSource,
                    config.SeriesSource,
                    config.SeriesOverwriteExisting,
                    config.SeriesDeleteLeftoverExtensions);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Auto Organize failed for episode {Source}", source);
                _plugin.AddActivity("TV", "Error", source, null, ex.Message);
            }
            finally
            {
                itemCompleted();
            }
        }

        if (config.SeriesExtendedClean && !config.SeriesDryRun)
        {
            var removed = DeleteEmptyDirectories(config.SeriesSource);
            if (removed > 0)
            {
                _plugin.AddActivity("TV", "Info", config.SeriesSource, null, $"Очищены пустые папки: {removed}.");
            }
        }
    }

    private void Execute(
        string mediaType,
        string source,
        string destination,
        FileOperation operation,
        bool dryRun,
        bool processAssociatedFiles,
        bool deleteEmptyFolders,
        string moviesRoot,
        string seriesRoot,
        bool overwriteExisting,
        string leftoverExtensions)
    {
        // Final guard in the write path as well as in the source scanners.
        if (MediaImportSafety.FindDiscRoot(source) is not null)
        {
            _logger.LogWarning("Refused to process a file from a Blu-ray/DVD folder: {Source}", source);
            _plugin.AddActivity(mediaType, "Skipped", source, null,
                "Защита Blu-ray/DVD: отдельные файлы диска нельзя переносить.");
            return;
        }

        if (File.Exists(destination) && !overwriteExisting)
        {
            _logger.LogWarning("Auto Organize destination already exists; skipping: {Destination}", destination);
            _plugin.AddActivity(mediaType, "Skipped", source, destination, "Файл назначения уже существует.");
            return;
        }

        _logger.LogInformation(
            "Auto Organize: {Operation} {Source} -> {Destination}{DryRun}",
            operation,
            source,
            destination,
            dryRun ? " [DRY RUN]" : string.Empty);

        if (dryRun)
        {
            _plugin.AddActivity(mediaType, "Preview", source, destination, $"Тестовый режим: {operation}, файлы не изменены.");
            return;
        }

        var sourceDirectory = Path.GetDirectoryName(source);
        var directory = Path.GetDirectoryName(destination)
            ?? throw new InvalidOperationException("Destination directory could not be determined.");
        Directory.CreateDirectory(directory);

        switch (operation)
        {
            case FileOperation.Move:
                File.Move(source, destination, overwriteExisting);
                break;
            case FileOperation.Copy:
                File.Copy(source, destination, overwriteExisting);
                break;
            case FileOperation.Hardlink:
                if (overwriteExisting && File.Exists(destination))
                {
                    File.Delete(destination);
                }

                HardLinkHelper.Create(source, destination);
                break;
            default:
                throw new InvalidOperationException($"Unsupported file operation: {operation}");
        }

        if (processAssociatedFiles)
        {
            ProcessAssociatedFiles(source, destination, operation, overwriteExisting);
        }

        if (sourceDirectory is not null && operation == FileOperation.Move)
        {
            var removed = DeleteLeftoverFiles(sourceDirectory, leftoverExtensions);
            if (removed > 0)
            {
                _logger.LogInformation(
                    "Auto Organize removed {Count} leftover files from {Directory}", removed, sourceDirectory);
            }
        }

        if (deleteEmptyFolders && operation == FileOperation.Move)
        {
            DeleteEmptyParents(sourceDirectory, moviesRoot, seriesRoot);
        }

        _plugin.AddActivity(mediaType, "Success", source, destination, OperationMessage(operation));
    }

    private static string OperationMessage(FileOperation operation)
    {
        return operation switch
        {
            FileOperation.Move => "Файл успешно перемещён.",
            FileOperation.Copy => "Файл успешно скопирован.",
            FileOperation.Hardlink => "Hardlink успешно создан.",
            _ => "Операция выполнена."
        };
    }

    private void ProcessAssociatedFiles(
        string originalSource,
        string videoDestination,
        FileOperation operation,
        bool overwriteExisting)
    {
        var sourceDirectory = Path.GetDirectoryName(originalSource);
        if (sourceDirectory is null || !Directory.Exists(sourceDirectory))
        {
            return;
        }

        var sourceStem = Path.GetFileNameWithoutExtension(originalSource);
        var destinationDirectory = Path.GetDirectoryName(videoDestination)!;
        var destinationStem = Path.GetFileNameWithoutExtension(videoDestination);

        foreach (var sidecar in Directory.EnumerateFiles(sourceDirectory, sourceStem + ".*", SearchOption.TopDirectoryOnly))
        {
            if (string.Equals(sidecar, originalSource, StringComparison.Ordinal))
            {
                continue;
            }

            var extension = Path.GetExtension(sidecar);
            if (!AssociatedExtensions.Contains(extension))
            {
                continue;
            }

            var sidecarName = Path.GetFileName(sidecar);
            var suffix = sidecarName.Length > sourceStem.Length ? sidecarName[sourceStem.Length..] : extension;
            var sidecarDestination = Path.Combine(destinationDirectory, destinationStem + suffix);
            if (File.Exists(sidecarDestination))
            {
                if (!overwriteExisting)
                {
                    continue;
                }

                File.Delete(sidecarDestination);
            }

            try
            {
                switch (operation)
                {
                    case FileOperation.Move:
                        File.Move(sidecar, sidecarDestination);
                        break;
                    case FileOperation.Copy:
                        File.Copy(sidecar, sidecarDestination, overwrite: true);
                        break;
                    case FileOperation.Hardlink:
                        HardLinkHelper.Create(sidecar, sidecarDestination);
                        break;
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // The video is already in place; a failed subtitle must not turn the
                // whole item into an error that will be skipped forever on retry.
                _logger.LogWarning(
                    ex,
                    "Auto Organize moved the video but could not process associated file {Sidecar}.",
                    sidecar);
            }
        }
    }

    private static IEnumerable<string> EnumerateVideoFiles(string root)
    {
        if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root))
        {
            return Enumerable.Empty<string>();
        }

        // IgnoreInaccessible keeps one locked folder from aborting the whole run;
        // skipping reparse points prevents junction loops and linked duplicates.
        return Directory.EnumerateFiles(root, "*", ScanOptions)
            .Where(path => VideoExtensions.Contains(Path.GetExtension(path)));
    }

    private static bool IsStable(string path, int minutes)
    {
        var info = new FileInfo(path);
        if (!info.Exists || info.Length == 0)
        {
            return false;
        }

        if (minutes > 0 && DateTime.UtcNow - info.LastWriteTimeUtc < TimeSpan.FromMinutes(minutes))
        {
            return false;
        }

        // A downloader can hold the file open long after the timestamp looks old
        // (preallocated torrents). On Windows an exclusive read fails while it is open.
        if (OperatingSystem.IsWindows())
        {
            try
            {
                using var handle = new FileStream(
                    path, FileMode.Open, FileAccess.Read, FileShare.None, 1, FileOptions.None);
            }
            catch (IOException)
            {
                return false;
            }
            catch (UnauthorizedAccessException)
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsPairConfigured(string source, string destination)
        => !string.IsNullOrWhiteSpace(source) && !string.IsNullOrWhiteSpace(destination);

    private static int DeleteLeftoverFiles(string directory, string rawExtensions)
    {
        var extensions = MediaFileRules.ParseExtensions(rawExtensions);
        if (extensions.Count == 0)
        {
            return 0;
        }

        var removed = 0;
        foreach (var file in Directory.EnumerateFiles(directory, "*", SearchOption.TopDirectoryOnly))
        {
            if (!extensions.Contains(Path.GetExtension(file)))
            {
                continue;
            }

            try
            {
                File.Delete(file);
                removed++;
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        return removed;
    }

    private static int DeleteEmptyDirectories(string root)
    {
        if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root))
        {
            return 0;
        }

        var options = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.ReparsePoint
        };

        var removed = 0;
        foreach (var directory in Directory.GetDirectories(root, "*", options)
                     .OrderByDescending(path => path.Length))
        {
            try
            {
                if (Directory.EnumerateFileSystemEntries(directory).Any())
                {
                    continue;
                }

                Directory.Delete(directory);
                removed++;
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        return removed;
    }

    private static void DeleteEmptyParents(string? directory, params string[] roots)
    {
        while (!string.IsNullOrWhiteSpace(directory) && Directory.Exists(directory))
        {
            var full = Path.GetFullPath(directory).TrimEnd(Path.DirectorySeparatorChar);
            if (roots.Any(root => !string.IsNullOrWhiteSpace(root) && string.Equals(
                    full,
                    Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar),
                    StringComparison.Ordinal)))
            {
                return;
            }

            if (Directory.EnumerateFileSystemEntries(directory).Any())
            {
                return;
            }

            var parent = Directory.GetParent(directory)?.FullName;
            Directory.Delete(directory);
            directory = parent;
        }
    }
}

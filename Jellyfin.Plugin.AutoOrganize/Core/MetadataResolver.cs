using System;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Providers;
using Microsoft.Extensions.Logging;
using JellyfinMovieInfo = MediaBrowser.Controller.Providers.MovieInfo;
using JellyfinSeriesInfo = MediaBrowser.Controller.Providers.SeriesInfo;

namespace Jellyfin.Plugin.AutoOrganize.Core;

/// <summary>
/// Resolves localized titles through the metadata providers already configured in Jellyfin.
/// </summary>
public sealed class MetadataResolver
{
    private readonly IProviderManager _providerManager;
    private readonly ILogger _logger;

    public MetadataResolver(IProviderManager providerManager, ILogger logger)
    {
        _providerManager = providerManager;
        _logger = logger;
    }

    public async Task<MovieInfo> ResolveMovieAsync(MovieInfo parsed, string locale, CancellationToken cancellationToken)
    {
        var (language, country) = ParseLocale(locale);
        var query = new RemoteSearchQuery<JellyfinMovieInfo>
        {
            SearchInfo = new JellyfinMovieInfo
            {
                Name = parsed.Title,
                Year = parsed.Year,
                MetadataLanguage = language,
                MetadataCountryCode = country,
                IsAutomated = true
            },
            IncludeDisabledProviders = false
        };

        try
        {
            var results = (await _providerManager.GetRemoteSearchResults<Movie, JellyfinMovieInfo>(query, cancellationToken)
                .ConfigureAwait(false)).ToList();
            // Never trust the first provider search result. For example, a stream named
            // "00001.m2ts" can otherwise become an unrelated movie with a guessed year.
            // Require equivalent movie titles and the same production year, when known.
            var matches = results.Where(result =>
                MediaImportSafety.IsConfidentMovieMatch(
                    parsed.Title, parsed.Year, result.Name, result.ProductionYear)).ToList();

            // A provider configured for another language returns the localized
            // title, so the strict name comparison cannot succeed. When exactly
            // one result has the requested release year, accept it as the same film.
            if (matches.Count == 0 && parsed.Year.HasValue)
            {
                var sameYear = results.Where(result => result.ProductionYear == parsed.Year).ToList();
                if (sameYear.Count == 1)
                {
                    matches = sameYear;
                    _logger.LogInformation(
                        "Auto Organize: accepting the only provider result for {Title} ({Year}) as a localized match.",
                        parsed.Title,
                        parsed.Year);
                }
            }

            // Remakes and different movies may share the same name. When the source
            // has no year, don't arbitrarily choose between multiple release years.
            if (!parsed.Year.HasValue &&
                matches.Select(result => result.ProductionYear).Distinct().Skip(1).Any())
            {
                _logger.LogInformation(
                    "Auto Organize: ambiguous release years for {Title}; keeping source filename.",
                    parsed.Title);
                return parsed;
            }

            var best = matches.FirstOrDefault();
            if (best?.Name is null)
            {
                _logger.LogInformation(
                    "Auto Organize: no confident movie metadata match for {Title} ({Year}); keeping source title.",
                    parsed.Title, parsed.Year);
                return parsed;
            }

            _logger.LogInformation(
                "Auto Organize metadata match: {Input} -> {Title} ({Year}) via {Provider}",
                parsed.Title,
                best.Name,
                best.ProductionYear,
                best.SearchProviderName);

            return parsed with { Title = best.Name, Year = best.ProductionYear ?? parsed.Year };
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Auto Organize metadata lookup failed for movie {Title}; using parsed filename", parsed.Title);
            return parsed;
        }
    }

    public async Task<EpisodeInfo> ResolveSeriesAsync(EpisodeInfo parsed, string locale, CancellationToken cancellationToken)
    {
        var (language, country) = ParseLocale(locale);
        var query = new RemoteSearchQuery<JellyfinSeriesInfo>
        {
            SearchInfo = new JellyfinSeriesInfo
            {
                Name = parsed.Series,
                Year = parsed.SeriesYear,
                MetadataLanguage = language,
                MetadataCountryCode = country,
                IsAutomated = true
            },
            IncludeDisabledProviders = false
        };

        try
        {
            var results = (await _providerManager.GetRemoteSearchResults<Series, JellyfinSeriesInfo>(query, cancellationToken)
                .ConfigureAwait(false)).ToList();

            // Same rule as movies: the first search hit is not proof of identity.
            var matches = results.Where(result =>
                MediaImportSafety.IsConfidentMovieMatch(
                    parsed.Series, parsed.SeriesYear, result.Name, result.ProductionYear)).ToList();

            if (matches.Count == 0 && parsed.SeriesYear.HasValue)
            {
                var sameYear = results.Where(result => result.ProductionYear == parsed.SeriesYear).ToList();
                if (sameYear.Count == 1)
                {
                    matches = sameYear;
                    _logger.LogInformation(
                        "Auto Organize: accepting the only provider result for series {Title} ({Year}) as a localized match.",
                        parsed.Series,
                        parsed.SeriesYear);
                }
            }

            if (!parsed.SeriesYear.HasValue &&
                matches.Select(result => result.ProductionYear).Distinct().Skip(1).Any())
            {
                _logger.LogInformation(
                    "Auto Organize: ambiguous release years for series {Title}; keeping source title.",
                    parsed.Series);
                return parsed;
            }

            var best = matches.FirstOrDefault();
            if (best?.Name is null)
            {
                _logger.LogInformation(
                    "Auto Organize: no confident series metadata match for {Title}; keeping source title.",
                    parsed.Series);
                return parsed;
            }

            _logger.LogInformation(
                "Auto Organize metadata match: {Input} -> {Title} via {Provider}",
                parsed.Series,
                best.Name,
                best.SearchProviderName);

            int? tmdbSeriesId = parsed.TmdbSeriesId;
            if (best.ProviderIds is not null &&
                best.ProviderIds.TryGetValue("Tmdb", out var rawId) &&
                int.TryParse(rawId, NumberStyles.None, CultureInfo.InvariantCulture, out var parsedId))
            {
                tmdbSeriesId = parsedId;
            }

            return parsed with
            {
                Series = best.Name,
                SeriesYear = best.ProductionYear ?? parsed.SeriesYear,
                TmdbSeriesId = tmdbSeriesId
            };
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Auto Organize metadata lookup failed for series {Title}; using parsed filename", parsed.Series);
            return parsed;
        }
    }

    private static (string Language, string? Country) ParseLocale(string locale)
    {
        if (string.IsNullOrWhiteSpace(locale))
        {
            return ("en", null);
        }

        try
        {
            var culture = CultureInfo.GetCultureInfo(locale);
            string? country = null;
            if (!culture.IsNeutralCulture)
            {
                country = new RegionInfo(culture.Name).TwoLetterISORegionName;
            }

            return (culture.TwoLetterISOLanguageName, country);
        }
        catch (CultureNotFoundException)
        {
            return (locale, null);
        }
    }
}

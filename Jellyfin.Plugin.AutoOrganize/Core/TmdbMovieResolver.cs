using System;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.AutoOrganize.Core;

/// <summary>
/// Searches a movie by its original filename title, verifies the release year,
/// and requests the localized title by verified TMDB ID.
/// </summary>
public sealed class TmdbMovieResolver
{
    private static readonly HttpClient Client = new() { Timeout = TimeSpan.FromSeconds(15) };
    private readonly ILogger _logger;

    public TmdbMovieResolver(ILogger logger) => _logger = logger;

    public async Task<TmdbMovieLookupResult> ResolveAsync(
        MovieInfo parsed, string apiKey, string locale, CancellationToken token)
    {
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            return new(parsed, false, "TMDB: API-ключ не задан.");
        }

        try
        {
            // Search in English to compare the original_title with the source
            // filename, independent of the requested localization.
            var searchUrl = "https://api.themoviedb.org/3/search/movie?language=en-US"
                + "&query=" + Uri.EscapeDataString(parsed.Title);
            using var search = await FetchAsync(searchUrl, apiKey, token).ConfigureAwait(false);
            var id = TmdbMovieMatching.FindUniqueMovieId(search.RootElement, parsed);
            if (!id.HasValue)
            {
                return new(parsed, false,
                    "TMDB: точного и однозначного совпадения по оригинальному названию"
                    + (parsed.Year.HasValue ? " и году" : "") + " нет.");
            }

            var language = string.IsNullOrWhiteSpace(locale) ? "ru-RU" : locale.Trim();
            var detailUrl = "https://api.themoviedb.org/3/movie/" +
                id.Value.ToString(CultureInfo.InvariantCulture) + "?language=" + Uri.EscapeDataString(language);
            using var detail = await FetchAsync(detailUrl, apiKey, token).ConfigureAwait(false);
            var localizedTitle = TmdbMovieMatching.ReadLocalizedTitle(detail.RootElement, parsed, id.Value);
            if (string.IsNullOrWhiteSpace(localizedTitle))
            {
                return new(parsed, false,
                    "TMDB: идентификатор найден, но локализованное название не подтверждено.");
            }

            _logger.LogInformation("Auto Organize TMDB movie match: {Original} ({Year}) -> {Localized} (TMDB {Id}, {Locale})",
                parsed.Title, parsed.Year, localizedTitle, id.Value, language);
            return new(parsed with { Title = localizedTitle }, true,
                "TMDB: " + parsed.Title + " -> " + localizedTitle + " (ID " + id.Value + ").");
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            throw;
        }
        catch (HttpRequestException ex)
        {
            // Do not log exception text or the URL: a v3 TMDB key may be in the query string.
            var status = ex.StatusCode;
            var message = status switch
            {
                HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden =>
                    "TMDB: API-ключ неверен или доступ запрещён (HTTP " +
                    ((int)status.Value).ToString(CultureInfo.InvariantCulture) + ").",
                _ => "TMDB: HTTP-ошибка " +
                     (status.HasValue ? ((int)status.Value).ToString(CultureInfo.InvariantCulture) : "сети") + "."
            };
            _logger.LogWarning("Auto Organize TMDB movie lookup failed for {Title}: {Status}",
                parsed.Title, status);
            return new(parsed, false, message);
        }
        catch (OperationCanceledException)
        {
            return new(parsed, false, "TMDB: превышено время ожидания ответа.");
        }
        catch (Exception ex)
        {
            _logger.LogWarning("Auto Organize TMDB movie lookup failed for {Title}: {Type}",
                parsed.Title, ex.GetType().Name);
            return new(parsed, false, "TMDB: ошибка обработки ответа (" + ex.GetType().Name + ").");
        }
    }

    private static async Task<JsonDocument> FetchAsync(string url, string apiKey, CancellationToken token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        if (apiKey.Contains('.', StringComparison.Ordinal))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey.Trim());
        }
        else
        {
            request.RequestUri = new Uri(url + (url.Contains('?', StringComparison.Ordinal) ? "&" : "?")
                + "api_key=" + Uri.EscapeDataString(apiKey.Trim()));
        }

        using var response = await Client.SendAsync(
            request, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
        return await JsonDocument.ParseAsync(stream, cancellationToken: token).ConfigureAwait(false);
    }
}

public sealed record TmdbMovieLookupResult(MovieInfo Movie, bool Verified, string Message);

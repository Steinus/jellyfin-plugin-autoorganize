using Jellyfin.Plugin.AutoOrganize.Core;

static void Equal(string expected, string actual, string label)
{
    if (!string.Equals(expected, actual, StringComparison.Ordinal))
    {
        throw new Exception(label + ": expected " + expected + " but got " + actual);
    }
    Console.WriteLine("OK: " + label);
}

const string replaceColon = " - ";
var info = new EpisodeInfo("Укрытие", 3, 5, "Воспоминание", 2023, SourceStem: "Укрытие.S03E05", OriginalSeriesTitle: "Укрытие");
Equal("Укрытие (2023)", TemplateRenderer.Episode("%sn (%sy)", info, "", replaceColon), "series folder");
Equal("Season 3", TemplateRenderer.Episode("Season %s", info, "", replaceColon), "season unpadded");
Equal("Season 03", TemplateRenderer.Episode("Season %0s", info, "", replaceColon), "season padded");
Equal("Season 00", TemplateRenderer.Episode("Season %0s", info with { Season = 0 }, "", replaceColon), "specials default");
Equal("Укрытие - S03E05 - Воспоминание.mkv",
    TemplateRenderer.Episode("%sn - S%0sE%0e - %en.%ext", info, ".mkv", replaceColon),
    "localized TMDB episode title");
Equal("Укрытие (2023)", TemplateRenderer.Episode("{n} ({y})", info, "", replaceColon), "FileBot name and year");
Equal("Season 03", TemplateRenderer.Episode("{'Season 0'+s}", info, "", replaceColon), "FileBot season expression");
Equal("Укрытие - S03E05 - Воспоминание.mkv",
    TemplateRenderer.Episode("{n} - {s00e00} - {t}{ext}", info, ".mkv", replaceColon),
    "FileBot episode expression");
var unknown = info with { EpisodeTitle = null };
Equal("Укрытие - S03E05.mkv",
    TemplateRenderer.Episode("%sn - S%0sE%0e - %en.%ext", unknown, ".mkv", replaceColon),
    "empty title must not become underscore");
Equal("Укрытие - S03E05.mkv",
    TemplateRenderer.Episode("{n} - {s00e00} - {t}{ext}", unknown, ".mkv", replaceColon),
    "FileBot empty title cleanup");
Equal("Укрытие - S03E05.mkv",
    TemplateRenderer.Episode("{series} - S{season:00}E{episode:00} - {episodeTitle}{ext}",
        unknown, ".mkv", replaceColon),
    "legacy empty title cleanup");
var parsed = MediaFileParser.ParseEpisode("/video/Укрытие.S03E05.mkv");
if (parsed is null || parsed.Season != 3 || parsed.Episode != 5 || parsed.Series != "Укрытие")
    throw new Exception("Failed to parse a single episode");
Console.WriteLine("OK: episode parser");
var parsedMulti = MediaFileParser.ParseEpisode("/video/Укрытие.S03E05E06.mkv");
if (parsedMulti is null || parsedMulti.EndingEpisode != 6)
    throw new Exception("Failed to parse multiple episodes");
Console.WriteLine("OK: multi-episode parser");
Console.WriteLine("All naming smoke tests passed.");

static void Assert(bool condition, string label)
{
    if (!condition) throw new Exception("FAILED: " + label);
    Console.WriteLine("OK: " + label);
}

var blurayClip = "/sharefolder/Video2/Torrents/Movies/GENTLEMEN_OF_FORTUNE/BDMV/STREAM/00001.m2ts";
Equal("/sharefolder/Video2/Torrents/Movies/GENTLEMEN_OF_FORTUNE",
    MediaImportSafety.FindDiscRoot(blurayClip) ?? "", "Blu-ray disc root detected");
Assert(!MediaImportSafety.IsDescriptiveMovieFile(blurayClip), "Blu-ray stream ignored");
Equal("D:/Films/GENTLEMEN_OF_FORTUNE",
    MediaImportSafety.FindDiscRoot("D:\\Films\\GENTLEMEN_OF_FORTUNE\\bdmv\\STREAM\\00000.m2ts") ?? "",
    "Windows Blu-ray paths supported");
Assert(MediaImportSafety.FindDiscRoot("/media/BDMV_remuxes/Good.Movie.2021.mkv") is null,
    "non-BDMV folder name not blocked");
Assert(MediaImportSafety.FindDiscRoot("/media/SomeMovie/VIDEO_TS/VTS_01_1.VOB") is not null,
    "DVD structure recognized");
Assert(!MediaImportSafety.IsDescriptiveMovieFile("/media/00000.m2ts"), "anonymous .m2ts blocked");
Assert(!MediaImportSafety.IsDescriptiveMovieFile("/media/000042.mkv"), "numeric video file blocked");
Assert(!MediaImportSafety.IsDescriptiveMovieFile("/media/My.Movie.2023.sample.mkv"), "sample clip blocked");
Assert(MediaImportSafety.IsDescriptiveMovieFile("/media/Terminator.2.Judgment.Day.1991.mkv"),
    "descriptive movie file allowed");
Assert(!MediaImportSafety.IsConfidentMovieMatch("000042", null, "Toy Story 3", 2010),
    "provider must not rename numeric clip to unrelated film");
Assert(!MediaImportSafety.IsConfidentMovieMatch("The Matrix", 1999, "The Matrix", 2003),
    "provider year mismatch blocked");
Assert(!MediaImportSafety.IsConfidentMovieMatch("Gentlemen of Fortune", 1971, "Final Destination 5", 2011),
    "completely unrelated result blocked");
Assert(MediaImportSafety.IsConfidentMovieMatch("Terminator 2 - Judgment Day", 1991,
    "Terminator 2: Judgment Day", 1991), "punctuation-insensitive matching");
Assert(MediaImportSafety.IsConfidentMovieMatch("Toy Story 3", 2010, "Toy Story 3", 2010),
    "correct film metadata match accepted");
Console.WriteLine("All Blu-ray safety and metadata match smoke tests passed.");

// Release year must not be taken from a title such as "Blade Runner 2049".
var blade = MediaFileParser.ParseMovie("/movies/Blade.Runner.2049.2017.1080p.mkv");
Equal("Blade Runner 2049", blade.Title, "year inside title preserved");
Assert(blade.Year == 2017, "last plausible release year wins");

var bladeNoYear = MediaFileParser.ParseMovie("/movies/Blade.Runner.2049.mkv");
Equal("Blade Runner 2049", bladeNoYear.Title, "future-looking number is not a year");
Assert(bladeNoYear.Year is null, "no release year for 2049");

var nineteen = MediaFileParser.ParseMovie("/movies/1917.2019.1080p.mkv");
Equal("1917", nineteen.Title, "numeric title kept");
Assert(nineteen.Year == 2019, "release year after numeric title");

var kubrick = MediaFileParser.ParseMovie("/movies/2001.A.Space.Odyssey.1968.mkv");
Assert(kubrick.Year == 1968 && kubrick.Title == "2001 A Space Odyssey", "classic title with a number");

var dotted = MediaFileParser.ParseEpisode("/tv/Show.S01.E02.1080p.mkv");
Assert(dotted is { Season: 1, Episode: 2 }, "S01.E02 parsed");
var xStyle = MediaFileParser.ParseEpisode("/tv/Show.1x02.mkv");
Assert(xStyle is { Season: 1, Episode: 2 }, "1x02 parsed");
var yearShow = MediaFileParser.ParseEpisode("/tv/1923.S01E01.mkv");
Assert(yearShow is { Series: "1923", SeriesYear: null }, "show named after a year");
var yearInName = MediaFileParser.ParseEpisode("/tv/Укрытие.2023.S03E05.mkv");
Assert(yearInName is { Series: "Укрытие", SeriesYear: 2023 }, "series year extracted");

// A colon replacement must never inject a path separator or blow the length limit.
Equal("AB", FilenameSanitizer.Sanitize("A:B", "/"), "invalid colon replacement cannot inject a separator");
var longName = FilenameSanitizer.Sanitize(new string('Ж', 400) + ".mkv", " - ");
Assert(longName.Length <= 120, "long segment is bounded");
Assert(longName.EndsWith(".mkv", StringComparison.Ordinal), "extension survives truncation");
var traversal = FilenameSanitizer.Sanitize("A:B", "..\\..");
Assert(!traversal.Contains('/') && !traversal.Contains('\\'), "backslash replacement removed");

// The destination must never be the scanned folder, its child, or its parent.
PathSafety.ValidatePair("/media/watch", "/media/library");
var nestedRejected = false;
try
{
    PathSafety.ValidatePair("/media/watch", "/media/watch/library");
}
catch (InvalidOperationException)
{
    nestedRejected = true;
}

Assert(nestedRejected, "destination inside source rejected");

var sameRejected = false;
try
{
    PathSafety.ValidatePair("/media/watch", "/media/watch");
}
catch (InvalidOperationException)
{
    sameRejected = true;
}

Assert(sameRejected, "same folder rejected");

var parentRejected = false;
try
{
    PathSafety.ValidatePair("/media/watch", "/media");
}
catch (InvalidOperationException)
{
    parentRejected = true;
}

Assert(parentRejected, "source inside destination rejected");
Assert(PathSafety.IsInside("/media/watch/movie", "/media/watch", StringComparison.Ordinal), "nested path detected");
Assert(!PathSafety.IsInside("/media/watch2/movie", "/media/watch", StringComparison.Ordinal),
    "sibling with a shared prefix is not nested");
Console.WriteLine("All parser, sanitizer and path safety smoke tests passed.");

// File rules used by the organizer: size limit and leftover extensions.
var leftovers = MediaFileRules.ParseExtensions(" .srt; nfo, .NFO ");
Assert(leftovers.SetEquals(new[] { ".srt", ".nfo" }), "leftover extensions parsed and normalized");
Assert(MediaFileRules.ParseExtensions("  ").Count == 0, "empty leftover list stays empty");
Assert(MediaFileRules.IsBelowMinimumSize(10L * 1024 * 1024, 50), "small file rejected");
Assert(!MediaFileRules.IsBelowMinimumSize(60L * 1024 * 1024, 50), "large file accepted");
Assert(!MediaFileRules.IsBelowMinimumSize(1, 0), "zero limit disables the size check");
Console.WriteLine("All file rule smoke tests passed.");


// A movie with an English release name can have a completely different
// localized title. Match the ORIGINAL title and year first, then use its ID.
var hailMary = MediaFileParser.ParseMovie("/movies/Project.Hail.Mary.2026.REMUX.mkv");
Equal("Project Hail Mary", hailMary.Title, "Project Hail Mary source title");
Assert(hailMary.Year == 2026, "Project Hail Mary source year");

using var searchResults = System.Text.Json.JsonDocument.Parse("""
    {"results":[
        {"id":687163,"original_title":"Project Hail Mary","title":"Project Hail Mary","release_date":"2026-03-20"},
        {"id":20000,"original_title":"Unrelated Film","title":"Unrelated Film","release_date":"2026-01-01"}
    ]}
    """);
Assert(TmdbMovieMatching.FindUniqueMovieId(searchResults.RootElement, hailMary) == 687163,
    "original English title + year identifies TMDB 687163 even with another 2026 movie");

using var russianDetails = System.Text.Json.JsonDocument.Parse("""
    {"id":687163,"original_title":"Project Hail Mary","title":"Проект «Конец света»","release_date":"2026-03-20"}
    """);
Equal("Проект «Конец света»",
    TmdbMovieMatching.ReadLocalizedTitle(russianDetails.RootElement, hailMary, 687163) ?? "",
    "Russian localization read only after TMDB ID and original title match");
Assert(TmdbMovieMatching.ReadLocalizedTitle(russianDetails.RootElement, hailMary, 12345) is null,
    "wrong TMDB ID rejected");

using var unrelatedResults = System.Text.Json.JsonDocument.Parse("""
    {"results":[{"id":12345,"original_title":"Completely Different Movie","title":"Другой фильм","release_date":"2026-03-20"}]}
    """);
Assert(TmdbMovieMatching.FindUniqueMovieId(unrelatedResults.RootElement, hailMary) is null,
    "same-year unrelated movie is not accepted");
using var twoProjects = System.Text.Json.JsonDocument.Parse("""
    {"results":[
        {"id":687163,"original_title":"Project Hail Mary","release_date":"2026-03-20"},
        {"id":999999,"original_title":"Project Hail Mary","release_date":"2026-09-10"}
    ]}
    """);
Assert(TmdbMovieMatching.FindUniqueMovieId(twoProjects.RootElement, hailMary) is null,
    "ambiguous movie titles with same year are rejected");

using var wrongYear = System.Text.Json.JsonDocument.Parse("""
    {"id":687163,"original_title":"Project Hail Mary","title":"Проект «Конец света»","release_date":"2025-03-20"}
    """);
Assert(TmdbMovieMatching.ReadLocalizedTitle(wrongYear.RootElement, hailMary, 687163) is null,
    "inconsistent details release year rejected");
Console.WriteLine("All TMDB localized movie identity tests passed.");

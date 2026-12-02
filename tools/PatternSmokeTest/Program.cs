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

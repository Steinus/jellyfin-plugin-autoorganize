# Jellyfin Auto Organize

Private development project for an Emby Auto Organize-style workflow in Jellyfin.

## Compatibility

Current development target: **Jellyfin 12.4 / .NET 10**.

## Current milestone (0.2.6)

- English/Russian settings UI with Activity Log, TV and Movie tabs.
- Minimum file size, overwrite, leftover cleanup, extended clean and Jellyfin library pickers.

- Separate watch/source and destination folders for movies and TV shows.
- Move, Copy and Hardlink modes.
- Dry-run enabled by default.
- Configurable movie and episode naming templates.
- Localized title lookup through Jellyfin's already configured metadata providers (no separate TMDB API key).
- Windows/SMB-safe filenames. By default `:` becomes ` - `.
- Sidecar handling for subtitles, NFO and common image files.
- Minimum file age to avoid touching downloads that are still being written.
- Jellyfin Scheduled Task integration (default every 10 minutes).

## Important: Blu-ray folders and torrents

- The organizer handles standalone media files. A Blu-ray disc folder (`BDMV/STREAM/*.m2ts`) is **not** a set of independent movies. Blu-ray `BDMV` and DVD `VIDEO_TS` trees are skipped and left intact, with a single entry per disc in the Auto Organize activity log.
- Numeric clip filenames such as `00000.m2ts` and sample/trailer files are skipped. The metadata resolver will not accept an unrelated first result; it requires agreement on the movie title (ignoring punctuation) and, when provided, the year.
- For safety, automated matching may leave a file's original title unchanged instead of incorrectly localizing it. Manual correction or a verified metadata match is preferable to a false title.
- **Watch only completed downloads.** The minimum file age does **not** prove that an active torrent is fully downloaded. qBittorrent may create or preallocate a file that appears stable before download completion.
- Full-disc automatic copying, renaming or moving is **not yet supported**; do not point this plugin at disc images expecting them to be imported as one film.

## Safety defaults

The plugin ships with processing disabled and dry-run enabled. Configure paths, enable processing, run the scheduled task, and inspect Jellyfin logs before disabling dry-run.

## Current limitation

0.1.0 performs provider lookup through Jellyfin after conservative filename parsing. Automatic matching is intentionally protected by dry-run defaults; a persistent manual-review queue and confidence scoring are still planned.

## Example

Movie input:

`/media/Torrents/Movies/Spider-Man.Brand.New.Day.2026.mkv`

Default output:

`/media/Movies/Spider-Man Brand New Day (2026)/Spider-Man Brand New Day (2026).mkv`

A Russian provider title such as `Человек-паук: Новый день` will be sanitized to:

`Человек-паук - Новый день (2026)`

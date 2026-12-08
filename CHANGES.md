# Auto Organize: safety patch + Jellyfin 12.4

Drop these files over the repository root (same paths), then:

    dotnet build Jellyfin.Plugin.AutoOrganize.slnx -c Release
    dotnet run --project tools/PatternSmokeTest/PatternSmokeTest.csproj -c Release
    node tools/check-settings-page.cjs

## Jellyfin 12.4

- `Jellyfin.Controller` / `Jellyfin.Model` bumped from 12.2.0 to 12.4.0.
- `build.yaml` targetAbi is 12.4.0.0; the publish workflow now reads targetAbi
  from build.yaml instead of hardcoding it, so meta.json and manifest.json
  cannot drift again.
- README compatibility line updated.

Note: a build with targetAbi 12.4 will not install on Jellyfin 12.2. Users on
12.2 stay on the previous release unless a second 12.2 artifact is published.

## Safety changes

- `Core/PathSafety.cs` (new): rejects identical, nested and linked
  source/destination folders. Windows comparison is case-insensitive.
- `Core/FilenameSanitizer.cs`: the configured colon replacement is stripped of
  path separators (a value such as `/` could escape the destination folder);
  segments are capped at 120 characters while keeping the extension.
- `Core/MediaFileParser.cs`: the release year is the last plausible year in the
  name, so "Blade Runner 2049" keeps its title; understands `S01.E02` and
  `1x02`; a show named after a year ("1923") keeps its name.
- `Core/OrganizeService.cs`: scans skip reparse points and unreadable folders
  instead of aborting; a file that is still open is treated as downloading; a
  failed subtitle/NFO move no longer marks the imported video as an error.
- `Core/MetadataResolver.cs`: series matches now require a confident title and
  year (previously the first search hit was accepted); a single provider result
  with the exact release year is accepted as a localized title.
- `build.yaml`: changelog updated for the release notes.

No configuration schema changes: existing settings keep working.

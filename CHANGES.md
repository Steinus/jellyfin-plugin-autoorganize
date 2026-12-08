# Auto Organize: new settings UI (EN/RU) + Jellyfin 12.4

Apply these files over the repository root, then remove the three legacy pages
that are no longer used (they are no longer embedded):

```powershell
Remove-Item "Jellyfin.Plugin.AutoOrganize\Configuration\configPage.html",
            "Jellyfin.Plugin.AutoOrganize\Configuration\moviesPage.html",
            "Jellyfin.Plugin.AutoOrganize\Configuration\seriesPage.html" -ErrorAction SilentlyContinue
```

Checks:

```powershell
dotnet build Jellyfin.Plugin.AutoOrganize.slnx -c Release
dotnet run --project tools/PatternSmokeTest/PatternSmokeTest.csproj -c Release
node tools/check-settings-page.cjs
```

## UI

- Three tabs: **Activity Log**, **TV**, **Movie**. The layout follows the
  current Jellyfin settings style: centred pill tabs, labelled fields,
  collapsible pattern sections, a full-width accent Save button.
- English and Russian. The language is taken from the browser, remembered in
  `localStorage`, switched with the RU/EN button in the header, and can be
  forced with `?lang=en` or `?lang=ru`.
- Pattern previews are live and translated; the resulting path is shown above
  the transfer method.
- Library pickers list the Jellyfin movie and TV libraries and fill the
  destination path in one click.
- The activity log shows the entry count, localized statuses and localized
  known messages; old entries stay readable.

## New settings (all backward compatible, defaults keep old behaviour)

| Setting | Default | Effect |
| --- | --- | --- |
| Minimum file size, MB | 0 (off) | Skip files smaller than the limit |
| Overwrite existing files | off | Replace an existing destination file |
| Delete left over files | empty | Delete listed extensions from the watch folder after a successful move |
| Extended clean | off | Remove all empty folders under the watch folder after the run |
| Create subdirectory per movie | on | Put each movie into its own folder |
| Default library | – | Fills the destination path from a Jellyfin library |

## Backend

- `Core/MediaFileRules.cs` (new): extension-list parsing and the size limit,
  covered by smoke tests.
- `OrganizeService`: size filter, overwrite for videos and sidecars, leftover
  cleanup after a move, extended empty-folder cleanup.
- Removed the unused `configPage.html`, `moviesPage.html` and `seriesPage.html`
  embedded resources.

## Not included

The reference screenshots also show a **Smart Matches** tab. It needs a
persistent review queue and manual match API, which this plugin does not have
yet, so the tab is intentionally omitted rather than faked. The existing safety
work from 0.2.6.4 (path validation, sanitized names, release-year parsing,
confident metadata matching) is unchanged.

// Checks the embedded Jellyfin settings page: JS syntax, unique IDs,
// required controls, collapsible sections and EN/RU translation coverage.
const fs = require('node:fs');

const path = 'Jellyfin.Plugin.AutoOrganize/Configuration/logsPage.html';
const text = fs.readFileSync(path, 'utf8');

const scripts = [...text.matchAll(/<script\b[^>]*>([\s\S]*?)<\/script>/gi)];
if (scripts.length !== 1) throw new Error('Expected a single inline settings script');
const code = scripts[0][1];
new Function(code);

const ids = [...text.matchAll(/\bid="([^"]+)"/g)].map((m) => m[1]);
const duplicates = ids.filter((id, pos) => ids.indexOf(id) !== pos);
if (duplicates.length) throw new Error('Duplicate element IDs: ' + duplicates.join(', '));

const required = [
    'AoTabLogs', 'AoTabSeries', 'AoTabMovies', 'AoLang',
    'AoPanelLogs', 'AoPanelSeries', 'AoPanelMovies',
    'RunAutoOrganize', 'ClearLog', 'LogList', 'AoLogCount', 'RunStatus',
    'SeriesForm', 'SeriesEnabled', 'SeriesSource', 'SeriesDestination', 'SeriesLibrary',
    'SeriesMinimumFileSizeMb', 'SeasonFolderTemplate', 'SeasonZeroFolderName',
    'SeriesFolderTemplate', 'EpisodeFileTemplate', 'MultiEpisodeFileTemplate',
    'SeriesPathPreview', 'SeriesOperation', 'SeriesOverwriteExisting',
    'SeriesDeleteLeftoverExtensions', 'SeriesExtendedClean',
    'SeriesDirTokens', 'EpisodeTokens', 'MovieFolderTokens', 'MovieFileTokens',
    'TmdbApiKey', 'UseTmdbEpisodeTitles',
    'MoviesForm', 'MoviesEnabled', 'MoviesSource', 'MoviesDestination', 'MoviesLibrary',
    'MoviesMinimumFileSizeMb', 'MoviesCreateSubdirectory', 'MovieTmdbApiKey', 'UseTmdbMovieTitles',
    'MovieFolderTemplate',
    'MovieFileTemplate', 'MoviesPathPreview', 'MoviesOperation', 'MoviesOverwriteExisting',
    'MoviesDeleteLeftoverExtensions', 'MoviesExtendedClean'
];
for (const id of required) {
    if (!ids.includes(id)) throw new Error('Missing control ID: ' + id);
}

const details = (text.match(/<details class="ao-collapse">/g) || []).length;
if (details !== 4) throw new Error('Expected four collapsible pattern sections, found ' + details);

const qRefs = [...new Set([...code.matchAll(/\bq\('([^']+)'\)/g)].map((m) => m[1]))];
const missingRefs = qRefs.filter((id) => !ids.includes(id));
if (missingRefs.length) throw new Error('q() references missing IDs: ' + missingRefs.join(', '));

const i18nMatch = code.match(/var I18N = (\{[\s\S]*?\n    \});/);
if (!i18nMatch) throw new Error('Could not locate the I18N dictionary');
const i18n = new Function('return ' + i18nMatch[1])();
if (!i18n.en || !i18n.ru) throw new Error('I18N must contain en and ru');

const usedKeys = [...new Set([...text.matchAll(/data-i18n="([^"]+)"/g)].map((m) => m[1]))];
const missing = usedKeys.filter((key) => !i18n.en[key] || !i18n.ru[key]);
if (missing.length) throw new Error('Missing translations: ' + missing.join(', '));

const calledKeys = [...new Set([...code.matchAll(/\bt\('([^']+)'\)/g)].map((m) => m[1]))];
const missingCalled = calledKeys.filter((key) => !i18n.en[key] || !i18n.ru[key]);
if (missingCalled.length) throw new Error('t() keys without translation: ' + missingCalled.join(', '));

const enKeys = Object.keys(i18n.en);
const ruKeys = Object.keys(i18n.ru);
const unbalanced = enKeys.filter((key) => !(key in i18n.ru)).concat(ruKeys.filter((key) => !(key in i18n.en)));
if (unbalanced.length) throw new Error('EN/RU dictionary mismatch: ' + unbalanced.join(', '));

console.log('Settings JS syntax, unique IDs, ' + required.length + ' controls, ' + details +
    ' spoilers, ' + usedKeys.length + ' translated labels: OK');

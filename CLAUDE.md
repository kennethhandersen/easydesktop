# EasyDesktop

Full-screen start page for Windows 11 with big shortcuts, where nothing can be moved or deleted by accident.

## Most important

- **Nothing may be changed by accident.** Anything that changes something belongs in the editing view (Ctrl+Shift+T). Shortcuts and icons are saved only by "Save and lock".
- `main` must always build: GitHub makes a release from it when the version is new, and users' PCs download that release.
- The repo is public: no private pictures, names, addresses or keys.
- **Everything in the repo is in English:** code, comments, file names, commit messages and documentation. Danish and German belong only in the translation files.

## Code

- One source file, `EasyDesktop.cs` (WinForms, UTF-8 with BOM), built by `.github/workflows/build.yml` with `dotnet publish` (`EasyDesktop.csproj`, .NET 11, 64-bit, everything in one file). No NuGet packages. The next long-term version is .NET 12.
- Pixel sizes are written with `Ui.U(...)`, so they follow the scaling of the screen.

## Texts and languages

- All visible texts are written in English with `L.T("...")`. The English text is the key in `languages/da.txt` and `languages/de.txt` (`English => translation`).
- New or changed texts must be corrected in **all** language files. Inserted values are written as `{0}`.
- The tile name "Internet" has a special meaning (the browser's icon) and must be the same in all languages.

## Version

- Raise the version with every change, in three places: `Program.Version`, `AssemblyVersion` and `AssemblyFileVersion`. Fixes: 1.5.0 → 1.5.1. New features: 1.5.x → 1.6.0.
- The program finds new versions by reading `const string Version` in `EasyDesktop.cs` on `main`, so the form of that line must not change.
- `.github/workflows/build.yml` builds the exe and makes a release when `Version` is new. Everyone runs that same exe, so Windows can get to know the file; there are no .bat files to build it locally. Every new unsigned version starts from scratch, so collect small changes in one release.
- The program updates itself (`Updates.Install`) from `releases/download/v{version}/EasyDesktop-{version}.zip`. The name and the contents of the zip must not change.
- PCs with a version before 1.14 cannot update by themselves to 2.0 or later. They must download the zip.
- `.github/workflows/net10.yml` tries a new edition beside 1.22.0 on Windows, also the update and an add-on built for the old edition.
- Write what is new in `CHANGELOG.md` under `## {version}`: 2-5 short lines for the people who use the program. GitHub shows them with the release, and the build fails without them.
- The commit message starts with the version. Update `README.md` when something works differently.

## Icon

- `images/icon.svg` is the original. `easydesktop.ico` (16 to 256, without the small dots up to 32) and `web/public/icon-*.png` (square corners) are made from it, so change them together.

## Data on the PC

`%AppData%\EasyDesktop`: `shortcuts.txt` (type, name, target separated by tabs; a fourth field means that the line belongs to the group above it), `settings.txt` (settings), `pin.txt`, and the folders `Copies`, `Backgrounds`, `Icons`, `Shortcuts` (shortcut files), `Logos` and `Places` (Windows spotlight pictures; Microsoft's service is not documented and may change). Before 1.20 the files, the folders and the words in them had Danish names (`Store.OldNames`, `Store.OldKeys`, `Shortcut.English`). **They must still be readable**, because backups, packages and shared folders use them. Do not rename anything again. A backup is a zip with the same files and folders (without `pin.txt`, `Copies` and `Logos`).

## Layout

- Three blocks on the board: tiles, the list of small shortcuts, and the clock (only without the top bar). The places are in `Store.Place`, from 0 to 1, so they fit any screen; null means that the program finds the place.
- The layout is only in `settings.txt` (`topbar`, `clock`, `buttons`, `layout.screen`, `place.*`, `columns.*`, `tile.small`, `tile.picture`, `tile.column`, `tile.at`), never in `shortcuts.txt`, so older versions can still read the shortcuts. The look belongs to the name of the tile.
- A tile with `Shortcut.At` has a place of its own. `Board.Zoom` scales everything on the board when the screen is not `layout.screen`, so sizes in `Board` use `U()`, not `Ui.U()`.
- With a layout of its own, the board has the same size while editing as in daily use, and the menu lies on top of it. `AutoScroll` is turned on in `FitBoard` only when the tiles do not fit; otherwise Windows can get stuck with both scroll bars.
- `monitor` (1 = the main screen, then from left to right) and `monitor.black` are in `settings.txt` too. The black windows must never take the focus.
- Without these lines, daily use must look exactly as before.

## Turn off with an update

- Windows 11 finishes an update at turn-off only if Windows Update is told first (`Power.TellWindowsUpdate`), as the start menu does. Microsoft has not documented it; the interfaces come from Open-Shell. It cannot be tested without a PC that waits for a restart, so `update-log.txt` in `Store.Local` says how it went the last time.

## Edition for Microsoft Store (`store`)

- The same `EasyDesktop.exe` in an MSIX package, built and tried by `.github/workflows/store.yml`. `StoreApp.Is` tells the program that it runs from the package. Without a package, everything must work exactly as before.
- In the package, `Store.Local` is the package's `LocalState`, and add-ons lie there too, because the program's own folder is read-only. The Store updates the program, so everything in `Updates` is off, and `Power.TellWindowsUpdate` is never used, because the Store allows only documented ways.
- "Start with Windows" is Windows' `StartupTask`. It takes no options, so the shared folder is remembered in `shared-folder.txt`.
- The name and publisher from Partner Center are in `store.yml` and must match exactly. A fork can use the repository variables `STORE_NAME`, `STORE_PUBLISHER` and `STORE_PUBLISHER_NAME`.

## Shared folder (`--folder`)

- `Store.Dir` is then the shared folder, with the same files as above. `Store.Local` is `%AppData%\EasyDesktop` (not in the Store edition) and holds what belongs to the PC (logos, places, `Shared copy`).
- The folder can also be chosen in the program (`Welcome`, `PickShared`, `FolderDialog`). It is then in `shared-folder.txt` in `Store.Local`, and `--folder` wins over it (`Store.FromOptions`). `Guide` runs the first time in an empty shared folder.
- The second line in `shared-folder.txt` is `server` on the PC where the setup was made (`Store.IsServer`). It only decides the word and the gear at the bottom right (`InfoLine`, `info=0` in `settings.txt` hides it).
- `LookAtShared` compares `Store.Stamp` with `Store.Seen` and shows changes by itself, but never while somebody is in the middle of something. `Store.Reach` moves between the server and the copy every time the setup is loaded.
- Without a shared folder, `covers`, `accent` and add-ons, everything must work exactly as in ordinary use.
- A shared folder is renamed only when something is saved (`Store.Rename`), never just by starting.
- If the folder cannot be reached, `Store.Offline` is true: `Shared copy` is shown and nothing can be saved.
- The PCs may be reset at every restart (Deep Freeze), so nothing important may be kept only in `Store.Local`.

## Shared PCs

- `--wait` (`WaitScreen`): the file `%TEMP%\club-status.txt` and its form (`40|text`, `done`) are used by scripts out there and must not change. The option is kept in "Start with Windows", but not when the program restarts itself.
- `ask.<tile>=<question>|<button 1>|<button 2>|<command>` in `settings.txt` is `Shortcut.Ask`. The lines stay in `Store.Other` too, so add-ons can read them. Add-ons get the click first (`Addons.Open`), then the question comes.
- A command can only be set in the editing view, and `CommandsOk` asks before a backup or a package brings one along.
- `Front.RaiseProgram` never raises browsers, explorer or programs started with options, except `Update.exe --processStart` (Discord and others).

## Add-ons (`addons`)

- `AddonTile.Kind` still gives the old names `fil` and `mappe`; `Type` gives them in English.
- `Addon`, `AddonHost` and `AddonTile` are the only public types. Others build on them: **add members, but never change or remove any**.
- What only some need (games, accounts, clubs) belongs in an add-on, not in this program. No game pictures or club logos in this repo.
- Add-ons are loaded only from `addons` next to the program, never from the shared folder.
- A package is a `.zip` with `addons/*.dll` and, if wanted, the same files as a backup. Others make them, so the form must not change. Nothing is installed without asking first.
- Unknown lines in `settings.txt` belong to add-ons and are kept when saving.
- `examples/HelloAddon.cs` and `.csproj` must always build. They are also inside the program as the template that users can save, and `SaveTemplate` replaces the name in them.
- Every build puts `api/EasyDesktop.dll` in the repo folder (not in git): only the public types, for building add-ons. It is a file of its own under Releases, never in the zip.

## Web version (`web`)

- Plain HTML, CSS and JavaScript without a build step in `web/public`; small helpers in `web/functions/api` fetch news, places and logos. They run both as Cloudflare Pages Functions and through `web/worker.js`, which the **Deploy to Cloudflare** button uses. A new helper must be added in `worker.js` too.
- Same format as the Windows version: `shortcuts.txt` and the backup zip must work both ways. If the format changes in one place, change it in the other too.
- Texts are written with `T('English')` and translated in `web/public/languages.js`. It has its own version in `VERSION` in `app.js`.
- Text from users and feeds is inserted only with `textContent`, and addresses must go through `safe()` or `publicUrl()`.

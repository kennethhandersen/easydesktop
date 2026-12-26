# EasyDesktop

Full-screen start page for Windows 11 with big shortcuts, where nothing can be moved or deleted by accident.

## Most important

- **Nothing may be changed by accident.** Anything that changes something belongs in the editing view (Ctrl+Shift+T). Shortcuts and icons are saved only by "Save and lock".
- `main` must always build: GitHub makes a release from it when the version is new, and users' PCs download that release.
- The repo is public: no private pictures, names, addresses or keys.
- **Everything in the repo is in English:** code, comments, file names, commit messages and documentation. Danish and German belong only in the translation files.

## Code

- One source file, `EasyDesktop.cs` (WinForms, UTF-8 with BOM), built by `.github/workflows/build.yml` with `dotnet build` (`EasyDesktop.csproj`, .NET Framework 4.8). **C# 5 only** (no `$""`, `?.`, `nameof`), no NuGet.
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
- PCs with a version before 1.14 update once more with their old .bat files, which build `EasyDesktop.cs` from `main`. Keep the file name, the icon name and the csc options.
- The commit message starts with the version. Update `README.md` when something works differently.

## Data on the PC

`%AppData%\EasyDesktop`: `genveje.txt` (type, name, target separated by tabs; a fourth field means that the line belongs to the group above it), `indstillinger.txt` (settings), `pin.txt`, and the folders `Kopier` (copies), `Baggrunde` (backgrounds), `Ikoner` (icons), `Genveje` (shortcut files), `Logoer` (logos) and `Steder` (Windows spotlight pictures; Microsoft's service is not documented and may change). The names and the words inside the files are Danish because existing installations and backups use them, so **do not rename them**. New versions must be able to read old files. A backup is a zip with the same files and folders (without `pin.txt`, `Kopier` and `Logoer`).

## Web version (`web`)

- Plain HTML, CSS and JavaScript without a build step in `web/public`; small helpers in `web/functions/api` (Cloudflare Pages Functions) fetch news, places and logos.
- Same format as the Windows version: `genveje.txt` and the backup zip must work both ways. If the format changes in one place, change it in the other too.
- Texts are written with `T('English')` and translated in `web/public/languages.js`. It has its own version in `VERSION` in `app.js`.
- Text from users and feeds is inserted only with `textContent`, and addresses must go through `safe()` or `publicUrl()`.

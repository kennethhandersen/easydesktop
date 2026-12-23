# EasyDesktop

Fuldskærms-startside til Windows 11 med store genveje, til brugere, der let kommer til at flytte eller slette noget. Bygget efter samme mønster som club-launcher.

## Vigtigst

- **Intet må kunne ændres ved et uheld.** Alt, der ændrer noget, hører til i Tilpas (Ctrl+Shift+T). Genveje og ikoner gemmes først ved "Gem og lås".
- `main` skal altid kunne bygges: `Opdater.bat` henter den direkte til brugernes pc'er.
- Repoet er beregnet til at være offentligt: ingen private billeder, navne, adresser eller nøgler.

## Kode

- Én kildefil, `EasyDesktop.cs` (WinForms, UTF-8 med BOM), bygget med `Byg.bat` og Windows' egen csc.exe. **Kun C# 5** (ingen `$""`, `?.`, `nameof`), ingen NuGet.
- Mål i pixel skrives med `Ui.U(...)`, så de passer til skærmens skalering.
- Kommentarer på dansk.

## Tekster og sprog

- Alle synlige tekster skrives på dansk med `L.T("...")`. Den danske tekst er nøglen i `sprog/en.txt` og `sprog/de.txt` (`dansk => oversættelse`).
- Nye eller ændrede tekster skal rettes i **alle** sprogfiler. Indsatte værdier skrives som `{0}`.
- Feltnavnet "Internet" har en særlig betydning (browserens ikon) og skal hedde det samme på alle sprog.

## Version

- Hæv versionen ved hver ændring, tre steder: `Program.Version`, `AssemblyVersion` og `AssemblyFileVersion`. Rettelser: 1.5.0 → 1.5.1. Nyt: 1.5.x → 1.6.0.
- Programmet finder nye versioner ved at læse `const string Version` i `EasyDesktop.cs` på `main`, så linjens form må ikke ændres.
- `.github/workflows/byg.yml` bygger exe-filen og laver en release, når `Version` er ny. Ændres valgene til csc i `Byg.bat`, skal de også ændres der.
- Commit-beskeden starter med versionen. Ret både `README.md` (engelsk) og `README.da.md`, når noget virker anderledes.

## Data på pc'en

`%AppData%\EasyDesktop`: `genveje.txt` (type, navn, mål adskilt af tab; et fjerde felt betyder, at linjen hører til gruppen ovenover), `indstillinger.txt`, `Kopier`, `Baggrunde`, `Ikoner`, `Logoer` og `Steder` (billeder fra Windows-spotlight; Microsofts tjeneste er ikke dokumenteret og kan ændre sig). Nye udgaver skal kunne læse gamle filer. Backup er en zip med de samme filer og mapper (uden `Kopier` og `Logoer`).

## Webudgaven (`web`)

- Almindelig HTML, CSS og JavaScript uden byggetrin i `web/public`; små hjælpere i `web/functions/api` (Cloudflare Pages Functions) henter nyheder, steder og logoer.
- Samme format som Windows-udgaven: `genveje.txt` og backup-zip skal kunne flyttes begge veje. Ændres formatet det ene sted, skal det også ændres det andet.
- Tekster skrives med `T('dansk')` og oversættes i `web/public/sprog.js`. Egen version i `VERSION` i `app.js`.
- Tekst fra brugere og feeds sættes kun ind med `textContent`, og adresser skal gennem `sikker()` eller `offentlig()`.

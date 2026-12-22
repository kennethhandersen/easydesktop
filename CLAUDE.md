# EasyDesktop

Fuldskærms-startside med store genveje til en ældre bruger på Windows 11. Bygget efter samme mønster som club-launcher.

- Én kildefil, `EasyDesktop.cs` (WinForms, UTF-8 med BOM), bygget med `Byg.bat` og Windows' egen csc.exe. **Kun C# 5**, ingen NuGet.
- Vigtigst: intet må kunne ændres ved et uheld. Alt, der ændrer noget, hører til i Tilpas (Ctrl+Shift+T), og intet gemmes før "Gem og lås".
- Hæv versionen ved hver ændring: `Version`, `AssemblyVersion` og `AssemblyFileVersion`. Commit-beskeden starter med versionen.
- `Opdater.bat` henter `main` som zip, så `main` skal altid kunne bygges.
- Kommentarer og tekster på dansk.

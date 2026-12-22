# EasyDesktop

Store, tydelige genveje til Windows 11. Ét klik åbner et program, en hjemmeside, en mappe eller en fil.

## Første gang

1. Læg filerne i en fast mappe, for eksempel `C:\EasyDesktop`.
2. Dobbeltklik på `Byg.bat`. Den bruger den C#-compiler, der følger med Windows, og laver en genvej på skrivebordet.

Første gang åbner programmet i Tilpas. Sæt felterne op, og tryk på **Gem og lås**.

## Til daglig

Felterne er låst: de kan ikke flyttes, rettes eller fjernes. Vinduet fylder hele skærmen, og Alt+F4 lukker det ikke. **Start forfra** lukker de sider, programmet har åbnet, og henter det sidst gemte igen.

Hjemmesider åbner i Edge (eller Chrome, hvis det er standard) i deres eget vindue uden faner, adresselinje og favoritter. Er siden allerede åben, hentes den frem.

## Ikoner

Programmer og mapper viser Windows' egne ikoner. Feltet, der hedder **Internet**, viser browserens ikon, og **Mail** åbner det Outlook, der er på computeren (Gmail i browseren, hvis Outlook ikke er installeret). Andre hjemmesider henter deres eget logo. Findes der ikke et, vises det første bogstav.

Et andet ikon vælges med **Ret** og **Vælg ikon**. Man kan også lægge en fil med feltets navn, for eksempel `internet.png` eller `mail.png`, i mappen `ikoner` ved siden af programmet. Ligger mappen i repoet, følger ikonerne med ved "Hent ny version".

## Tilpas

- **Ctrl+Shift+T** åbner Tilpas. Tilføj, ret, fjern eller træk felterne rundt. Filer og genveje kan også trækkes ind.
- **Gem og lås** gemmer. **Fortryd alt** går tilbage til det sidst gemte.
- **Tilføj** og **Favoritter samlet i ét felt** lægger op til 20 genveje sammen. Et klik på feltet folder dem ud i bunden under billedet, to rækker med ti. Er der højst fire, vises de store midt på skærmen. **Ny hjemmeside** lægger en side direkte i feltet, og **Fjern** deler feltet op igen.
- **Baggrund** vælger et eller flere billeder. Er der flere, begyndes der altid med det første efter filnavn, og derefter skiftes der, hver gang klokken er hel. Felterne står i bunden, når der er et billede. Private billeder skal ikke i repoet, hvis det er offentligt.
- **Hent en kopi** viser tidligere udgaver. Der gemmes en kopi, hver gang genvejene er ændret (de 30 nyeste).
- **Ctrl+Shift+Q** lukker programmet.

## Ny version

Tryk på **Hent ny version** i Tilpas, eller dobbeltklik på `Opdater.bat`. Den henter `main` fra dette repo og bygger programmet igen. Det kræver, at repoet er offentligt.

## Data

Genveje og indstillinger ligger i `%AppData%\EasyDesktop` og bliver ikke rørt af en opdatering. Er listen væk eller ødelagt, bruges den nyeste hele kopi af sig selv.

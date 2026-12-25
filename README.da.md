# EasyDesktop

*[English](README.md)*

En rolig startside til Windows 11, der fylder hele skærmen og har få, store genveje. Du bestemmer, hvad der er på skærmen, og sådan bliver det: til daglig er alle felter låst, så intet bliver flyttet eller slettet ved et uheld.

![EasyDesktop til daglig](billeder/daily.png)

| Favoritter åbnet | Stedets navn og læs mere | Tilpas |
|---|---|---|
| ![Favoritter åbnet](billeder/favourites.png) | ![Stedets navn og læs mere](billeder/places.png) | ![Tilpas](billeder/editing.png) |

*Baggrund, ikoner og overskrifter er eksempler, lavet til billederne.*

- **Store felter** til programmer, hjemmesider, mapper og filer, med deres rigtige ikoner
- **Låst til daglig**, og Alt+F4 lukker ikke programmet
- **Hjemmesider åbner uden faner, adresselinje og favoritlinje**, i Edge eller Chrome
- **Start forfra** lukker de sider, programmet har åbnet, og henter det sidst gemte
- **Automatiske kopier** af genvejene (de 30 nyeste)
- **Favoritter** samlet i ét felt, op til 16
- **Nyheder og sport:** et bredt felt med de tre nyeste overskrifter fra en side med RSS. Et klik viser flere overskrifter med stor skrift
- **Egne baggrundsbilleder**, der skifter på hel time
- **Billederne, som Windows bruger:** steder fra hele verden fra Windows-spotlight, med stedets navn og et link til at læse mere
- **En hel mappe med billeder**, vist som en collage med 10 ad gangen
- **Windows-opdateringer:** knappen Sluk hedder **Opdater og sluk**, når Windows har en opdatering klar
- **Sprog:** dansk, engelsk og tysk

## Første gang

1. Vælg **Code → Download ZIP** her på siden. Højreklik på zip-filen, vælg **Egenskaber**, og fjern blokeringen, hvis den vises.
2. Pak den ud i en fast mappe, for eksempel `C:\EasyDesktop`.
3. Dobbeltklik på `Byg.bat`. Den bruger den C#-compiler, der følger med Windows, så der skal ikke installeres andet. Den laver også en genvej på skrivebordet.

Første gang åbner programmet i Tilpas. Sæt felterne op, og tryk på **Gem og lås**.

Eller hent det færdige program under [Releases](https://github.com/kennethhandersen/easydesktop/releases). Det er ikke signeret endnu, så Windows kan advare om det, og Smart App Control kan stoppe det.

## Taster

| Tast | Hvad den gør |
|---|---|
| Ctrl+Shift+T | Åbner Tilpas |
| Ctrl+Shift+Q | Lukker programmet |
| Esc | Lukker et åbent favoritfelt |

Knappen **?** i Tilpas viser hjælp og version.

## Godt at vide

- **Favoritter:** Vælg **Tilføj → Favoritter samlet i ét felt**. Et klik viser dem store midt på skærmen, op til 4 x 4. Man kan lave flere, for eksempel Nyheder, Sport og Bank.
- **Ikoner:** Feltet, der hedder **Internet**, viser browserens ikon, og mailfeltet åbner det Outlook, der er installeret (Gmail, hvis der ikke er et). Andre hjemmesider henter deres logo fra siden selv. Et andet ikon vælges med **Ret → Vælg ikon**, eller ved at lægge for eksempel `internet.png` i en mappe, der hedder `ikoner`, ved siden af programmet.
- **Baggrund fra en mappe:** Vælg **Baggrund → Vælg en mappe med billeder**. Programmet laver en collage af 10 billeder ad gangen, også fra undermapper, og tager de næste 10 hvert kvarter, eller når der trykkes på **Næste billeder** øverst. Billederne er blandet, men alle kommer med, før de første kommer igen. Billederne bliver i mappen og er derfor ikke med i en backup.
- **Steder fra hele verden:** Billederne fra Windows-spotlight med navnet på stedet. Et klik åbner en side, hvor man kan læse mere. De hentes fra Microsoft, skifter hvert kvarter og vises også uden net.
- **Baggrund:** Er der flere billeder, begyndes der altid med det første efter filnavn. Med et billede bagved står felterne i bunden.
- **Opdateringer:** Programmet ser efter en ny version her på GitHub kort efter start og hver sjette time. Er der en, bliver knappen til den fremhævet i Tilpas, så den daglige brug ikke forstyrres. Den hentes først, når man selv trykker på **Hent version** i Tilpas eller kører `Opdater.bat`. Genvejene bliver ikke rørt.
- **Pinkode:** Vælg **Pinkode** i Tilpas og derefter **Gem og lås**. Så spørger Ctrl+Shift+T og Ctrl+Shift+Q om koden. **Sluk** virker altid uden. Er den glemt, så slet `pin.txt` i `%AppData%\EasyDesktop`, og start programmet igen. Den holder nysgerrige fingre ude, men er ikke rigtig sikkerhed.
- **Backup:** Knappen i Tilpas gemmer det hele i én zip-fil, som også kan hentes på en anden pc. Den kan også gå tilbage til en tidligere udgave eller åbne mappen med filerne.
- **Dine data** ligger i `%AppData%\EasyDesktop` og sendes ingen steder hen.

## Privatliv

Der indsamles intet om dig eller din brug. Programmet går kun på nettet efter:

- logoer til de hjemmesider, du tilføjer, fra siderne selv
- overskrifter fra de nyhedskilder, du vælger
- steder fra hele verden, fra Microsoft, hvis du vælger den baggrund
- versionsnummeret her på GitHub for at se, om der er en ny version

De kan, som alle hjemmesider, se din IP-adresse. Webudgaven henter logoer, overskrifter og listen over steder gennem sin egen server.

## Webudgaven

I mappen `web` ligger en udgave, der kører i browseren. Den passer til pc'er, hvor Smart App Control stopper ukendte programmer, og til iPhone, iPad og Android. Den læser de samme backup-filer.

**Læg den på nettet (gratis med Cloudflare Pages):** Workers & Pages → Create → Pages → Connect to Git → vælg repoet. Root directory: `web`. Build command: tom. Build output directory: `public`.

- **På en pc:** Åbn siden i Edge → menuen → Apps → Installér dette websted som en app. Sig ja til at starte den automatisk ved login.
- **På iPhone og iPad:** Åbn siden i Safari → Del → Føj til hjemmeskærm.
- **Tilpas:** Hold uret nede i tre sekunder.
- Den kan ikke åbne Windows-programmer, lukke de sider, den har åbnet, eller slukke pc'en. Mailfeltet åbner Gmail.
- Genveje og billeder gemmes kun i browseren på den enkelte enhed. Tag en backup, før browserdata slettes.

## Licens

[MIT](LICENSE)

## Oversæt den

Oversættelserne er almindelige tekstfiler i mappen `sprog`. Kopier `en.txt` til for eksempel `sv.txt`, og oversæt teksten til højre for `=>`. Den første linje, `Dansk`, er sprogets navn.

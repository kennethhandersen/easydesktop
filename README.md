# EasyDesktop

A calm full-screen start page for Windows 11 with a few big shortcuts. You decide what is on the screen, and it stays that way: every tile is locked in daily use, so nothing is moved or deleted by accident.

![EasyDesktop in daily use](images/daily.png)

| Favourites opened | Name of the place and read more | Editing view |
|---|---|---|
| ![Favourites opened](images/favourites.png) | ![Name of the place and read more](images/places.png) | ![Editing view](images/editing.png) |

*The background, icons and headlines are examples made for these pictures.*

- **Big tiles** for programs, websites, folders and files, with their real icons
- **Locked by default**, and Alt+F4 does not close it
- **Websites open without tabs, address bar or bookmarks bar**, in Edge or Chrome
- **Start over** closes the pages it opened and brings back what was last saved
- **Automatic copies** of your shortcuts (the 30 newest)
- **Favourites** collected in one tile, up to 16
- **News and sport:** a wide tile with the three newest headlines from any site with RSS. A click shows more headlines in large type
- **Your own background pictures**, changing on the hour
- **The pictures Windows uses:** the places around the world from Windows spotlight, with the name of the place and a link to read more
- **A whole folder of pictures**, shown as a collage of 10 at a time
- **Windows updates:** the button for turning off says **Update and turn off** when Windows has an update ready
- **Languages:** English, Danish and German

## Install

1. Choose **Code → Download ZIP** on this page. Right-click the ZIP file, choose **Properties**, and tick **Unblock** if it is shown.
2. Unpack it to a permanent folder, for example `C:\EasyDesktop`.
3. Double-click `Build.bat`. It uses the C# compiler that comes with Windows, so nothing else is needed. It also puts a shortcut on the desktop.

The first time, the program opens in the editing view. Set up the tiles and choose **Save and lock**.

Or download the finished program from [Releases](https://github.com/kennethhandersen/easydesktop/releases). It is not signed yet, so Windows may warn about it, and Smart App Control may stop it.

## Keys

| Key | What it does |
|---|---|
| Ctrl+Shift+T | Opens the editing view |
| Ctrl+Shift+Q | Closes the program |
| Esc | Closes an open favourites tile |

The **?** button in the editing view shows help and the version.

## Good to know

- **Favourites:** Choose **Add → Favourites together in one tile**. A click shows them large in the middle of the screen, up to 4 x 4. You can make several, for example News, Sport and Bank.
- **Icons:** The tile named **Internet** shows the browser's icon, and the mail tile opens the installed Outlook (Gmail if there is none). Other websites fetch their own logo from the site. You can choose another icon with **Edit → Choose icon**, or put for example `internet.png` in a folder called `icons` next to the program.
- **Background from a folder:** Choose **Background → Choose a folder of pictures**. The program makes a collage of 10 pictures at a time, subfolders included, and takes the next 10 every 15 minutes, or when you press **Next pictures** at the top. The pictures are shuffled, but all are shown before the first ones return. The pictures stay in the folder, so they are not part of a backup.
- **Places around the world:** The Windows spotlight pictures with the name of the place. A click opens a page where you can read more. They are fetched from Microsoft, change every 15 minutes and are also shown without a connection.
- **Background:** With several pictures, the program always begins with the first by file name.
- **Updates:** The program looks for a new version here on GitHub shortly after start and every six hours. If there is one, the button for it is highlighted in the editing view, so daily use is never disturbed. You install it yourself with **Get version** in the editing view, or by running `Update.bat`. Your shortcuts are not touched.
- **PIN:** Choose **PIN** in the editing view, and then **Save and lock**. After that, Ctrl+Shift+T and Ctrl+Shift+Q ask for the PIN. **Turn off** always works without it. If you forget it, delete `pin.txt` in `%AppData%\EasyDesktop` and start the program again. It keeps curious fingers out, but is not real security.
- **Backup:** The button in the editing view saves everything in one ZIP file, which can also be restored on another PC. It can also bring back an earlier version or open the folder with the files.
- **Your data** is in `%AppData%\EasyDesktop` and is not sent anywhere.

## Privacy

Nothing about you or your use is collected. The program goes online only for:

- the logos of the websites you add, fetched from the sites themselves
- headlines, from the feeds you choose
- places around the world, from Microsoft, if you choose that background
- the version number here on GitHub, to see if there is a new version

As with any website, they can see your IP address. The web version fetches logos, headlines and the list of places through its own server.

## Code signing policy

The releases are not signed yet. The plan is free code signing provided by [SignPath.io](https://signpath.io), certificate by [SignPath Foundation](https://signpath.org).

- Author, reviewer and approver: [kennethhandersen](https://github.com/kennethhandersen)
- Releases are built from this repo by [GitHub Actions](https://github.com/kennethhandersen/easydesktop/actions), and each release is approved by hand before it is signed.
- What the program sends and fetches is described under [Privacy](#privacy).

## Uninstall

1. In the editing view, set **Start with Windows** to **No** and choose **Close program**.
2. Delete the program's folder and the shortcut on the desktop.
3. To remove your shortcuts and settings too, delete `%AppData%\EasyDesktop`.

## Web version

The folder `web` holds a version that runs in the browser. It suits PCs where Smart App Control stops unknown programs, and iPhone, iPad and Android. It reads the same backup files.

**Put it online (free with Cloudflare Pages):** Workers & Pages → Create → Pages → Connect to Git → choose the repo. Root directory: `web`. Build command: empty. Build output directory: `public`.

- **On a PC:** Open the page in Edge → menu → Apps → Install this site as an app. Say yes to starting it at sign-in.
- **On iPhone and iPad:** Open the page in Safari → Share → Add to Home Screen.
- **Editing view:** Press and hold the clock for three seconds.
- It cannot open Windows programs, close the pages it has opened or turn off the PC. The mail tile opens Gmail.
- Shortcuts and pictures are kept only in the browser on each device. Take a backup before clearing browser data.

## Licence

[MIT](LICENSE)

## Translate it

The translations are plain text files in the folder `languages`. Copy `de.txt` to for example `sv.txt` and translate the text to the right of `=>`. The first line, `English`, is the name of the language.

Made by Kenneth Andersen in Denmark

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
- **Your own layout:** move the blocks around, show a shortcut as a big picture or a small button, and let the background fill the whole screen
- **Favourites** collected in one tile, up to 16
- **News and sport:** a wide tile with the three newest headlines from any site with RSS. A click shows more headlines in large type
- **Your own background pictures**, changing on the hour
- **The pictures Windows uses:** the places around the world from Windows spotlight, with the name of the place and a link to read more
- **A whole folder of pictures**, shown as a collage of 10 at a time
- **Windows updates:** the button for turning off says **Update and turn off the computer** when Windows has an update ready, and asks Windows to install it
- **Languages:** English, Danish and German

## Install

1. Download the ZIP file from the [newest release](https://github.com/kennethhandersen/easydesktop/releases/latest). Right-click it, choose **Properties**, and tick **Unblock** if it is shown.
2. Unpack it to a permanent folder, for example `C:\EasyDesktop`. Keep the `languages` folder next to the program.
3. Start `EasyDesktop.exe`. The first time, it puts a shortcut on the desktop and opens in the editing view. Set up the tiles and choose **Save and lock**. Ctrl+Shift+T opens the editing view again, and Ctrl+Shift+Q closes the program. The program says so too, the first time.

The program is not signed yet, so Windows may warn about it, and Smart App Control may stop it.

## Your own layout

![A layout with small shortcuts and picture tiles](images/layout.png)

Everything is set in the editing view (Ctrl+Shift+T) and saved with **Save and lock**.

- **Top bar: No** lets the background fill the screen. Then you can also place everything freely, and **Clock and buttons** chooses if you want the clock and date, **Start over**, **Restart** and **Turn off**. The last two always ask first. The clock is moved like the other blocks.
- **Move:** Drag the button on a block to place the whole block. It falls into place near the edges, the middle and the other blocks. **Columns** next to it decides how many there are in each row.
- **Drag an icon** to a place of its own anywhere on the screen, or to the list to make it small. Drag it back to the tiles to make it large again. A tile with favourites can be moved the same way.
- **Add** is in the menu at the top. A block with nothing in it disappears by itself, and comes back when something new is added.
- **Several columns:** Choose **Add → Favourites together in one tile**, and then **A column that is always open**. The column is moved as one, and you can drop more shortcuts in it.
- **Look:** Light or dark, your own colour for markings and buttons, and if wide icons, for example of games, fill their tiles.
- **Edit → Show as:** Choose if a shortcut is a tile with an icon, a tile filled by a picture (**Choose picture**), or a small shortcut in the list.
- **Menu to the bottom** moves the menu if it covers something. It hides while you drag.
- **Standard layout** puts everything back.

On a PC with another screen size, the whole layout is made smaller or larger, so it looks the same.

## Keys

| Key | What it does |
|---|---|
| Ctrl+Shift+T | Opens the editing view |
| Ctrl+Shift+Q | Closes the program |
| Esc | Closes an open favourites tile |
| Arrow keys and Enter | Choose and open a tile |

The **?** button in the editing view shows help and the version.

## Good to know

- **Favourites:** Choose **Add → Favourites together in one tile**. A click shows them large in the middle of the screen, up to 4 x 4. You can make several, for example News, Sport and Bank.
- **Icons:** The tile named **Internet** shows the browser's icon, and the mail tile opens the installed Outlook (Gmail if there is none). Other websites fetch their own logo from the site. You can choose another icon with **Edit → Choose icon**, or put for example `internet.png` in a folder called `icons` next to the program.
- **Slow programs:** The tile says **Opening…** until something has come in front, so an extra click does not start the program twice. If Outlook is already open, its window comes forward.
- **Windows updates:** Some updates, for example of drivers, may still need **Restart now** in Windows Update. `update-log.txt` in `%AppData%\EasyDesktop` says how the last attempt went.
- **Background from a folder:** Choose **Background → Choose a folder of pictures**. The program makes a collage of 10 pictures at a time, subfolders included, and takes the next 10 every 15 minutes, or when you press **Next pictures** at the top. The pictures are shuffled, but all are shown before the first ones return. The pictures stay in the folder, so they are not part of a backup.
- **Places around the world:** The Windows spotlight pictures with the name of the place. A click opens the Wikipedia article about it, in your language if there is one. They are fetched from Microsoft, change every 15 minutes and are also shown without a connection.
- **Switch background:** Choose **Background → Button to switch between them** to get a button in daily use that switches between your own pictures and the places around the world. **Start over** brings back the one you saved.
- **Background:** With several pictures, the program always begins with the first by file name.
- **Updates:** The program looks for a new version here on GitHub shortly after start and every six hours. If there is one, the button for it is highlighted in the editing view, so daily use is never disturbed. You install it yourself with **Get version** in the editing view. The program then downloads the finished release from GitHub. If Windows will not start the new version, the old one stays. Your shortcuts are not touched.
- **PIN:** Choose **PIN** in the editing view, and then **Save and lock**. After that, Ctrl+Shift+T and Ctrl+Shift+Q ask for the PIN. **Turn off the computer** always works without it. If you forget it, delete `pin.txt` in `%AppData%\EasyDesktop` and start the program again. It keeps curious fingers out, but is not real security.
- **More than one screen:** With several screens connected, **Screens** in the editing view chooses which one the program is on, and if the others should be black. Other programs can still be used on them. If the chosen screen is not connected, the main screen is used.
- **Backup:** The button in the editing view saves everything in one ZIP file, which can also be restored on another PC. It can also bring back an earlier version or open the folder with the files.
- **Your data** is in `%AppData%\EasyDesktop` and is not sent anywhere. Before 1.20 the files there had Danish names. They are renamed by themselves, and older backups can still be used, but versions before 1.20 cannot read the new names.

## Several PCs with the same setup

A club, a school or a library can keep the shortcuts in one folder on a server, so a change is made only once.

1. **On the first PC:** Start EasyDesktop and choose **Set up for several PCs (server)**. Type the folder, for example `\\server\share\easydesktop`. A short guide helps with the look, the background and a PIN. Add the shortcuts and choose **Save and lock**, which saves to the server.
2. **On the other PCs:** Start EasyDesktop, choose **Connect to a shared folder (client)** and type the same folder.

On a PC that is already in use, both are under **Shared folder** in the editing view. **Set up for several PCs (server)** then copies what the PC has saved to the folder. The choice belongs to the Windows user.

- The bottom right corner says if the PC is a **server**, a **client** or **standalone**. Only a client has no gear for the editing view, but Ctrl+Shift+T still works there, so choose a PIN. **Shared folder** can change what the PC is.
- The other PCs show a change by themselves within a minute, but never while somebody is editing or has a window from the program open.
- Let ordinary users only read the folder, so only you can change it. A PIN helps too.
- Every PC keeps a copy, which is used if the server cannot be reached. Nothing can be changed meanwhile. The PC uses the server again by itself when it is back.
- The folder can also be given when the program is started, for example from a script: `EasyDesktop.exe --folder "\\server\share\easydesktop"`. In the edition with the ZIP file, it then belongs to that shortcut and is not remembered.

To update a PC from a script or a scheduled task, for example while the disk is unlocked for maintenance:

```
EasyDesktop.exe --autoupdate
```

It installs the newest version and closes again, also when nobody is signed in. It needs permission to write in the program's folder. If EasyDesktop is open, it carries on, and the new version is used from the next start. The exit code is 0 when it went well or there was nothing new, and 1 if it failed and the old version was kept. `autoupdate-log.txt` next to the program says what happened. In PowerShell:

```powershell
$p = Start-Process "C:\EasyDesktop\EasyDesktop.exe" "--autoupdate" -Wait -PassThru
$p.ExitCode
```

**A waiting screen at start.** Start the program with `--wait` to cover the screen until a start-up script is done, for example while games are being updated. The script writes to `%TEMP%\club-status.txt` for the same user:

- `40|Updating games` moves the bar to 40 % and shows the text. Only the last line in the file counts.
- `done` removes the screen. Ctrl+Shift+Q does too, with the PIN if there is one.

Let the script write a line at once when it starts, and always `done` at the end, also when something fails. The screen stays until then.

**Ask before a tile opens.** In the editing view, choose **Edit** on a tile and then **Ask before it opens**. The tile then shows a question with two buttons: the first opens the tile as usual, the second runs a script or program with the target of the tile as its parameter. It is saved in `settings.txt`:

```
ask.My game=Which account?|Shared account|My own account|own-account.ps1
```

A file name without a path is looked up next to `settings.txt`, so the script can be in the shared folder. Everybody who can write there can change what the PCs run, so let the others only read it.

Before 1.20 some files in the folder had Danish names. The first PC that saves with a newer version renames them, so update all the PCs first.

## Add-ons

You can build on EasyDesktop without changing it. An add-on is a `.dll` file in a folder called `addons` next to the program. Without one, the program runs as usual, and updates do not touch the folder.

**To add one:** Open the editing view with Ctrl+Shift+T, choose **Add-ons → Add from a file**, or drag the file into the window. It is removed in the same place.

**To make your own:** Choose **Add-ons → Save a template for your own**. You get a small working example, and the first lines in it say how to build it.

**To share one:** Put it in your own repo on GitHub with the topic `easydesktop-addon`, so others can find it in the [list of add-ons](https://github.com/topics/easydesktop-addon). Nobody checks what is in that list, so look at the code before you use one. You can also just send the `.dll` file, or make a package: a `.zip` with the `.dll` in a folder called `addons`. If you put the files from a backup in the same `.zip`, your shortcuts, icons and background come with it.

An add-on can react when a tile is clicked, ask a question, show its own windows and have its own settings in `settings.txt`. The template is [HelloAddon.cs](examples/HelloAddon.cs) with [HelloAddon.csproj](examples/HelloAddon.csproj). It is built with the free .NET 11 SDK and `EasyDesktop.dll` from [Releases](https://github.com/kennethhandersen/easydesktop/releases). Add-ons built for version 1.16 to 1.23 can still be used.

An add-on is a program and can do everything you can do on the PC. Use only add-ons from someone you trust.

## Privacy

Nothing about you or your use is collected. The program goes online only for:

- the logos of the websites you add, fetched from the sites themselves
- headlines, from the feeds you choose
- places around the world, from Microsoft, if you choose that background or the button to switch to it
- the article about a place, from Wikipedia, when you click the name of the place
- the version number here on GitHub, to see if there is a new version

As with any website, they can see your IP address. The web version fetches logos, headlines the list of places and the article about a place through its own server.

## Is it safe?

The program is **not code signed yet**, so Windows cannot show who made it and may warn about it. We are looking for a way to get it signed. Free signing for open source requires a project that is better known, so a star, a review or a mention helps.

Until then, you can check it yourself:

- All the source code is in this repo, and the finished program is built from it by [GitHub Actions](https://github.com/kennethhandersen/easydesktop/actions), not on a private PC.
- Download it only from [Releases](https://github.com/kennethhandersen/easydesktop/releases) here. GitHub shows the SHA-256 checksum of the file there.
- You can upload the file to [VirusTotal](https://www.virustotal.com), which checks it with many antivirus programs.
- What the program sends and fetches is described under [Privacy](#privacy).

Do not turn off your antivirus or Smart App Control just to run it. If Windows stops it, use the [web version](#web-version) or wait for a signed release.

## Uninstall

1. In the editing view, set **Start with Windows** to **No** and choose **Close program**.
2. Delete the program's folder and the shortcut on the desktop.
3. To remove your shortcuts and settings too, delete `%AppData%\EasyDesktop`.

## Web version

The folder `web` holds a version that runs in the browser. It suits PCs where Smart App Control stops unknown programs, and iPhone, iPad and Android. It reads the same backup files.

**Get your own, free with Cloudflare:**

[![Deploy to Cloudflare](https://deploy.workers.cloudflare.com/button)](https://deploy.workers.cloudflare.com/?url=https://github.com/kennethhandersen/easydesktop/tree/main/web)

Press the button, sign in to Cloudflare and GitHub, and follow the steps. You get your own copy with your own address. It does not follow new versions here by itself.

To follow new versions, fork this repo instead. In Cloudflare, create a Worker from the fork and set the root directory to `web`. Then press **Sync fork** on GitHub when there is something new. Cloudflare Pages also works: root directory `web`, no build command, output directory `public`.

- **On a PC:** Open the page in Edge → menu → Apps → Install this site as an app. Say yes to starting it at sign-in.
- **On iPhone and iPad:** Open the page in Safari → Share → Add to Home Screen.
- **Editing view:** Press and hold the clock for three seconds.
- It cannot open Windows programs, close the pages it has opened or turn off the PC. The mail tile opens Gmail.
- Shortcuts and pictures are kept only in the browser on each device. Take a backup before clearing browser data.

## What is new

See [CHANGELOG.md](CHANGELOG.md).

## Licence

[MIT](LICENSE)

## Translate it

The translations are plain text files in the folder `languages`. Copy `de.txt` to for example `sv.txt` and translate the text to the right of `=>`. The first line, `English`, is the name of the language.

Made by Kenneth Andersen in Denmark

# What is new

The newest version is first. The text for each version is also shown under [Releases](https://github.com/kennethhandersen/easydesktop/releases).

## 2.0.0

- **Several PCs with the same setup:** a guide puts the setup in a folder on a server, and the other PCs only choose the folder. They show changes by themselves and keep a copy for when the server cannot be reached.
- **Shared PCs:** a tile can ask a question before it opens, with a second button that runs a script. `--wait` shows a waiting screen until a start-up script is done.
- **Programs that are already open**, such as Discord, come forward instead of starting again. At the bottom right you can see the user and the PC, with a gear for the editing view.
- EasyDesktop now runs on .NET 11, which is packed into the program (about 50 MB). It needs a 64-bit Windows 10 or 11. Your shortcuts, settings and PIN still work.
- **Add-ons are no longer supported.** Files in the folder `addons` are not used any more.

## 1.23.0

- Ready for Microsoft Store: the same program can now be packed for the Store, which signs it and looks after updates.
- The ordinary edition here works exactly as before.
- There is now a [privacy policy](https://github.com/kennethhandersen/easydesktop/blob/main/PRIVACY.md).

## 1.22.0

- **Update from a script:** `EasyDesktop.exe --autoupdate` installs the newest version and closes again, without opening the start page. Made for clubs and schools with many PCs.
- It gives exit code 0 when it went well and writes what happened in `autoupdate-log.txt` next to the program.

## 1.21.0

- **Switch background in daily use:** a new button switches between your own pictures and the places around the world. Turn it on under **Background** in the editing view.
- **Read about the place you see:** a click on the name of the place now opens the Wikipedia article about it, in your language if there is one, otherwise in English.

## 1.20.5

- The last file with a Danish name, the list of places around the world, is now called `places.txt`. It is renamed by itself.
- The guide has new pictures and explains slow programs and Windows updates better.
- Every release now says what is new.

## 1.20.4

- Tells Windows Update before turning off or restarting with an update. Some updates may still need **Restart now** in Windows Update.
- If the update cannot be started, the program says so and asks if you want to continue without it.

## 1.17 to 1.20

- **Your own layout:** move the blocks, place each icon freely, use big pictures or small shortcuts, make open columns, and hide the top bar.
- **Several screens:** choose which one the program is on, and make the others black.
- **Look:** choose your own colour for markings and buttons.
- **Add-ons:** save a template and build your own.
- **Web version:** put your own copy on Cloudflare with one button.
- Outlook and other slow programs are not opened twice.
- New icon, and a shortcut on the desktop the first time the program runs.
- **Before you update to 1.20:** the files with your shortcuts and settings got English names. They are renamed by themselves, but versions before 1.20 cannot read them. With a shared folder, update all the PCs before you save.

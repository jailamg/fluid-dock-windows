<img src="docs/icon.png" width="96" alt="">

# Fluid Dock

A dock for Windows, like the one on a Mac, with the liquid look of [Dynamic Island for Windows](https://github.com/jailamg/dynamic-island-windows).
(It has nothing to do with Docker, the container software. Only the project folder is called `docker`.)

![The dock with the icons growing under the mouse](docs/hover.png)

## Download

Get `FluidDock.exe` from the [latest release](https://github.com/jailamg/fluid-dock-windows/releases/latest), put it in a folder of your own, and double-click it.
It needs 64-bit Windows 10 (version 2004 or later) or Windows 11, and nothing else. Windows may warn that the app is not signed: choose *More info*, then *Run anyway*, if you downloaded it from there.
To close it, right-click the line between the icons and choose *Exit*.

## What it does

- **Icons grow under the mouse**, the edge of the bar moves like water, and an app hops while it starts.
- **Starts with apps that are on the PC**: File Explorer, your browser, Store, Notepad, Calculator, Terminal, Settings, plus Downloads and the Recycle Bin.
- **Add apps**: open *All apps* (the first icon) and press **+**, drag an app from there, or drop a program, shortcut, file or folder on the dock.
- **Change the order** by dragging. **Remove** by dragging an icon away from the dock, or with a right click.
- **See the windows of an app** by holding the mouse on its icon: live pictures, a click to go there, and an X to close one.
- **Folders open above the dock**, newest files first. Open them there, or drag them to another app. Shift+click opens File Explorer.
- **Groups**: hold an app over another one until it says *Make a group*. Click the group to open its apps, to rename it or to take one out.
- **Profiles**: a dock for work and one for home, changed with one click on the round button. Add them in Settings.
- **Numbers** on the icons: how many notifications an app has waiting. What they say is never read.
- **Open apps** have a dot under them. Others that are open appear after the line; *Keep in Dock* in the right-click menu makes them stay.
- **Click** opens an app or brings it to the front. Click again to put it away, or to go to its next window. Shift+click or middle click opens another one.
- **Drop files** on an app to open them with it, or on the Recycle Bin.
- **Gets out of the way** when a window needs the room; the edge of the screen calls it back. Hold the mouse at the middle of the same edge on another screen to move it there.
- **Lies on any edge**: bottom, top, left or right.
- **Themes for festivals**: Christmas, New Year, Chinese New Year, Hari Raya, Deepavali, Merdeka and Halloween come by themselves on their days, each with a character that walks on the dock. Rain can be chosen at any time. On **birthdays** you enter there is cake, a banner with the name, and balloons that burst under the mouse. The mouse goes through all of it.
- **Settings**: position, theme, icon size, zoom, when it shows, colour, shape, finish, hiding the Windows taskbar, and starting with Windows.
- **Updates itself**: looks for a new version once a day, says so once, and installs it only when you click. Nothing about you or your PC is sent.

![Christmas and Chinese New Year](docs/themes.png)

Snow piles up on the edge and melts under the mouse. The character greets the mouse, is lifted by icons that grow, and jumps when an app starts nearby.
While a theme shows it uses about 10 to 15% of one processor core; without one, next to nothing. With Windows' *Animation effects* off it is a still picture.
The dates of Deepavali are built in until 2035; Hari Raya can differ by a day from the announced one, which the theme covers.

## Not in this version

Windows are not minimised into it, and Windows gives no list of the real badge numbers of apps:
the dock counts notifications that came since the app was last in front, and reads a "(3)" at the start of a window title. Files cannot be dropped on Store apps.

## Build

Needs the .NET 10 SDK. `publish.ps1` makes one exe, `dist\FluidDock.exe`, that runs without installing anything.
Settings are in `%APPDATA%\FluidDock`.

Updates are signed with a key that is only on the maker's PC and in its backup, never in this repository or on GitHub; `tools\signing-key.ps1` makes, copies and restores it.
`tools\release.ps1 -Notes "What is new"` publishes the version in `FluidDock.csproj` to the [releases](https://github.com/jailamg/fluid-dock-windows/releases) of this repository, where the app looks for updates. `-Try` does everything but publish.

`tests/DockCheck` checks the app: `logic`, `apps`, `files`, `folders`, `pictures <folder>`, `themes <folder>`, `figures <folder>` and `windows <folder>` run quietly.

`film <file.mp4>` and `film-tall <file.mp4>` make the introduction film, 1920x1080 and 1080x1920, about four minutes each.
`update <older exe> <newer exe> <folder> [race]` goes through a whole update from a small server on this PC, with two Debug builds, and `github` does it from the real releases.
`cover`, `taskbar`, `theme`, `sides`, `menu`, `features` and `live` start the real app; the last four use the mouse for up to a minute, once nobody has used the PC for a while.

## Licence

GNU General Public License version 3, see [LICENSE](LICENSE).

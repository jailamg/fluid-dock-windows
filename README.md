<img src="docs/icon.png" width="96" alt="">

# Fluid Dock

A dock for Windows, like the one on a Mac, with the liquid look of [Dynamic Island for Windows](https://github.com/jailamg/dynamic-island-windows).
(It has nothing to do with Docker, the container software. Only the project folder is called `docker`.)

![The dock with the icons growing under the mouse](docs/hover.png)

## What it does

- **Icons grow under the mouse**, the edge of the bar moves like water, and an app hops while it starts.
- **Starts with apps that are on the PC**: File Explorer, your browser, Store, Notepad, Calculator, Terminal, Settings, plus Downloads and the Recycle Bin.
- **Add apps**: open *All apps* (the first icon) and press **+**, drag an app from there, or drop a program, shortcut, file or folder on the dock.
- **Change the order** by dragging. **Remove** by dragging an icon away from the dock, or with a right click.
- **Open apps** have a dot under them. Others that are open appear after the line; *Keep in Dock* in the right-click menu makes them stay.
- **Click** opens an app or brings it to the front. Click again to put it away, or to go to its next window. Shift+click or middle click opens another one.
- **Drop files** on an app to open them with it, or on the Recycle Bin.
- **Gets out of the way** when a window needs the room; the edge of the screen calls it back. Hold the mouse at the middle of the same edge on another screen to move it there.
- **Lies on any edge**: bottom, top, left or right.
- **Settings**: position, icon size, zoom, when it shows, colour, shape, finish, hiding the Windows taskbar, and starting with Windows.

## Not in this version

Windows are not minimised into it, folders open in File Explorer instead of fanning out,
and there are no badges with numbers. Files cannot be dropped on Store apps.

## Build

Needs the .NET 10 SDK. `publish.ps1` makes one exe, `dist\FluidDock.exe`, that runs without installing anything.
Settings are in `%APPDATA%\FluidDock`.

`tests/DockCheck` checks the app: `logic`, `apps`, `files`, `pictures <folder>` and `windows <folder>` run quietly.
`cover`, `taskbar` and `live` start the real app; `live` uses the mouse for about half a minute, once nobody has used the PC for a while.

## Licence

GNU General Public License version 3, see [LICENSE](LICENSE).

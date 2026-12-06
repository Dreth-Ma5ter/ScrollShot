# ScrollShot

A lightweight Windows scrolling screenshot capture and stitching tool built with pure **.NET Framework 4.8 WPF & Win32 P/Invoke** — zero external dependencies, single standalone `ScrollShot.exe` (~230 KB), works out of the box on Windows 10 & Windows 11.

![ScrollShot GTA 6 Theme](docs/screenshots/theme-gta6.png)

## Download

Grab the latest standalone executable from [**Releases**](https://github.com/Dreth-Ma5ter/ScrollShot/releases) (`ScrollShot.exe`), or run directly from [`dist/ScrollShot.exe`](dist/ScrollShot.exe). No `.NET Core` / `.NET 8/10` installation required.

## Features

- **Region & Window Scrolling Capture**: Drag any scrollable area (`Ctrl+Shift+S`) or click any window (`Ctrl+Shift+W`) to scroll from top to bottom and stitch seamlessly.
- **Seamless Interior Stitching**:
  - Automatically detects and preserves sticky headers & footers once.
  - Places internal stitch seams inside the clean overlap interior and ignores scrollbars, floating side-tabs, and 1px window border hairlines.
  - Waits for browser smooth-scroll animations to settle before capturing each frame.
  - Automatically stops when the bottom of the page is reached (or press `Esc` / click **Stop** in the floating capture-excluded HUD anytime).
- **Customizable Global Hotkeys**: Rebind Capture Region, Capture Window, and Stop & Stitch shortcuts from the built-in **Hotkeys** menu.
- **Built-in Preview & Export**: Inspect the stitched result (`Fit`, `100%`, `50%` zoom), auto-copy to clipboard, and auto-save as `PNG` or `JPG`.
- **6 Modern Themes**: Instant live theme switching between **GTA 6**, **GTA V**, **Fallout**, **RDR2**, **Dark**, and **Light**.

## Screenshots & Themes

| GTA 6 (Vice Neon) | GTA V (Los Santos) |
| :---: | :---: |
| ![GTA 6](docs/screenshots/theme-gta6.png) | ![GTA V](docs/screenshots/theme-gtav.png) |

| Fallout (Pip-OS) | RDR2 (Frontier) |
| :---: | :---: |
| ![Fallout](docs/screenshots/theme-fallout.png) | ![RDR2](docs/screenshots/theme-rdr2.png) |

| Dark (Obsidian) | Light (Daylight) |
| :---: | :---: |
| ![Dark](docs/screenshots/theme-dark.png) | ![Light](docs/screenshots/theme-light.png) |

### Customize Hotkeys Menu

![Customize Hotkeys](docs/screenshots/hotkeys-modal.png)

## Build from Source

```powershell
& "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\MSBuild.exe" ScrollShot.csproj /p:Configuration=Release /t:Rebuild
```

Output executable: `dist\ScrollShot.exe`

## Run Tests

```powershell
& "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\MSBuild.exe" ScrollShot.Tests\ScrollShot.Tests.csproj /p:Configuration=Release /t:Rebuild
& .\ScrollShot.Tests\bin\netfx\ScrollShot.Tests.exe
```

# ScrollShot

Lightweight Windows scrolling screenshot capture and stitching app built with pure .NET Framework 4.8 WPF & Win32 P/Invoke (zero external dependencies, single standalone `ScrollShot.exe`).

## Features
- **Region & Window Capture**: Drag any scrollable area (`Ctrl+Shift+S`) or click any window (`Ctrl+Shift+W`), plus customizable global hotkeys.
- **Smart Stitching**: Detects sticky headers/footers, ignores scrollbars and window border hairlines, waits for smooth-scrolling animations to settle, and places internal seams inside the clean overlap interior.
- **6 Built-in Themes**: `GTA 6`, `GTA V`, `Fallout`, `RDR2`, `Dark`, and `Light`.
- **Standalone EXE**: Prebuilt in `dist/ScrollShot.exe` (~229 KB), running natively on Windows 10 & Windows 11 with no extra runtime install.

## Build
```powershell
& "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\MSBuild.exe" ScrollShot.csproj /p:Configuration=Release /t:Rebuild
```

## Run Tests
```powershell
& "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\MSBuild.exe" ScrollShot.Tests\ScrollShot.Tests.csproj /p:Configuration=Release /t:Rebuild
& .\ScrollShot.Tests\bin\netfx\ScrollShot.Tests.exe
```

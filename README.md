# UpTrack

*Your trackpad, upgraded.*

Hold a key to turn your touchpad into a set of sliders, buttons and custom gestures. Release it to point normally.

[![UpTrack demo showing Left Alt, volume, brightness and drawing shapes to trigger custom actions](brag-output/UpTrack-demo.gif)](brag-output/UpTrack-demo.mp4)

[Watch with sound · 15 seconds](brag-output/UpTrack-demo.mp4) · Music by [Sascha Ende](https://ende.app/) ([CC BY 4.0](https://creativecommons.org/licenses/by/4.0/), excerpt with fade)

## Get started

1. Download **UpTrack.exe** from [Releases](https://github.com/TanishAgrawal/UpTrack/releases/latest), keep it in a permanent folder and run it. No installer is needed.
2. Choose **Start tour**. Choose your hold key, then hold it before touching the pad. The demo uses **Left Alt**. In practice, check that the dot follows your finger.
3. Select **Enable**. Slide up or down on the right for volume or on the left for brightness. For buttons and shapes, lift your finger to confirm or release the key first to cancel.
4. Click a control to edit it, or drag a new one onto the layout. Use **Ctrl+Z** to undo layout changes.

**Minimize to tray** keeps gestures running. Click the tray icon to reopen settings. Closing the window quits UpTrack.

Turn on **Settings → Start with Windows** to launch in the tray at sign-in. If you move the executable, enable the option again from its new location. Settings and trained gestures stay in `%LOCALAPPDATA%\UpTrack\settings.json`.

## Requirements

- Windows 11 x64 (Intel or AMD), .NET Framework 4.8 or 4.8.1 with WPF.
- A Windows Precision Touchpad reporting absolute X/Y, contact count, tip and confidence through Raw Input (HID page 0x0D, usage 0x05).
- Brightness requires WMI display support. Seeking requires a compatible media player. Pointer blocking can briefly affect an external mouse.

## Build

Quit UpTrack, then run these commands from the project folder in PowerShell.

```powershell
.\build.ps1 -Test
.\build.ps1
```

The executable is written to `bin\UpTrack.exe`.

Inspired by **ZincWolf Trackpad** for macOS.

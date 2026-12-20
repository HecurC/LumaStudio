# Luma Studio

[Русская инструкция](README.ru.md) · [Windows 4.0.0](https://github.com/HecurC/LumaStudio/releases/tag/studio-4.2) · [Controller compatibility](docs/ble.md) · [Contributing](CONTRIBUTING.md) · [MIT](LICENSE)

Turn music, screen colors or a custom timeline into light on an ELK-BLEDOM Bluetooth LE strip. Luma runs on Windows 11 x64. You can preview effects and edit scenes before connecting any hardware.

**One strip, one color at a time.** Luma sends RGB, brightness and power commands to the controller. The preview shows what Luma requested. The strip does not report its actual color.

![Luma Studio 4.0 in English with the 2021 effect selected](https://github.com/HecurC/LumaStudio/releases/download/studio-4.2/Studio-en.png)

## Try it

1. [Download LumaStudio4.exe](https://github.com/HecurC/LumaStudio/releases/download/studio-4.2/LumaStudio4.exe) or [build from source](CONTRIBUTING.md#build-and-test). The portable executable is unsigned. Compare its SHA-256 with [SHA256SUMS](https://github.com/HecurC/LumaStudio/releases/download/studio-4.2/SHA256SUMS) to check the download. A matching checksum does not verify publisher identity.
2. Run the app. To switch languages, select **EN** or **RU** and confirm the restart. Try **2021** in **Effects** or edit a scene in **Timeline**.
3. To control a strip, disconnect other apps and phones from it, enable Bluetooth on the PC and select **Find strip** (Найти ленту). Choose your device if several appear. No manual pairing in Windows Settings is needed.
4. Set a low brightness and press **On** (Вкл). Pick a color or enter a six-digit HEX value. Right-click a palette slot to save the color.

**Testing a controller?** [Share your result](https://github.com/HecurC/LumaStudio/issues/new?template=compatibility.yml), including failed connections or swapped colors. The [BLE guide](docs/ble.md) explains which names and profiles the three clients look for and how to check them.

## Choose a light source

| Source | What drives the strip | Try this |
| --- | --- | --- |
| Effects | 30 modes including static color, Aurora, 2021 and Hyperpop | Change the loop length while the effect plays. |
| [Timeline](https://github.com/HecurC/LumaStudio/releases/download/studio-4.2/Studio-custom.png) | Three saved scenes, each with 2–10 colors and a 4–60 second loop | Give one frame more time, then switch from smooth fades to steps. |
| [Audio](https://github.com/HecurC/LumaStudio/releases/download/studio-4.2/Studio-audio.png) | Eight mappings of system output or microphone audio | Select a device, start **Sync** and try the beat mode. Tempo estimates take several beats to settle. |
| [Ambilight](https://github.com/HecurC/LumaStudio/releases/download/studio-4.2/Studio-screen.png) | A weighted average from a 64 × 36 sample of the selected monitor | Choose edges or center, then minimize Luma to the tray. Protected video can appear black. |

Spotify Desktop provides the track title and playback state through Windows media sessions. Beat detection uses audio from **all apps on the selected device**. A separate output can isolate Spotify. Direct ASIO playback may bypass the Windows mixer.

Screen and audio analysis run in memory on the PC. Leaving the corresponding tab stops capture. Closing the window exits the app. The default minimize action keeps it running in the tray. Automatic update checks are opt-in. Settings and downloaded updates live in `%LOCALAPPDATA%\LumaBledom`.

## Control it from a phone

**With the PC running** · Keep the PC connected to the strip. Select **Wi-Fi**, choose the private address of your home adapter and scan the QR code or enter the displayed address and PIN. The browser controls power, brightness, color and effects. It receives no microphone audio or screen frames. The remote is off by default and uses unencrypted HTTP. Use only a trusted network, keep the QR code and PIN private and stop the remote when finished.

**Without a PC** · Disconnect the PC before using either standalone Bluetooth remote. These earlier mobile builds support power, brightness, hue, 2021, rainbow and breathing.

- [Android 12+ APK](https://github.com/HecurC/LumaStudio/releases/download/mobile-2/Luma-test.apk) uses a disposable test signing key. A rebuilt APK may require uninstalling the previous build.
- [iOS 15+ IPA](https://github.com/HecurC/LumaStudio/releases/download/mobile-2/Luma-unsigned.ipa) is unsigned and requires personal signing.

## Development

Run `node --test tests/remote.test.mjs` with Node.js 24 on any platform. The tests exercise the shipped remote script with simulated requests and no external packages. For the Windows build, hardware-free self-tests, mobile toolchains and release behavior, see [CONTRIBUTING.md](CONTRIBUTING.md).

[Report a bug](https://github.com/HecurC/LumaStudio/issues/new?template=bug.yml) · [Browse releases](https://github.com/HecurC/LumaStudio/releases) · [Run history](https://github.com/HecurC/LumaStudio/actions) · [BLE protocol reference](https://github.com/user154lt/ELK-BLEDOM-Command-Util)

# ELK-BLEDOM compatibility and command reference

[English guide](../README.md) · [Русская инструкция](../README.ru.md) · [Report a controller](https://github.com/HecurC/LumaStudio/issues/new?template=compatibility.yml)

A matching Bluetooth name gets a device into the picker. Successful discovery, a writable channel and correct physical colors are three separate checks. Controllers sold with the same name can differ.

## Check your strip

1. Disconnect other controllers, including phone apps. Select **Find strip** in Luma. Record the advertised model name without its address or unique suffix.
2. On Windows, open **Diagnostics** and look for **Channel open**. Copy just the profile and write mode, for example `FFF0/FFF3 WriteWithoutResponse`. If no channel opened, record the last step that worked.
3. Start at low brightness. Test power, then solid red (`#FF0000`), green (`#00FF00`) and blue (`#0000FF`) one at a time. Note the actual colors on the strip, not just the preview.
4. Change brightness, disconnect and reconnect. [Report the result](https://github.com/HecurC/LumaStudio/issues/new?template=compatibility.yml) with the platform and version. Omit addresses, PINs, QR codes, full logs and screenshots containing personal details.

## Profiles implemented in source

| Client | Case-insensitive name match | GATT service → characteristic |
| --- | --- | --- |
| [Windows](../windows/Bluetooth.cs) | Contains `BLEDOM`, `ELK-BLEDDM` or `ELK-BLEDOB` | `FFF0 → FFF3` or `FFE5 → FFE9` |
| [Android](../android/Remote.java) | Contains `BLEDOM` | `FFF0 → FFF3` or `FFE5 → FFE9` |
| [iOS](../ios/Luma.swift) | Contains `BLEDOM` | `FFF0 → FFF3` or `FFE5 → FFE9` |

These are discovery rules, not hardware certifications. The browser remote uses the Windows connection. It does not scan for devices. On Windows the characteristic must support writes. Luma prefers writes without response and falls back to writes with response.

## Nine-byte examples

All bytes below are hexadecimal. The values match the assertions in [Panel.Check](../windows/Panel.cs). They describe what Luma sends, not a complete specification of the controller.

| Operation | Bytes |
| --- | --- |
| Power on | `7E 04 04 F0 00 01 FF 00 EF` |
| Power off | `7E 04 04 00 00 00 FF 00 EF` |
| Brightness 60% | `7E 04 01 3C FF FF FF 00 EF` |
| Color #FF00AA | `7E 07 05 03 FF 00 AA 10 EF` |

The brightness byte holds an integer percentage (60 decimal is `3C`). Color uses the red, green and blue bytes in that order. Desktop effects compute a new RGB value on the PC. The 100 ms timer sends at most one pending command per tick and skips writes while a previous write is in flight. Power takes priority, followed by brightness and color. A slow link can therefore skip animation frames.

For a protocol change, compare all three implementations and include a reproducible sample with the expected bytes. See also [ELK-BLEDOM Command Util](https://github.com/user154lt/ELK-BLEDOM-Command-Util).

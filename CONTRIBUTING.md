# Contributing to Luma Studio

English and Russian reports are welcome. Можно писать по-русски.

- **Have a strip?** Run the [compatibility check](docs/ble.md#check-your-strip) and [report your result](https://github.com/HecurC/LumaStudio/issues/new?template=compatibility.yml). Failures are useful too. Search [existing reports](https://github.com/HecurC/LumaStudio/issues?q=is%3Aissue+in%3Atitle+Compatibility) first.
- **Found a bug?** [Describe the shortest reproduction](https://github.com/HecurC/LumaStudio/issues/new?template=bug.yml). Redact addresses, PINs, QR codes, personal paths and other identifying data.
- **No hardware?** Try the remote tests below, check the Russian and English UI against each other or reproduce a timeline issue in offline preview.

## Build and test

### Wi-Fi remote on any OS

From the repository root with Node.js 24, run

```sh
node --test tests/remote.test.mjs
```

The [suite](tests/remote.test.mjs) executes the script embedded in [Remote.html](windows/Remote.html) with a minimal DOM, simulated timers and a fake HTTP transport. It tests pairing, localization, effect selection, command ordering, brightness updates and recovery after a rejected request. No packages or live connections are required. Rendering, real browser behavior and the C# server need separate checks.

### Windows 11 x64

Use PowerShell from the repository root in a writable checkout. The build uses the Windows .NET Framework compiler, WPF and WinRT metadata. It does not require NuGet.

```powershell
Set-Location windows
.\build.ps1
foreach ($flags in '--self-test --en', '--self-test') {
    $app = Start-Process .\LumaStudio4.exe -ArgumentList $flags -WindowStyle Hidden -PassThru -Wait
    if ($app.ExitCode -ne 0) {
        Get-Content Luma-test.error -ErrorAction SilentlyContinue
        throw "Self-test failed ($flags)"
    }
    Get-Content self-test.log
}
```

Check for both `PASS | en` and `PASS | ru`. The second run overwrites the first log and screenshots. The tests use synthetic audio, an off-screen image, simulated BLE writes and a loopback HTTP listener. They cannot establish physical compatibility.

### Standalone mobile clients

| Target | From the repository root | Output |
| --- | --- | --- |
| Android, JDK 17, Android SDK with build tools and API 35, `ANDROID_HOME` set | `bash android/build.sh` | `dist/Luma-test.apk` with a per-build test key |
| iOS, macOS with Xcode and the iPhoneOS SDK | `bash ios/build.sh` | `dist/Luma-unsigned.ipa` for personal signing |

## Where to change code

| Area | Start here |
| --- | --- |
| Scan filters, channels and BLE writes | [Bluetooth.cs](windows/Bluetooth.cs), [Remote.java](android/Remote.java), [Luma.swift](ios/Luma.swift) |
| Frame scheduling, previews and power | [Panel.cs](windows/Panel.cs) |
| Effects, scenes and weights | [Studio.cs](windows/Studio.cs), [Live.cs](windows/Live.cs) |
| Audio capture and tempo | [Audio.cs](windows/Audio.cs), [Pulse.cs](windows/Pulse.cs) |
| Browser remote, request handling and UI dispatch | [Remote.html](windows/Remote.html), [Remote.cs](windows/Remote.cs), [Desktop.cs](windows/Desktop.cs) |
| Desktop layout and translations | [Panel.xaml](windows/Panel.xaml), [Language.cs](windows/Language.cs) |

## Pull requests and releases

Keep a PR focused on one behavior. Include the observed problem, the change and the tests you ran. Separate simulated results from physical tests. For UI changes, check both languages. For BLE changes, compare the [frame examples](docs/ble.md#nine-byte-examples) across clients. Leave generated files, logs, signing material and local configuration out of the diff.

[Luma checks](.github/workflows/checks.yml) runs remote and desktop tests on PRs touching Windows, tests or that workflow. On pushes to main it checks the remote when the HTML, tests or checks workflow change. It has read-only repository permissions and publishes no releases.

**Before merging**, check the changed paths. Pushes to main touching `windows/**` or `.github/workflows/windows.yml` trigger the [Windows release workflow](.github/workflows/windows.yml). Changes under `android/**` or `ios/**` trigger [mobile publishing](.github/workflows/mobile.yml). Check the version, expected assets and release target first. A manual run of either build workflow skips its publishing job.

# SoundReplay

A lightweight Windows tray app that listens to your PC audio (and, optionally, your microphone) and lets you save the moment you just missed with a single key press.

* **F3** (configurable) — save the last 10 s / 15 s / 30 s / 1 / 2 / 5 min as an MP3
* **F4** (configurable) — start recording, press again to stop; the file is saved with a `Rec` suffix
* System audio + microphone mixed into one file (microphone can be turned off)
* No windows or confirmation prompts; optional tray notification after saving
* Nothing is written to disk in the background — the passive buffer lives in memory only
* Everything is configured from the tray icon: hotkeys, save folder, clip length, notifications, autostart
* English and Russian interface (chosen in the installer)
* Self-contained: no extra software or codecs required

Files are saved to `Downloads\SR30` by default and named by time, e.g. `14꞉30.mp3` (Windows does not allow `:` in file names, so U+A789 is used).

## Download

Get the installer (`SoundReplay-Setup.exe`) from the [Releases](../../releases) page.
The app is not code-signed, so Windows SmartScreen may show an "unknown publisher" warning.

## Requirements

Windows 10 / 11, 64-bit. For microphone capture, "Let desktop apps access your microphone" must be enabled in Windows privacy settings.

## Privacy

SoundReplay does not use the network and does not collect or send any data. Audio is saved only when you press a hotkey.

## Build from source

Requirements: [.NET SDK 11](https://dotnet.microsoft.com/download) and [Inno Setup](https://jrsoftware.org/isdl.php) (only for the installer).

```
build.bat
```

The installer appears in `installer_output\SoundReplay-Setup.exe`. To build only the exe: `dotnet publish SoundReplay.csproj -c Release -o publish`.

A GitHub Actions workflow (`.github/workflows/build.yml`) builds the exe and installer automatically. Pushing a tag such as `v1.1.0` publishes a GitHub Release with both files attached.

## License

[MIT](LICENSE). Third-party components: see [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

---

## Кратко по-русски

SoundReplay — программа в системном трее для Windows. Постоянно слушает звук компьютера (и, по желанию, микрофон) и по горячей клавише F3 сохраняет последние 10 с – 5 мин в mp3, а по F4 начинает и останавливает запись. Установщик — на странице [Releases](../../releases). Исходный код открыт под лицензией MIT.

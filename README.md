<div align="center">

<img src="docs/images/logo.png" alt="ZeroStrap logo" width="96" />

# ZeroStrap

**A dark, minimal Roblox bootstrapper.**<br>
Fast Flags, game profiles, mods, macros, themes and full backups — in one calm app that saves on its own.

[![Latest release](https://img.shields.io/github/v/release/6402770-sys/ZeroStrap?style=flat-square&label=release&color=111111)](https://github.com/6402770-sys/ZeroStrap/releases/latest)
[![Downloads](https://img.shields.io/github/downloads/6402770-sys/ZeroStrap/total?style=flat-square&color=111111)](https://github.com/6402770-sys/ZeroStrap/releases)
[![Platform](https://img.shields.io/badge/platform-Windows-111111?style=flat-square)](#installing)
[![License](https://img.shields.io/github/license/6402770-sys/ZeroStrap?style=flat-square&color=111111)](LICENSE)

[**Download**](https://github.com/6402770-sys/ZeroStrap/releases/latest) · [Release notes](RELEASE_NOTES.md) · [Build from source](#building-from-source)

<br>

<img src="docs/images/home.png" alt="ZeroStrap Home: launch button, active state, recent games, this week and recent changes" width="860" />

</div>

<br>

ZeroStrap is a third-party replacement for the standard Roblox bootstrapper. It's a fork of [Bloxstrap](https://github.com/bloxstraplabs/bloxstrap) by pizzaboxer, rebuilt with its own interface, design system and features. Windows only.

## Highlights

|  |  |
|---|---|
| 🏠 **Home** | Launch Roblox, see what's active, replay recent games with one click, and a "This week" view of your play time |
| 🚩 **Fast Flags** | Flag editor with search, presets, collections (Zero's and your own), engine settings and the flag catalog; import and export `.json` |
| 🎮 **Game profiles** | Extra flags and macros for a specific game, applied automatically when you launch it |
| 🧩 **Mods** | Installed mods, a library and conflicts; import mod packs from a zip with a preview |
| ⌨️ **Macros** | Record or build macros, start them with any key, up to 8 at once, with an in-game overlay |
| 🎨 **Appearance** | Obsidian and Light themes, plus a Theme Studio for your own |
| 🛟 **Backups** | One file with everything; restore only the parts you want, move it to another PC |
| 💾 **Saves automatically** | No Save button — Fast Flag changes can be undone from the toast |

Also: Discord Rich Presence as "Playing ZeroStrap", launch diagnostics that explain why Roblox didn't start, a single tray icon while you play, and a command palette on **Ctrl+K**.

## A closer look

<table>
  <tr>
    <td width="50%">
      <img src="docs/images/fast-flags.png" alt="Fast Flags section with the Collections tab" /><br>
      <sub><b>Fast Flags</b> — flags, collections, engine settings and the catalog in one place.</sub>
    </td>
    <td width="50%">
      <img src="docs/images/game-profiles.png" alt="Game profiles list" /><br>
      <sub><b>Game profiles</b> — per-game flags and macros, applied on launch.</sub>
    </td>
  </tr>
  <tr>
    <td width="50%">
      <img src="docs/images/macros.png" alt="Macros page with a macro open in the editor" /><br>
      <sub><b>Macros</b> — record once, run with a shortcut, edit as a list or timeline.</sub>
    </td>
    <td width="50%">
      <img src="docs/images/mods.png" alt="Mods page with installed mods" /><br>
      <sub><b>Mods</b> — turn mods on or off without touching the others.</sub>
    </td>
  </tr>
  <tr>
    <td width="50%">
      <img src="docs/images/appearance.png" alt="Appearance page with themes" /><br>
      <sub><b>Appearance</b> — built-in themes and your own.</sub>
    </td>
    <td width="50%">
      <img src="docs/images/settings.png" alt="Settings section with launch options" /><br>
      <sub><b>Settings</b> — launch behaviour, integrations, shortcuts and About.</sub>
    </td>
  </tr>
</table>

> [!NOTE]
> Some Roblox experiences don't allow automation. You're responsible for following each experience's rules and Roblox's Terms of Use.

## Installing

1. Download `ZeroStrap-<version>-win-x64.zip` from the [latest release](https://github.com/6402770-sys/ZeroStrap/releases/latest) and extract it.
2. Run `ZeroStrap.exe` — an existing install is updated in place.
3. If prompted, install the [.NET 6 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/6.0).

> [!TIP]
> The binary is unsigned, so Windows SmartScreen may warn on first run. Click **More info → Run anyway**.

## Building from source

```
git clone https://github.com/6402770-sys/ZeroStrap.git
cd ZeroStrap
dotnet build ZeroStrap.sln -c Release
dotnet test ZeroStrap.Tests
```

Output: `ZeroStrap/bin/Release/net6.0-windows/ZeroStrap.exe`. The single-file build used for releases:

```
dotnet publish ZeroStrap/ZeroStrap.csproj -p:PublishProfile=Publish-x64
```

## Credits

- **Zero** — project creator and maintainer.
- Original Bloxstrap project and codebase: [pizzaboxer / bloxstraplabs](https://github.com/bloxstraplabs/bloxstrap) — MIT licensed, see [LICENSE](LICENSE).
- UI framework: [WPF-UI](https://github.com/lepoco/wpfui) (vendored under `wpfui/`).

## License

MIT. See [LICENSE](LICENSE) for the full text and attribution.

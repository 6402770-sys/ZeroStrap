# ZeroStrap

ZeroStrap is a third-party replacement for the standard Roblox bootstrapper: a dark, minimal launcher with Fast Flag management, game profiles, mods, macros, themes and full backups.

ZeroStrap is a fork of [Bloxstrap](https://github.com/bloxstraplabs/bloxstrap) by pizzaboxer, rebuilt with its own interface, design system and features. It is only supported on Windows.

Current version: **v3.2.0** — see the [release notes](RELEASE_NOTES.md).

## Features

- **Home** — launch Roblox, see what's active (flags, mods, armed macros, memory flags), your recent games with one-click **Play**, a "This week" view with a day-by-day chart, and recent changes
- **Fast Flags** — flag editor with search, presets, collections (Zero's and your own), engine settings and the flag catalog; import and export flags as `.json`
- **Game profiles** — give a game its own extra flags (or a collection) and its own macros; applied automatically when you launch that game
- **Mods** — installed mods, a library and a conflicts view; import mod packs from a zip with a preview; ZeroStrap only touches the files it installed
- **Macros** — record or build macros, edit them in a list or on a timeline, start them with any key; up to 8 at once, an in-game overlay, and they keep working after ZeroStrap closes
- **Appearance** — Obsidian and Light themes, a Theme Studio for your own (colors, typography, backgrounds, motion)
- **System** — logs, diagnostics, updates and **backups**: one file with everything, restore only the parts you want, export and import between PCs
- **Settings** — launch behaviour, integrations, shortcuts and About
- **Saves automatically** — no Save button; Fast Flag changes can be undone from the toast
- **Discord Rich Presence** — shows "Playing ZeroStrap" with the game you're in
- **Launch diagnostics** — if Roblox fails to start, ZeroStrap tells you the likely cause and offers a fix
- **Command palette** — Ctrl+K from anywhere to jump to a section, setting or action

Some Roblox experiences don't allow automation. You're responsible for following each experience's rules and Roblox's Terms of Use.

## Installing

1. Download `ZeroStrap-<version>-win-x64.zip` from the [latest release](https://github.com/6402770-sys/ZeroStrap/releases/latest) and extract it.
2. Run `ZeroStrap.exe` (an existing install is updated in place).
3. If prompted, install the [.NET 6 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/6.0).

Windows SmartScreen may warn on first run because the binary is unsigned. Click **More info → Run anyway**.

## Building from source

```
git clone https://github.com/6402770-sys/ZeroStrap.git
cd ZeroStrap
dotnet build ZeroStrap.sln -c Release
dotnet test ZeroStrap.Tests
```

Output: `ZeroStrap/bin/Release/net6.0-windows/ZeroStrap.exe`. For the single-file build used in releases:

```
dotnet publish ZeroStrap/ZeroStrap.csproj -p:PublishProfile=Publish-x64
```

## Credits

- Zero — project creator and maintainer.
- Original Bloxstrap project and codebase: [pizzaboxer / bloxstraplabs](https://github.com/bloxstraplabs/bloxstrap) — MIT licensed, see [LICENSE](LICENSE).
- UI framework: [WPF-UI](https://github.com/lepoco/wpfui) (vendored under `wpfui/`).

## License

MIT. See [LICENSE](LICENSE) for the full text and attribution.

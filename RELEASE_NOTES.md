# ZeroStrap v3.2.0

A cleaner, calmer ZeroStrap: a redesigned interface that saves on its own, game profiles, full backups, our own Discord Rich Presence, and a fix for Roblox failing to launch with memory flags.

## Highlights

- **Redesigned interface**
  - New sidebar: Home, Fast Flags, Game profiles, Mods, Macros, Appearance, System — and Settings at the bottom
  - **Fast Flags** is its own section with Flags, Collections, Engine settings and Catalog tabs
  - **Settings** holds Launch, Integrations, Shortcuts and About
  - **Saves automatically** — no more Save button; Fast Flag changes show a toast with **Undo**
  - New **Home**: launch button, what's active (flags, mods, macros, memory flags), your recent games with **Play**, a "This week" view with a day-by-day chart, and recent changes
  - Plain titles with icons, icons on every setting, consistent buttons
- **Game profiles** — give a game its own extra Fast Flags (or a collection, including your own) and its own macros; applied automatically when you launch that game
- **Backups** — one file with everything (settings, flags, collections, themes, mods, macros, game profiles); restore only the parts you want, export and import between PCs; a safety backup is taken before every restore
- **Fast Flags import/export** — `.json` files in the usual format, in the flag editor and in game profiles
- **Own Discord Rich Presence** — shows "Playing ZeroStrap" with the ZeroStrap logo
- **One tray icon while you play** — the ZeroStrap menu gets a Macros section (stop playing, turn off until next launch, open ZeroStrap)
- **Launch diagnostics** — if Roblox fails to start, ZeroStrap says the likely cause and offers to open the log, restore the flags from your last working launch, or launch without memory flags

## Fixes

- Roblox no longer crashes at launch when an offset source serves offsets for a different Roblox version: memory flags are only written when the offsets match the build being launched
- Settings changed without pressing Save were lost when closing ZeroStrap — everything now saves automatically

## Notes

- Game profiles apply when the launch comes from that game's page; switching games inside Roblox keeps the profile you launched with.
- Recent games and "This week" are read from Roblox's own log files.
- Some Roblox experiences don't allow automation. You're responsible for following each experience's rules and Roblox's Terms of Use.

## Install

1. Download `ZeroStrap-3.2.0-win-x64.zip` below and extract it
2. Run `ZeroStrap.exe` (an existing install is updated in place)
3. If prompted, install the [.NET 6 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/6.0)

The binary is unsigned, so Windows SmartScreen may warn on first run: **More info → Run anyway**.

## Credits

Based on [Bloxstrap](https://github.com/bloxstraplabs/bloxstrap) by pizzaboxer, MIT licensed — see `LICENSE`.

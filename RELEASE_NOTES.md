# ZeroStrap v3.2.1

A small fix release: launching Roblox no longer opens an error dialog when the Windows taskbar can't show ZeroStrap's progress.

## Fixes

- **Error dialog while launching Roblox** — on some PCs, usually with a third-party taskbar, Windows refuses the progress shown on ZeroStrap's taskbar button. ZeroStrap treated that as a crash ("The method or operation is not implemented") in the middle of the launch. It now skips only the taskbar progress and keeps launching

## Install

1. Download `ZeroStrap-3.2.1-win-x64.zip` below and extract it
2. Run `ZeroStrap.exe` (an existing install is updated in place)
3. If prompted, install the [.NET 6 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/6.0)

The binary is unsigned, so Windows SmartScreen may warn on first run: **More info → Run anyway**.

## Credits

Based on [Bloxstrap](https://github.com/bloxstraplabs/bloxstrap) by pizzaboxer, MIT licensed — see `LICENSE`.

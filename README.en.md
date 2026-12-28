# WickedMap: a minimap for No Rest for the Wicked

[中文](README.md)

A standalone minimap overlay for *No Rest for the Wicked*. It is not a mod, and nothing goes into the game folder.

**For offline single-player only. It stops reading when the session is not offline single-player. The interface is currently in Chinese only.**

![Minimap](docs/minimap.png)

## Features

- Round or square minimap with adjustable size, position, opacity and zoom, either north-up or rotating with your character
- Live player position and facing
- Wood, ore, fishing spots, dig spots, herbs, mushrooms, produce and other resources
- Key items, locked doors, boss doors, merchants and whisper spots
- Randomly spawned chests and shiny items near you, shown live with the actual chest size
- Icons can disappear, fade or stay after you gather, open or take something
- Optional dots for all 3,122 possible chest and shiny item locations
- Click-through when locked

## Requirements

- Windows 10 or 11, 64-bit
- [.NET 8 Desktop Runtime (x64)](https://dotnet.microsoft.com/download/dotnet/8.0)
- Game BuildID 37081 (PTR). Live tracking does not work on other builds
- Borderless window mode. The overlay may not show in exclusive fullscreen

## How to use

1. Download `WickedMap-0.1.4.zip` from Releases and extract it anywhere.
2. Run `WickedMap.exe`.
3. Click 设置 (Settings) above the minimap and tick the first checkbox, 读取我的位置 (Read my position).
4. Load an offline single-player save. The minimap then follows your character.

| Input | Action |
| --- | --- |
| Drag the top bar | Move the minimap |
| Mouse wheel | Zoom |
| Click an icon | Mark or unmark as collected |
| Ctrl+Alt+M | Show or hide |
| Ctrl+Alt+L | Lock or unlock |
| Ctrl+Alt+O | Open settings |
| Ctrl+Alt+Plus / Minus | Zoom |

To exit, right-click the tray icon.

## Known limits

- Random chests only appear once the area around them has loaded.
- Resource respawn times are estimates.
- A game update will require an update to this tool.

## Safety

The tool only reads the game's memory to get positions and item states. It does not write to memory, change game files or connect to the internet. Settings are stored in `settings.json` next to the program.

## Build

Requires the .NET 8 SDK:

```
cd app
dotnet build -c Release -o ../build
```

## Disclaimer

This is an unofficial fan-made tool, not affiliated with Moon Studios. Use it at your own risk. The license covers this project's source code only. The game's name, and the map and location data generated from game files, belong to their respective owners.

# WickedMap: a minimap for No Rest for the Wicked

[中文](README.md) · [Download](https://github.com/suins7/WickedMap/releases/latest) · [Changelog](CHANGELOG.md)

A standalone minimap overlay for *No Rest for the Wicked*. It shows your live position, resources, chests, merchants and quest targets on top of the game.

It is not a mod, and nothing goes into the game folder. The whole tool is a single `WickedMap.exe`.

> **For offline single-player only.** It stops reading when the session is not offline single-player. The interface is currently in Chinese only.

![Minimap](docs/minimap.png)

## Features

**Map**
- Round or square, with adjustable size, position, opacity, zoom and icon size
- North-up, or rotating with your character
- Live player position and facing, with marks for targets above or below you

**Resources and items**
- Wood, ore, fishing spots, dig spots, herbs, mushrooms, produce and more
- Randomly spawned chests and shiny items near you, with chest size
- Icons can disappear, fade or stay after you gather, open or take something
- Optional dots for every possible chest and shiny item location

**People, keys and doors**
- Merchants, bounty givers, whisper spots, key items, locked doors and boss doors
- Where each key is, which door it opens, and whether you already have or used it
- Opened doors are detected automatically

**Quest guidance**
- A route to the quest target, with walking distance and height difference. It stays attached to you as you move
- Prefers wide paths and avoids ladders, climbing, drops, narrow gaps and doors that are still closed
- When no route is found, an arrow shows the direction and straight-line distance
- Click the 任务 (Quests) icon beside the minimap to choose a quest, or turn guidance off

**Stays out of the way**
- Click-through when locked, while hovering an icon still shows its description
- Descriptions appear outside the minimap, on the side you choose
- Hides when you switch away from the game and closes when the game exits (both optional)

## Requirements

- Windows 10 or 11, 64-bit
- [.NET 8 Desktop Runtime (x64)](https://dotnet.microsoft.com/download/dotnet/8.0)
- Game BuildID 37081 (PTR). Live tracking does not work on other builds
- Borderless window mode. The overlay may not show in exclusive fullscreen

## Quick start

1. Download `WickedMap-<version>.zip` from [Releases](https://github.com/suins7/WickedMap/releases/latest) and extract it anywhere.
2. Run `WickedMap.exe`.
3. Click 设置 (Settings) above the minimap and tick the first checkbox, 读取我的位置 (Read my position).
4. Load an offline single-player save. The minimap then follows your character.

| Input | Action |
| --- | --- |
| Drag the top bar | Move the minimap |
| Mouse wheel | Zoom |
| Drag the map | Look around. Click 居中 (Center) to return |
| Click a resource icon | Mark or unmark as collected |
| Click a quest marker | Follow that quest |
| Click the 任务 icon | Choose a quest, or 不指引任务 (no guidance) |
| Ctrl+Alt+M | Show or hide |
| Ctrl+Alt+L | Lock or unlock |
| Ctrl+Alt+O | Open settings |
| Ctrl+Alt+Plus / Minus | Zoom |

While locked, only the 任务 icon can be clicked. To exit, right-click the tray icon.

![Settings](docs/settings.png)

## Updates

Version 0.1.11 and later check for updates at startup and can update with one click. You can turn this off in settings. Version 0.1.10 and earlier must be updated by hand once.

## Known limits

- Routes are calculated from the terrain in the game files and have not all been walked in the game, so a few spots may not be passable. Please report them with a screenshot. You can also turn routes off in settings and use the arrow only.
- A few targets have no route and show only direction and straight-line distance. If such a target is in another area, only the area name is shown.
- Random chests only appear once the area around them has loaded.
- Resource respawn times are estimates.
- The state of a few doors may be wrong.
- A game update will require an update to this tool.

## Safety and privacy

- The tool only reads the game's memory. It does not write to memory or change game files.
- It connects to GitHub only to check for and download updates, and uploads nothing.
- It normally creates no files. During an update, two temporary files appear next to the program and are then deleted.
- Settings and collected points are stored in the registry under `HKEY_CURRENT_USER\Software\WickedMap`. To remove everything, click 清除全部设置并退出 (Erase all settings and exit) at the bottom of the settings window, then delete the program.

## Feedback

Please open an [issue](https://github.com/suins7/WickedMap/issues) with the tool version, your location and what happened. A screenshot helps.

## Build

Requires the .NET 8 SDK:

```
cd app
dotnet publish -c Release -o ../build
```

## Disclaimer

This is an unofficial fan-made tool, not affiliated with Moon Studios. Use it at your own risk. The [license](LICENSE) covers this project's source code only. The game's name, and the map and location data generated from game files, belong to their respective owners.

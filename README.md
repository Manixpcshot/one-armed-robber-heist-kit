# Heist Kit

An unofficial Windows practice panel and bag tracker for **One-Armed Robber**. The panel runs as a small companion window and reads live game data through a UE4SS Lua mod.

![Heist Kit preview with sample data](assets/heist-kit-preview.png)

[Download the installer](https://github.com/Manixpcshot/one-armed-robber-heist-kit/releases/latest/download/Install-HeistKit.cmd) · [راهنمای فارسی](README.fa.md)

## Install

1. Close One-Armed Robber. Download and run **Install-HeistKit.cmd**. It finds the Steam installation, checks the latest release download, installs UE4SS v4.0.0 if needed, and starts the companion. If needed, use **Heist Kit** in the Windows Start menu to start it again.
2. Launch the game from Steam and enter a solo mission. Use windowed or borderless display mode so the companion can appear above the game.
3. Press **F5** with the game focused. Use **F5** or **Esc** to close the panel. Use the tray icon to exit the companion.

## Features

| Tab | Controls |
| --- | --- |
| Overview | Current map, session timer, number of tracked bags, and the total value of items currently in those bags. |
| Tracker | Relative top-down radar and distances in meters. Select a row to highlight its bag. |
| Practice | Movement speed and jump strength from 1× to 3×. Damage protection changes the native damage flag and replenishes a living player's health. Reset restores the current character's baseline settings. |

The Lua bridge confirms an Unreal standalone mission before reading locations or applying practice settings. The tracker reports valuables attached to a bag and omits the payout, loose valuables, shop balance, and online sessions.

## Source and build

From Windows PowerShell, run:

```powershell
.\scripts\Build.ps1
```

The build produces `dist/HeistKit-Windows.zip` and `dist/Install-HeistKit.cmd`. To inspect the interface with example data, run `dist/HeistKit.exe --preview`. Source code uses the [MIT license](LICENSE). The cover art was created for this project. The installer downloads [UE4SS](https://github.com/UE4SS-RE/RE-UE4SS/releases/tag/v4.0.0) separately.

To disable the mod, close the game and remove `enabled.txt` from `OAR/Binaries/Win64/ue4ss/Mods/HeistKit/`. Other UE4SS mods can remain installed. Exit the companion from its tray menu before an update.

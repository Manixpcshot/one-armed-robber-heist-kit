# Heist Kit

An unofficial Windows practice panel and bag tracker for **One-Armed Robber**. The panel runs as a small companion window and reads live game data through a UE4SS Lua mod.

![Heist Kit preview with sample data](assets/heist-kit-preview.png)

[Bag tracker](assets/heist-kit-tracker.png) · [Sandbox](assets/heist-kit-sandbox.png) · [Mobility](assets/heist-kit-mobility.png) · [Stealth & Gear](assets/heist-kit-stealth.png) · [Profiles](assets/heist-kit-profiles.png)

[Download the installer](https://github.com/Manixpcshot/one-armed-robber-heist-kit/releases/latest/download/Install-HeistKit.cmd) · [راهنمای فارسی](README.fa.md)

## Install

1. Close One-Armed Robber. Download and run **Install-HeistKit.cmd**. It finds the Steam installation, checks the latest release download, installs UE4SS v4.0.0 if needed, and restarts the companion on updates. **Heist Kit** in the Windows Start menu opens the panel directly.
2. Launch the game from Steam. In **Play**, set **Lobby type** to **Private** and press **Start game** with only your player in the lobby. Use windowed or borderless display mode so the panel can appear above the game.
3. Press **F5** with the game focused. The game bridge starts the companion if needed. Use **F5** or **Esc** to close the panel. **Reduce motion** disables the entry and tab transitions and radar animation.

## Features

| Tab | Controls |
| --- | --- |
| Overview | Current map, session timer, number of tracked bags, and the total value of items currently in those bags. |
| Tracker | Relative top-down radar and distances in meters. Select a row to highlight its bag. Show filled bags only and sort by distance or value. |
| Practice | Movement speed and jump strength from 1× to 3×. Damage protection changes the native damage flag and replenishes a living player's health. Reset restores the current character's baseline settings. |
| Sandbox | Character model visibility, an active-session wallet floor of 99,999,999, character time scale, low gravity, 5× loot value, triple crouch speed, stronger air steering, quicker braking, 1.6× character time, and three jumps before landing. |
| Profiles | Store named combinations locally, load them in another mission, update or remove them, or choose a built-in kit. |
| Economy | Add or set cash, set the current level or XP, and restore the original values. |

Use the [Economy panel](assets/heist-kit-economy.png) in the one-player private Main Menu or in a solo mission. Changes follow the player from the menu into the mission during the current game session. A manual wallet edit turns off Unlimited Cash and uses the original wallet as its starting balance. **Restore original values** restores the values before the edits. The panel uses in-memory game fields.

The bridge enables practice and bag telemetry in standalone missions and one-player private sessions hosted by the local player. The panel displays connection and session state. Practice changes show an acknowledgement after the game applies them. Tracker value counts valuables attached to bags. Ghost mode hides the character and disables guard sight sensors. Quiet mode and Blind cameras separately disable noise sensors and camera overlaps. These options leave existing alarms intact. Unlimited ammo refills the held magazine. No recoil adjusts the held weapon. Auto heal replenishes a living player. The cash floor is applied during the active mission. Switching it off restores the original wallet value. Profiles are stored beside the companion in profiles.tsv.

## Source and build

From Windows PowerShell, run:

```powershell
.\scripts\Build.ps1
```

The build produces `dist/HeistKit-Windows.zip` and `dist/Install-HeistKit.cmd`. To inspect the interface with example data, run `dist/HeistKit.exe --preview`. Source code uses the [MIT license](LICENSE). The cover art was created for this project. The installer downloads [UE4SS](https://github.com/UE4SS-RE/RE-UE4SS/releases/tag/v4.0.0) separately.

To disable the mod, close the game and remove `enabled.txt` from `OAR/Binaries/Win64/ue4ss/Mods/HeistKit/`. Other UE4SS mods can remain installed.

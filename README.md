# Drive to Escape

A voxel-style, top-down police-chase driving game for Windows, made in Unity 6.

Escape the police for as long as you can. Stars climb while they can see you, and hiding for 10 seconds loses them. Get boxed in and you're **BUSTED**; run out of hearts and you're **WASTED**.

![Main menu](shots/menu_new.png)

![Free roam in the city](shots/train.png)

## Download and play

1. Open the [latest release](../../releases/latest) and download `Drive-to-Escape-Windows.zip`.
2. Unzip it anywhere.
3. Open the `Drive to Escape` folder and run `Escape.exe`.

Nothing needs installing. Windows may show a "Windows protected your PC" box the first time, because the game isn't signed: choose **More info**, then **Run anyway**.

The game's working title was *Escape*, so the program file and the title screen still say Escape.

## Controls

| Action | Key |
|---|---|
| Steer | A / D |
| Brake | S |
| Drift | Ctrl |
| Nitro | Shift |
| Power | E |
| Horn | H |
| Radio | R |
| Get in or out of any vehicle | Space |
| Map | M |
| Photo mode | P |
| Pause | Esc |

Keys can be changed in **Settings**.

## What's in the game

- Six modes, including the police chase, Free Roam (no police) and Drift King
- A garage of cars to buy with in-game cash, plus boats, jets, helicopters and a UFO parked around the map
- Outfits, quests, daily challenges, stats and achievements
- A city with a river, sea, railway, farmland and plenty of things to crash into

## What's in this repository

| Folder | What it is |
|---|---|
| `escape-unity/` | The game: a Unity 6 project (editor version 6000.6.8f1) |
| `escape/` | The first prototype, made in Godot 4.7. Much smaller and older than the Unity game |
| `.esc-tools/` | Build and test helper scripts, and a backup of a save file |
| `shots/` | Screenshots taken during development |
| `reference/` | Reference images used while designing the game |

`escape-unity/FEATURES.md`, `DEFECTS.md` and `ROADMAP_NEXT.md` track what is done, what was fixed and what was planned next.

## Building it yourself

1. Install Unity **6000.6.8f1** through Unity Hub.
2. Open the `escape-unity` folder as a project. The first open takes a few minutes while Unity rebuilds its `Library` cache, which is not stored here.
3. Build for Windows from **File > Build Profiles**.

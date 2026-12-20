# Escape

Voxel-style arcade police-chase driving game, built with Godot 4.7. All art
is generated in code from coloured cubes (`scripts/voxel.gd`, `scripts/voxel_art.gd`).

## Run it

- **Play:** double-click `Play Escape.bat`
- **Edit:** double-click `Open in Godot.bat`, then press F5 to run

## Controls

| Action | Keyboard | Gamepad |
|---|---|---|
| Steer (the car drives itself) | A, D / Left, Right | Left stick |
| Brake / reverse | S / Down | Left trigger |
| Nitro | Shift | X |
| Handbrake drift | Space | Right bumper |
| Pause | Esc | Start |
| Start / retry | Enter / R | A |

## How to lose

- **Busted:** police box you in while you're (nearly) stopped.
- **Splash:** you drive into a lake.

## Code layout

| File | What it does |
|---|---|
| `scripts/main.gd` | Game flow, police spawning, wanted level, scoring, busted check |
| `scripts/world.gd` | Voxel city generation, collisions, police pathfinding |
| `scripts/traffic_car.gd` | Civilian traffic that follows the road lanes |
| `scripts/car.gd` | Shared arcade car physics |
| `scripts/player_car.gd` | Player input |
| `scripts/police_car.gd` | Police chase AI, crash damage |
| `scripts/coins.gd` | Cash pickups |
| `scripts/explosion.gd` | Wreck fireball and flying debris |
| `scripts/hud.gd`, `wanted_stars.gd` | HUD and menus |
| `scripts/save_data.gd` | Best score and banked cash |

## Tests

Headless smoke test (drives 25s, then stops and expects to get busted):

```
godot --headless --path . --script res://tests/smoke_test.gd -- <seed>
```

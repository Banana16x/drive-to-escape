# Escape — Feature Tracker

Tracks the 500-feature expansion list against what is actually in the game.

- **Priority:** C = Core, I = Important, O = Optional, E = Experimental
- **Status:** Done = works and was tested in Play mode · Partial = a simpler version works (see note) · Not started · Deferred = conflicts with the game's design (see note)

The game is an arcade, top-down (isometric) chase in the style of Escape Road. Cars are arcade physics bodies that stay flat on the ground. Features that need full 3D simulation (rollovers, cockpit cameras, per-wheel WheelColliders) don't fit that design, so they're marked Deferred instead of being faked.

## 1. Vehicle physics
| # | Feature | Pri | Status | Notes |
|---|---|---|---|---|
| 1 | Individual wheel suspension | O | Partial | Body bounces on one spring; wheels don't move separately |
| 2 | Suspension rebound | I | Done | Body bounces after landings, kerbs and crashes |
| 3 | Suspension bottoming out | O | Not started | |
| 4 | Suspension upgrades | O | Not started | |
| 5 | Adaptive suspension | O | Partial | Rough ground (sand, dirt, grass) jiggles the body |
| 6 | Weight distribution | O | Not started | Per-car mass only |
| 7 | Forward/sideways tyre grip | I | Partial | Arcade grip value per car |
| 8 | Dynamic tyre grip | I | Partial | Handbrake and ice change grip; no temperature |
| 9 | Wheelspin | O | Not started | |
| 10 | Burnouts | O | Not started | |
| 11 | Handbrake turns | C | Done | Ctrl drift |
| 12 | Drift angle detection | I | Done | Slip angle between heading and travel |
| 13 | Drift scoring | I | Done | Angle × speed × combo; bank by straightening up, crashing loses it; drift quest + achievement |
| 14 | Airborne control | I | Done | Limited steering during jumps |
| 15 | Landing stability | O | Partial | Same landing response for every car |
| 16 | Rollover detection | E | Deferred | Cars stay flat by design |
| 17 | Rollover recovery | E | Deferred | Same as above |
| 18 | Vehicle momentum | C | Done | Mass per car; momentum kept through jumps |
| 19 | Aerodynamic drag | O | Partial | Constant drag |
| 20 | Downforce | O | Not started | |

## 2. Engine and drivetrain
| # | Feature | Pri | Status | Notes |
|---|---|---|---|---|
| 21 | Engine RPM simulation | I | Done | Drives engine pitch |
| 22 | Idle behaviour | O | Partial | One idle per engine type |
| 23 | Engine startup | O | Not started | |
| 24 | Engine shutdown | O | Not started | Engine fades out when you exit |
| 25 | Rev limiter | O | Partial | Hard top-speed cap |
| 26 | Gearbox simulation | I | Done | 5 automatic gears, shown on HUD |
| 27 | Manual transmission | O | Not started | |
| 28 | Automatic transmission | I | Done | |
| 29 | Gearbox overheating | E | Not started | |
| 30 | Transmission damage | E | Not started | |
| 31 | Turbo lag | O | Not started | |
| 32 | Turbo gauge | O | Not started | |
| 33 | Supercharger | O | Not started | |
| 34 | Engine swaps | O | Not started | |
| 35 | Engine tuning | O | Not started | |
| 36 | Engine overheating | O | Not started | |
| 37 | Cooling system | O | Not started | |
| 38 | Fuel consumption | O | Not started | Nitro tank only |
| 39 | Fuel starvation | O | Not started | |
| 40 | Engine failure | O | Partial | Health drains in fractions of a heart; empty = car explodes |

## 3. Customization
| # | Feature | Pri | Status | Notes |
|---|---|---|---|---|
| 41 | Paint editor | I | Partial | Paint comes from skins; no colour picker |
| 42 | Metallic paint | O | Done | Paint finish per car |
| 43 | Pearlescent paint | O | Partial | Glossy with a soft glow, no colour shift |
| 44 | Matte paint | O | Done | |
| 45 | Chrome finish | O | Done | No reflection probes yet |
| 46 | Racing stripes | O | Partial | Built into some models |
| 47 | Custom decals | O | Not started | |
| 48 | Custom licence plates | O | Partial | Plates on models; no custom text |
| 49 | Window tint | O | Not started | |
| 50 | Rim designs | O | Not started | |
| 51 | Rim colour | O | Not started | |
| 52 | Tyre sidewalls | O | Not started | Too small to see at this camera distance |
| 53 | Spoilers | O | Partial | Part of some models |
| 54 | Front bumpers | O | Not started | |
| 55 | Rear bumpers | O | Not started | |
| 56 | Exhausts | O | Not started | |
| 57 | Neon underglow | O | Partial | Hover and Ghost cars have neon; not selectable |
| 58 | Interior customization | O | Not started | |
| 59 | Saved presets | O | Not started | |
| 60 | Random design generator | O | Not started | |

## 4. Damage and destruction
| # | Feature | Pri | Status | Notes |
|---|---|---|---|---|
| 61 | Per-panel damage | O | Not started | |
| 62 | Progressive dents | O | Partial | Paint scorches on the last heart |
| 63 | Cracked windshield | O | Not started | |
| 64 | Broken side windows | O | Not started | |
| 65 | Broken headlights | O | Not started | |
| 66 | Broken taillights | O | Not started | |
| 67 | Detached bumpers | O | Partial | Chunks in the car's colours fly off on each hit |
| 68 | Detached doors | O | Not started | |
| 69 | Hanging panels | O | Not started | |
| 70 | Wheel detachment | O | Not started | |
| 71 | Tyre punctures | O | Not started | |
| 72 | Flat tyres | O | Not started | |
| 73 | Engine smoke | I | Done | When at half hearts or less |
| 74 | Engine fire | I | Done | On the last heart |
| 75 | Fuel leak | O | Not started | |
| 76 | Oil leak | O | Not started | |
| 77 | Destruction stages | I | Done | 4 smoke stages (white, grey, black, black + fire), then a burnt wreck |
| 78 | Explosions | C | Done | |
| 79 | Persistent wrecks | I | Done | Wrecks stay for a few seconds |
| 80 | Repairable components | O | Partial | Whole-car repair at Gas & Repair |

## 5. Special vehicles
| # | Feature | Pri | Status | Notes |
|---|---|---|---|---|
| 81 | Time-travel vehicle | I | Partial | Time Machine jumps back 10 seconds; no eras yet |
| 82 | Flying car | I | Done | Sky Car: wings unfold, wheels fold |
| 83 | Hover car | I | Done | |
| 84 | Amphibious car | O | Done | Hover Car and Speedboat |
| 85 | Submarine | E | Not started | |
| 86 | Rocket car | I | Done | |
| 87 | Robot transformation | E | Not started | |
| 88 | Armoured transformation | I | Done | Transformer |
| 89 | Invisible car | I | Done | Ghost Car |
| 90 | Teleporting car | I | Done | Blinker |
| 91 | Magnetic car | O | Not started | |
| 92 | Gravity car | E | Not started | |
| 93 | Monster truck transformation | O | Partial | Monster Truck exists; it doesn't transform |
| 94 | Rocket jump | O | Partial | Hover Jump and Stomp |
| 95 | Energy shield | O | Partial | Armour makes you invulnerable |
| 96 | Drill vehicle | E | Not started | |
| 97 | Tank transformation | E | Not started | |
| 98 | Ice car | O | Done | Frostbite |
| 99 | Fire car | O | Done | Hellfire |
| 100 | Vehicle fusion | E | Not started | |

## 6. Characters
| # | Feature | Pri | Status | Notes |
|---|---|---|---|---|
| 101 | Clothing system | O | Done | Skins set shirt colour, hat, hair, sunglasses and backpack; townspeople draw from a 48-outfit wardrobe |
| 102 | Hairstyles | O | Done | Short, spiky, long, mohawk, bald |
| 103 | Hats | O | Done | Cap, beanie, cowboy hat, crown, headband (plus police caps) |
| 104 | Glasses | O | Done | Sunglasses |
| 105 | Backpacks | O | Done | |
| 106 | Facial expressions | O | Not started | |
| 107 | Idle variations | O | Not started | |
| 108 | Running styles | O | Partial | One procedural run cycle |
| 109 | Jumping styles | O | Not started | No jumping on foot yet |
| 110 | Falling animations | O | Not started | |
| 111 | Ragdoll | E | Not started | |
| 112 | Hard-landing reactions | O | Not started | |
| 113 | Swimming | I | Done | Simple swim |
| 114 | Climbing | E | Not started | |
| 115 | Crawling | E | Not started | |
| 116 | Emotes | O | Not started | |
| 117 | Voice packs | O | Not started | |
| 118 | Personality | O | Not started | |
| 119 | Character mastery | O | Not started | |
| 120 | Unlock cinematics | O | Not started | |

## 7. Character abilities
| # | Feature | Pri | Status | Notes |
|---|---|---|---|---|
| 121 | Speed boost | O | Partial | Run-speed perks on skins |
| 122 | Super jump | O | Not started | |
| 123 | Double jump | O | Not started | |
| 124 | Wall jump | E | Not started | |
| 125 | Invisibility | O | Not started | |
| 126 | Teleport | O | Not started | |
| 127 | Time freeze | O | Not started | |
| 128 | Shield | O | Done | Mint, Chrome: blocks bullets for 6 s (E) |
| 129 | Magnet | O | Done | Gold Rush, Royal: 4x cash pickup reach on foot (always on) |
| 130 | Vehicle hacking | O | Not started | |
| 131 | Police distraction | O | Done | Ninja smoke bomb: police lose track, people scatter |
| 132 | Healing | O | Not started | |
| 133 | Energy pulse | O | Not started | |
| 134 | Slow motion | O | Not started | |
| 135 | Super sprint | O | Done | Dash (Flame, Track Star, Neon): a 0.4 s burst at ~1.8x sprint |
| 136 | Gliding | E | Not started | |
| 137 | Grappling | E | Not started | |
| 138 | Disguise | O | Done | Ghost: new clothes for 10 s, police lose you |
| 139 | Ability combinations | E | Not started | |
| 140 | Ability upgrades | O | Not started | |

## 8. Time travel
| # | Feature | Pri | Status | Notes |
|---|---|---|---|---|
| 141 | Past era | E | Not started | |
| 142 | Present era | E | Done | The current map |
| 143 | Future era | E | Not started | |
| 144 | Ancient era | E | Not started | |
| 145 | Era selection menu | E | Not started | |
| 146 | Animated portal | I | Done | Spinning ring with light and particles |
| 147 | Travel transition | I | Partial | Slow motion, colour drain, lens warp |
| 148 | Temporal energy meter | O | Partial | The ability cooldown bar |
| 149 | Temporal cooldown | I | Done | |
| 150 | Time rewind | I | Partial | Jumps back to a recorded position; doesn't rewind other things |
| 151 | Time echo ghost | O | Not started | |
| 152 | Temporal duplicate | O | Not started | |
| 153 | Time loop missions | E | Not started | |
| 154 | Era police | E | Not started | |
| 155 | Era traffic | E | Not started | |
| 156 | Era collectibles | E | Not started | |
| 157 | Cross-era consequences | E | Not started | |
| 158 | Temporal anomalies | E | Not started | |
| 159 | Time dilation fields | E | Not started | |
| 160 | Temporal bosses | E | Not started | |

## 9. Police AI
| # | Feature | Pri | Status | Notes |
|---|---|---|---|---|
| 161 | Detection cones | C | Done | 65° view cone out to 80 units |
| 162 | Line of sight | C | Done | Buildings block their view |
| 163 | Sound detection | I | Done | They hear you within 35 units; a hard crash while hidden reveals where you are |
| 164 | Police memory | C | Done | Last known position |
| 165 | Search patterns | C | Done | Head to the last sighting, then sweep nearby streets |
| 166 | Roadblocks | I | Done | Police cars only, no barricade props |
| 167 | Spike strips | O | Done | From 3 stars, sometimes instead of a roadblock: half a heart and flat tyres (-38% speed) for 8 s; jump or fly over them |
| 168 | Formations | I | Partial | Some units flank from the sides |
| 169 | Unit replacement | I | Partial | New units keep arriving |
| 170 | Helicopter tracking | I | Done | |
| 171 | Spotlight | O | Done | Helicopter searchlight locks on to you at night, sweeps while searching |
| 172 | Drones | O | Not started | |
| 173 | Radio dialogue | I | Partial | On-screen text, no voice |
| 174 | Difficulty scaling | C | Done | Stars bring SWAT, army, helicopters, tanks |
| 175 | Tactical personalities | O | Partial | Each unit type behaves differently |
| 176 | Patrol routes | O | Not started | |
| 177 | Checkpoints | O | Not started | |
| 178 | Search termination | C | Done | Hidden for 10 seconds = you lose them, one star off |
| 179 | Pursuit statistics | O | Partial | Wrecks, escapes, top stars |
| 180 | Boss vehicles | O | Done | The Juggernaut: black armoured truck at 8 stars (+ every 6 more), 28 health, +1000 when wrecked |

## 10. Civilians and NPCs
| # | Feature | Pri | Status | Notes |
|---|---|---|---|---|
| 181 | Pedestrian crowds | I | Done | Up to 36 townspeople on the sidewalks around the player (Downtown, Suburb, Park); random skin, hair, clothes, some kids; fewer at night and in bad weather |
| 182 | Schedules | O | Not started | |
| 183 | Panic | O | Done | Run away with arms flailing from the player, sirens, very fast cars, gunshots and explosions |
| 184 | Conversations | O | Partial | People who meet stop, face each other and chat with hand gestures for a few seconds (no speech) |
| 185 | Road crossing | O | Done | Cross at corner crosswalks; look both ways, wait for a gap in traffic and for the red light downtown |
| 186 | Avoidance | O | Done | Step around each other; dive out of the way of a car heading at them (80%), or get knocked flat, get up and flee |
| 187 | Driver personalities | O | Partial | Each driver gets a random cruising speed |
| 188 | Pulling over for emergencies | I | Done | Traffic pulls over for sirens |
| 189 | Accident reactions | O | Partial | Drivers honk when bumped; people panic at crashes and explosions |
| 190 | Honking | O | Done | Traffic honks when stuck, at people in the road, and when the player bumps it |
| 191 | Parked-car occupants | O | Not started | |
| 192 | NPC dialogue | O | Not started | |
| 193 | NPC memory | O | Not started | |
| 194 | Security guards | O | Not started | |
| 195 | Garage attendants | O | Not started | |
| 196 | Racing rivals | O | Not started | |
| 197 | Spectators | O | Not started | |
| 198 | Emergency responders | O | Not started | |
| 199 | Evacuation | O | Not started | |
| 200 | Rescue missions | O | Not started | |

## 11. Traffic
| # | Feature | Pri | Status | Notes |
|---|---|---|---|---|
| 201 | Multiple lanes | C | Partial | 2 lanes each way |
| 202 | Lane changing | O | Partial | Traffic pulls into the other lane to get round a stopped car (not for overtaking slow cars) |
| 203 | Merging | O | Not started | |
| 204 | Traffic lights | I | Done | Downtown junctions |
| 205 | Light timing by density | O | Not started | |
| 206 | Pedestrian signals | O | Partial | People wait for the cross traffic to get a red light (no walk-signal model) |
| 207 | Roundabouts | O | Not started | |
| 208 | Highway traffic | O | Not started | |
| 209 | Congestion | O | Partial | Cars queue behind each other |
| 210 | AI accidents | O | Partial | Hard crashes leave cars disabled and smoking |
| 211 | Emergency priority | I | Done | |
| 212 | Honking | O | Done | See 190 |
| 213 | Parking AI | O | Not started | |
| 214 | Reversing | O | Done | Traffic stuck behind something for 6 s backs up with the wheels turned, then tries again |
| 215 | Density zones | O | Not started | |
| 216 | Weather response | O | Done | Traffic slows in rain, snow and fog |
| 217 | Fewer cars at night | O | Done | Traffic drops to 55% at night |
| 218 | Vehicle variety | I | Done | Chosen by district: taxis and buses downtown, SUVs and family cars in the suburbs, pickups on farms and in the desert |
| 219 | Despawning | C | Done | No pooling yet |
| 220 | Traffic debug view | O | Not started | |

## 12. World
| # | Feature | Pri | Status | Notes |
|---|---|---|---|---|
| 221 | Residential district | C | Done | Suburbs |
| 222 | Downtown | C | Done | |
| 223 | Industrial district | O | Done | Harbour strip: the two coastal block rows west of centre; warehouses, container yards, gantry cranes |
| 224 | Airport | O | Done | A desert airfield with runway markings, hangar and control tower; a jet waits on the runway |
| 225 | Harbour | O | Not started | |
| 226 | Mountains | O | Not started | |
| 227 | Forest | O | Partial | Parks with trees |
| 228 | Desert | I | Done | Mesas, cacti, rocks |
| 229 | Snow region | O | Not started | |
| 230 | Coast | O | Partial | Lakes, no beaches |
| 231 | Tunnels | O | Not started | |
| 232 | Parking structures | O | Not started | |
| 233 | Rooftop routes | E | Not started | |
| 234 | Secret facilities | E | Not started | |
| 235 | Enterable buildings | E | Not started | |
| 236 | Interiors | E | Not started | |
| 237 | Elevators | E | Not started | |
| 238 | Construction sites | O | Partial | Roadworks with cones, barriers and signs; no machinery |
| 239 | Hidden shortcuts | O | Not started | Lots are open, so you can cut across them |
| 240 | District discovery | O | Not started | |

## 13. Weather
| # | Feature | Pri | Status | Notes |
|---|---|---|---|---|
| 241 | Dynamic rain | I | Done | Rain changes during runs (Dynamic weather) or can be pinned in Settings |
| 242 | Heavy rain | I | Done | Storm: heavier rain, more fog, less grip |
| 243 | Thunderstorms | O | Done | Lightning flashes with thunder |
| 244 | Dynamic fog | O | Done | Fog blends in and out |
| 245 | Morning mist | O | Not started | |
| 246 | Snowfall | O | Done | Snowfall |
| 247 | Snow cover | O | Done | Ground, roofs and trees turn white as snow settles |
| 248 | Ice roads | O | Done | Snow and ice make every car slide more |
| 249 | Sandstorms | O | Done | Orange haze and blowing sand |
| 250 | Wind gusts | O | Not started | |
| 251 | Tornadoes | E | Not started | |
| 252 | Earthquakes | E | Not started | |
| 253 | Heatwaves | O | Not started | |
| 254 | Day/night cycle | C | Done | Streetlights, lit windows, headlights |
| 255 | Sunrise and sunset | I | Done | |
| 256 | Wet road reflections | O | Partial | Wet roads turn dark and glossy; no reflection probes |
| 257 | Puddles | O | Not started | |
| 258 | Mud on cars | O | Not started | |
| 259 | Weather-aware traffic | O | Done | Same as 216 |
| 260 | Weather forecast | O | Not started | |

## 14. Water
| # | Feature | Pri | Status | Notes |
|---|---|---|---|---|
| 261 | Boat collection | O | Partial | One speedboat |
| 262 | Boat acceleration | I | Done | |
| 263 | Boat steering | I | Done | |
| 264 | Boat drifting | O | Partial | Uses the car drift |
| 265 | Boat wakes | O | Done | Spray behind the boat |
| 266 | Splashes | I | Done | |
| 267 | Boat damage | O | Not started | |
| 268 | Boat sinking | O | Not started | Cars sink; boats don't |
| 269 | Water rescues | O | Not started | |
| 270 | Police boats | O | Not started | Police can't follow you onto water |
| 271 | Harbour patrols | O | Not started | |
| 272 | Swimming | I | Done | |
| 273 | Diving | E | Not started | |
| 274 | Underwater collectibles | E | Not started | |
| 275 | Underwater caves | E | Not started | |
| 276 | Underwater visuals | E | Not started | |
| 277 | Submarines | E | Not started | |
| 278 | Amphibious switching | O | Done | Hover Car |
| 279 | Ferries | O | Not started | |
| 280 | Changing water level | E | Not started | |

## 15. Aircraft
| # | Feature | Pri | Status | Notes |
|---|---|---|---|---|
| 281 | Aircraft collection | O | Partial | Jet, UFO, Helicopter and Sky Car |
| 282 | Runway acceleration | O | Not started | Arcade take-off is instant |
| 283 | Lift-based take-off | O | Not started | |
| 284 | Landing | O | Partial | Lands once over clear ground |
| 285 | Banking | O | Not started | |
| 286 | Pitch | O | Not started | |
| 287 | Roll | O | Not started | |
| 288 | Yaw | O | Done | Steering |
| 289 | Aircraft damage | O | Not started | |
| 290 | Engine failure | O | Not started | |
| 291 | Helicopter flight | O | Partial | Flyable, arcade style |
| 292 | Rooftop landing | E | Not started | |
| 293 | Gliders | O | Not started | |
| 294 | Parachutes | O | Not started | |
| 295 | Wingsuits | E | Not started | |
| 296 | Sky collectibles | O | Not started | |
| 297 | Air races | O | Not started | |
| 298 | Police helicopter AI | I | Done | |
| 299 | Background air traffic | O | Not started | |
| 300 | Aircraft garage | O | Not started | Aircraft are parked around the map |

## 16. Interactive objects
| # | Feature | Pri | Status | Notes |
|---|---|---|---|---|
| 301 | Breakable streetlights | O | Not started | |
| 302 | Breakable signs | O | Done | Roadwork signs |
| 303 | Breakable fences | O | Done | Farm fences |
| 304 | Glass storefronts | O | Not started | |
| 305 | Movable bins | O | Done | Bins, cones and hydrants get knocked flying |
| 306 | Shipping containers | O | Done | Stacked 1-3 high in the container yards (solid) |
| 307 | Garage doors | O | Not started | |
| 308 | Security gates | O | Not started | |
| 309 | Elevator platforms | E | Not started | |
| 310 | Drawbridges | E | Not started | |
| 311 | Railway crossings | O | Not started | |
| 312 | Trains | O | Not started | |
| 313 | Falling construction objects | O | Not started | |
| 314 | Industrial machinery | O | Partial | Gantry cranes (static) |
| 315 | Switches | O | Not started | |
| 316 | Security cameras | O | Not started | |
| 317 | Alarm panels | O | Not started | |
| 318 | Billboards | O | Not started | |
| 319 | Road barriers | O | Done | |
| 320 | Movable ramps | O | Not started | Ramps are fixed |

## 17. Power-ups
| # | Feature | Pri | Status | Notes |
|---|---|---|---|---|
| 321 | Nitro pickup | I | Done | Power-up crate: full nitro (cash stacks also refill some) |
| 322 | Invincibility | O | Partial | Transformer armour |
| 323 | Police confusion | I | Done | Cloak, Blink and Time Jump make them lose you |
| 324 | EMP pulse | O | Done | Crate: police cars within 50 m die for 5 s |
| 325 | Shockwave | O | Done | Monster Truck stomp |
| 326 | Magnet | O | Done | Crate: 12 s cash magnet (and the Gold Rush / Royal skins on foot) |
| 327 | Time slowdown | O | Partial | Global slow motion during Time Jump |
| 328 | Time freeze | O | Not started | |
| 329 | Teleport | I | Done | |
| 330 | Decoy clone | O | Not started | |
| 331 | Smoke screen | O | Done | Ninja skin smoke bomb (on foot) |
| 332 | Oil slick | O | Done | Crate: 4 s oil trail that spins out pursuers |
| 333 | Repair pickup | I | Done | Heart pickups and Gas & Repair stations |
| 334 | Jump pickup | O | Not started | |
| 335 | Speed pickup | O | Not started | |
| 336 | Shield pickup | O | Done | Crate: 8 s no damage |
| 337 | Energy collection | O | Not started | |
| 338 | Ability overcharge | O | Not started | |
| 339 | Random power-up boxes | O | Done | 3 "?" crates on roads nearby (on the minimap); prize rolled on pickup |
| 340 | Power-up stacking | E | Not started | |

## 18. Missions
| # | Feature | Pri | Status | Notes |
|---|---|---|---|---|
| 341 | Survival missions | C | Done | Survive quests |
| 342 | Escape missions | I | Done | "Lose the police" quest |
| 343 | Delivery missions | O | Not started | |
| 344 | Time trials | O | Partial | Timed modes (Blitz 90 s, Wrecking Crew 60 s, Drift King 90 s) with a countdown; no checkpoint races yet |
| 345 | Drift missions | O | Done | Drift King mode: 90 s, no police, drift score with medals |
| 346 | Jump missions | O | Partial | "Hit N ramps" quest |
| 347 | Precision driving | O | Not started | |
| 348 | Off-road missions | O | Not started | |
| 349 | Convoy protection | O | Not started | |
| 350 | Police career | E | Not started | |
| 351 | Vehicle theft | O | Not started | |
| 352 | Rescue missions | O | Not started | |
| 353 | Treasure hunts | O | Not started | |
| 354 | Time-travel missions | E | Not started | |
| 355 | Boss pursuits | O | Not started | |
| 356 | Randomized missions | I | Done | 9 quest templates that get harder |
| 357 | Daily missions | I | Done | Daily challenge: the same mode, car, twist and city for everyone each day; pays once, streak reward up to $600, free skin spin every 7 days |
| 358 | Weekly missions | O | Not started | |
| 359 | Mission replay | O | Done | Retry keeps the mode (and the daily challenge) |
| 360 | Medals | O | Done | Bronze/silver/gold per mode ($150/$300/$600) on the MODES screen; Classic medals paid for old bests |

## 19. Game modes
| # | Feature | Pri | Status | Notes |
|---|---|---|---|---|
| 361 | Classic chase | C | Done | |
| 362 | Free roam | I | Done | No police, keep the cash you find |
| 363 | Practice mode | O | Not started | |
| 364 | Endless survival | C | Done | Unlimited stars |
| 365 | Police mode | E | Not started | |
| 366 | Racing mode | O | Not started | |
| 367 | Off-road mode | O | Not started | |
| 368 | Destruction mode | O | Done | Wrecking Crew: monster truck, wrecks add time |
| 369 | Stunt mode | O | Not started | |
| 370 | Time-travel campaign | E | Not started | |
| 371 | Boss chase | O | Not started | |
| 372 | Hide-and-seek | O | Not started | The search AI exists to build on |
| 373 | Convoy mode | O | Not started | |
| 374 | Delivery career | O | Not started | |
| 375 | Random challenge mode | O | Done | The daily challenge (seeded by the date) |
| 376 | Sandbox mode | O | Not started | |
| 377 | Hardcore mode | O | Not started | |
| 378 | One-life mode | O | Not started | |
| 379 | Co-op | E | Not started | Multiplayer stays last |
| 380 | Spectator mode | E | Not started | |

## 20. Economy and progression
| # | Feature | Pri | Status | Notes |
|---|---|---|---|---|
| 381 | Multiple currencies | O | Not started | One currency (cash) |
| 382 | Vehicle prices | C | Done | |
| 383 | Character prices | O | Partial | Skins come from the skin machine |
| 384 | Rarity | I | Done | Vehicles and skins |
| 385 | Vehicle collection bonuses | O | Partial | "Own 5 vehicles" achievement |
| 386 | Character collection bonuses | O | Partial | "Own 8 skins" achievement |
| 387 | Vehicle mastery | O | Done | Per garage car: distance and wrecks earn mastery XP; bronze/silver/gold pay $200/$400/$800; shown on the garage card |
| 388 | Character mastery | O | Not started | |
| 389 | Driving skill rating | O | Not started | |
| 390 | Player levels / XP | I | Done | XP from every run (score/8 + wrecks + escapes); level-up pays cash, free skin spin every 5 levels; older saves start with XP for past play |
| 391 | Unlockable garages | O | Not started | |
| 392 | Garage decoration | O | Not started | |
| 393 | Daily login rewards | I | Done | 7-day streak |
| 394 | Achievement rewards | I | Done | 12 achievements |
| 395 | Seasonal rewards | O | Not started | |
| 396 | Reward history | O | Not started | |
| 397 | Vehicle trade-in | O | Not started | |
| 398 | Duplicate protection | O | Partial | Duplicate skins refund cash |
| 399 | Player statistics | I | Done | Stats screen |
| 400 | Completion percentage | O | Done | Cars, skins, achievements, medals and mastery; on the main menu and stats |

## 21. Map and navigation
| # | Feature | Pri | Status | Notes |
|---|---|---|---|---|
| 401 | Full world map | I | Done | M or Tab: whole island, turned to match the camera |
| 402 | Minimap | I | Done | Round minimap, turned to match the camera |
| 403 | GPS navigation | O | Not started | |
| 404 | Route recalculation | O | Not started | |
| 405 | Police markers | I | Done | Police on minimap and map (flashing) |
| 406 | Mission markers | I | Partial | Edge arrows to vehicles and repair |
| 407 | Garage markers | O | Done | Gas & Repair on the map, and an arrow when hurt |
| 408 | Collectible markers | O | Not started | |
| 409 | Fast travel | O | Not started | |
| 410 | Map zoom | O | Not started | |
| 411 | Map rotation | O | Not started | |
| 412 | Map filters | O | Not started | |
| 413 | Underground map | E | Not started | |
| 414 | District labels | O | Not started | |
| 415 | Road closures | O | Not started | |
| 416 | Route difficulty | O | Not started | |
| 417 | Scenic spots | O | Not started | |
| 418 | Custom waypoints | O | Not started | |
| 419 | Exploration percentage | O | Not started | |
| 420 | Map events | O | Not started | |

## 22. Camera
| # | Feature | Pri | Status | Notes |
|---|---|---|---|---|
| 421 | Dynamic chase camera | C | Done | Zooms out with speed |
| 422 | Drift camera | O | Not started | |
| 423 | Collision shake | C | Done | |
| 424 | First-person camera | E | Deferred | Needs car interiors; doesn't fit the isometric style |
| 425 | Third-person rear camera | O | Not started | Could be an optional camera mode |
| 426 | Hood camera | E | Deferred | |
| 427 | Bumper camera | E | Deferred | |
| 428 | Roof camera | E | Deferred | |
| 429 | Reversing camera | E | Deferred | |
| 430 | Cinematic entry | O | Not started | |
| 431 | Cinematic exit | O | Not started | |
| 432 | Time-travel orbit camera | O | Not started | |
| 433 | Transformation camera | O | Not started | |
| 434 | Helicopter camera | O | Not started | |
| 435 | Photo mode | O | Not started | |
| 436 | Speed zoom / FOV | I | Done | Orthographic zoom-out |
| 437 | Obstruction handling | C | Done | Buildings in the way turn see-through |
| 438 | Camera sensitivity | O | Not started | |
| 439 | Replay camera | O | Not started | |
| 440 | Slow-motion moments | O | Partial | Time Jump only |

## 23. Graphics
| # | Feature | Pri | Status | Notes |
|---|---|---|---|---|
| 441 | Paint reflections | O | Not started | No reflection probes |
| 442 | Dirt on cars | O | Not started | |
| 443 | Wet cars | O | Not started | |
| 444 | Tyre smoke | C | Done | |
| 445 | Sparks | I | Done | On crashes |
| 446 | Exhaust flames | O | Done | Nitro and rocket flames |
| 447 | Engine heat distortion | O | Not started | |
| 448 | Heat haze | O | Not started | |
| 449 | Temporal distortion | O | Done | Colour drain, colour fringing, lens warp |
| 450 | Portal effects | O | Done | |
| 451 | Transformation effects | O | Done | Sparks and energy |
| 452 | Destruction dust | O | Done | |
| 453 | Glass shattering | O | Not started | |
| 454 | Water reflections | O | Partial | Custom water shader with glint and fresnel |
| 455 | Underwater effects | E | Not started | |
| 456 | Neon reflections | O | Not started | |
| 457 | Light beams in fog | O | Not started | |
| 458 | Swaying vegetation | O | Not started | |
| 459 | Shadow quality | I | Done | Set by graphics preset |
| 460 | Graphics presets | C | Done | Low to Ultra |

## 24. Audio
| # | Feature | Pri | Status | Notes |
|---|---|---|---|---|
| 461 | Per-vehicle engine sound | I | Partial | 6 engine types |
| 462 | RPM-based pitch | C | Done | |
| 463 | Turbo sounds | O | Not started | |
| 464 | Gear-shift sounds | O | Partial | Pitch drops at each shift |
| 465 | Backfire pops | O | Not started | |
| 466 | Tyre squeal | C | Done | |
| 467 | Surface tyre sounds | O | Not started | |
| 468 | Material collision sounds | O | Partial | Light and heavy impacts |
| 469 | Interior audio | E | Deferred | No interior view |
| 470 | Window-open audio | E | Deferred | |
| 471 | Police radio | I | Partial | Text only |
| 472 | Siren variety | O | Partial | Pitch varies per car |
| 473 | Dynamic music | I | Partial | Separate menu and chase tracks; no intensity layers |
| 474 | District ambience | O | Partial | One city ambience |
| 475 | Weather ambience | O | Done | Rain and wind sounds |
| 476 | Time-travel sounds | O | Done | |
| 477 | Character voice reactions | O | Not started | |
| 478 | Damage rattles | O | Not started | |
| 479 | Doppler effect | O | Not started | Turned off; teleports made it pop |
| 480 | Audio accessibility | I | Partial | Volume settings; no subtitles |

## 25. Technical
| # | Feature | Pri | Status | Notes |
|---|---|---|---|---|
| 481 | Modular vehicle architecture | C | Partial | Car physics, player and police are separate; abilities are modular; audio lives in PlayerCar |
| 482 | Vehicle database | I | Done | Resources/GameCatalog asset, editable in the Inspector, validated |
| 483 | Character database | I | Partial | Skins are in the catalog; no separate characters yet |
| 484 | Ability framework | C | Done | VehicleAbility base class |
| 485 | Mission framework | I | Partial | Quest templates live in the catalog |
| 486 | World event framework | O | Not started | |
| 487 | Game state machine | C | Done | Title, playing, paused, ended |
| 488 | Object pooling | I | Partial | Particles pooled; cars aren't |
| 489 | World streaming | E | Not started | The map is small enough to load whole |
| 490 | Distance-based AI updates | I | Not started | |
| 491 | LOD management | O | Not started | |
| 492 | Occlusion culling | O | Not started | |
| 493 | Save migration | C | Done | Save format v2; old saves load |
| 494 | Multiple save slots | O | Not started | |
| 495 | Automatic backups | I | Done | Safe write via temp file, keeps a .bak, falls back to it if the save is damaged |
| 496 | Cloud saves | O | Not started | Steam Cloud at release |
| 497 | Developer debug menu | I | Done | F1 in the Editor and dev builds |
| 498 | Physics telemetry | O | Done | F2: speed, gear, slip, grip, pursuit state, weather |
| 499 | Automated tests | I | Partial | 16 edit-mode tests (content, saves, progression, world, police sight); no play-mode tests yet |
| 500 | Performance benchmarks | I | Partial | F2 shows FPS and memory; no benchmark scene |

## In the game but not in the 500 list
- Escape Road–style isometric camera, unlimited wanted stars, hearts and heart pickups, cash stacks, nitro
- Get out and into any vehicle (Space); cars that drive into water sink and you swim out
- Pursuit units: Police, SWAT, army Humvees, tanks (which flatten other cops), helicopters
- Farm and park districts, lakes with a water shader, streetlamps
- Skin machine (500 cash spin) with skin perks
- WANTED-poster game-over screen
- Mouse steering (hold left button)
- Garage: stat bars compared with your current car, buy confirmation, sort and filter, turntable preview

## Added overnight 2026-12-03 → 04 (see DEFECTS.md D87–D120 for details)
- **World:** railway with level crossings and freight trains · motorbikes · golden gnome collectibles (30) · boost pads · speed cameras · car washes · explosive gas stations · river mega ramps · neon signs and tower crowns at night
- **Police:** surveillance drones (7+ stars) · K-9 dogs when you're on foot · spike strips with roadblocks · helicopter searchlight beam · the Police Chief's gold cruiser · fog/sandstorms hide you
- **Events:** tornado · meteor shower · bank job (earlier) · taxi fares · street races against a rival
- **Modes/meta:** Time Trial mode · weekly challenge · achievement pop-ups (34 achievements) · WANTED poster screen · paint shop · photo mode (P while paused) · key rebinding (Settings > Controls)
- **More (rounds 4-7):** speed cameras · the Police Chief's gold cruiser · street races vs a rival · garage test drives · stunt jumps with slow-mo · ambulances and fire engines · lightning strikes in storms · hideout garages · bounty hunters at 10+ stars · Disco Van and Mole Drill crate cars · fog/sandstorms hide you
- **Feel/sound:** near-miss bonuses · horn (H) with a different horn per vehicle · turbo, blow-off and backfire sounds · gravel skids off-road · chase music that gets more intense with the stars
- **Rounds 8-12 (early morning 2026-12-04, D134–D157):** December holiday theme (tree, street lights, gifts) · first-run tips · HOW TO PLAY screen · combo meter + police pile-ups · snowball volley power-up · stars graph on the WANTED poster · radio stations (R) · radio chirp · drive-in cinema hideout · tyre smoke colours · bus jumps · daily reward week dots · concrete barriers at 6+ stars · siren Doppler · black ice in snow · midnight fireworks · cash rain · star milestone bonuses · car alarms · pigeon flocks

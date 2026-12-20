# Escape — overnight roadmap (started 2026-12-03, ~10 h unattended)

The user said: keep adding features for ~10 hours, don't stop. Each round: pick the first
unchecked item, build it, test it in Play mode (screenshot), run tests, build the exe, copy
to Desktop, log it in DEFECTS.md, tick it here. Every 2-3 rounds run a review workflow on
the new code and fix what it confirms.

## Save safety (every round)
Tools live in `C:\Users\7800X3D\Projects\GameBack\.esc-tools\` (play.sh, stop.sh, build.cs) with the
save backup in `.esc-tools\save_backup\`. (They used to be in /tmp, which got wiped between sessions -
if /tmp/esc is empty again: `mkdir -p /tmp/esc && cp .esc-tools/{play.sh,stop.sh,build.cs} /tmp/esc/`.)
1. `play.sh` - if `%USERPROFILE%\AppData\LocalLow\GameBack\Escape\save.json` differs from the backup,
   the user played: it copies the CURRENT save (+ .bak, + a dated copy) over the backup. Then it enters
   Play mode, waits for `isPlaying`, sets `Escape.SaveData.Folder = <temp>\EscapeTestSave` and prints
   `SAFE ...` (or `ABORT`). Never eval anything in Play mode unless it printed SAFE.
2. `stop.sh` - leaves Play mode, `cmp`s the real save with the backup and restores it if a test changed it.
3. If Unity is closed: `unity open <project>` then `unity status --until-ready --project-path <project>`;
   if the scene is empty, `unity command scene open --path Assets/Scenes/Main.unity`.
4. Never edit scripts while in Play mode. Use literal (index/substr) perl edits or the Edit tool.
5. Build: `unity command script eval --file .esc-tools/build.cs` twice, then
   `cp -rf ../Builds/Escape/. /c/Users/7800X3D/Desktop/Escape/` (only if Escape.exe is not running).

## Backlog (in order)
- [x] Trains: a railway line across the map with level crossings (barriers + lights), trains that smash anything on the tracks
- [x] Paint shop: change any owned car's colour and finish in the garage (cash)
- [x] Motorbike map vehicles: fast, fragile, lean in turns; one in each district
- [x] Police drones at 7+ stars: small fast flyers that spot you (reveal) and buzz overhead
- [x] Time Trial mode: checkpoint rings across the city, medals by time
- [x] Collectibles: 30 hidden golden gnomes across the map, counter in stats, reward per 10
- [x] Tornado weather event: a moving twister that flings cars and cops
- [x] Nitro boost pads on highways/long straights
- [x] Car horn (H) that scares pedestrians and makes traffic move over
- [x] Achievement toast/screen polish + 5 new achievements for the new features
- [x] Sound polish: turbo whistle, backfire pops on gear change, tyre squeal by surface
- [x] Neon night district lighting (downtown signs glow at night)
- [x] Wanted-level music intensity layers (more drums at higher stars)
- [x] Photo mode (P while paused: free camera, hide HUD, screenshot to Pictures)
- [x] Review workflow over everything above, fix confirmed issues

## Backlog round 2 (after the review)
- [x] Stunt bonuses: near-miss with traffic at speed (+score, "NEAR MISS!" chain)
- [x] Police roadblock variety: spike strip + cars, and a helicopter spotlight at night
- [x] Garage turntable (already existed: the car spins in the showroom)
- [x] Weekly challenge: a harder 7-day seeded challenge with a bigger payout
- [x] Destructible gas station: ram the pumps -> big explosion that wrecks nearby cops (cooldown per station)
- [x] Car wash in each district: drive through to clean fire/scorch and lose 1 star (once per run each)
- [x] Settings: key rebinding for the main controls (steer, nitro, drift, power, horn)
- [x] Review workflow over round 2

## Done this session
- Bank Job, Meteor shower, Giant donut signs (+ review fixes)

## Backlog round 3
- [x] Police K-9 units on foot: when you're on foot at 3+ stars, dogs chase you (fast, knock you down)
- [x] Taxi side-job: pick up a waving pedestrian, drop them at a marker for cash (Free Roam + Chase)
- [x] Ramps: big stunt ramps over the river (jump the water)
- [x] Wanted poster in the menu: shows your best run's stats like a poster
- [x] Car horn melodies per car (ice-cream truck jingle, clown honk, airhorn on trucks)
- [x] Review workflow over round 3

## Backlog round 4
- [x] Speed traps: roadside speed cameras; blast past fast for score ("SPEED TRAP 212 KM/H +212"), personal best per camera
- [x] Police Chief: a gold-trimmed cruiser joins once per run at 4+ stars; wreck it for +1000 and a dispatch meltdown
- [x] Street race challenge: a rival car flashes its lights at you; race it to a finish flag for cash (Chase/Free Roam)
- [x] Sandstorm (already existed) - fog/sandstorm now cut police sight (orange haze, low visibility, police lose you faster)
- [x] Review workflow over round 4

## Backlog round 5
- [x] Ambulance & fire truck traffic with sirens that also make traffic pull over (city life)
- [x] Neon flicker at dusk + streetlights flicker on at dusk
- [x] Hidden "stunt jumps": 8 marked unique jumps (off buildings/piers) with slow-mo + bonus the first time
- [x] Garage "test drive": try a car you don't own for 30 s in Free Roam
- [x] Review workflow over round 5

## Backlog round 6
- [x] Hideout garages: roller-door garages around town; drive in while not seen up close -> door shuts, police lose you (each once per run)
- [x] Lightning strikes in storms: bolts hit near the chase, wrecking cops caught under them (warning flash first)
- [x] Bounty hunters at 10+ stars: black unmarked SUVs (not police) that ram hard and ignore evasion
- [x] Review workflow over round 6

## Backlog round 7
- [x] Performance check with everything on (8 stars, storm, night): keep 200+ fps in the editor; fix hot spots
- [x] New crate car: Disco Van - DISCO BALL power: police within 30 m are dazzled (spin out, lose you for 3 s), party lights
- [x] New crate car: Mole Drill - BURROW power: dives underground for 3 s (invisible, passes under everything), pops up in a dirt burst
- [x] Review workflow over round 7

## Backlog round 8
- [x] Holiday season (December only): string lights on suburb houses, a big decorated tree downtown, gift boxes to collect for cash
- [x] First-run hints: short on-screen tips the first few runs (steer, drift, nitro, get out, power, horn)
- [x] HOW TO PLAY screen in the menu (controls + what the icons and pickups mean)
- [x] Review workflow over round 8

## Backlog round 9
- [x] Snowball volley power-up crate: throw snowballs (E) that spin out cops (December flavour)
- [x] Cops crash into each other: police cars that collide at speed both take damage (chain pile-ups, +bonus)
- [x] Combo meter: chaining wrecks/near misses/jumps within 4 s multiplies the bonus (x2..x5)
- [x] Run summary graph on the game-over poster: stars over time sparkline
- [x] Radio station toggle: R cycles three synth music styles during a run
- [x] Review workflow over round 9

## Backlog round 10
- [x] Drive-in cinema lot: a giant screen in the desert playing a looping cartoon; parking there at night blinds police for a moment
- [x] Police dispatch radio chirp: short synthesized "radio chirp" sound before each radio message
- [x] Tyre smoke colour in the paint shop (cash)
- [x] Bus jump: drive up the back of a bus - drive up a parked bus as a ramp
- [x] Daily login streak calendar on the home screen (7 dots)
- [x] Review workflow over round 10

## Backlog round 11
- [x] Police barricades at 6+ stars: drop concrete barriers across the road ahead
- [x] Ice patches in snow weather: slippery blue patches on roads
- [x] Fireworks at midnight (game clock) with a bonus for driving under them
- [x] Cop car sirens with Doppler pitch shift as they pass
- [x] (dropped) Ghost replay - Time Trial courses are random each run, so an old line would not match
- [x] Review workflow over round 11 (ghost replay still to do)

## Backlog round 12
- [x] Cash rain event (15 s of extra cash stacks)
- [x] Star milestones (5/10/15/20 stars pay out)
- [x] Car alarms on parked cars
- [x] Pigeon flocks in the parks
- [x] Final review of alarms + pigeons + milestones
- [x] Review workflow over cash rain + fireworks

## Backlog round 13
- [x] Dispatch chatter (silly police radio lines)
- [x] "NEW BEST!" moment mid-run
- [x] Speedometer redline above 250 km/h

## Ideas for next time
- [x] Toast queue (two toasts at once no longer overwrite each other)
- [ ] Measure fps in the built exe (editor holds ~230 at 10 stars)
- [ ] Listen-test all synthesized sounds (radio stations, chirp, horns, doppler)

## Backlog round 14 (user: "I SAY KEEP CODING", 09:30)
- [x] Getaway extraction: at 8+ stars a friendly helicopter lands at a marker; reach it to end the run in style with a big bonus
- [x] Fruit/hot-dog carts on downtown pavements that explode into food when hit
- [x] Seagull flocks at the harbour and docks (scatter like the pigeons)
- [x] Police tow trucks that come and haul wrecked cop cars away
- [x] Rival gang cars at 4+ stars that ram the police too (chaos)
- [x] Review workflow over round 14

## Backlog round 15
- [x] Street performers / buskers downtown that pedestrians crowd around
- [x] Billboard smash: some roadside billboards can be driven through for +100 (they topple)
- [x] Police PIT manoeuvre at 5+ stars: cruisers try to clip your rear corner to spin you
- [x] Nitro refill canisters that drop from wrecked SWAT vans
- [x] Weather radar on the full map (shows storms/sandstorms coming)
- [x] Review workflow over round 15 (clean; one hardening tweak)

## Backlog round 16
- [x] Water towers in the farmland you can knock down: they burst and flood the road (cops skid in the puddle)
- [x] Police roadblock "stingers" thrown by officers standing at junctions at 7+ stars (spinning chain you can dodge)
- [x] Getaway driver ratings: end-of-run letter grade (S/A/B/C/D) on the poster from wrecks, near misses, air time and stars
- [x] Sky-diver drop: a plane flies over at random and drops a parachute crate with cash you have to catch where it lands
- [x] Night-time police spotlight sweeps from the station rooftops (stay out of the beams or gain heat)
- [x] Review workflow over round 16 (two passes, all confirmed issues fixed)

## Backlog round 17 (user: "more feature keep going")
- [x] Wrecking-ball crane (industrial zone - the docks are only small jetties): drive under it to set it swinging and flatten chasing cops
- [x] Sky cash (cars cannot land on roofs, so: cash floating at the top of ramp jumps, only reachable in the air)
- [x] Drawbridge on the river that lifts every few minutes - jump the gap for a big bonus
- [x] Neon "drift zones" downtown: painted squares that pay double drift points while you're in them
- [x] Rainbow road after a storm: a short-lived rainbow arch you can drive under for a lucky bonus
- [x] Review workflow over round 17 (two passes, all confirmed issues fixed)

## Backlog round 18
- [x] (dropped) Pizza delivery - the taxi job already plays exactly like this
- [x] Street parade (floats + drummers) that blocks a road for a minute - police get stuck behind it
- [x] Golden car: a rare gold traffic car; ram it for a cash bonus (and +1 star in a chase)
- [x] Bowling pins: giant sets of pins in open lots - strike them all for +300
- [x] Phone-in tip-offs: random "a witness reports..." radio calls that put a cop on your last turn unless you change direction
- [x] Review workflow over round 18 (parade, golden car, bowling reviewed and fixed; tip-offs tested both ways but not in the review)

## Backlog round 19
- [x] Fire hydrants (already burst) now gush for 8 s and flood the kerb lane - cops driving through lose control
- [x] Ice-cream van that roams the suburbs playing a jingle: tailgate it for a few seconds for a free nitro "scoop"
- [x] Roadworks with a steamroller: a slow steamroller on a coned-off lane that flattens any cop it rolls over
- [x] News blimp over the city in police runs: its big screen shows your wanted stars and a live "BREAKING: CHASE" ticker
- [x] Junkyard car-crusher pile in the desert: drive up the stack of wrecks and over the top for a big jump bonus
- [x] Review workflow over round 19 (14 confirmed issues fixed and re-tested)

## User bug round (2026-12-16) - done, D195-D201
- [x] FPS setting made the screen flash
- [x] Settings text said "like Escape Road"
- [x] Cars stacked on top of each other
- [x] Bridge glitch (SPACE in a boat at a bridge put you on the road) - really fixed this time, 9 cases tested
- [x] Nitro too OP
- [x] Review workflow over the fixes (10 confirmed issues fixed)
Rule from this round: a user-reported bug is only "Fixed" after reproducing it (or its exact scenario) in Play mode
and seeing it gone - D77 was logged as fixed from reading the code and made the bridge bug worse.

## Backlog round 20
- [x] Fuel tanker trucks in traffic: ram one (or lure a cop into it) and it goes up in a huge fireball that wrecks police nearby
- [x] Speed zones: marked stretches of road with a target speed - blast through above it for a bronze/silver/gold bonus
- [x] Rings of fire: flaming hoops just past a few jump ramps at night - fly through one for +250
- [x] Ringing phone booths: stop by one for a 60-second mini-job (smash 5 things / reach a marker / lose the cops) that pays cash
- [x] River ferry that shuttles between two docks: drive on, ride across - the police can't follow
- [x] Review workflow over round 20 (two passes: 16 confirmed issues fixed and re-tested)
- [x] Polish: edge-arrow labels (e.g. "HELICOPTER") can overlap the speed box at the bottom left

## Backlog round 21
- [x] Car transporter lorry in traffic with its ramp down: drive up the back and launch off the top deck
- [x] Demolition derby ring in the desert: drive in and survive 60 s against derby cars for cash per wreck
- [x] Police helicopter net at 9+ stars: a chopper drops a net ahead of you - dodge it or lose control for 2 s
- [x] Lowrider hydraulics: tap a key to bounce the car (a small hop that dodges spike strips and scares pedestrians)
- [x] Shooting-star wish at night: a streak crosses the sky now and then - honk while it is visible for a lucky bonus
- [x] Review workflow over round 21

## Backlog round 22
- [x] Armoured cash van in traffic (one at a time): ram it three times and the back doors burst - a trail of cash stacks spills down the road, and the guards call it in (+1 star)
- [x] Circus cannon in a park: drive into the barrel and get fired across the map ("HUMAN CANNONBALL! +250")
- [x] Steam manholes downtown: now and then a cover blows - be on it when it goes and the car is popped into the air (+50), a cop on it spins out
- [x] Tumbleweeds rolling across the desert roads: smash through them for a few points and a combo tick
- [x] Giant football in a park: push it into the goal for a bonus (it resets after a goal)
- [x] Review workflow over round 22

## Backlog round 23
- [x] Toll booths on two long avenues: a striped barrier arm across each lane - smash through one ("TOLL DODGED! +75"), the arm flies off and is put back a minute later
- [x] Oil drums in the industrial zone: knock one over and it spills a slick - police that cross it spin out (+50 each), and so do you
- [x] Airport jet blast: the airliner on the apron runs its engines up now and then - anything behind it is blown down the tarmac (a free boost for you, police flung)
- [x] Water ramps on the river: hit one in a boat for a jump and points
- [x] Cattle crossing on a farm road: a herd ambles across - honk and they trot clear; police wait for them
- [x] Review workflow over round 23

## Backlog round 24
- [x] Dynamite plunger in the desert: drive over the plunger and a rock pile blasts across the road behind you - a wall for the police for 20 s
- [x] Farm windmill: big sails sweep low across a farm track - time your pass; a police car clipped by a sail is flung
- [x] Subway tunnels: two tunnel mouths in town - drive into one and come out of the other (the police lose sight of you)
- [x] Fireworks truck in traffic: ram it and it goes off - rockets everywhere, nearby police dazzled
- [x] Skate-park half-pipe in a park: ride up the walls for air and a trick bonus
- [x] Review workflow over round 24

## Backlog round 25
- [x] Beat the train: cross a level crossing just ahead of the train for a close-call bonus (the closer, the more)
- [x] UFO over a farm field at night: drive into its beam and be lifted and set down somewhere else on the map ("ABDUCTED! +150")
- [x] Pinata in a park: a big paper donkey on a rope - three hits and it bursts in a shower of cash stacks
- [x] Runaway shopping trolleys downtown: they roll along the pavement edge - smash them for a few points and a combo tick
- [x] Mud patch by the farm gates: no grip and flying mud for you, and police cars bog down in it
- [x] Review workflow over round 25

## Backlog round 26
- [x] Giant dominoes in a park: a curving row of twelve man-high dominoes - tip the first and they go down one after another for a rising bonus
- [x] Beehives at the edge of a farm field: knock one over and the swarm goes for the nearest police car, which swerves about blind
- [x] Paint spill downtown: three big puddles from a tipped paint lorry - drive through one and your tyres lay coloured stripes for a while
- [x] Speed bumps on suburban streets: take one fast for a little air and a bonus - the police bounce too
- [x] Bouncy castle in a park: drive in for a big soft bounce and a shower of coloured balls
- [x] Review workflow over round 26

## Backlog round 27
- [x] Pane of glass: two workers carry a big sheet of glass across a downtown street - smash through it (they jump clear) for "CLASSIC! +100"
- [x] Rolling hay bales on the farm roads: knock a round bale and it rolls off down the road, bowling over any police car in its way
- [x] Hanging piano downtown: a piano on a crane hook over the street - drive under it and the rope goes; it lands on whoever is right behind you
- [x] Balloon arch over a street: burst through it for a pop-pop-pop bonus, and a few balloons stay tied to the car for a while
- [x] Scarecrows in a farm field: knock one down and a cloud of crows goes up - the police helicopter loses sight of you for a moment
- [x] Review workflow over round 27

## Backlog round 28
- [x] Desert geyser: it blows every half minute - be on it for big air; a police car over it is tossed
- [x] Parking meters downtown: mow down a row for a spray of coins to grab
- [x] Rail rider: drive along the railway tracks for sparks and a trickle of points - and get off before the train
- [x] Cement mixer in traffic: ram it and it spills wet cement - the police bog down in it and your tyres leave grey tracks
- [x] Scrapyard magnet in the industrial district: a crane magnet over the road that plucks up police cars passing under it
- [x] Review workflow over round 28

## Backlog round 29
- [x] Pinball bumpers in a downtown car park: three big rubber bumpers that fling any car that touches them - bounce off all three for a prize, and watch the police ping about
- [x] Donut ring: a painted circle on a car park - spin the car a full turn inside it for "DONUT!" (more for two and three in a row)
- [x] Slalom: a line of cones down a wide street (and buoys on the river for boats) - weave every gate without touching one for a bonus
- [x] Jump the shark: a fin circles in the river just beyond a water ramp - fly over it off the ramp for "JUMPED THE SHARK!"
- [x] Factory smoke: a bank of chimney smoke drifts across an industrial street now and then - inside it the police cannot see you
- [x] Review workflow over round 29

## Backlog round 30
- [x] Wedding car in traffic: a white car trailing tin cans and ribbons - ram it and the cans scatter across the road and trip the police
- [x] Windsock tunnel: a line of three giant ring-fans in the desert that blow a car along - a free boost, and the police are blown too
- [x] Marching band on a park path: drive through and the players scatter, instruments flying - the tuba lands on a police car
- [x] Drive-in burger bar: pull through the lane in the suburbs for a burger - one heart back, once a run
- [x] Lighthouse on the coast: its beam sweeps the bay at night - a boat caught in it is seen by every police boat
- [x] Review workflow over round 30

## Backlog round 31
- [x] Giant rubber duck in the bay: bump it with a boat and it squeaks and scoots off across the water - police boats bounce off it
- [x] Earthquake crack: now and then the ground shakes and a road splits open for a while - hop it or go round; a police car that drops a wheel in is stuck
- [x] Mirage in the desert: an oasis of palms and a pool that shimmers by the road - and vanishes with a pop when you drive up to it
- [x] Ghost train at night: a glowing phantom train runs down a street where there are no tracks - drive through it for a fright and a prize
- [x] Barnstormer: a barn with both doors open beside a farm road - drive in one end and out the other in a burst of hay and chickens
- [x] Review workflow over round 31

## Backlog round 32
- [x] Buried treasure: a message in a bottle bobs by a pier - pick it up and an X appears on the map; park on the X to dig up a chest of cash
- [x] Red-light runner: jump a red light downtown for a few points - a streak of five without stopping pays big (and the cross traffic is real)
- [x] Giant dice in a park: ram the two big dice and they tumble - a double pays, double six pays a lot
- [x] Birds on a wire: a row of birds on the power line over a farm road - honk as you pass under and they all go up (one leaves a present on a police windscreen)
- [x] Runaway balloons: tear past the balloon seller and the bunch gets loose - follow its shadow and be under it when it comes down
- [x] Review workflow over round 32

## Backlog round 33
- [x] Whale in the bay: now and then a whale surfaces and blows - be over its back in a boat as it comes up and get tossed into the air (police boats too)
- [x] Kite flyer in a park: drive through the string and the kite snags on the car and flies behind it - points for every second it stays up
- [x] Lawn sprinklers in the suburbs: drive through the spray for a rainbow and a few points - it washes paint and cement off the car
- [x] Giant golf ball on a tee: ram it and it flies down the fairway - nearer the flag pays more, in the hole pays a lot
- [x] Giant trampoline in a park: drive on and bounce - each bounce in a row goes higher and pays more (police bounce off too)
- [x] Review workflow over round 33

## Backlog round 34
- [x] Dolphin pod in the bay: a pod swims a loop round the bay - keep a boat alongside them for a few seconds and they leap over it for a prize
- [x] Maize maze on a farm: a field of tall maize the car ploughs paths through - find the golden scarecrow in the middle (police lose sight of you in the maize for a moment)
- [x] Carousel in a park: ram it and it spins faster and faster - at full speed the painted horses fly off, and one lands on a police car
- [x] See-saw in a park: park on the low end and when a police car lands on the high end you are flung across the park
- [x] Musical zebra crossing: the stripes play notes as the tyres cross them - hit it at the right speed and it plays the tune for a prize
- [x] Review workflow over round 34

## Backlog round 35
- [x] Submarine in the bay: a periscope cuts along the surface - ram it with a boat and the submarine surfaces under a police boat (or just in a great rush of water) for a prize
- [x] Giant chess set in a park: knock the pieces over for a few points each - the king pays most, and a toppled piece falls on a police car that is too close
- [x] Bubble machine in a park: it blows giant soap bubbles across the grass - pop them with the car for points, and a string of pops in a row pays more
- [x] Dinosaur bones in the desert: a great skeleton half out of the sand - drive in through the jaws and out along the ribcage for a prize, and the skull snaps shut on a police car behind
- [x] Bull in a paddock on a farm: it charges whatever comes through its gate - dodge it for points, or lead it into a police car
- [x] Review workflow over round 35

## Backlog round 36
- [x] Whack-a-mole in a park: moles pop up out of a ring of holes - run over the one that is up before it ducks, and a run of hits pays more
- [x] Hopscotch numbers on a street: big chalk numbers 1 to 8 down a quiet street - drive over them in order without missing one for a prize, faster pays more
- [x] Jack-in-the-box in a park: a giant box with a crank - ram it and the clown springs out, and a police car close by is boxed on the nose
- [x] Sand worm in the desert: a mound of sand that follows the car across a desert block - outrun it to the road for a prize, or be tossed
- [x] Lobster pots in the bay: a string of marker buoys - collect them all with a boat before the time runs out
- [x] Review workflow over round 36

## Backlog round 37
- [x] High striker in a park: ram the pad and the puck shoots up the tower - hit it hard enough and it rings the bell at the top
- [x] Light-up floor in a park: nine big tiles flash a pattern - drive over them in the same order to win, and the pattern gets longer each time
- [x] Roadrunner in the desert: a big bird sprints off down a desert road when you come up behind it - stay ahead of it to the next junction for a prize
- [x] Fruit machine downtown: ram the lever of a giant fruit machine and its three reels spin - three alike pays big (points, never cash)
- [x] Bullseye landing: a ramp aimed at a big painted target on the ground - the nearer the middle the car lands, the more it pays
- [x] Review workflow over round 37

## Backlog round 38
- [x] Newton's cradle in a park: five giant steel balls hanging in a frame - ram the end one and the ball at the far end swings out and whacks any police car beside it
- [x] Barrel race on a farm: three barrels in a paddock - round all three in a cloverleaf and get back over the line before the clock runs out
- [x] Duck family crossing: a mother duck and her ducklings waddle across a quiet suburban street now and then - stop and let them over for a good-driver bonus (they are never hurt: they flutter out of the way)
- [x] Big wave in the bay: every so often a wave rolls in across the bay - stay on its crest in a boat as long as you can
- [x] Conveyor belt in the industrial estate: a long moving belt - ride it for a free push, or drive its whole length against it for a prize
- [x] Review workflow over round 38

## Backlog round 39
- [x] Giant pinwheels along a suburban street: a row of tall garden pinwheels that spin up as the car rushes past - set them all spinning in one pass for a prize
- [x] Drive-through car vending tower downtown: a glass tower of toy cars - ram the big button and a prize capsule rolls out (a boost, a repair, or points; never cash)
- [x] Tug of war in a park: a giant rope with a team of scarecrow-like dummies on one end - hook the car on by driving over the ring and pull them over the line
- [x] Stepping stones in the bay: a line of flat rocks just under the surface - a boat that skims over each in turn makes them pop up and chime; all of them in order pays
- [ ] Tumbleweed bowling in the desert: a rack of giant skittles at the end of a strip - knock a tumbleweed down the strip with the car and score by the pins that fall
- [ ] Review workflow over round 39

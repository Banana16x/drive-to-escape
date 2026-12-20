class_name VoxelArt
extends RefCounted
## The game's voxel models, generated in code. Meshes are cached, so asking
## for the same model twice is free.

enum CarKind { SPORTS, SEDAN, POLICE, TAXI, VAN }

const CAR_VOXEL := 0.2
const TREE_VOXEL := 0.4
const BUILDING_VOXEL := 0.5

const GLASS := Color("23344f")
const TIRE := Color("1b1b1f")
const HUB := Color("8a8f98")
const HEADLIGHT := Color("fff3b0")
const TAILLIGHT := Color("e0262b")
const BUMPER := Color("3b3e45")

const TRAFFIC_COLORS := [
	Color("d8432f"), Color("2f8f4e"), Color("e8e3d8"), Color("3a7bd5"),
	Color("8c8f96"), Color("e27b2d"), Color("6b3fa0"), Color("2a9d9a"),
]
const WALL_COLORS := [
	Color("e2cfa8"), Color("c9a77c"), Color("d9d4cb"), Color("b7c3cf"),
	Color("d88f6f"), Color("efe6d2"), Color("a9b89a"),
]
const WINDOW := Color("4f86c6")
const WINDOW_LIT := Color("8fc3f0")

static var _cache := {}


static func car(kind: CarKind, color := Color.WHITE) -> ArrayMesh:
	var key := "car_%d_%s" % [kind, color.to_html()]
	if not _cache.has(key):
		_cache[key] = Voxel.build(_car_voxels(kind, color), CAR_VOXEL)
	return _cache[key]


static func tree(variant: int) -> ArrayMesh:
	var key := "tree_%d" % variant
	if not _cache.has(key):
		_cache[key] = Voxel.build(_tree_voxels(variant), TREE_VOXEL)
	return _cache[key]


## A building with the given footprint (in voxels) and number of floors.
static func building(width: int, depth: int, floors: int, variant: int) -> ArrayMesh:
	var key := "bld_%d_%d_%d_%d" % [width, depth, floors, variant]
	if not _cache.has(key):
		_cache[key] = Voxel.build(_building_voxels(width, depth, floors, variant), BUILDING_VOXEL)
	return _cache[key]


# --- Cars: 7 voxels wide (x), 14 long (z, front = +Z). ---

static func _car_voxels(kind: CarKind, color: Color) -> Dictionary:
	var v := {}
	var body := color
	var lower := color.darkened(0.25)
	var cabin_from := 4
	var cabin_to := 9
	var cabin_top := 4
	match kind:
		CarKind.POLICE:
			body = Color("f2f2f2")
			lower = Color("1d1f26")
		CarKind.TAXI:
			body = Color("f3c623")
			lower = Color("d9a514")
		CarKind.VAN:
			cabin_from = 1
			cabin_to = 10
			cabin_top = 5
		CarKind.SPORTS:
			cabin_from = 5
			cabin_to = 9
			cabin_top = 3

	# Chassis and body.
	Voxel.fill(v, Vector3i(0, 1, 0), Vector3i(6, 1, 13), lower)
	Voxel.fill(v, Vector3i(0, 2, 0), Vector3i(6, 2, 13), body)
	# Cabin with windows all round.
	Voxel.fill(v, Vector3i(1, 3, cabin_from), Vector3i(5, cabin_top, cabin_to), body)
	Voxel.fill(v, Vector3i(1, 3, cabin_to), Vector3i(5, cabin_top, cabin_to), GLASS)
	Voxel.fill(v, Vector3i(1, 3, cabin_from), Vector3i(5, cabin_top, cabin_from), GLASS)
	Voxel.fill(v, Vector3i(1, cabin_top, cabin_from + 1), Vector3i(1, cabin_top, cabin_to - 1), GLASS)
	Voxel.fill(v, Vector3i(5, cabin_top, cabin_from + 1), Vector3i(5, cabin_top, cabin_to - 1), GLASS)
	Voxel.fill(v, Vector3i(2, cabin_top + 1, cabin_from + 1), Vector3i(4, cabin_top + 1, cabin_to - 1), body)
	# Bumpers and lights.
	Voxel.fill(v, Vector3i(0, 1, 13), Vector3i(6, 1, 13), BUMPER)
	Voxel.fill(v, Vector3i(0, 1, 0), Vector3i(6, 1, 0), BUMPER)
	for x in [0, 1, 5, 6]:
		v[Vector3i(x, 2, 13)] = HEADLIGHT
	for x in [0, 1, 5, 6]:
		v[Vector3i(x, 2, 0)] = TAILLIGHT
	# Wheels stick out below and to the sides.
	for z in [2, 10]:
		for x in [-1, 7]:
			Voxel.fill(v, Vector3i(x, 0, z), Vector3i(x, 1, z + 1), TIRE)
		Voxel.fill(v, Vector3i(0, 0, z), Vector3i(6, 0, z + 1), TIRE)
		v[Vector3i(-1, 1, z)] = HUB
		v[Vector3i(7, 1, z)] = HUB

	match kind:
		CarKind.SPORTS:
			# Racing stripe.
			for z in range(0, 14):
				if v.get(Vector3i(3, 2, z)) == body:
					v[Vector3i(3, 2, z)] = Color.WHITE
			v[Vector3i(3, cabin_top + 1, 7)] = Color.WHITE
			Voxel.fill(v, Vector3i(0, 3, 0), Vector3i(6, 3, 0), lower)   # spoiler
		CarKind.POLICE:
			# Light bar: red | white | blue.
			var y := cabin_top + 2
			Voxel.fill(v, Vector3i(1, y, 6), Vector3i(2, y, 7), Color("ff2b2b"))
			Voxel.fill(v, Vector3i(3, y, 6), Vector3i(3, y, 7), Color.WHITE)
			Voxel.fill(v, Vector3i(4, y, 6), Vector3i(5, y, 7), Color("2b6bff"))
			# Black doors.
			for z in range(5, 9):
				v[Vector3i(0, 2, z)] = lower
				v[Vector3i(6, 2, z)] = lower
		CarKind.TAXI:
			Voxel.fill(v, Vector3i(2, cabin_top + 2, 6), Vector3i(4, cabin_top + 2, 7), Color("1d1f26"))
	return v


# --- Trees ---

static func _tree_voxels(variant: int) -> Dictionary:
	var rng := RandomNumberGenerator.new()
	rng.seed = variant * 7919
	var v := {}
	var trunk := Color("6b4a2f")
	var height := rng.randi_range(2, 4)
	Voxel.fill(v, Vector3i(0, 0, 0), Vector3i(0, height, 0), trunk)
	var greens := [Color("4f9a3c"), Color("3f8a33"), Color("5fae47"), Color("37772d")]
	var r := rng.randi_range(1, 2)
	for x in range(-r, r + 1):
		for z in range(-r, r + 1):
			for y in range(height + 1, height + 2 + r * 2):
				# Trim the corners for a rounder canopy.
				if absi(x) == r and absi(z) == r and (y == height + 1 or y == height + 1 + r * 2):
					continue
				v[Vector3i(x, y, z)] = greens[rng.randi() % greens.size()]
	return v


# --- Buildings: hollow shell, windows on every floor, roof details. ---

static func _building_voxels(width: int, depth: int, floors: int, variant: int) -> Dictionary:
	var rng := RandomNumberGenerator.new()
	rng.seed = hash([width, depth, floors, variant])
	var wall: Color = WALL_COLORS[variant % WALL_COLORS.size()]
	var trim := wall.darkened(0.18)
	var floor_h := 4
	var height := floors * floor_h
	var v := {}
	for y in range(0, height):
		var in_floor := y % floor_h
		for x in width:
			for z in depth:
				var edge_x := x == 0 or x == width - 1
				var edge_z := z == 0 or z == depth - 1
				if not (edge_x or edge_z):
					continue
				var c := wall
				if in_floor == 0:
					c = trim   # band between floors
				elif (in_floor == 1 or in_floor == 2) and not (edge_x and edge_z):
					var along := z if edge_x else x
					if along % 3 != 0:
						c = WINDOW_LIT if rng.randf() < 0.15 else WINDOW
				v[Vector3i(x, y, z)] = c
	# Ground floor door on the front.
	var door := width / 2
	Voxel.fill(v, Vector3i(door, 0, depth - 1), Vector3i(door + 1, 2, depth - 1), Color("3a2a1f"))
	# Roof slab with a raised rim and some rooftop boxes.
	var roof := Color("6d6f75")
	Voxel.fill(v, Vector3i(1, height - 1, 1), Vector3i(width - 2, height - 1, depth - 2), roof)
	for x in width:
		for z in depth:
			if x == 0 or z == 0 or x == width - 1 or z == depth - 1:
				v[Vector3i(x, height, z)] = trim
	for i in rng.randi_range(1, 3):
		var bx := rng.randi_range(2, width - 4)
		var bz := rng.randi_range(2, depth - 4)
		Voxel.fill(v, Vector3i(bx, height, bz), Vector3i(bx + 1, height, bz + 1), Color("b9bcc2"))
	return v

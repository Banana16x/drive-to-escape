class_name World
extends Node3D
## Builds the voxel city: a road grid with building blocks, parks (drivable
## shortcuts) and lakes. The city is an island, so driving off the edge also
## means a splash. Provides tile lookups, traffic lanes and police pathfinding.

enum Tile { ROAD, BUILDING, PARK, WATER }

const TILE := 7.0                 # world units per tile; roads are one tile wide
const BLOCK := 4                  # tiles per city block, including its road
const BLOCKS_PER_SIDE := 16
const MAP_TILES := BLOCK * BLOCKS_PER_SIDE + 1   # +1 so both map edges are roads
const MAP_SIZE := TILE * MAP_TILES
const LOT := TILE * (BLOCK - 1)   # size of a block's interior
const CURB := 0.12                # sidewalk height

const WALL_LAYER := 1
const GROUND_LAYER := 8

const ASPHALT := Color("4a4d55")
const LANE_PAINT := Color("e9e6da")
const SIDEWALK := Color("a8a49a")
const LOT_GROUND := Color("8e8b84")
const GRASS := Color("5d9e45")
const SEA := Color("2f8fd8")

var rng := RandomNumberGenerator.new()
var astar := AStarGrid2D.new()
var _block_types := {}    # Vector2i block -> Tile
var _instances := {}      # ArrayMesh -> Array[Transform3D]


func generate(seed_value: int) -> void:
	rng.seed = seed_value
	var spawn_block := Vector2i(BLOCKS_PER_SIDE / 2, BLOCKS_PER_SIDE / 2)
	for by in BLOCKS_PER_SIDE:
		for bx in BLOCKS_PER_SIDE:
			var roll := rng.randf()
			var type := Tile.BUILDING
			if roll < 0.10:
				type = Tile.WATER
			elif roll < 0.25:
				type = Tile.PARK
			# No lakes right next to the spawn point.
			if type == Tile.WATER and absi(bx - spawn_block.x) <= 1 and absi(by - spawn_block.y) <= 1:
				type = Tile.BUILDING
			_block_types[Vector2i(bx, by)] = type
	_build_sea()
	_build_ground()
	_build_blocks()
	_flush_instances()
	_build_collision()
	_build_navigation()


func spawn_position() -> Vector3:
	return tile_center(Vector2i(MAP_TILES / 2, MAP_TILES / 2))


func tile_center(t: Vector2i) -> Vector3:
	return Vector3((t.x + 0.5) * TILE, 0.0, (t.y + 0.5) * TILE)


func tile_of(p: Vector3) -> Vector2i:
	return Vector2i(floori(p.x / TILE), floori(p.z / TILE))


func tile_at(t: Vector2i) -> Tile:
	if t.x < 0 or t.y < 0 or t.x >= MAP_TILES or t.y >= MAP_TILES:
		return Tile.WATER
	if t.x % BLOCK == 0 or t.y % BLOCK == 0:
		return Tile.ROAD
	return _block_types[Vector2i(t.x / BLOCK, t.y / BLOCK)]


## True if p is over water. With a margin, p must be at least that far
## past the shoreline (gives the player a little leeway at the edge).
func is_water(p: Vector3, margin := 0.0) -> bool:
	if tile_at(tile_of(p)) != Tile.WATER:
		return false
	if margin > 0.0:
		for offset in [Vector3(margin, 0, 0), Vector3(-margin, 0, 0), Vector3(0, 0, margin), Vector3(0, 0, -margin)]:
			if tile_at(tile_of(p + offset)) != Tile.WATER:
				return false
	return true


func segment_crosses_water(a: Vector3, b: Vector3) -> bool:
	var steps := int(a.distance_to(b) / 2.0)
	for i in range(1, steps):
		if is_water(a.lerp(b, float(i) / steps)):
			return true
	return false


## Random road tile center between min_dist and max_dist from center,
## or Vector3.INF if none was found.
func random_road_position_near(center: Vector3, min_dist: float, max_dist: float) -> Vector3:
	for i in 40:
		var dir := Vector3.FORWARD.rotated(Vector3.UP, rng.randf() * TAU)
		var t := tile_of(center + dir * rng.randf_range(min_dist, max_dist))
		if tile_at(t) == Tile.ROAD:
			return tile_center(t)
	return Vector3.INF


## Path of tile centers avoiding buildings and water. Empty if the start
## point is not on a drivable tile.
func find_path(from: Vector3, to: Vector3) -> PackedVector3Array:
	var a := _clamped(tile_of(from))
	var b := _clamped(tile_of(to))
	var out := PackedVector3Array()
	if astar.is_point_solid(a):
		return out
	for p in astar.get_point_path(a, b, true):
		out.append(Vector3(p.x, 0.0, p.y))
	return out


func _clamped(t: Vector2i) -> Vector2i:
	return Vector2i(clampi(t.x, 0, MAP_TILES - 1), clampi(t.y, 0, MAP_TILES - 1))


func _block_center(b: Vector2i) -> Vector3:
	return Vector3((b.x * BLOCK + 1) * TILE + LOT / 2.0, 0.0, (b.y * BLOCK + 1) * TILE + LOT / 2.0)


func _build_sea() -> void:
	var water := StandardMaterial3D.new()
	water.albedo_color = SEA
	water.roughness = 0.1
	water.metallic = 0.3
	var plane := PlaneMesh.new()
	plane.size = Vector2.ONE * MAP_SIZE * 4.0
	plane.material = water
	var sea := MeshInstance3D.new()
	sea.mesh = plane
	sea.position = Vector3(MAP_SIZE / 2.0, -0.8, MAP_SIZE / 2.0)
	add_child(sea)

	# Invisible floor so crash debris has something to land on.
	var floor_body := StaticBody3D.new()
	floor_body.collision_layer = GROUND_LAYER
	floor_body.collision_mask = 0
	var shape := BoxShape3D.new()
	shape.size = Vector3(MAP_SIZE, 1.0, MAP_SIZE)
	var col := CollisionShape3D.new()
	col.shape = shape
	floor_body.add_child(col)
	floor_body.position = Vector3(MAP_SIZE / 2.0, -0.5, MAP_SIZE / 2.0)
	add_child(floor_body)


## Roads, lane markings, sidewalks and grass, merged into one mesh.
func _build_ground() -> void:
	var st := SurfaceTool.new()
	st.begin(Mesh.PRIMITIVE_TRIANGLES)
	for i in range(0, MAP_TILES, BLOCK):
		var a := i * TILE
		# One strip per road row and column (the island's foundation).
		Voxel.add_box(st, AABB(Vector3(0, -0.6, a), Vector3(MAP_SIZE, 0.6, TILE)), ASPHALT)
		Voxel.add_box(st, AABB(Vector3(a, -0.6, 0), Vector3(TILE, 0.6, MAP_SIZE)), ASPHALT)
		# Dashed centre lines between intersections.
		var c := a + TILE / 2.0
		for j in range(0, MAP_TILES - 1, BLOCK):
			var seg_start := (j + 1) * TILE + 1.0
			var seg_end := (j + BLOCK) * TILE - 1.0
			var d := seg_start
			while d + 1.6 <= seg_end:
				Voxel.add_box(st, AABB(Vector3(d, 0.0, c - 0.1), Vector3(1.6, 0.02, 0.2)), LANE_PAINT)
				Voxel.add_box(st, AABB(Vector3(c - 0.1, 0.0, d), Vector3(0.2, 0.02, 1.6)), LANE_PAINT)
				d += 3.2
	for b in _block_types:
		var type: Tile = _block_types[b]
		if type == Tile.WATER:
			continue
		var lot := AABB(_block_center(b) - Vector3(LOT / 2.0, 0.6, LOT / 2.0), Vector3(LOT, 0.6 + CURB, LOT))
		Voxel.add_box(st, lot, SIDEWALK)
		var inner := lot.grow(-1.2)
		inner.size.y += 0.02
		Voxel.add_box(st, inner, GRASS if type == Tile.PARK else LOT_GROUND)
	st.set_material(Voxel.material())
	var ground := MeshInstance3D.new()
	ground.mesh = st.commit()
	add_child(ground)


func _build_blocks() -> void:
	# A small set of building designs, reused across the city.
	var big: Array[ArrayMesh] = []
	var small: Array[ArrayMesh] = []
	for i in 4:
		big.append(VoxelArt.building(32, 32, rng.randi_range(3, 8), rng.randi()))
	for i in 10:
		small.append(VoxelArt.building(14, 14, rng.randi_range(2, 6), rng.randi()))
	var trees: Array[ArrayMesh] = []
	for i in 4:
		trees.append(VoxelArt.tree(i))

	for b in _block_types:
		var c := _block_center(b) + Vector3(0, CURB, 0)
		match _block_types[b]:
			Tile.BUILDING:
				if rng.randf() < 0.35:
					_place(big[rng.randi() % big.size()], c, _random_turn())
				else:
					for dx in [-1, 1]:
						for dz in [-1, 1]:
							_place(small[rng.randi() % small.size()], c + Vector3(dx, 0, dz) * 4.6, _random_turn())
					for offset in [Vector3.ZERO, Vector3(4.6, 0, 0), Vector3(-4.6, 0, 0), Vector3(0, 0, 4.6), Vector3(0, 0, -4.6)]:
						if rng.randf() < 0.6:
							_place(trees[rng.randi() % trees.size()], c + offset, _random_turn())
			Tile.PARK:
				for i in rng.randi_range(6, 12):
					var p := c + Vector3(rng.randf_range(-8, 8), 0, rng.randf_range(-8, 8))
					_place(trees[rng.randi() % trees.size()], p, _random_turn())


func _random_turn() -> float:
	return rng.randi_range(0, 3) * PI / 2.0


func _place(mesh: ArrayMesh, pos: Vector3, yaw: float) -> void:
	if not _instances.has(mesh):
		_instances[mesh] = []
	_instances[mesh].append(Transform3D(Basis(Vector3.UP, yaw), pos))


## One MultiMesh per model, so each design is drawn in a single call.
func _flush_instances() -> void:
	for mesh: ArrayMesh in _instances:
		var xforms: Array = _instances[mesh]
		var mm := MultiMesh.new()
		mm.transform_format = MultiMesh.TRANSFORM_3D
		mm.mesh = mesh
		mm.instance_count = xforms.size()
		for i in xforms.size():
			mm.set_instance_transform(i, xforms[i])
		var mmi := MultiMeshInstance3D.new()
		mmi.multimesh = mm
		add_child(mmi)
	_instances.clear()


func _build_collision() -> void:
	var size := LOT - 3.0
	for b in _block_types:
		if _block_types[b] == Tile.BUILDING:
			var body := StaticBody3D.new()
			body.collision_layer = WALL_LAYER
			body.collision_mask = 0
			var shape := BoxShape3D.new()
			shape.size = Vector3(size, 12.0, size)
			var col := CollisionShape3D.new()
			col.shape = shape
			body.add_child(col)
			body.position = _block_center(b) + Vector3(0, 6.0, 0)
			add_child(body)


func _build_navigation() -> void:
	astar.region = Rect2i(0, 0, MAP_TILES, MAP_TILES)
	astar.cell_size = Vector2(TILE, TILE)
	astar.offset = Vector2(TILE, TILE) / 2.0
	astar.diagonal_mode = AStarGrid2D.DIAGONAL_MODE_ONLY_IF_NO_OBSTACLES
	astar.update()
	for z in MAP_TILES:
		for x in MAP_TILES:
			var tile := tile_at(Vector2i(x, z))
			if tile == Tile.BUILDING or tile == Tile.WATER:
				astar.set_point_solid(Vector2i(x, z))

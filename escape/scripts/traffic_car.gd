class_name TrafficCar
extends Car
## Civilian car: drives in the right-hand lane from intersection to
## intersection, picks a random way to go at each one, and brakes for
## anything in front of it.

const LANE_OFFSET := 1.75
const CRUISE_SPEED := 13.0
const LOOK_AHEAD := 7.0
const ARRIVE_DISTANCE := 3.0
const DIRECTIONS := [Vector2i(1, 0), Vector2i(-1, 0), Vector2i(0, 1), Vector2i(0, -1)]

var world: World
var _dir := Vector2i(0, -1)
var _target := Vector2i.ZERO      # next intersection tile


func _init() -> void:
	var kinds := [VoxelArt.CarKind.SEDAN, VoxelArt.CarKind.SEDAN, VoxelArt.CarKind.TAXI, VoxelArt.CarKind.VAN]
	var kind: VoxelArt.CarKind = kinds[randi() % kinds.size()]
	mesh = VoxelArt.car(kind, VoxelArt.TRAFFIC_COLORS[randi() % VoxelArt.TRAFFIC_COLORS.size()])
	max_speed = CRUISE_SPEED
	silhouette_color = Color(1, 1, 1, 0.0)


func _ready() -> void:
	super()
	collision_layer = TRAFFIC_LAYER
	collision_mask = WALL_LAYER | PLAYER_LAYER | POLICE_LAYER | TRAFFIC_LAYER


## Places the car on the road tile at pos, heading for the next intersection.
func setup(p_world: World, pos: Vector3) -> void:
	world = p_world
	var t := world.tile_of(pos)
	var along_x := t.y % World.BLOCK == 0     # on an east-west road
	_dir = Vector2i(1 if randf() < 0.5 else -1, 0) if along_x else Vector2i(0, 1 if randf() < 0.5 else -1)
	# Next intersection ahead along this road.
	var next := t
	while not (next.x % World.BLOCK == 0 and next.y % World.BLOCK == 0):
		next += _dir
	_target = next
	position = world.tile_center(t) + _right() * LANE_OFFSET
	rotation.y = atan2(_dir.x, _dir.y)


func _right() -> Vector3:
	return Vector3(_dir.x, 0, _dir.y).cross(Vector3.UP)


func _lane_point(t: Vector2i) -> Vector3:
	return world.tile_center(t) + _right() * LANE_OFFSET


func _update_controls(_delta: float) -> void:
	if world == null:
		return
	if global_position.distance_to(_lane_point(_target)) < ARRIVE_DISTANCE:
		_pick_next_direction()
	var aim := _lane_point(_target)
	var to_aim := aim - global_position
	to_aim.y = 0.0
	var angle := forward().signed_angle_to(to_aim, Vector3.UP)
	steer = clampf(-angle * 2.0, -1.0, 1.0)
	throttle = 1.0 if forward_speed() < CRUISE_SPEED else 0.0
	if absf(angle) > 0.5 and forward_speed() > 7.0:
		throttle = -0.5   # slow for the turn
	if _blocked_ahead():
		throttle = -1.0 if forward_speed() > 0.5 else 0.0


func _pick_next_direction() -> void:
	var options: Array[Vector2i] = []
	for d: Vector2i in DIRECTIONS:
		if d == -_dir:
			continue   # no U-turns
		var next: Vector2i = _target + d * World.BLOCK
		if next.x >= 0 and next.y >= 0 and next.x < World.MAP_TILES and next.y < World.MAP_TILES:
			options.append(d)
	if options.is_empty():
		options.append(-_dir)
	# Half the time keep going straight (if possible), otherwise pick any way.
	if not (options.has(_dir) and randf() < 0.5):
		_dir = options[randi() % options.size()]
	_target += _dir * World.BLOCK


func _blocked_ahead() -> bool:
	var from := global_position + Vector3(0, 0.5, 0) + forward() * 1.6
	var query := PhysicsRayQueryParameters3D.create(from, from + forward() * LOOK_AHEAD,
		PLAYER_LAYER | POLICE_LAYER | TRAFFIC_LAYER)
	query.exclude = [get_rid()]
	return not get_world_3d().direct_space_state.intersect_ray(query).is_empty()

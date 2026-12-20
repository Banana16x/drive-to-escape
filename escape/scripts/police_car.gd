class_name PoliceCar
extends Car
## Chases the player: drives straight at them when there is a clear line,
## otherwise follows an A* path along the roads. Wrecks after enough crashes
## and stays on the road as a burnt-out obstacle for a while.

signal wrecked(car: PoliceCar)

const CRASH_SPEED := 14.5         # car-vs-car impact speed that causes damage
const WALL_CRASH_SPEED := 19.0    # only hard wall hits hurt police
const STUCK_TIME := 1.0
const REVERSE_TIME := 0.8
const BLOCK_DISTANCE := 3.6
const WRECK_LIFETIME := 8.0

var target: Car
var world: World
var health := 4.0
var is_wrecked := false

var _path := PackedVector3Array()
var _path_timer := 0.0
var _stuck_timer := 0.0
var _reverse_timer := 0.0
var _reverse_steer := 0.0
var _flash_time := 0.0
var _light_red: OmniLight3D
var _light_blue: OmniLight3D


func _init() -> void:
	mesh = VoxelArt.car(VoxelArt.CarKind.POLICE)
	silhouette_color = Color(0.3, 0.5, 1.0, 0.6)
	max_speed = 24.0
	acceleration = 32.0
	turn_speed = 2.8


func setup(p_target: Car, p_world: World, speed_multiplier: float) -> void:
	target = p_target
	world = p_world
	max_speed *= speed_multiplier
	acceleration *= speed_multiplier


func _ready() -> void:
	super()
	collision_layer = POLICE_LAYER
	collision_mask = WALL_LAYER | PLAYER_LAYER | POLICE_LAYER | TRAFFIC_LAYER
	var top := mesh.get_aabb().end.y
	_light_red = _make_light(Color(1, 0.1, 0.1), Vector3(0.35, top + 0.3, 0))
	_light_blue = _make_light(Color(0.15, 0.3, 1), Vector3(-0.35, top + 0.3, 0))


func _make_light(color: Color, pos: Vector3) -> OmniLight3D:
	var light := OmniLight3D.new()
	light.light_color = color
	light.omni_range = 6.0
	light.light_energy = 4.0
	light.position = pos
	add_child(light)
	return light


func _process(delta: float) -> void:
	_flash_time += delta
	var red_on := fmod(_flash_time, 0.4) < 0.2
	_light_red.visible = red_on
	_light_blue.visible = not red_on


func take_damage(amount: float) -> void:
	if is_wrecked:
		return
	health -= amount
	if health <= 0.0:
		_wreck()


func _wreck() -> void:
	is_wrecked = true
	wrecked.emit(self)
	set_physics_process(false)
	set_process(false)
	velocity = Vector3.ZERO
	_light_red.visible = false
	_light_blue.visible = false
	if world.is_water(global_position):
		queue_free()
		return
	var burnt := StandardMaterial3D.new()
	burnt.albedo_color = Color(0.12, 0.11, 0.1)
	burnt.roughness = 1.0
	_model.material_override = burnt
	_model.material_overlay = null
	get_tree().create_timer(WRECK_LIFETIME, false).timeout.connect(queue_free)


func _update_controls(delta: float) -> void:
	if target == null or not is_instance_valid(target):
		throttle = 0.0
		return
	if _reverse_timer > 0.0:
		_reverse_timer -= delta
		throttle = -1.0
		steer = -_reverse_steer
		handbrake = false
		return

	var aim := _get_aim_point(delta)
	var to_aim := aim - global_position
	to_aim.y = 0.0
	# Positive angle = target is to the left (counter-clockwise from above).
	var angle := forward().signed_angle_to(to_aim, Vector3.UP)
	steer = clampf(-angle * 2.5, -1.0, 1.0)
	throttle = 1.0 if absf(angle) < 1.9 else 0.4
	# Slow down for sharp corners instead of slamming into buildings.
	if absf(angle) > 0.6 and forward_speed() > 17.0:
		throttle = -0.4
	handbrake = absf(angle) > 1.2 and forward_speed() > 13.5
	# Ease off when closing in, to box the player in rather than pile up.
	var dist := global_position.distance_to(target.global_position)
	if forward_speed() > target.velocity.length() + 7.0 + dist:
		throttle = -0.5
	# Touching a slow player: stop and block instead of bulldozing them.
	if dist < BLOCK_DISTANCE and target.velocity.length() < 9.0:
		throttle = 0.0
		handbrake = true
	# Brake hard if we're about to slide into the water.
	if world.is_water(global_position + velocity * 0.45):
		throttle = -1.0
		handbrake = false

	# Back up when stuck against a wall (but keep pushing when boxing in the player).
	if absf(forward_speed()) < 1.8 and dist > 5.5:
		_stuck_timer += delta
	else:
		_stuck_timer = 0.0
	if _stuck_timer > STUCK_TIME:
		_stuck_timer = 0.0
		_reverse_timer = REVERSE_TIME
		_reverse_steer = steer


func _get_aim_point(delta: float) -> Vector3:
	var dist := global_position.distance_to(target.global_position)
	var predicted := target.global_position + target.velocity * clampf(dist / 40.0, 0.0, 0.8)
	if _can_see(predicted):
		_path.clear()
		return predicted

	_path_timer -= delta
	if _path_timer <= 0.0 or _path.is_empty():
		_path_timer = randf_range(0.4, 0.6)
		_path = world.find_path(global_position, target.global_position)
	while _path.size() > 1 and global_position.distance_to(_path[0]) < 4.5:
		_path.remove_at(0)
	if _path.is_empty():
		return predicted
	return _path[0]


func _can_see(point: Vector3) -> bool:
	var up := Vector3(0, 0.5, 0)
	var space := get_world_3d().direct_space_state
	var query := PhysicsRayQueryParameters3D.create(global_position + up, point + up, WALL_LAYER)
	if not space.intersect_ray(query).is_empty():
		return false
	return not world.segment_crosses_water(global_position, point)


func _after_move(pre_velocity: Vector3) -> void:
	if world.is_water(global_position):
		_wreck()
		return
	for i in get_slide_collision_count():
		var c := get_slide_collision(i)
		var other := c.get_collider()
		var impact := -pre_velocity.dot(c.get_normal())
		if other is PlayerCar:
			if try_ram(impact):
				other.shove(-c.get_normal(), impact * 0.4)
		elif other is PoliceCar or other is TrafficCar:
			# Each car handles its own side of the collision.
			if impact > CRASH_SPEED:
				take_damage(impact / 22.7)
		elif impact > WALL_CRASH_SPEED:
			take_damage((impact - WALL_CRASH_SPEED) / 6.8)
		if is_wrecked:
			return

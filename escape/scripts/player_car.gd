class_name PlayerCar
extends Car

const NITRO_DURATION := 3.0      # seconds of boost from a full tank
const NITRO_REGEN := 0.04        # tank fraction refilled per second
const NITRO_SPEED := 1.35
const NITRO_ACCEL := 2.0

var controls_enabled := true
var nitro := 1.0
var nitro_active := false

var _base_max_speed := 0.0
var _base_acceleration := 0.0
var _flames: Array[MeshInstance3D] = []


func _init() -> void:
	mesh = VoxelArt.car(VoxelArt.CarKind.SPORTS, Color("2f5fd0"))
	silhouette_color = Color(1.0, 0.85, 0.2, 0.75)


func _ready() -> void:
	super()
	collision_layer = PLAYER_LAYER
	collision_mask = WALL_LAYER | POLICE_LAYER | TRAFFIC_LAYER
	_base_max_speed = max_speed
	_base_acceleration = acceleration
	_build_flames()


func add_nitro(amount: float) -> void:
	nitro = minf(1.0, nitro + amount)


func _update_controls(delta: float) -> void:
	if not controls_enabled:
		throttle = 0.0
		steer = 0.0
		handbrake = true
		nitro_active = false
	else:
		# Auto-drive like Escape Road: always on the gas unless braking.
		throttle = -1.0 if Input.is_action_pressed("brake") else 1.0
		steer = Input.get_axis("steer_left", "steer_right")
		handbrake = Input.is_action_pressed("handbrake")
		nitro_active = Input.is_action_pressed("nitro") and nitro > 0.0
	if nitro_active:
		throttle = 1.0
		nitro = maxf(0.0, nitro - delta / NITRO_DURATION)
	else:
		nitro = minf(1.0, nitro + NITRO_REGEN * delta)
	max_speed = _base_max_speed * (NITRO_SPEED if nitro_active else 1.0)
	acceleration = _base_acceleration * (NITRO_ACCEL if nitro_active else 1.0)
	for f in _flames:
		f.visible = nitro_active
		f.scale = Vector3.ONE * randf_range(0.8, 1.2)


func _after_move(pre_velocity: Vector3) -> void:
	# Ramming police cars damages them; any car we ram gets shoved away.
	for i in get_slide_collision_count():
		var c := get_slide_collision(i)
		var other := c.get_collider()
		if other is PoliceCar or other is TrafficCar:
			var impact := -pre_velocity.dot(c.get_normal())
			if try_ram(impact):
				other.shove(-c.get_normal(), impact * 0.6)
				if other is PoliceCar and impact > 14.0:
					other.take_damage(impact / 18.0)


func _build_flames() -> void:
	var mat := StandardMaterial3D.new()
	mat.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
	mat.albedo_color = Color(1.0, 0.55, 0.1)
	var cone := CylinderMesh.new()
	cone.top_radius = 0.0
	cone.bottom_radius = 0.14
	cone.height = 0.9
	cone.material = mat
	var rear := mesh.get_aabb().position.z
	for x in [-0.3, 0.3]:
		var f := MeshInstance3D.new()
		f.mesh = cone
		# Point the cone backwards (-Z).
		f.rotation = Vector3(-PI / 2.0, 0.0, 0.0)
		f.position = Vector3(x, 0.35, rear - 0.4)
		f.visible = false
		add_child(f)
		_flames.append(f)

class_name Car
extends CharacterBody3D
## Shared arcade car physics on the ground plane, plus a little body roll.
## Subclasses set throttle/steer/handbrake in _update_controls(). Car models
## are voxel meshes facing +Z.

const WALL_LAYER := 1
const PLAYER_LAYER := 2
const POLICE_LAYER := 4
const TRAFFIC_LAYER := 16
const RAM_SPEED := 7.0           # slower contact just blocks, it doesn't shove
const RAM_COOLDOWN := 0.6

var max_speed := 28.0
var max_reverse_speed := 11.0
var acceleration := 34.0
var brake_force := 60.0
var turn_speed := 3.4            # radians/sec at full steer and speed
var grip := 11.0                 # how fast sideways sliding is cancelled
var drift_grip := 2.0            # grip while the handbrake is held
var drag := 0.6

var mesh: ArrayMesh
var silhouette_color := Color(1, 1, 1, 0.5)

# Controls, each frame: throttle -1..1, steer -1 (left)..1 (right).
var throttle := 0.0
var steer := 0.0
var handbrake := false

var _ram_cooldown := 0.0
var _model: MeshInstance3D
var _roll := 0.0


func _ready() -> void:
	motion_mode = CharacterBody3D.MOTION_MODE_FLOATING
	wall_min_slide_angle = 0.0
	_model = MeshInstance3D.new()
	_model.mesh = mesh
	add_child(_model)
	var box := mesh.get_aabb()
	var shape := BoxShape3D.new()
	shape.size = Vector3(box.size.x * 0.9, 1.0, box.size.z * 0.95)
	var col := CollisionShape3D.new()
	col.shape = shape
	col.position = Vector3(box.get_center().x, 0.5, box.get_center().z)
	add_child(col)
	# Flat-colour silhouette drawn only where the car is hidden behind buildings.
	var xray := StandardMaterial3D.new()
	xray.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
	xray.transparency = BaseMaterial3D.TRANSPARENCY_ALPHA
	xray.albedo_color = silhouette_color
	xray.depth_test = BaseMaterial3D.DEPTH_TEST_INVERTED
	_model.material_overlay = xray


func _physics_process(delta: float) -> void:
	_ram_cooldown = maxf(0.0, _ram_cooldown - delta)
	_update_controls(delta)
	_apply_physics(delta)
	_animate_model(delta)


func _update_controls(_delta: float) -> void:
	pass


## Called after moving, with the velocity from before collisions changed it.
func _after_move(_pre_velocity: Vector3) -> void:
	pass


func forward() -> Vector3:
	return global_transform.basis.z


func forward_speed() -> float:
	return velocity.dot(forward())


## Knocks this car along push_dir up to the given speed. Never adds on top of
## existing speed in that direction, so repeated contacts can't build up.
func shove(push_dir: Vector3, speed: float) -> void:
	push_dir.y = 0.0
	push_dir = push_dir.normalized()
	var current := velocity.dot(push_dir)
	if current < speed:
		velocity += push_dir * (speed - current)


## True if this car's collision counts as a ram (fast enough, and not
## too soon after its last ram), so leaning on another car doesn't push it.
func try_ram(impact: float) -> bool:
	if impact < RAM_SPEED or _ram_cooldown > 0.0:
		return false
	_ram_cooldown = RAM_COOLDOWN
	return true


func _apply_physics(delta: float) -> void:
	var speed := forward_speed()
	# Steering only works while moving and reverses when driving backwards.
	var steer_strength := clampf(absf(speed) / 6.0, 0.0, 1.0)
	var turn := steer * turn_speed * steer_strength * signf(speed)
	if handbrake:
		turn *= 1.4
	rotation.y -= turn * delta

	var fwd := forward()
	speed = velocity.dot(fwd)
	if throttle > 0.0:
		velocity += fwd * acceleration * throttle * delta
	elif throttle < 0.0:
		if speed > 0.5:
			velocity += fwd * brake_force * throttle * delta
		else:
			velocity += fwd * acceleration * 0.6 * throttle * delta

	var forward_part := fwd * velocity.dot(fwd)
	var side_part := velocity - forward_part
	var g := drift_grip if handbrake else grip
	side_part = side_part.lerp(Vector3.ZERO, clampf(g * delta, 0.0, 1.0))
	var d := drag
	if handbrake:
		d += 1.2
	if throttle == 0.0:
		d += 0.8
	forward_part *= maxf(0.0, 1.0 - d * delta)
	velocity = forward_part + side_part

	var fs := velocity.dot(fwd)
	if fs > max_speed:
		# Ease back down (e.g. when nitro ends) rather than stopping dead.
		velocity -= fwd * (fs - max_speed) * clampf(4.0 * delta, 0.0, 1.0)
	elif fs < -max_reverse_speed:
		velocity -= fwd * (fs + max_reverse_speed)
	velocity.y = 0.0
	velocity = velocity.limit_length(max_speed * 1.5)

	var pre_velocity := velocity
	move_and_slide()
	position.y = 0.0
	# Godot can keep the full velocity after a head-on hit; remove the part
	# pointing into whatever we hit so speed reflects reality.
	for i in get_slide_collision_count():
		var n := get_slide_collision(i).get_normal()
		n.y = 0.0
		var into := velocity.dot(n)
		if into < 0.0:
			velocity -= n * into
	_after_move(pre_velocity)


func _animate_model(delta: float) -> void:
	var speed := forward_speed()
	# Lean outward in turns.
	var target_roll := -steer * clampf(absf(speed) / max_speed, 0.0, 1.0) * 0.07
	_roll = lerpf(_roll, target_roll, clampf(delta * 6.0, 0.0, 1.0))
	_model.rotation.z = _roll



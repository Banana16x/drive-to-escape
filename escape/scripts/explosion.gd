class_name Explosion
extends Node3D
## Fireball flash plus flying voxel debris, used when a police car is wrecked.

const FLASH_TIME := 0.7
const LIFETIME := 4.0
const DEBRIS_COLORS := [Color("1d1f26"), Color("f2f2f2"), Color("3b3e45"), Color("ff7a1a"), Color("1b1b1f")]

var _t := 0.0
var _flash: MeshInstance3D
var _flash_mat: StandardMaterial3D
var _light: OmniLight3D


func _ready() -> void:
	_flash_mat = StandardMaterial3D.new()
	_flash_mat.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
	_flash_mat.transparency = BaseMaterial3D.TRANSPARENCY_ALPHA
	_flash_mat.albedo_color = Color(1.0, 0.6, 0.15)
	var sphere := SphereMesh.new()
	_flash = MeshInstance3D.new()
	_flash.mesh = sphere
	_flash.material_override = _flash_mat
	_flash.position.y = 1.0
	add_child(_flash)

	_light = OmniLight3D.new()
	_light.light_color = Color(1.0, 0.6, 0.2)
	_light.omni_range = 14.0
	_light.light_energy = 6.0
	_light.position.y = 2.0
	add_child(_light)

	for i in 10:
		var body := RigidBody3D.new()
		body.collision_layer = 0
		body.collision_mask = World.GROUND_LAYER | World.WALL_LAYER
		var cube := MeshInstance3D.new()
		cube.mesh = BoxMesh.new()
		cube.mesh.size = Vector3.ONE * randf_range(0.2, 0.45)
		var mat := StandardMaterial3D.new()
		mat.albedo_color = DEBRIS_COLORS[i % DEBRIS_COLORS.size()]
		cube.material_override = mat
		body.add_child(cube)
		var shape := CollisionShape3D.new()
		shape.shape = BoxShape3D.new()
		shape.shape.size = Vector3.ONE * 0.4
		body.add_child(shape)
		body.position = Vector3(randf_range(-0.5, 0.5), 1.0, randf_range(-0.5, 0.5))
		body.linear_velocity = Vector3(randf_range(-5, 5), randf_range(6, 10), randf_range(-5, 5))
		body.angular_velocity = Vector3(randf_range(-8, 8), randf_range(-8, 8), randf_range(-8, 8))
		add_child(body)


func _process(delta: float) -> void:
	_t += delta
	var k := minf(_t / FLASH_TIME, 1.0)
	_flash.scale = Vector3.ONE * (1.0 + 4.0 * k)
	_flash.visible = k < 1.0
	_flash_mat.albedo_color.a = 1.0 - k
	_light.light_energy = 6.0 * (1.0 - k)
	if _t > LIFETIME:
		queue_free()

class_name Coins
extends Node3D
## Spinning cash pickups scattered on roads around the player.

const VALUE := 10
const DESPAWN_DISTANCE := 100.0

var world: World
var _coins: Array[MeshInstance3D] = []
var _mesh: BoxMesh
var _time := 0.0


func _ready() -> void:
	var mat := StandardMaterial3D.new()
	mat.albedo_color = Color(1.0, 0.8, 0.2)
	mat.metallic = 0.7
	mat.roughness = 0.3
	mat.emission_enabled = true
	mat.emission = Color(0.5, 0.35, 0.0)
	_mesh = BoxMesh.new()   # gold block to match the voxel style
	_mesh.size = Vector3(0.9, 0.9, 0.9)
	_mesh.material = mat


func maintain(center: Vector3, count: int) -> void:
	for c in _coins.duplicate():
		if c.position.distance_to(center) > DESPAWN_DISTANCE:
			_remove(c)
	var attempts := 0
	while _coins.size() < count and attempts < count * 2:
		attempts += 1
		var p := world.random_road_position_near(center, 14.0, 80.0)
		if p != Vector3.INF:
			var coin := MeshInstance3D.new()
			coin.mesh = _mesh
			coin.position = p + Vector3(0, 1.0, 0)
			add_child(coin)
			_coins.append(coin)


## Removes coins within radius of p (ignoring height) and returns how many.
func collect_near(p: Vector3, radius: float) -> int:
	var count := 0
	for c in _coins.duplicate():
		if Vector2(c.position.x - p.x, c.position.z - p.z).length() < radius:
			_remove(c)
			count += 1
	return count


func _remove(coin: MeshInstance3D) -> void:
	_coins.erase(coin)
	coin.queue_free()


func _process(delta: float) -> void:
	_time += delta
	for c in _coins:
		# Spin around the vertical axis and bob up and down.
		c.rotation.y = _time * 3.0
		c.position.y = 1.0 + sin(_time * 4.0 + c.position.x) * 0.15

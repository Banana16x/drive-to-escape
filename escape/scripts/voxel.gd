class_name Voxel
extends RefCounted
## Builds meshes out of coloured cubes. All of the game's art is made this way:
## a model is a Dictionary of Vector3i -> Color, turned into one mesh with the
## hidden faces between neighbouring cubes skipped.

const FACES := [
	[Vector3i(1, 0, 0), [Vector3(1, 0, 0), Vector3(1, 1, 0), Vector3(1, 1, 1), Vector3(1, 0, 1)]],
	[Vector3i(-1, 0, 0), [Vector3(0, 0, 0), Vector3(0, 0, 1), Vector3(0, 1, 1), Vector3(0, 1, 0)]],
	[Vector3i(0, 1, 0), [Vector3(0, 1, 0), Vector3(0, 1, 1), Vector3(1, 1, 1), Vector3(1, 1, 0)]],
	[Vector3i(0, -1, 0), [Vector3(0, 0, 0), Vector3(1, 0, 0), Vector3(1, 0, 1), Vector3(0, 0, 1)]],
	[Vector3i(0, 0, 1), [Vector3(0, 0, 1), Vector3(1, 0, 1), Vector3(1, 1, 1), Vector3(0, 1, 1)]],
	[Vector3i(0, 0, -1), [Vector3(0, 0, 0), Vector3(0, 1, 0), Vector3(1, 1, 0), Vector3(1, 0, 0)]],
]

static var _material: StandardMaterial3D


## Shared material: colours come from the mesh's vertex colours.
static func material() -> StandardMaterial3D:
	if _material == null:
		_material = StandardMaterial3D.new()
		_material.vertex_color_use_as_albedo = true
		_material.vertex_color_is_srgb = true   # colours are written as normal sRGB
		_material.roughness = 0.85
	return _material


## Fills the box between two corners (inclusive) with one colour.
static func fill(voxels: Dictionary, from: Vector3i, to: Vector3i, color: Color) -> void:
	for x in range(mini(from.x, to.x), maxi(from.x, to.x) + 1):
		for y in range(mini(from.y, to.y), maxi(from.y, to.y) + 1):
			for z in range(mini(from.z, to.z), maxi(from.z, to.z) + 1):
				voxels[Vector3i(x, y, z)] = color


## Builds the mesh. size = edge length of one cube. The model is centred on
## X/Z and sits on y = 0.
static func build(voxels: Dictionary, size: float) -> ArrayMesh:
	var lo := Vector3i(1 << 20, 1 << 20, 1 << 20)
	var hi := -lo
	for p: Vector3i in voxels:
		lo = Vector3i(mini(lo.x, p.x), mini(lo.y, p.y), mini(lo.z, p.z))
		hi = Vector3i(maxi(hi.x, p.x), maxi(hi.y, p.y), maxi(hi.z, p.z))
	var origin := -Vector3((lo.x + hi.x + 1) / 2.0, lo.y, (lo.z + hi.z + 1) / 2.0) * size

	var st := SurfaceTool.new()
	st.begin(Mesh.PRIMITIVE_TRIANGLES)
	for p: Vector3i in voxels:
		var color: Color = voxels[p]
		for face in FACES:
			if voxels.has(p + face[0]):
				continue
			var normal := Vector3(face[0])
			var q: Array = []
			for corner: Vector3 in face[1]:
				q.append((Vector3(p) + corner) * size + origin)
			_add_quad(st, q, normal, color)
	st.set_material(material())
	return st.commit()


## Adds a solid box (in world units) to a SurfaceTool, all faces.
static func add_box(st: SurfaceTool, box: AABB, color: Color) -> void:
	for face in FACES:
		var q: Array = []
		for corner: Vector3 in face[1]:
			q.append(box.position + corner * box.size)
		_add_quad(st, q, Vector3(face[0]), color)


static func _add_quad(st: SurfaceTool, q: Array, normal: Vector3, color: Color) -> void:
	# Godot treats clockwise triangles (seen from outside) as front faces.
	var order := [0, 1, 2, 0, 2, 3]
	if (q[1] - q[0]).cross(q[2] - q[0]).dot(normal) > 0.0:
		order = [0, 2, 1, 0, 3, 2]
	for i in order:
		st.set_color(color)
		st.set_normal(normal)
		st.add_vertex(q[i])

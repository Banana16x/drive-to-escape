class_name WantedStars
extends Control
## Draws the 1-5 star wanted level.

const MAX_LEVEL := 5

var level := 0:
	set(value):
		level = value
		queue_redraw()


func _init() -> void:
	custom_minimum_size = Vector2(MAX_LEVEL * 40, 40)
	mouse_filter = Control.MOUSE_FILTER_IGNORE


func _draw() -> void:
	for i in MAX_LEVEL:
		var pts := _star(Vector2(20 + i * 40, 20), 17.0, 7.0)
		draw_colored_polygon(pts, Color("ffd23f") if i < level else Color(1, 1, 1, 0.15))
		pts.append(pts[0])
		draw_polyline(pts, Color.BLACK, 2.0)


static func _star(center: Vector2, outer: float, inner: float) -> PackedVector2Array:
	var pts := PackedVector2Array()
	for k in 10:
		var r := outer if k % 2 == 0 else inner
		var a := -PI / 2.0 + k * PI / 5.0
		pts.append(center + Vector2(cos(a), sin(a)) * r)
	return pts

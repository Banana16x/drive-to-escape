class_name Hud
extends CanvasLayer
## In-run stats plus the menu / pause / game-over overlay. Built in code.

var _run_ui: Control
var _time_label: Label
var _score_label: Label
var _cash_label: Label
var _speed_label: Label
var _stars: WantedStars
var _bust_box: VBoxContainer
var _bust_bar: ProgressBar
var _nitro_bar: ProgressBar

var _overlay: Control
var _title: Label
var _body: Label
var _hint: Label


func _ready() -> void:
	process_mode = Node.PROCESS_MODE_ALWAYS
	_build_run_ui()
	_build_overlay()


func update_run(time: float, score: int, cash: int, wanted: int, bust_ratio: float, speed_kmh: int, nitro: float) -> void:
	_time_label.text = "TIME  %s" % format_time(time)
	_score_label.text = "SCORE  %d" % score
	_cash_label.text = "CASH  $%d" % cash
	_speed_label.text = "%d km/h" % speed_kmh
	_nitro_bar.value = nitro
	_stars.level = wanted
	_bust_box.visible = bust_ratio > 0.0
	_bust_bar.value = bust_ratio


func show_menu(best: int, total_cash: int) -> void:
	_run_ui.visible = false
	_show_overlay("ESCAPE",
		"Best score: %d     Total cash: $%d\n\nW/S or Up/Down: drive     A/D or Left/Right: steer\nSPACE: handbrake drift     SHIFT: nitro     ESC: pause\n\nOutrun the police. Don't get boxed in. Stay out of the water." % [
			best, total_cash],
		"ENTER  start          ESC  quit")


func show_run() -> void:
	_run_ui.visible = true
	_overlay.visible = false


func show_pause() -> void:
	_show_overlay("PAUSED", "", "ESC  resume          Q  quit to menu")


func show_game_over(reason: String, score: int, best: int, time: float, cash: int) -> void:
	var record := "NEW BEST!\n" if score >= best and score > 0 else ""
	_show_overlay(reason,
		"%sScore: %d     Best: %d\nSurvived: %s     Cash: $%d" % [record, score, best, format_time(time), cash],
		"ENTER / R  retry          ESC  menu")


static func format_time(seconds: float) -> String:
	return "%d:%02d" % [int(seconds) / 60, int(seconds) % 60]



func _show_overlay(title: String, body: String, hint: String) -> void:
	_title.text = title
	_body.text = body
	_body.visible = body != ""
	_hint.text = hint
	_overlay.visible = true


func _build_run_ui() -> void:
	_run_ui = Control.new()
	_run_ui.set_anchors_preset(Control.PRESET_FULL_RECT)
	_run_ui.mouse_filter = Control.MOUSE_FILTER_IGNORE
	add_child(_run_ui)

	var stats := VBoxContainer.new()
	stats.position = Vector2(24, 16)
	_run_ui.add_child(stats)
	_time_label = _make_label(30)
	_score_label = _make_label(30)
	_cash_label = _make_label(26, Color("ffd23f"))
	for l in [_time_label, _score_label, _cash_label]:
		stats.add_child(l)

	_stars = WantedStars.new()
	_run_ui.add_child(_stars)
	_stars.set_anchors_and_offsets_preset(Control.PRESET_TOP_RIGHT, Control.PRESET_MODE_MINSIZE, 24)

	_speed_label = _make_label(28)
	_speed_label.text = "0 km/h"
	_run_ui.add_child(_speed_label)
	_speed_label.set_anchors_and_offsets_preset(Control.PRESET_BOTTOM_LEFT, Control.PRESET_MODE_MINSIZE, 24)

	var nitro_box := VBoxContainer.new()
	var nitro_label := _make_label(22, Color("5fd3ff"))
	nitro_label.text = "NITRO  [SHIFT]"
	nitro_box.add_child(nitro_label)
	_nitro_bar = ProgressBar.new()
	_nitro_bar.max_value = 1.0
	_nitro_bar.show_percentage = false
	_nitro_bar.custom_minimum_size = Vector2(220, 16)
	var nitro_fill := StyleBoxFlat.new()
	nitro_fill.bg_color = Color("5fd3ff")
	_nitro_bar.add_theme_stylebox_override("fill", nitro_fill)
	nitro_box.add_child(_nitro_bar)
	_run_ui.add_child(nitro_box)
	nitro_box.set_anchors_and_offsets_preset(Control.PRESET_BOTTOM_RIGHT, Control.PRESET_MODE_MINSIZE, 24)

	_bust_box = VBoxContainer.new()
	_bust_box.custom_minimum_size = Vector2(320, 0)
	var bust_label := _make_label(26, Color("ff4040"))
	bust_label.text = "GETTING BUSTED!"
	bust_label.horizontal_alignment = HORIZONTAL_ALIGNMENT_CENTER
	_bust_box.add_child(bust_label)
	_bust_bar = ProgressBar.new()
	_bust_bar.max_value = 1.0
	_bust_bar.show_percentage = false
	_bust_bar.custom_minimum_size = Vector2(320, 20)
	var fill := StyleBoxFlat.new()
	fill.bg_color = Color("ff4040")
	_bust_bar.add_theme_stylebox_override("fill", fill)
	_bust_box.add_child(_bust_bar)
	_run_ui.add_child(_bust_box)
	_bust_box.set_anchors_and_offsets_preset(Control.PRESET_CENTER_BOTTOM, Control.PRESET_MODE_MINSIZE, 60)
	_bust_box.visible = false


func _build_overlay() -> void:
	_overlay = ColorRect.new()
	_overlay.color = Color(0, 0, 0, 0.6)
	_overlay.set_anchors_preset(Control.PRESET_FULL_RECT)
	add_child(_overlay)

	var center := CenterContainer.new()
	center.set_anchors_preset(Control.PRESET_FULL_RECT)
	_overlay.add_child(center)
	var box := VBoxContainer.new()
	box.add_theme_constant_override("separation", 24)
	center.add_child(box)

	_title = _make_label(72, Color("ffd23f"))
	_body = _make_label(24)
	_hint = _make_label(24, Color(1, 1, 1, 0.7))
	for l in [_title, _body, _hint]:
		l.horizontal_alignment = HORIZONTAL_ALIGNMENT_CENTER
		box.add_child(l)


func _make_label(size: int, color := Color.WHITE) -> Label:
	var l := Label.new()
	l.add_theme_font_size_override("font_size", size)
	l.add_theme_color_override("font_color", color)
	l.add_theme_color_override("font_outline_color", Color.BLACK)
	l.add_theme_constant_override("outline_size", 6)
	return l

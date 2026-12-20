extends SceneTree
## Plays a scripted run in a real window and saves screenshots, so changes
## can be checked visually. Run (not headless):
##   godot --path . --script res://tests/screenshot.gd -- <out_dir> [seed]

var main: Node
var out_dir := ""
var started := false
var shots := [0.5, 3.0, 8.0, 14.0, 22.0]
var shot_index := 0


func _initialize() -> void:
	var args := OS.get_cmdline_user_args()
	out_dir = args[0]
	seed(int(args[1]) if args.size() > 1 else 12345)
	main = load("res://scenes/main.tscn").instantiate()
	root.add_child(main)


func _process(_delta: float) -> bool:
	if not started:
		started = true
		main._start_run()
		Input.action_press("accelerate")
		return false
	var t: float = main.run_time
	# Drive forward, drift right at 4s, nitro at 10s. Re-press every frame:
	# Godot releases held actions if the window loses focus.
	_hold(true, "accelerate")
	_hold(t > 4.0 and t < 5.2, "steer_right")
	_hold(t > 4.0 and t < 5.2, "handbrake")
	_hold(t > 10.0 and t < 12.0, "nitro")
	if shot_index < shots.size() and t >= shots[shot_index]:
		var path := "%s/shot_%02d.png" % [out_dir, shot_index]
		root.get_texture().get_image().save_png(path)
		print("saved ", path.get_file(), " t=%.1f" % t, " pos=", main.player.global_position.snapped(Vector3.ONE * 0.1), " vel=", main.player.velocity.length(), " cam=", main.camera.global_position.snapped(Vector3.ONE * 0.1), " police=", main._active_police().size())
		shot_index += 1
	if main.state != main.State.PLAYING:
		root.get_texture().get_image().save_png("%s/shot_end.png" % out_dir)
		print("ended: ", main.end_reason, " at ", t)
		return true
	return shot_index >= shots.size()


func _hold(on: bool, action: String) -> void:
	if on:
		Input.action_press(action)
	else:
		Input.action_release(action)

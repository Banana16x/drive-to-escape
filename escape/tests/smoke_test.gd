extends SceneTree
## Headless smoke test: drives around for 25s while the police chase,
## then stops the car and checks that the police bust the player.
## Run: godot --headless --path . --script res://tests/smoke_test.gd [-- seed]

var main: Node
var started := false
var stopped := false
var next_report := 5.0
var top_speed := 0.0


func _initialize() -> void:
	var args := OS.get_cmdline_user_args()
	seed(int(args[0]) if args.size() > 0 else 12345)
	main = load("res://scenes/main.tscn").instantiate()
	root.add_child(main)


func _process(_delta: float) -> bool:
	if not started:
		started = true
		main._start_run()
		Input.action_press("accelerate")
		return false
	var t: float = main.run_time
	top_speed = maxf(top_speed, main.player.velocity.length())
	if main.state != main.State.PLAYING:
		print("RUN ENDED (%s) at %.1fs  stopped=%s  score=%d  wrecks=%d  top_speed=%.0f" % [
			main.end_reason, t, stopped, main._score(), main.wreck_bonus / main.WRECK_BONUS, top_speed])
		return true

	if t >= next_report and not stopped:
		next_report += 10.0
		print("t=%5.1f speed=%3.0f police=%d wanted=%d cash=%d score=%d wrecks=%d" % [
			t, main.player.velocity.length(), main.police_root.get_child_count(),
			main.wanted_level, main.run_cash, main._score(), main.wreck_bonus / main.WRECK_BONUS])

	if t > 25.0 and not stopped:
		stopped = true
		print("stopping the car at %.1fs to test busting" % t)
		# The car drives itself, so take the controls away to make it stop.
		main.player.controls_enabled = false

	if stopped:
		if t > 85.0:
			print("FAIL: not busted 60s after stopping")
			return true
		return false

	# Weave: alternate right/left drifts to exercise turning.
	var phase := int(t / 1.5) % 4
	_hold(phase == 1, "steer_right")
	_hold(phase == 3, "steer_left")
	_hold(phase == 1 or phase == 3, "handbrake")
	return false


func _hold(on: bool, action: String) -> void:
	if on:
		Input.action_press(action)
	else:
		Input.action_release(action)

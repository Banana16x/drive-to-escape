extends Node3D
## Game flow: menu -> run -> game over. Owns the world, cars, camera, lighting,
## spawning, scoring, the wanted level and the "busted" check.

enum State { MENU, PLAYING, PAUSED, GAME_OVER }

const BUST_TIME := 1.6           # seconds boxed in before getting busted
const BUST_RADIUS := 4.5
const BUST_SPEED := 3.2
const SECONDS_PER_STAR := 25.0
const COIN_COUNT := 25
const COIN_RADIUS := 2.2
const COIN_NITRO := 0.08         # nitro tank refilled per coin
const WRECK_BONUS := 50
const POLICE_DESPAWN_DISTANCE := 120.0
const TRAFFIC_COUNT := 22
const TRAFFIC_DESPAWN_DISTANCE := 110.0
const GAME_OVER_INPUT_DELAY := 0.8
const CAMERA_OFFSET := Vector3(0, 36, 22)   # angled like Escape Road; silhouettes show the car behind buildings
const KMH_PER_UNIT := 5.5

var state := State.MENU
var save := SaveData.new()

var world: World
var coins: Coins
var police_root: Node3D
var effects_root: Node3D
var traffic_root: Node3D
var player: PlayerCar
var camera: Camera3D
var hud: Hud

var run_time := 0.0
var run_cash := 0
var wreck_bonus := 0
var wanted_level := 1
var bust_meter := 0.0
var spawn_timer := 0.0
var game_over_time := 0.0
var end_reason := ""

var _cam_focus := Vector3.ZERO
var _cam_zoom := 1.0


func _ready() -> void:
	process_mode = Node.PROCESS_MODE_ALWAYS
	_setup_input()
	save.load_data()
	_setup_environment()

	camera = Camera3D.new()
	camera.fov = 30.0
	camera.far = 500.0
	add_child(camera)

	hud = Hud.new()
	add_child(hud)

	_reset_world()
	_show_menu()


func _notification(what: int) -> void:
	if what == NOTIFICATION_WM_CLOSE_REQUEST:
		save.save_data()


func _process(delta: float) -> void:
	if state == State.PAUSED:
		return
	if player:
		_update_camera(delta)
		_update_traffic()
	if state == State.GAME_OVER:
		game_over_time += delta
	if state != State.PLAYING:
		return

	run_time += delta
	wanted_level = mini(WantedStars.MAX_LEVEL, 1 + int(run_time / SECONDS_PER_STAR))
	_update_police(delta)
	_update_bust(delta)

	coins.maintain(player.global_position, COIN_COUNT)
	var collected := coins.collect_near(player.global_position, COIN_RADIUS)
	run_cash += collected * Coins.VALUE
	player.add_nitro(collected * COIN_NITRO)

	if world.is_water(player.global_position, 1.2):
		_end_run("SPLASH!")
		return
	hud.update_run(run_time, _score(), run_cash, wanted_level, bust_meter / BUST_TIME,
		int(player.velocity.length() * KMH_PER_UNIT), player.nitro)


func _unhandled_input(event: InputEvent) -> void:
	match state:
		State.MENU:
			if event.is_action_pressed("confirm"):
				_start_run()
			elif event.is_action_pressed("pause"):
				save.save_data()
				get_tree().quit()
		State.PLAYING:
			if event.is_action_pressed("pause"):
				state = State.PAUSED
				get_tree().paused = true
				hud.show_pause()
		State.PAUSED:
			if event.is_action_pressed("pause"):
				state = State.PLAYING
				get_tree().paused = false
				hud.show_run()
			elif event is InputEventKey and event.pressed and event.physical_keycode == KEY_Q:
				get_tree().paused = false
				_end_run("")
				_reset_world()
				_show_menu()
		State.GAME_OVER:
			if game_over_time < GAME_OVER_INPUT_DELAY:
				return
			if event.is_action_pressed("confirm"):
				_start_run()
			elif event.is_action_pressed("pause"):
				_reset_world()
				_show_menu()


func _start_run() -> void:
	_reset_world()
	run_time = 0.0
	run_cash = 0
	wreck_bonus = 0
	wanted_level = 1
	bust_meter = 0.0
	spawn_timer = 2.0   # short head start before the first police car
	player.controls_enabled = true
	state = State.PLAYING
	hud.show_run()


func _end_run(reason: String) -> void:
	state = State.GAME_OVER
	end_reason = reason
	game_over_time = 0.0
	player.controls_enabled = false
	var score := _score()
	save.best_score = maxi(save.best_score, score)
	save.total_cash += run_cash
	save.save_data()
	if reason != "":
		hud.show_game_over(reason, score, save.best_score, run_time, run_cash)


func _show_menu() -> void:
	state = State.MENU
	hud.show_menu(save.best_score, save.total_cash)


func _score() -> int:
	return int(run_time * 10.0) + run_cash + wreck_bonus


func _active_police() -> Array[PoliceCar]:
	var result: Array[PoliceCar] = []
	for cop: PoliceCar in police_root.get_children():
		if not cop.is_wrecked:
			result.append(cop)
	return result


func _reset_world() -> void:
	for node in [world, coins, police_root, traffic_root, effects_root, player]:
		if node:
			node.queue_free()

	world = World.new()
	world.generate(randi())
	coins = Coins.new()
	coins.world = world
	police_root = Node3D.new()
	effects_root = Node3D.new()
	traffic_root = Node3D.new()
	player = PlayerCar.new()
	player.position = world.spawn_position()
	player.rotation.y = PI   # face "up" the screen (-Z)
	player.controls_enabled = false

	for node in [world, coins, traffic_root, police_root, player, effects_root]:
		node.process_mode = Node.PROCESS_MODE_PAUSABLE
		add_child(node)
	_cam_focus = player.position
	_cam_zoom = 1.0


func _setup_environment() -> void:
	var env := Environment.new()
	env.background_mode = Environment.BG_COLOR
	env.background_color = Color("8ec9ef")
	env.ambient_light_source = Environment.AMBIENT_SOURCE_COLOR
	env.ambient_light_color = Color(0.85, 0.9, 1.0)
	env.ambient_light_energy = 0.75
	env.adjustment_enabled = true
	env.adjustment_saturation = 1.3
	env.adjustment_contrast = 1.1
	env.tonemap_mode = Environment.TONE_MAPPER_FILMIC
	env.ssao_enabled = true
	env.glow_enabled = true
	var world_env := WorldEnvironment.new()
	world_env.environment = env
	add_child(world_env)

	var sun := DirectionalLight3D.new()
	sun.rotation_degrees = Vector3(-55, -35, 0)
	sun.light_energy = 1.3
	sun.shadow_enabled = true
	sun.directional_shadow_max_distance = 140.0
	add_child(sun)


func _update_camera(delta: float) -> void:
	# Look ahead in the driving direction and pull back at speed.
	var speed_ratio := clampf(player.velocity.length() / 28.0, 0.0, 1.0)
	var target := player.global_position + player.velocity * 0.35
	_cam_focus = _cam_focus.lerp(target, clampf(delta * 5.0, 0.0, 1.0))
	_cam_zoom = lerpf(_cam_zoom, lerpf(1.0, 1.2, speed_ratio), clampf(delta * 2.0, 0.0, 1.0))
	camera.look_at_from_position(_cam_focus + CAMERA_OFFSET * _cam_zoom, _cam_focus)


## Keeps civilian cars driving around near the player.
func _update_traffic() -> void:
	for car: TrafficCar in traffic_root.get_children():
		if car.global_position.distance_to(player.global_position) > TRAFFIC_DESPAWN_DISTANCE:
			car.queue_free()
	if traffic_root.get_child_count() >= TRAFFIC_COUNT:
		return
	var pos := world.random_road_position_near(player.global_position, 30.0, 95.0)
	if pos == Vector3.INF:
		return
	var car := TrafficCar.new()
	car.setup(world, pos)
	traffic_root.add_child(car)


func _update_police(delta: float) -> void:
	for cop: PoliceCar in police_root.get_children():
		if not cop.is_wrecked and cop.global_position.distance_to(player.global_position) > POLICE_DESPAWN_DISTANCE:
			cop.queue_free()

	spawn_timer -= delta
	var max_police := 1 + wanted_level * 2
	if spawn_timer > 0.0 or _active_police().size() >= max_police:
		return
	spawn_timer = maxf(0.8, 3.0 - wanted_level * 0.4)
	var pos := world.random_road_position_near(player.global_position, 41.0, 64.0)
	if pos == Vector3.INF:
		return
	var cop := PoliceCar.new()
	cop.setup(player, world, 0.92 + wanted_level * 0.05)
	cop.position = pos
	var to_player := player.global_position - pos
	cop.rotation.y = atan2(to_player.x, to_player.z)
	cop.wrecked.connect(_on_police_wrecked)
	police_root.add_child(cop)


func _update_bust(delta: float) -> void:
	var near := 0
	for cop in _active_police():
		if cop.global_position.distance_to(player.global_position) < BUST_RADIUS:
			near += 1
	if near > 0 and player.velocity.length() < BUST_SPEED:
		bust_meter += delta * (1.0 + 0.5 * (near - 1))
	else:
		bust_meter = maxf(0.0, bust_meter - delta * 1.5)
	if bust_meter >= BUST_TIME:
		_end_run("BUSTED!")


func _on_police_wrecked(cop: PoliceCar) -> void:
	var boom := Explosion.new()
	boom.position = cop.global_position
	effects_root.add_child(boom)
	if state == State.PLAYING:
		wreck_bonus += WRECK_BONUS


func _setup_input() -> void:
	_add_keys("accelerate", [KEY_W, KEY_UP])
	_add_keys("brake", [KEY_S, KEY_DOWN])
	_add_keys("steer_left", [KEY_A, KEY_LEFT])
	_add_keys("steer_right", [KEY_D, KEY_RIGHT])
	_add_keys("handbrake", [KEY_SPACE])
	_add_keys("nitro", [KEY_SHIFT])
	_add_keys("pause", [KEY_ESCAPE])
	_add_keys("confirm", [KEY_ENTER, KEY_KP_ENTER, KEY_R])
	# Gamepad.
	_add_axis("accelerate", JOY_AXIS_TRIGGER_RIGHT, 1.0)
	_add_axis("brake", JOY_AXIS_TRIGGER_LEFT, 1.0)
	_add_axis("steer_left", JOY_AXIS_LEFT_X, -1.0)
	_add_axis("steer_right", JOY_AXIS_LEFT_X, 1.0)
	_add_button("handbrake", JOY_BUTTON_RIGHT_SHOULDER)
	_add_button("nitro", JOY_BUTTON_X)
	_add_button("pause", JOY_BUTTON_START)
	_add_button("confirm", JOY_BUTTON_A)


func _ensure_action(action: String) -> void:
	if not InputMap.has_action(action):
		InputMap.add_action(action, 0.2)


func _add_keys(action: String, keys: Array) -> void:
	_ensure_action(action)
	for k in keys:
		var ev := InputEventKey.new()
		ev.physical_keycode = k
		InputMap.action_add_event(action, ev)


func _add_axis(action: String, axis: JoyAxis, value: float) -> void:
	_ensure_action(action)
	var ev := InputEventJoypadMotion.new()
	ev.axis = axis
	ev.axis_value = value
	InputMap.action_add_event(action, ev)


func _add_button(action: String, button: JoyButton) -> void:
	_ensure_action(action)
	var ev := InputEventJoypadButton.new()
	ev.button_index = button
	InputMap.action_add_event(action, ev)

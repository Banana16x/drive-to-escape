class_name SaveData
extends RefCounted
## Local progress (best score, banked cash).

const PATH := "user://save.cfg"

var best_score := 0
var total_cash := 0


func load_data() -> void:
	var cfg := ConfigFile.new()
	if cfg.load(PATH) != OK:
		return
	best_score = cfg.get_value("stats", "best_score", 0)
	total_cash = cfg.get_value("stats", "total_cash", 0)


func save_data() -> void:
	var cfg := ConfigFile.new()
	cfg.set_value("stats", "best_score", best_score)
	cfg.set_value("stats", "total_cash", total_cash)
	cfg.save(PATH)

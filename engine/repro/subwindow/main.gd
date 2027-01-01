extends Control
# A second OS window opened and closed again and again while the render thread draws many small viewports. Closing a window frees
# its swap chain, and that ends the frame in work from the main thread: with the separate render thread the process dies with
# "Index p_index = N is out of bounds (count = N)" in the render graph, or with a broken command buffer.
# SUBWINDOW_SECS (default 10) is the length.
var start = Time.get_ticks_msec()
var secs = 10.0
var polys = []
var win: Window
var closed = 0
var frames = 0

func _ready():
	if OS.has_environment("SUBWINDOW_SECS"):
		secs = OS.get_environment("SUBWINDOW_SECS").to_float()
	for i in 24:
		var v = SubViewport.new()
		v.size = Vector2i(96, 96)
		v.render_target_update_mode = SubViewport.UPDATE_ALWAYS
		add_child(v)
		var p = Polygon2D.new()
		v.add_child(p)
		polys.append(p)
		var s = Sprite2D.new()
		s.texture = v.get_texture()
		s.position = Vector2(100 + (i % 6) * 150, 100 + (i / 6) * 150)
		add_child(s)

func _process(_d):
	frames += 1
	for p in polys:
		var a = PackedVector2Array()
		for k in 24:
			a.append(Vector2(48, 48) + Vector2(40 + 6 * sin(frames * 0.1 + k), 0).rotated(k * TAU / 24))
		p.polygon = a
	if win and frames % 4 == 0:
		win.queue_free()
		win = null
		closed += 1
	elif not win and frames % 4 == 2:
		win = Window.new()
		win.size = Vector2i(200, 150)
		win.position = Vector2i(50, 50)
		add_child(win)
	if (Time.get_ticks_msec() - start) / 1000.0 > secs:
		print("SUBWINDOW done closed=%d frames=%d" % [closed, frames])
		get_tree().quit()

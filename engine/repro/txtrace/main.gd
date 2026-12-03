extends Control
# Glyph atlas race: 60 labels get 4 new random glyphs (CJK and Latin, many sizes and outlines) every frame, so the
# text server keeps writing new glyphs into its atlas pages while earlier uploads of those pages are queued.
# With the separate render thread on stock 4.7.2 this logs "_texture_2d_update" errors; it quits after 1200 frames
# or 45 seconds, whichever comes first (new CJK glyphs at large sizes make a frame slow on a software display).
var labels = []
var n = 0
func _ready():
	seed(1)
	for i in 60:
		var l = Label.new()
		l.position = Vector2((i % 10) * 120, (i / 10) * 110)
		l.add_theme_font_size_override("font_size", 8 + (i * 3) % 90)
		l.add_theme_constant_override("outline_size", i % 5)
		add_child(l)
		labels.append(l)
func _process(_d):
	n += 1
	for l in labels:
		var s = ""
		for k in 4:
			s += char(0x4E00 + randi() % 20000) if randi() % 2 == 0 else char(0x41 + randi() % 58)
		l.text = s
	if n == 1200 or Time.get_ticks_msec() > 45000:
		print("txtrace done: %d frames" % n)
		get_tree().quit()

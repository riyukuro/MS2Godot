extends Node3D
# Material update list race: every frame the main thread makes new ShaderMaterials and StandardMaterial3Ds (their
# RIDs are made with material_create_from_shader, which queues a material update on the calling thread) and drops
# the ones made the frame before (the render thread frees them). It also makes CHURN ShaderMaterials a frame and drops
# each one at once: the render thread frees it while it is still queued for its update, as the main thread queues the
# next ones. With the separate render thread on stock 4.7.2 and 4.8-rc2 the two threads change material_update_list at once, the
# render thread logs self_list.h errors and can hang (main thread stuck in sync). Quits after FRAMES frames or 60 s.
const PER_FRAME = 400
const CHURN = 2000
const FRAMES = 3000
var shader: Shader
var keep = []
var meshes = []
var n = 0
func _ready():
	shader = Shader.new()
	shader.code = "shader_type spatial; uniform vec4 tint : source_color; void fragment() { ALBEDO = tint.rgb; }"
	var cam = Camera3D.new()
	cam.position = Vector3(0, 0, 12)
	add_child(cam)
	var box = BoxMesh.new()
	for i in 32:
		var mi = MeshInstance3D.new()
		mi.mesh = box
		mi.position = Vector3((i % 8) - 3.5, (i / 8) - 1.5, 0) * 1.5
		add_child(mi)
		meshes.append(mi)
func _process(_d):
	n += 1
	var made = []
	for i in PER_FRAME:
		var m
		if i % 2 == 0:
			m = ShaderMaterial.new()
			m.shader = shader
			m.set_shader_parameter("tint", Color(randf(), randf(), randf()))
		else:
			m = StandardMaterial3D.new()
			m.albedo_color = Color(randf(), randf(), randf())
		m.get_rid()
		made.append(m)
	for i in CHURN:
		var c = ShaderMaterial.new()
		c.shader = shader
		c.get_rid()
	for i in meshes.size():
		meshes[i].material_override = made[(n + i) % made.size()]
	keep = made
	if n % 500 == 0:
		print("frame ", n)
	if n == FRAMES or Time.get_ticks_msec() > 60000:
		print("matstress done: %d frames" % n)
		get_tree().quit()

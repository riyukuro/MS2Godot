extends Node3D
# Repro for RID_Alloc::get_owned_list() returning uninitialized slots (validator bit 31 set) in
# RendererCompositorStorage::compositor_effect_free() with --render-thread separate.
const BATCH = 32
const FRAMES = 200
var n = 0
var keep_c = []
var keep_e = []

func _ready():
	var cam = Camera3D.new()
	add_child(cam)

func _process(_d):
	n += 1
	# Drop previous frame's Compositors first so their RID slots are freed on the render thread,
	# leaving stale CowData pointers in slot memory.
	keep_c.clear()
	# Allocate new Compositors on the main thread (compositor_allocate reuses freed slots with the
	# uninitialized bit set and queues compositor_initialize on the render thread), interleaved with
	# freeing old CompositorEffects so compositor_effect_free runs on the render thread before
	# compositor_initialize finishes.
	var old_e = keep_e
	keep_e = []
	for i in BATCH:
		var c = Compositor.new()
		var e = CompositorEffect.new()
		c.compositor_effects = [e]
		keep_c.append(c)
		keep_e.append(e)
		if i < old_e.size():
			old_e[i] = null
	old_e.clear()
	if n % 50 == 0:
		print("frame ", n)
	if n >= FRAMES:
		print("compositor done: %d frames" % n)
		get_tree().quit()

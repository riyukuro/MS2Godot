extends Node3D
# Quit crash: a camera and one mesh, quit after 120 frames. With the separate render thread on stock 4.7.2 and 4.8-rc2 the quit
# logs "This function (finalize) can only be called from the render thread" and the process dies (core dump).
var n = 0
func _ready():
	var cam = Camera3D.new()
	cam.position = Vector3(0, 0, 3)
	add_child(cam)
	var mi = MeshInstance3D.new()
	mi.mesh = BoxMesh.new()
	add_child(mi)
func _process(_d):
	n += 1
	if n == 120:
		print("quit requested")
		get_tree().quit()

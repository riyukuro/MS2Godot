extends Node3D
# Texture arrays made and let go on two threads while four others upload plain textures. The layers of one array go to the
# graphics card by several of the engine's transfer workers. An engine that remembers only the last of them records the image
# barriers of the others after the image is gone: the validation layer reports it (run.sh counts it as validation_errors), and
# Mesa's Radeon driver crashes on it.
const SECONDS = 10
const LAYERS = 30
const MAKERS = 2
const LOADERS = 4
const SIZE = 128
var stop = false
var threads: Array[Thread] = []
var made = 0
var lock = Mutex.new()
func _ready():
	for i in MAKERS + LOADERS:
		var t = Thread.new()
		t.start(make_arrays if i < MAKERS else make_plain)
		threads.append(t)
func picture(value):
	var bytes = PackedByteArray()
	bytes.resize(SIZE * SIZE) # DXT5 has one byte a pixel
	bytes.fill(value)
	return Image.create_from_data(SIZE, SIZE, false, Image.FORMAT_DXT5, bytes)
func make_arrays():
	var layers: Array[Image] = []
	for i in LAYERS:
		layers.append(picture(i + 1))
	while not stop:
		var a = Texture2DArray.new()
		a.create_from_images(layers)
		OS.delay_usec(500)
		a = null
		lock.lock()
		made += 1
		lock.unlock()
		OS.delay_usec(2000)
func make_plain():
	var image = picture(7)
	while not stop:
		var t = ImageTexture.create_from_image(image)
		OS.delay_usec(300)
		t = null
func _process(_d):
	if Time.get_ticks_msec() < SECONDS * 1000:
		return
	stop = true
	for t in threads:
		t.wait_to_finish()
	threads.clear()
	print("arraylayers done: %d arrays" % made)
	set_process(false)
	get_tree().quit()

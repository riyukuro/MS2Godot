extends Node3D
# Path tracer test for custom shader samplers (sampler2DArray, sampler3D) and textureQueryLod in hit shaders.
# Four unshaded quads, raster frame first, then the same frame path traced (denoiser off):
#   arr   sampler2DArray, layer 1 is red: red = marker.
#   vol   sampler3D, slice 1 of 2 is green: green = marker.
#   lod   textureQueryLod on a 256x256 sampler2D: red = LOD / 4, blue = marker.
#   alod  textureQueryLod on the sampler2DArray: red = LOD / 4, green = marker.
# marker is 0.5 in raster and 1.0 only when the quad's own custom hit shader drew it: hit shaders have no
# derivatives and answer fwidth() with a constant 1e-6. A raster fallback or a failed hit shader reads 0.5 or other.
# The traced LOD comes from a ray cone, not screen derivatives, so it must be within MAX_LOD_DIFF of raster. The cone
# narrows by cos^2 off the view axis as the raster derivatives do, so both quads (about 11 and 29 degrees off axis)
# match raster to a few hundredths; without that the off-axis quad reads about 0.4 above raster.
# Prints one PTS line per quad and frame, then "PTSAMPLERS PASS" or "PTSAMPLERS FAIL <reasons>", and saves
# raster.png / traced.png to the directory in env PTSAMPLERS_OUT when set.
const MAX_LOD_DIFF = 0.25
const TRACE_TIMEOUT = 90.0
const MARKER = "float marker(vec2 uv) { return fwidth(uv.x) < 1e-5 ? 1.0 : 0.5; }\n"

var cam: Camera3D
var env: Environment
var quads = {}
var phase = 0
var t = 0.0
var raster = {}
var last_fail = ""

func _shader(code: String) -> ShaderMaterial:
	var sh = Shader.new()
	sh.code = "shader_type spatial;\nrender_mode unshaded, cull_disabled;\n" + MARKER + code
	var m = ShaderMaterial.new()
	m.shader = sh
	return m

func _solid(c: Color, size: int, mips: bool) -> Image:
	var img = Image.create(size, size, false, Image.FORMAT_RGBA8)
	img.fill(c)
	if mips:
		img.generate_mipmaps()
	return img

func _quad(name: String, x: float, mat: Material):
	var mi = MeshInstance3D.new()
	var q = QuadMesh.new()
	q.size = Vector2(2, 2)
	mi.mesh = q
	mi.material_override = mat
	mi.position = Vector3(x, 0, -8)
	add_child(mi)
	quads[name] = mi

func _ready():
	cam = Camera3D.new()
	add_child(cam)
	env = Environment.new()
	env.background_mode = Environment.BG_COLOR
	env.background_color = Color(0.05, 0.05, 0.05)
	env.tonemap_mode = Environment.TONE_MAPPER_LINEAR
	var we = WorldEnvironment.new()
	we.environment = env
	add_child(we)

	var arr = Texture2DArray.new()
	arr.create_from_images([_solid(Color(0, 0, 1), 256, true), _solid(Color(1, 0, 0), 256, true)])
	var vol = ImageTexture3D.new()
	vol.create(Image.FORMAT_RGBA8, 16, 16, 2, false, [_solid(Color(0, 0, 1), 16, false), _solid(Color(0, 1, 0), 16, false)])
	var flat = ImageTexture.create_from_image(_solid(Color(1, 1, 1), 256, true))

	var m_arr = _shader("uniform sampler2DArray arr;\nvoid fragment() { ALBEDO = texture(arr, vec3(UV, 1.0)).rgb * marker(UV); }\n")
	m_arr.set_shader_parameter("arr", arr)
	var m_vol = _shader("uniform sampler3D vol;\nvoid fragment() { ALBEDO = texture(vol, vec3(UV, 0.75)).rgb * marker(UV); }\n")
	m_vol.set_shader_parameter("vol", vol)
	var m_lod = _shader("uniform sampler2D flat_tex : filter_linear_mipmap;\nvoid fragment() { float l = textureQueryLod(flat_tex, UV).y; ALBEDO = vec3(clamp(l / 4.0, 0.0, 1.0), 0.0, texture(flat_tex, UV).b * marker(UV)); }\n")
	m_lod.set_shader_parameter("flat_tex", flat)
	var m_alod = _shader("uniform sampler2DArray arr : filter_linear_mipmap;\nvoid fragment() { float l = textureQueryLod(arr, UV).y; ALBEDO = vec3(clamp(l / 4.0, 0.0, 1.0), marker(UV), 0.0); }\n")
	m_alod.set_shader_parameter("arr", arr)
	_quad("arr", -4.5, m_arr)
	_quad("vol", -1.5, m_vol)
	_quad("lod", 1.5, m_lod)
	_quad("alod", 4.5, m_alod)
	print("PTS adapter ", RenderingServer.get_video_adapter_name())

func _traced() -> int:
	if not ClassDB.class_has_integer_constant("Viewport", "RENDER_INFO_RT_TRACED"):
		return -1 # engine without the query
	return get_viewport().get_render_info(Viewport.RENDER_INFO_TYPE_VISIBLE, ClassDB.class_get_integer_constant("Viewport", "RENDER_INFO_RT_TRACED"))

func _read(tag: String) -> Dictionary:
	var img = get_viewport().get_texture().get_image()
	var out = {}
	for k in quads:
		var p = cam.unproject_position(quads[k].global_position)
		var c = img.get_pixelv(Vector2i(p)).srgb_to_linear()
		out[k] = c
		print("PTS %s %s r=%.3f g=%.3f b=%.3f lod=%.2f" % [tag, k, c.r, c.g, c.b, c.r * 4.0])
	var dir = OS.get_environment("PTSAMPLERS_OUT")
	if dir != "":
		img.save_png(dir.path_join(tag + ".png"))
	return out

func _check(c: Dictionary) -> String:
	var bad = []
	if not (c["arr"].r > 0.8 and c["arr"].g < 0.2 and c["arr"].b < 0.2):
		bad.append("arr")
	if not (c["vol"].g > 0.8 and c["vol"].r < 0.2 and c["vol"].b < 0.2):
		bad.append("vol")
	if not (c["lod"].b > 0.8 and absf(c["lod"].r - raster["lod"].r) * 4.0 <= MAX_LOD_DIFF):
		bad.append("lod")
	if not (c["alod"].g > 0.8 and absf(c["alod"].r - raster["alod"].r) * 4.0 <= MAX_LOD_DIFF):
		bad.append("alod")
	return " ".join(bad)

func _process(d):
	t += d
	if phase == 0 and t > 2.0:
		raster = _read("raster")
		env.pathtracing_denoiser = 0
		env.pathtracing_max_bounces = 1
		env.pathtracing_enabled = true
		phase = 1
		t = 0.0
	elif phase == 1 and int((t - d) / 2.0) != int(t / 2.0):
		# Custom hit groups compile in the background; poll until all four quads read right.
		var tr = _traced()
		print("PTS t=%.0f traced=%d" % [t, tr])
		if tr == 0:
			return
		last_fail = _check(_read("traced"))
		if last_fail == "":
			print("PTSAMPLERS PASS")
			get_tree().quit(0)
		elif t > TRACE_TIMEOUT:
			print("PTSAMPLERS FAIL " + last_fail)
			get_tree().quit(1)
	elif phase == 1 and t > TRACE_TIMEOUT + 5.0:
		print("PTSAMPLERS FAIL no traced frame")
		get_tree().quit(1)

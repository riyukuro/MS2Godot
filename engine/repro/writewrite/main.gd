extends Node
# The same kind of write into one buffer or texture as the last use of one frame and the first use of the next, on the main
# rendering device. Each frame writes, copies out and writes again: the last write lies behind every other barrier of its
# frame and the first one of the next frame before them, so only a barrier of its own separates the two. An engine that
# looks for earlier writes in the current frame only gives none, and the validation layer's synchronisation check reports it.
# The kind is the first argument after --: bufclear, buffer, texclear, image, slices (two layers, each through its own view),
# color and depth (a render target that is cleared).
const FRAMES = 200
const SIZE = 256
const BYTES = 65536
const IMAGE = """#version 450
layout(local_size_x = 8, local_size_y = 8) in;
layout(set = 0, binding = 0, rgba8) uniform writeonly image2D t;
void main() { imageStore(t, ivec2(gl_GlobalInvocationID.xy), vec4(1)); }"""
const BUFFER = """#version 450
layout(local_size_x = 8) in;
layout(set = 0, binding = 0, std430) buffer B { uint v[]; };
void main() { v[gl_GlobalInvocationID.x] = 1u; }"""
var rd: RenderingDevice
var kind = ""
var layers = 1
var target: RID
var copy: RID
var pipeline: RID
var framebuffer: RID
var sets = []
var frames = 0

func _ready():
	kind = OS.get_cmdline_user_args()[0]
	layers = 2 if kind == "slices" else 1
	RenderingServer.call_on_render_thread(setup)

func _process(_delta):
	RenderingServer.call_on_render_thread(step)
	frames += 1
	if frames == FRAMES:
		print("WRITEWRITE ", kind, " frames=", frames)
		get_tree().quit()

func setup():
	rd = RenderingServer.get_rendering_device()
	if kind in ["bufclear", "buffer"]:
		target = rd.storage_buffer_create(BYTES)
		copy = rd.storage_buffer_create(BYTES)
	else:
		var write_bit = {"texclear": RenderingDevice.TEXTURE_USAGE_CAN_COPY_TO_BIT, "color": RenderingDevice.TEXTURE_USAGE_COLOR_ATTACHMENT_BIT,
				"depth": RenderingDevice.TEXTURE_USAGE_DEPTH_STENCIL_ATTACHMENT_BIT}.get(kind, RenderingDevice.TEXTURE_USAGE_STORAGE_BIT)
		target = texture(write_bit | RenderingDevice.TEXTURE_USAGE_CAN_COPY_FROM_BIT)
		copy = texture(RenderingDevice.TEXTURE_USAGE_CAN_COPY_TO_BIT | (write_bit if kind == "depth" else 0))
	if kind in ["color", "depth"]:
		framebuffer = rd.framebuffer_create([target])
	if kind in ["bufclear", "texclear", "color", "depth"]:
		return
	var source = RDShaderSource.new()
	source.source_compute = BUFFER if kind == "buffer" else IMAGE
	var shader = rd.shader_create_from_spirv(rd.shader_compile_spirv_from_source(source))
	pipeline = rd.compute_pipeline_create(shader)
	for i in layers:
		var uniform = RDUniform.new()
		uniform.uniform_type = RenderingDevice.UNIFORM_TYPE_STORAGE_BUFFER if kind == "buffer" else RenderingDevice.UNIFORM_TYPE_IMAGE
		uniform.add_id(rd.texture_create_shared_from_slice(RDTextureView.new(), target, i, 0) if kind == "slices" else target)
		sets.append(rd.uniform_set_create([uniform], shader, 0))

func texture(usage):
	var format = RDTextureFormat.new()
	format.width = SIZE
	format.height = SIZE
	format.format = RenderingDevice.DATA_FORMAT_D32_SFLOAT if kind == "depth" else RenderingDevice.DATA_FORMAT_R8G8B8A8_UNORM
	format.array_layers = layers
	if layers > 1:
		format.texture_type = RenderingDevice.TEXTURE_TYPE_2D_ARRAY
	format.usage_bits = usage | RenderingDevice.TEXTURE_USAGE_SAMPLING_BIT
	return rd.texture_create(format, RDTextureView.new())

func step():
	write()
	if kind in ["bufclear", "buffer"]:
		rd.buffer_copy(target, copy, 0, 0, BYTES)
	else:
		for i in layers:
			rd.texture_copy(target, copy, Vector3(), Vector3(), Vector3(SIZE, SIZE, 1), 0, 0, i, i)
	write()

func write():
	if kind == "bufclear":
		rd.buffer_clear(target, 0, BYTES)
	elif kind == "texclear":
		rd.texture_clear(target, Color.RED, 0, 1, 0, 1)
	elif framebuffer.is_valid():
		rd.draw_list_begin(framebuffer, RenderingDevice.DRAW_CLEAR_ALL, [Color.RED])
		rd.draw_list_end()
	else:
		var list = rd.compute_list_begin()
		rd.compute_list_bind_compute_pipeline(list, pipeline)
		for uniform_set in sets:
			rd.compute_list_bind_uniform_set(list, uniform_set, 0)
			rd.compute_list_dispatch(list, 32, 1 if kind == "buffer" else 32, 1)
		rd.compute_list_end()

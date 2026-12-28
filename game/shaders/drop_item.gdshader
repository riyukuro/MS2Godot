// A dropped item in one draw: the glass box of its grade with the item's icon inside (DropItemDraw). The pixels are those of
// character_lit.gdshader for the same two meshes: the box as MS2GlassMaterial and the icon as MS2StandardMaterial, both lit
// by MS2Light (its light form 1) with no specular and no normal map, blended with SRCALPHA / INVSRCALPHA.
//
// All items of a field share the material, so the engine draws the ones that follow each other in its depth order as
// instances of one call; which model an item has (its material colours) and which icon are values of the instance.
// An item is three instances of the one mesh, each sorted by itself as the box's panels and the icon are when each is a draw:
// the box's panels that draw before the icon, the icon, and the panels that draw after it. An instance drops the triangles that
// are not its part's. A panel's side is told by the client's sort key (the depth of its bound's centre less the bound's radius)
// against the icon's, so a panel seen nearly from its edge draws before the icon, as the client has it.
// An item that lies on the ground has its bob and its turn from here (DropMotion's rest), so nothing of it is written while it lies.
// Vertex: UV2.x 0 the icon, 1 the box; CUSTOM0 the bound of the triangle's panel, centre and radius, less the icon's, in the model's space.
// CASTER: the shadow's form (ModelBuilder.Attached: opaque, cut by the base map's alpha test alone).
shader_type spatial;
#include "res://shaders/ms2_lights.gdshaderinc"
#include "res://shaders/ms2_fog.gdshaderinc"
#include "res://shaders/field_billboard.gdshaderinc"
#ifdef CASTER
render_mode unshaded, cull_disabled, skip_vertex_transform;
#else
render_mode unshaded, blend_mix, depth_draw_never, cull_disabled, skip_vertex_transform;
#endif

global uniform vec3 ms2_ambient;
global uniform vec3 ms2_sun_color;
global uniform vec3 ms2_sun_ambient;
global uniform vec3 ms2_sun_dir;
global uniform vec3 ms2_hfog_color;
global uniform vec3 ms2_hfog;
global uniform vec3 ms2_env_tone;

const bool specular_on = false;
const float spec_power = 1.0;
#include "res://shaders/ms2_std_light.gdshaderinc"

// x the model (the row of the box_ arrays) + MODELS * the part (0 the icon, 1 the box behind the icon, 2 the box before it, 3 all of it),
// y the icon's layer, z SetNodeAlpha's factor (the fade of a removed item), w when it came to rest on drop_time's clock,
// below 0 while its node carries it
instance uniform vec4 drop_look = vec4(24.0, 0.0, 1.0, -1.0);

const int MODELS = 8;   // DropItemDraw.MaxModels
uniform float drop_time = 0.0;
uniform vec2 rest_bob = vec2(0.0, 1.0);   // the style's bounce height and period
uniform float rest_turn = 0.0;            // its turn about the up axis, radians a second
uniform vec4 box_ambient[MODELS];    // w the material alpha
uniform vec3 box_diffuse[MODELS];
uniform vec3 box_emissive[MODELS];
uniform vec4 icon_ambient[MODELS];
uniform vec3 icon_diffuse[MODELS];
uniform vec3 icon_emissive[MODELS];
uniform sampler2D base_tex : filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D gloss_tex : filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D env_tex : filter_linear_mipmap, repeat_disable;
uniform sampler2DArray icon_tex : filter_linear_mipmap_anisotropic, repeat_enable;
uniform vec3 env_u = vec3(1.0, 0.0, 0.0);   // in the model's space
uniform vec3 env_v = vec3(0.0, 1.0, 0.0);
// the alpha tests: clip above, below, equal to w (character_lit's alpha_clip and alpha_ref); zero without one
uniform vec4 box_test[MODELS];
uniform vec4 icon_test[MODELS];

varying flat int row;
varying flat int box;
varying flat vec3 eu;
varying flat vec3 ev;
varying vec3 world_normal;
varying vec3 world_pos;

void vertex() {
	int look = int(drop_look.x + 0.5);
	int part = look / MODELS;
	row = look - part * MODELS;
	box = int(UV2.x + 0.5);
	mat4 model = MODEL_MATRIX;
	if (drop_look.w >= 0.0) {
		float t = drop_time - drop_look.w;
		float c = cos(rest_turn * t), s = sin(rest_turn * t);
		mat3 turned = mat3(vec3(c, 0.0, -s), vec3(0.0, 1.0, 0.0), vec3(s, 0.0, c)) * mat3(model);
		model = mat4(vec4(turned[0], 0.0), vec4(turned[1], 0.0), vec4(turned[2], 0.0), model[3]);
		model[3].y -= 0.5 * rest_bob.x * sin(TAU * fract(t / rest_bob.y));
	}
	bool mine;
	if (box == 0) {
		mine = part == 0 || part == 3;
		mat4 f = bb_matrix(model, MAIN_CAM_INV_VIEW_MATRIX);
		VERTEX = (f * vec4(VERTEX, 1.0)).xyz;
		NORMAL = normalize(mat3(f) * NORMAL);
	} else {
		float later = CUSTOM0.w * length(model[0].xyz) + dot(mat3(model) * CUSTOM0.xyz, INV_VIEW_MATRIX[2].xyz);
		mine = part == 3 || part == (later > 0.0 ? 2 : 1);
	}
	world_normal = mat3(model) * NORMAL;
	world_pos = (model * vec4(mine ? VERTEX : vec3(0.0), 1.0)).xyz;
	VERTEX = (VIEW_MATRIX * vec4(world_pos, 1.0)).xyz;
	NORMAL = normalize(mat3(VIEW_MATRIX) * world_normal);
	fog_share = ms2_fog_share(VIEW_MATRIX, world_pos, CAMERA_VISIBLE_LAYERS);
	eu = normalize(mat3(model) * env_u);
	ev = normalize(mat3(model) * env_v);
}

bool cut(vec4 test, float a) {
	return test.x > 0.5 && a > test.w || test.y > 0.5 && a < test.w || test.z > 0.5 && a == test.w;
}

void fragment() {
	vec4 t = box != 0 ? texture(base_tex, UV) : texture(icon_tex, vec3(UV, drop_look.y));
#ifdef CASTER
	if (cut(box != 0 ? box_test[row] : icon_test[row], t.a)) {
		discard;
	}
	ALBEDO = vec3(0.0);
#else
	vec4 mat_a = box != 0 ? box_ambient[row] : icon_ambient[row];
	vec3 mat_d = box != 0 ? box_diffuse[row] : icon_diffuse[row];
	vec3 mat_e = box != 0 ? box_emissive[row] : icon_emissive[row];
	float a = t.a * (mat_a.w * drop_look.z);
	vec3 n = normalize(world_normal);
	vec3 v = normalize(INV_VIEW_MATRIX[3].xyz - world_pos);
	float i0 = max(dot(-ms2_sun_dir, n), 0.0);
	vec3 diffuse = ms2_sun_color * i0 + ms2_sun_ambient * (1.0 - i0);
	vec3 ambient = ms2_ambient;
	vec3 no_spec = vec3(0.0);
	ms2_std_lights(world_pos, n, v, false, diffuse, ambient, no_spec);
	diffuse += ms2_own_light_at(world_pos, n);
	vec3 env = vec3(0.0);
	if (box != 0) {
		// the reflection (no tint: no light runs in the client's pixel shader for this material), then the glass's opacity
		// and its alpha test, then the day's tone (character_lit)
		vec3 r = normalize(reflect(-v, n));
		env = clamp(texture(env_tex, vec2(0.5 * dot(eu, r) + 0.5, -0.5 * dot(ev, r) + 0.5)).rgb, 0.0, 1.0) * clamp(texture(gloss_tex, UV).rgb, 0.0, 1.0);
		a = clamp(a + (env.r + env.g + env.b) / 3.0, 0.0, 1.0);
		env *= ms2_env_tone;
	}
	if (cut(box != 0 ? box_test[row] : icon_test[row], a)) {
		discard;
	}
	vec3 c = (mat_e + ambient * mat_a.rgb + diffuse * mat_d) * t.rgb + env;
	if ((CAMERA_VISIBLE_LAYERS & FOG_LAYER) != 0u) {
		c = mix(c, ms2_hfog_color, ms2_hfog_share(world_pos.y, ms2_hfog));
	}
	ALBEDO = clamp(mix(c, ms2_fog_color, fog_share), 0.0, 1.0);
	FOG = vec4(0.0);
	ALPHA = min(a, 1.0);
#endif
}

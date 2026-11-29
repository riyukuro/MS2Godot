// The item icon on a ground drop (CDropItem::SetIconTexture, dropitem.cpp:386): the icon is the base map of the grade model's
// "Item_Icon:0" mesh, which hangs under an NiBillboardNode (ALWAYS_FACE_CAMERA) in every drop model, so it keeps facing the
// camera while the box around it spins (CDropItem::FUN_1411925e0 turns the whole entity). Unshaded, alpha tested at 0.5.
// ALPHA starts at 1 - GeometryInstance3D.transparency, the removal fade DropLayer.Fade sets on every mesh of the drop (the
// client fades the whole entity, vfunc_40(1, 0, 0, 0.5)), so the icon's alpha multiplies it instead of replacing it.
shader_type spatial;
render_mode unshaded, cull_back;
#include "res://shaders/field_billboard.gdshaderinc"

uniform sampler2D icon : source_color, filter_linear, repeat_enable;

void vertex() {
	if (bb_mode >= 0) {
		mat4 f = bb_matrix(MODEL_MATRIX, MAIN_CAM_INV_VIEW_MATRIX);
		VERTEX = (f * vec4(VERTEX, 1.0)).xyz;
		NORMAL = normalize(mat3(f) * NORMAL);
	}
}

void fragment() {
	vec4 c = texture(icon, UV);
	ALBEDO = c.rgb;
	ALPHA *= c.a;
	ALPHA_SCISSOR_THRESHOLD = 0.5;
}

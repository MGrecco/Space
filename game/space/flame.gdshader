// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

shader_type spatial;
render_mode unshaded, blend_add, shadows_disabled, cull_disabled, depth_draw_never;

// One soft puff of fire, always turned to the camera. Vertex color is its tint.
#include "noise.gdshaderinc"

varying float id;

void vertex() {
	id = float(INSTANCE_ID % 97);
	float size = length(MODEL_MATRIX[0].xyz);
	MODELVIEW_MATRIX = VIEW_MATRIX * mat4(INV_VIEW_MATRIX[0] * size, INV_VIEW_MATRIX[1] * size, INV_VIEW_MATRIX[2] * size, MODEL_MATRIX[3]);
}

void fragment() {
	float d = length(UV - 0.5) * 2.0;
	float torn = noise3(vec3(UV * 4.0 + id, TIME * 1.7)) * 0.7;
	float puff = smoothstep(1.0, 0.0, d + torn * 0.75);
	ALBEDO = COLOR.rgb * (0.5 + puff * 1.6);
	ALPHA = puff * COLOR.a;
}

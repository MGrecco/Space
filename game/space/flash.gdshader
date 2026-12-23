// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

shader_type spatial;
render_mode unshaded, blend_add, shadows_disabled, cull_disabled, depth_draw_never;

// The first instant of an explosion: a glare with a thin streak across it, as a
// camera sees it. It always faces the camera.
uniform vec3 tint : source_color = vec3(1.0, 0.78, 0.52);
uniform float power = 1.0;

void vertex() {
	float size = length(MODEL_MATRIX[0].xyz);
	MODELVIEW_MATRIX = VIEW_MATRIX * mat4(INV_VIEW_MATRIX[0] * size, INV_VIEW_MATRIX[1] * size, INV_VIEW_MATRIX[2] * size, MODEL_MATRIX[3]);
}

void fragment() {
	vec2 p = UV * 2.0 - 1.0;
	float d = length(p);
	float edge = smoothstep(1.0, 0.3, d);
	float glare = 0.020 / (d * d + 0.012) + 0.10 * edge;
	float streak = 0.006 / (abs(p.y) + 0.010) * smoothstep(1.0, 0.0, abs(p.x));
	ALBEDO = tint * (glare + streak * 0.5) * edge * power;
}

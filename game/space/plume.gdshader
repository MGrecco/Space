// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

shader_type spatial;
render_mode unshaded, blend_add, shadows_disabled, cull_disabled, depth_draw_never;

// The plume behind an engine: it swells out of nothing, so no rim shows where it
// starts, and thins away astern.
uniform vec3 tint : source_color = vec3(0.45, 0.85, 1.0);
uniform float power = 0.0;
uniform float strength = 1.0;
varying float along;

void vertex() {
	along = clamp(UV.y * 2.0, 0.0, 1.0); // the side of the cone uses half the texture
}

void fragment() {
	float core = pow(abs(dot(NORMAL, VIEW)), 2.0);
	float fade = pow(1.0 - along, 2.2) * smoothstep(0.0, 0.22, along) * 1.5 * strength;
	float flicker = 0.92 + 0.08 * sin(TIME * 41.0 + along * 17.0);
	ALBEDO = mix(tint, vec3(1.0), fade * core * 0.7) * power * flicker;
	ALPHA = core * fade * clamp(power, 0.0, 1.0);
}

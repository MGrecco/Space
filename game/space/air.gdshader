// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

shader_type spatial;
render_mode unshaded, blend_add, cull_front, shadows_disabled;

// The glow of air around the edge of a planet, on a shell a little larger than it.
uniform vec3 to_star = vec3(-0.93, 0.25, -0.22);
uniform vec3 noon : source_color = vec3(0.40, 0.62, 0.95);
uniform vec3 dusk : source_color = vec3(0.95, 0.34, 0.15);

varying vec3 n;

void vertex() {
	n = normalize(mat3(MODEL_MATRIX) * NORMAL);
}

void fragment() {
	float sun = dot(normalize(n), normalize(to_star));
	float depth = pow(clamp(dot(-NORMAL, VIEW), 0.0, 1.0) * 3.4, 2.6);
	ALBEDO = mix(dusk, noon, smoothstep(0.0, 0.4, sun)) * clamp(depth, 0.0, 1.0) * smoothstep(-0.25, 0.25, sun) * 0.85;
}

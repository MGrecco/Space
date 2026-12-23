// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

shader_type spatial;
render_mode unshaded, blend_add, shadows_disabled, cull_disabled;

// A ball of burning gas. Age runs from 0, a flash, to 1, gone.
#include "noise.gdshaderinc"

uniform float age = 0.0;
uniform float seed = 0.0;
varying vec3 p;

void vertex() {
	p = VERTEX;
	VERTEX *= 1.0 + (fbm(p * 1.6 + seed, 2) - 0.38) * 0.7;
}

void fragment() {
	float edge = pow(abs(dot(normalize(NORMAL), VIEW)), 2.2);
	float churn = fbm(p * 3.0 + seed + vec3(0.0, age * 1.6, 0.0), 5);
	float left = smoothstep(age * 1.15 - 0.15, age * 1.15 + 0.20, churn + 0.12);
	float hot = clamp(1.25 - age * 1.7 + (churn - 0.5) * 0.9, 0.0, 1.0);
	vec3 color = mix(vec3(0.55, 0.07, 0.015), mix(vec3(1.0, 0.38, 0.07), vec3(1.0, 0.86, 0.6), smoothstep(0.55, 1.0, hot)), smoothstep(0.05, 0.6, hot));
	ALBEDO = color * (0.30 + hot * hot * 1.0);
	ALPHA = clamp(edge * left * (1.0 - smoothstep(0.65, 1.0, age)), 0.0, 1.0);
}

// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

shader_type spatial;
render_mode unshaded, shadows_disabled, cull_front, depth_draw_never, depth_test_disabled;

// A cloud of burning gas with real depth: every pixel looks through the cloud in
// steps, adding up fire and the smoke in front of it, and stops at whatever hull
// stands inside. Age runs from 0, a flash, to 1, gone.
#include "noise.gdshaderinc"

const int STEPS = 22;
uniform float age = 0.0;
uniform float seed = 0.0;
uniform vec3 to_star = vec3(-0.75, 0.42, 0.5);
uniform sampler2D depth : hint_depth_texture, filter_nearest;
varying vec3 eye; // in the cloud's own space, where its radius is 1
varying vec3 back;
varying vec3 star;

void vertex() {
	mat4 inside = inverse(MODEL_MATRIX);
	eye = (inside * vec4(CAMERA_POSITION_WORLD, 1.0)).xyz;
	star = normalize((inside * vec4(to_star, 0.0)).xyz);
	back = VERTEX;
}

void fragment() {
	vec3 way = normalize(back - eye);
	float middle = -dot(eye, way);
	float half_chord = 1.0 - (dot(eye, eye) - middle * middle);
	if (half_chord <= 0.0) discard;
	half_chord = sqrt(half_chord);
	float from = max(middle - half_chord, 0.0), to = middle + half_chord;

	// How far away the solid thing behind this pixel is.
	vec4 solid = INV_PROJECTION_MATRIX * vec4(SCREEN_UV * 2.0 - 1.0, texture(depth, SCREEN_UV).r, 1.0);
	if (abs(solid.w) > 0.0000001) to = min(to, length(solid.xyz / solid.w) / length(MODEL_MATRIX[0].xyz));
	if (to <= from) discard;

	float stride = 2.0 / float(STEPS);
	float t = from + stride * hash13(vec3(FRAGCOORD.xy, seed)); // hides the steps
	float clear = 1.0;
	vec3 light = vec3(0.0);
	float thin = 1.0 - smoothstep(0.55, 1.0, age);
	for (int i = 0; i < STEPS && t < to && clear > 0.03; i++, t += stride) {
		vec3 p = eye + way * t;
		float r = length(p);
		float churn = fbm(p * 2.3 + seed - normalize(p + 0.0001) * age * 0.7, 4);
		float thick = smoothstep(0.0, 0.32, churn * 1.75 - r * 0.95 - 0.10 - age * 0.22) * thin;
		if (thick < 0.01) continue;
		// The middle stays hot longest; the outside turns to soot.
		float hot = clamp(1.30 - age * 1.45 - r * 0.55 + (churn - 0.45) * 1.5, 0.0, 1.0);
		vec3 fire = mix(vec3(0.55, 0.05, 0.01), mix(vec3(1.0, 0.25, 0.03), vec3(1.0, 0.60, 0.24), smoothstep(0.55, 1.0, hot)), smoothstep(0.08, 0.55, hot));
		vec3 soot = vec3(0.035, 0.030, 0.028) * (0.35 + 1.6 * max(dot(p / max(r, 0.01), star), 0.0));
		float stop = 1.0 - exp(-thick * stride * 7.5);
		light += clear * stop * (fire * hot * hot * 2.5 + soot);
		clear *= 1.0 - stop;
	}
	ALPHA = 1.0 - clear;
	ALBEDO = light / max(ALPHA, 0.001);
}

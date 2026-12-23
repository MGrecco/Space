// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

shader_type spatial;
render_mode blend_add, cull_disabled, shadows_disabled, unshaded;

// A shield is almost invisible until something strikes it. Then it lights up
// around the place that was hit.
uniform vec3 tint : source_color = vec3(0.37, 0.82, 0.77);
uniform float strength = 0.0;
uniform float flare = 0.0;
uniform vec3 hit_from = vec3(0.0, 0.0, -1.0);

varying vec3 place;

void vertex() {
	place = normalize(VERTEX);
}

void fragment() {
	float edge = pow(1.0 - abs(dot(NORMAL, VIEW)), 2.5);
	float near = pow(max(dot(normalize(place), normalize(hit_from)), 0.0), 4.0);
	float ripple = 0.75 + 0.25 * sin(length(place - normalize(hit_from)) * 40.0 - TIME * 18.0);
	ALBEDO = tint;
	ALPHA = clamp(edge * strength + flare * near * ripple, 0.0, 1.0);
}

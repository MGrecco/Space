// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

shader_type canvas_item;

// The finish of a film print, over the view of space but not the controls:
// darker corners, cool shadows, warm highlights and a trace of grain.
uniform sampler2D screen : hint_screen_texture, filter_linear;

float grain(vec2 p) {
	return fract(sin(dot(p, vec2(12.9898, 78.233))) * 43758.5453);
}

void fragment() {
	vec2 away = SCREEN_UV - 0.5;
	float corner = dot(away, away);
	vec2 split = away * corner * 0.004;
	vec3 color = vec3(texture(screen, SCREEN_UV - split).r, texture(screen, SCREEN_UV).g, texture(screen, SCREEN_UV + split).b);
	float bright = dot(color, vec3(0.30, 0.59, 0.11));
	color *= mix(vec3(0.93, 0.99, 1.08), vec3(1.04, 1.0, 0.95), smoothstep(0.0, 0.6, bright));
	color *= 1.0 - smoothstep(0.12, 0.62, corner) * 0.55;
	color += (grain(FRAGCOORD.xy + fract(TIME) * 61.0) - 0.5) * 0.016 * (1.0 - bright * 0.6);
	COLOR = vec4(max(color, 0.0), 1.0);
}

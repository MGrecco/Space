// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

shader_type canvas_item;
render_mode blend_add, unshaded;

// Riding a current: threads of light that stream past from the point ahead. They
// gather faintly while the drive charges and rush by on the way.
uniform float strength = 0.0; // 0 none, 1 carried
uniform float run = 0.0; // how far the threads have streamed
uniform vec2 ahead = vec2(0.5, 0.45); // where the bow points, on the screen
uniform float shape = 1.78;

float hash(vec2 p) {
	p = fract(p * vec2(123.34, 456.21));
	p += dot(p, p + 45.32);
	return fract(p.x * p.y);
}

float threads(float angle, float depth, float count, float seed) {
	float lane = floor(angle * count);
	float across = abs(fract(angle * count) - 0.5) * 2.0;
	float luck = hash(vec2(lane, seed));
	float along = fract(depth * (0.25 + luck * 0.35) + luck * 17.0 + run * (0.7 + luck));
	return smoothstep(1.0, 0.15, across) * smoothstep(0.0, 0.5, along) * smoothstep(1.0, 0.85, along) * step(0.45, luck);
}

void fragment() {
	vec2 p = (SCREEN_UV - ahead) * vec2(shape, 1.0);
	float far = length(p);
	float angle = atan(p.y, p.x) / TAU + 0.5;
	float depth = 0.35 / (far + 0.03);
	float light = threads(angle, depth, 90.0, 1.0) + threads(angle, depth * 1.7, 170.0, 2.0) * 0.6 + threads(angle, depth * 0.6, 41.0, 3.0) * 0.5;
	float open = smoothstep(0.04, 0.55, far);
	vec3 color = mix(vec3(0.35, 0.95, 0.88), vec3(0.62, 0.50, 1.0), hash(vec2(floor(angle * 41.0), 5.0)));
	float mist = exp(-far * 5.0) * 0.35;
	COLOR = vec4(color * (light * open * 0.85 + mist * strength) * strength, 1.0);
}

// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

shader_type spatial;

// A rock adrift: a ball beaten out of shape, split by glowing cracks. They are
// widest on the side that is weakest, and spread as it takes damage.
#include "noise.gdshaderinc"

uniform float seed = 0.0;
uniform vec3 flaw = vec3(0.0); // toward the cracked side, or nothing
uniform float damage = 0.0; // 0 whole, 1 about to break

varying vec3 way;

float height(vec3 p, int detail) {
	float lumps = fbm(p * 1.3 + seed, detail);
	float edges = abs(noise3(p * 2.1 + seed * 3.0) - 0.5) * 2.0;
	return 0.72 + lumps * 0.38 + edges * 0.12;
}

void vertex() {
	way = normalize(VERTEX);
	VERTEX *= height(way, 3);
}

float crack(vec3 p) {
	vec3 bent = p + (vec3(noise3(p * 4.0 + seed), noise3(p * 4.0 + 9.0), noise3(p * 4.0 + 17.0)) - 0.5) * 0.5;
	return abs(noise3(bent * 3.1 + seed * 2.0) - 0.5);
}

void fragment() {
	vec3 p = normalize(way);
	const float e = 0.012;
	vec3 x = normalize(cross(p, abs(p.y) > 0.9 ? vec3(1, 0, 0) : vec3(0, 1, 0)));
	vec3 y = cross(p, x);
	float h = height(p, 6);
	float dx = (height(normalize(p + x * e), 6) - h) / e, dy = (height(normalize(p + y * e), 6) - h) / e;
	float pits = fbm(p * 26.0 + seed, 3);
	vec3 up = normalize(p * h - x * dx * 1.3 - y * dy * 1.3 + (pits - 0.5) * 0.35 * x);
	NORMAL = normalize((VIEW_MATRIX * MODEL_MATRIX * vec4(up, 0.0)).xyz);

	float side = length(flaw) > 0.5 ? smoothstep(0.55, 0.95, dot(p, normalize(flaw))) : 0.0;
	float width = 0.004 + 0.030 * side + 0.035 * damage;
	float open = crack(p);
	float line = (1.0 - smoothstep(width * 0.4, width, open)) * clamp(side + damage * 1.2, 0.0, 1.0);
	float warm = (1.0 - smoothstep(0.0, width * 5.0, open)) * clamp(side + damage, 0.0, 1.0);

	vec3 stone = mix(vec3(0.13, 0.115, 0.11), vec3(0.36, 0.32, 0.29), fbm(p * 5.0 + seed, 4));
	ALBEDO = stone * (0.6 + pits * 0.7) * (1.0 - line * 0.8);
	ROUGHNESS = 0.95;
	SPECULAR = 0.2;
	EMISSION = vec3(1.0, 0.36, 0.08) * (line * 3.2 + warm * 0.16) * (0.85 + 0.15 * sin(TIME * 1.7 + h * 20.0));
}

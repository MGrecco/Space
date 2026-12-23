// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

shader_type spatial;

// Orr: a small grey moon, cratered at every size.
#include "noise.gdshaderinc"

varying vec3 local;

// Bowls with raised rims, scattered over the surface. Gives height, and how
// much bright dust was thrown out.
vec2 craters(vec3 p, float seed) {
	vec3 cell = floor(p);
	float height = 0.0, bright = 0.0;
	for (int x = -1; x <= 1; x++) for (int y = -1; y <= 1; y++) for (int z = -1; z <= 1; z++) {
		vec3 c = cell + vec3(float(x), float(y), float(z));
		vec3 r = hash33(c + seed);
		float size = 0.16 + 0.34 * r.x * r.x;
		float d = distance(p, c + 0.5 + (r - 0.5) * 0.7) / size;
		if (d > 2.2) continue;
		float bowl = smoothstep(0.0, 1.0, d) - 1.0;
		float rim = exp(-pow((d - 1.0) * 4.0, 2.0)) * 0.42;
		height += (min(bowl, 0.0) * step(d, 1.0) + rim) * size;
		bright += smoothstep(2.2, 0.9, d) * step(0.8, r.y) * 0.3;
	}
	return vec2(height, bright);
}

vec2 surface(vec3 p) {
	vec2 a = craters(p * 3.2, 1.0) * vec2(0.34, 1.0);
	vec2 b = craters(p * 8.0, 2.0) * vec2(0.13, 0.7);
	vec2 c = craters(p * 21.0, 3.0) * vec2(0.045, 0.3);
	return vec2(a.x + b.x + c.x + fbm(p * 7.0, 5) * 0.05, a.y + b.y + c.y);
}

void vertex() {
	local = normalize(VERTEX);
}

void fragment() {
	vec2 s = surface(local);
	float e = 0.0022;
	vec3 slope = vec3(surface(local + vec3(e, 0, 0)).x, surface(local + vec3(0, e, 0)).x, surface(local + vec3(0, 0, e)).x) - s.x;
	NORMAL = normalize(NORMAL - (VIEW_MATRIX * MODEL_MATRIX * vec4(slope / e, 0.0)).xyz / length(MODEL_MATRIX[0].xyz) * 0.62);
	float plains = smoothstep(0.42, 0.62, fbm(local * 2.2 + 3.0, 4));
	vec3 rock = mix(vec3(0.27, 0.25, 0.24), vec3(0.44, 0.42, 0.40), plains);
	ALBEDO = rock * (0.75 + fbm(local * 40.0, 3) * 0.5) + s.y * 0.12;
	ROUGHNESS = 1.0;
	SPECULAR = 0.1;
}

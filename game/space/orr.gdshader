// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

shader_type spatial;

// Orr: a small grey moon, cratered at every size.
#include "noise.gdshaderinc"

varying vec3 local;

// Bowls with raised rims, scattered over the surface. Gives which way and how
// steeply the ground rises (xyz), and how much bright dust was thrown out (w).
vec4 craters(vec3 p, float seed) {
	vec3 cell = floor(p);
	vec4 sum = vec4(0.0);
	for (int x = -1; x <= 1; x++) for (int y = -1; y <= 1; y++) for (int z = -1; z <= 1; z++) {
		vec3 c = cell + vec3(float(x), float(y), float(z));
		vec3 r = hash33(c + seed);
		float size = 0.16 + 0.34 * r.x * r.x;
		vec3 from = p - (c + 0.5 + (r - 0.5) * 0.7);
		float far = length(from), d = far / size;
		if (d > 2.2) continue;
		float bowl = d < 1.0 ? 6.0 * d * (1.0 - d) : 0.0;
		float rim = exp(-pow((d - 1.0) * 4.0, 2.0)) * 0.42 * -32.0 * (d - 1.0);
		sum += vec4(from / max(far, 0.0001) * (bowl + rim), smoothstep(2.2, 0.9, d) * step(0.8, r.y) * 0.3);
	}
	return sum;
}

vec3 rolling(vec3 p) {
	const float e = 0.02;
	float h = fbm(p, 4);
	return (vec3(fbm(p + vec3(e, 0, 0), 4), fbm(p + vec3(0, e, 0), 4), fbm(p + vec3(0, 0, e), 4)) - h) / e;
}

// Detail too small to see from here is left out; it is costly to work out.
vec4 surface(vec3 p, float pixel) {
	vec4 sum = craters(p * 3.2, 1.0) * vec4(vec3(1.09), 1.0) + craters(p * 8.0, 2.0) * vec4(vec3(1.04), 0.7);
	if (pixel < 0.012) sum += craters(p * 21.0, 3.0) * vec4(vec3(0.945), 0.3) * smoothstep(0.012, 0.007, pixel);
	if (pixel < 0.004) sum += craters(p * 58.0, 4.0) * vec4(vec3(0.93), 0.2) * smoothstep(0.004, 0.0022, pixel);
	sum.xyz += rolling(p * 7.0) * 0.35;
	return sum;
}

void vertex() {
	local = normalize(VERTEX);
}

void fragment() {
	vec3 way = normalize(local);
	vec4 s = surface(way, length(fwidth(local)));
	vec3 slope = s.xyz - way * dot(s.xyz, way);
	NORMAL = normalize((VIEW_MATRIX * MODEL_MATRIX * vec4(way - slope * 0.55, 0.0)).xyz);
	float plains = smoothstep(0.42, 0.62, fbm(local * 2.2 + 3.0, 4));
	vec3 rock = mix(vec3(0.27, 0.25, 0.24), vec3(0.44, 0.42, 0.40), plains);
	ALBEDO = rock * (0.75 + fbm(local * 40.0, 3) * 0.5) + s.w * 0.12;
	ROUGHNESS = 1.0;
	SPECULAR = 0.1;
}

// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

shader_type sky;

// Deep space: layers of stars, a band of distant ones, and slow clouds of gas.
// The currents of the Aether show as faint teal threads.
#include "noise.gdshaderinc"

uniform vec3 to_star = vec3(-0.75, 0.42, 0.5);
uniform vec3 gas_a : source_color = vec3(0.10, 0.16, 0.36);
uniform vec3 gas_b : source_color = vec3(0.42, 0.16, 0.30);
uniform vec3 thread : source_color = vec3(0.18, 0.62, 0.58);

vec3 stars(vec3 way, float scale, float rare, float size) {
	vec3 p = way * scale;
	vec3 cell = floor(p);
	vec3 light = vec3(0.0);
	vec3 r = hash33(cell);
	if (r.x > rare) {
		vec3 middle = cell + 0.2 + 0.6 * hash33(cell + 7.0);
		// Measured across the sky, so stars stay round.
		float d = length(cross(way, normalize(middle))) * scale;
		float bright = pow(hash13(cell + 3.0), 7.0) * 2.4 + 0.14;
		vec3 tint = mix(vec3(1.0, 0.78, 0.6), vec3(0.68, 0.82, 1.0), r.y);
		light = tint * bright * (smoothstep(size, 0.0, d) + 0.10 * bright * smoothstep(size * 5.0, 0.0, d));
	}
	return light;
}

void sky() {
	vec3 way = EYEDIR;
	// A tilted band where the stars and gas are thickest.
	float tilt = dot(way, normalize(vec3(0.35, 0.86, 0.30)));
	float band = exp(-tilt * tilt * 9.0);

	vec3 warp = vec3(fbm(way * 2.1, 3), fbm(way * 2.1 + 5.2, 3), fbm(way * 2.1 + 9.7, 3));
	float gas = fbm(way * 2.6 + warp * 1.9, 5);
	float dust = fbm(way * 5.5 + warp * 2.6 + 3.0, 4);
	float cloud = smoothstep(0.38, 0.95, gas) * (0.18 + band);
	vec3 color = mix(gas_a, gas_b, smoothstep(0.35, 0.65, warp.y)) * cloud * 0.42;
	color += gas_a * band * 0.10;
	color *= 1.0 - smoothstep(0.45, 0.68, dust) * 0.75 * band; // dark lanes

	float line = abs(fbm(way * 3.2 + warp * 1.4 + 21.0, 4) - 0.47);
	color += thread * smoothstep(0.05, 0.0, line) * smoothstep(0.45, 0.8, gas) * 0.018;

	color += stars(way, 40.0, 0.965, 0.030);
	color += stars(way, 105.0, 0.965 - band * 0.05, 0.070) * 0.7;
	color += stars(way, 240.0, 0.970 - band * 0.16, 0.15) * 0.30;

	// The system's own star.
	float sun = max(dot(way, normalize(to_star)), 0.0);
	color += vec3(1.0, 0.86, 0.64) * (smoothstep(0.99955, 0.9998, sun) * 14.0 + pow(sun, 2500.0) * 3.0 + pow(sun, 350.0) * 0.45 + pow(sun, 40.0) * 0.07);
	COLOR = color + vec3(0.0015, 0.002, 0.004);
}

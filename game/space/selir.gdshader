// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

shader_type spatial;
render_mode unshaded;

// Selir always shows one face to its star: burning day, a thin ring of twilight
// where the seas and cities are, and endless night under ice.
#include "noise.gdshaderinc"

uniform vec3 to_star = vec3(-0.93, 0.25, -0.22);
uniform vec3 light_speech : source_color = vec3(0.55, 0.95, 0.88);

varying vec3 n;

void vertex() {
	n = normalize(mat3(MODEL_MATRIX) * NORMAL);
}

void fragment() {
	vec3 way = normalize(n);
	float sun = dot(way, normalize(to_star));

	vec3 warp = vec3(fbm(way * 3.0, 4), fbm(way * 3.0 + 4.1, 4), fbm(way * 3.0 + 8.3, 4));
	float height = fbm(way * 4.2 + warp * 1.2, 7);
	float fine = fbm(way * 19.0 + warp * 2.0, 5);

	// Ground by how much sun it gets: scorched, dry, green and sea, then ice.
	vec3 scorched = mix(vec3(0.62, 0.40, 0.21), vec3(0.88, 0.70, 0.45), height * 0.8 + fine * 0.5);
	vec3 dry = mix(vec3(0.36, 0.20, 0.12), vec3(0.66, 0.42, 0.25), fine + height * 0.3);
	vec3 land = mix(vec3(0.07, 0.13, 0.08), vec3(0.28, 0.27, 0.15), fine * 1.3);
	vec3 sea = vec3(0.012, 0.055, 0.085);
	vec3 ice = mix(vec3(0.28, 0.36, 0.46), vec3(0.55, 0.63, 0.72), fine);
	float shore = smoothstep(0.475, 0.49, height + (fine - 0.5) * 0.10);
	float edge = sun + (height - 0.5) * 0.35 + (fine - 0.5) * 0.10;
	vec3 ground = mix(mix(sea, land, shore), dry, smoothstep(0.10, 0.30, edge));
	ground = mix(ground, scorched, smoothstep(0.30, 0.62, edge));
	ground = mix(ice, ground, smoothstep(-0.32, -0.12, edge));

	// Cloud gathers where hot air meets cold.
	float swirl = fbm(way * vec3(3.2, 6.0, 3.2) + warp * 2.6 + vec3(TIME * 0.003, 0.0, 0.0), 6);
	float cloud = smoothstep(0.47, 0.70, swirl) * smoothstep(0.75, 0.15, sun) * smoothstep(-0.55, -0.05, sun);

	float day = smoothstep(-0.10, 0.34, sun);
	vec3 low = mix(vec3(1.0, 0.42, 0.20), vec3(1.0, 0.96, 0.90), smoothstep(0.02, 0.38, sun)); // light through thick air
	vec3 color = mix(ground, vec3(0.86, 0.85, 0.83), cloud * 0.85) * day * low;
	color += ground * 0.010 + vec3(0.002, 0.004, 0.009); // night is not quite black

	// The cities talk in light along the ring of dusk.
	float ring = smoothstep(-0.24, -0.08, sun) * smoothstep(0.09, -0.01, sun);
	float city = smoothstep(0.52, 0.68, fbm(way * 26.0, 3)) * shore;
	vec3 cell = way * 330.0;
	float id = hash13(floor(cell));
	float spark = smoothstep(0.5, 0.0, length(fract(cell) - 0.5)) * step(0.55, id);
	float pulse = 0.35 + 0.65 * pow(0.5 + 0.5 * sin(TIME * (0.5 + id * 1.4) + id * 90.0), 3.0);
	color += light_speech * ring * city * (spark * pulse * 3.0 + 0.10) * (1.0 - cloud * 0.8);

	// Air: blue over the day, red along the dusk.
	float rim = pow(1.0 - clamp(dot(NORMAL, VIEW), 0.0, 1.0), 3.2);
	color += mix(vec3(0.95, 0.32, 0.14), vec3(0.45, 0.66, 0.95), smoothstep(-0.02, 0.40, sun)) * rim * smoothstep(-0.22, 0.22, sun) * 0.85;
	ALBEDO = color * 0.50;
}

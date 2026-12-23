// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

shader_type spatial;
render_mode unshaded;

// Selir always shows one face to its star: burning day, a thin ring of
// twilight where the cities are, and endless night.
uniform vec3 to_star = vec3(-0.93, 0.22, 0.12);
uniform vec3 day : source_color = vec3(0.90, 0.72, 0.45);
uniform vec3 dusk : source_color = vec3(0.62, 0.30, 0.22);
uniform vec3 night : source_color = vec3(0.03, 0.05, 0.10);
uniform vec3 light_speech : source_color = vec3(0.55, 0.95, 0.88);

varying vec3 world_normal;

void vertex() {
	world_normal = normalize(mat3(MODEL_MATRIX) * NORMAL);
}

float hash(vec3 p) { return fract(sin(dot(p, vec3(12.9898, 78.233, 37.719))) * 43758.5453); }

float noise(vec3 p) {
	vec3 i = floor(p), f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	return mix(
		mix(mix(hash(i), hash(i + vec3(1, 0, 0)), f.x), mix(hash(i + vec3(0, 1, 0)), hash(i + vec3(1, 1, 0)), f.x), f.y),
		mix(mix(hash(i + vec3(0, 0, 1)), hash(i + vec3(1, 0, 1)), f.x), mix(hash(i + vec3(0, 1, 1)), hash(i + vec3(1, 1, 1)), f.x), f.y), f.z);
}

void fragment() {
	vec3 n = normalize(world_normal);
	float sun = dot(n, normalize(to_star));
	float bands = noise(n * vec3(5.0, 16.0, 5.0)) * 0.6 + noise(n * vec3(14.0, 34.0, 14.0)) * 0.4;
	vec3 color = mix(night, dusk, smoothstep(-0.12, 0.06, sun));
	color = mix(color, day, smoothstep(0.02, 0.45, sun)) * (0.45 + 0.6 * bands);

	// The cities talk in points of light along the twilight.
	vec3 cell = n * 60.0;
	float id = hash(floor(cell));
	float point = smoothstep(0.42, 0.10, length(fract(cell) - 0.5)) * step(0.55, id);
	float ring = smoothstep(-0.20, -0.08, sun) * smoothstep(0.10, 0.0, sun);
	float pulse = 0.35 + 0.65 * pow(0.5 + 0.5 * sin(TIME * (0.6 + id) + id * 90.0), 2.0);
	color += light_speech * point * ring * pulse * 1.6;

	float rim = pow(1.0 - clamp(dot(NORMAL, VIEW), 0.0, 1.0), 3.0);
	ALBEDO = color + day * rim * 0.35 * smoothstep(-0.25, 0.3, sun);
}

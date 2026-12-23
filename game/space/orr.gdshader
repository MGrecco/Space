// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

shader_type spatial;

// Orr: a small grey moon, roughened with layered noise.
uniform vec3 rock : source_color = vec3(0.40, 0.39, 0.41);

varying vec3 local;

float hash(vec3 p) { return fract(sin(dot(p, vec3(12.9898, 78.233, 37.719))) * 43758.5453); }

float noise(vec3 p) {
	vec3 i = floor(p), f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	return mix(
		mix(mix(hash(i), hash(i + vec3(1, 0, 0)), f.x), mix(hash(i + vec3(0, 1, 0)), hash(i + vec3(1, 1, 0)), f.x), f.y),
		mix(mix(hash(i + vec3(0, 0, 1)), hash(i + vec3(1, 0, 1)), f.x), mix(hash(i + vec3(0, 1, 1)), hash(i + vec3(1, 1, 1)), f.x), f.y), f.z);
}

float height(vec3 p) {
	return noise(p * 5.0) * 0.5 + noise(p * 13.0) * 0.3 + noise(p * 34.0) * 0.2;
}

void vertex() {
	local = normalize(VERTEX);
}

void fragment() {
	float h = height(local);
	vec3 slope = vec3(height(local + vec3(0.012, 0, 0)), height(local + vec3(0, 0.012, 0)), height(local + vec3(0, 0, 0.012))) - h;
	NORMAL = normalize(NORMAL - (VIEW_MATRIX * MODEL_MATRIX * vec4(slope, 0.0)).xyz * 0.25);
	ALBEDO = rock * (0.5 + 0.8 * h);
	ROUGHNESS = 0.95;
}

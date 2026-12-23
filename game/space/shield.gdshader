// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

shader_type spatial;
render_mode blend_add, cull_disabled, shadows_disabled, unshaded;

#include "res://space/noise.gdshaderinc"

// A shield can barely be seen until something strikes it. Each strike flashes
// where it lands and sends rings out across the shell, and the rings light up
// the fine lattice of cells that the shield is made of.
const int MOST = 14;
const float PHI = 1.618033989;
const float CELLS = 2400.0;

uniform vec3 tint : source_color = vec3(0.37, 0.82, 0.77);
uniform vec3 ember : source_color = vec3(1.0, 0.36, 0.12);
uniform float strength = 0.0; // 1 while the shield is up
uniform float sweep = 2.0;    // runs from -1.3 to 1.3 as the shield is raised
uniform vec4 impacts[14];     // where on the shell, and seconds ago
uniform vec4 forces[14];      // how hard, how worn that side is, and how far the rings go
uniform int impact_count = 0;

varying vec3 place;

void vertex() {
	place = VERTEX;
}

float part_of(float a, float b) {
	return fract(a * b);
}

// The cells are spread like the seeds of a sunflower, which covers a sphere
// evenly with no seams. Gives how close this is to a cell's edge, and its number.
vec2 cell_at(vec3 p) {
	float angle = atan(p.y, p.x), height = p.z;
	float k = max(2.0, floor(log(CELLS * PI * sqrt(5.0) * max(1.0 - height * height, 0.0001)) / log(PHI * PHI)));
	float f = pow(PHI, k) / sqrt(5.0);
	vec2 steps = vec2(round(f), round(f * PHI));
	vec2 turn = TAU * fract((steps + 1.0) * (PHI - 1.0)) - TAU * (PHI - 1.0);
	vec2 rise = -2.0 * steps / CELLS;
	float size = turn.x * rise.y - turn.y * rise.x;
	vec2 from = vec2(angle, height - (1.0 - 1.0 / CELLS));
	vec2 corner = floor(vec2(rise.y * from.x - turn.y * from.y, -rise.x * from.x + turn.x * from.y) / size);
	float first = 9.0, second = 9.0, number = 0.0;
	for (int s = 0; s < 16; s++) {
		vec2 at = corner + vec2(float(s % 4) - 1.0, float(s / 4) - 1.0);
		float z = dot(rise, at) + (1.0 - 1.0 / CELLS);
		z = clamp(z, -1.0, 1.0) * 2.0 - z;
		float i = clamp(floor(CELLS * 0.5 - z * CELLS * 0.5), 0.0, CELLS - 1.0);
		float a = TAU * part_of(i, PHI - 1.0);
		z = 1.0 - (2.0 * i + 1.0) / CELLS;
		float r = sqrt(max(1.0 - z * z, 0.0));
		float d = distance(vec3(cos(a) * r, sin(a) * r, z), p);
		if (d < first - 0.00001) {
			second = first;
			first = d;
			number = i;
		} else if (d < second && d > first + 0.00001) {
			second = d;
		}
	}
	return vec2(second - first, number);
}

void fragment() {
	vec3 p = normalize(place);
	float rim = pow(1.0 - abs(dot(normalize(NORMAL), VIEW)), 4.0);
	float wave = 0.0, core = 0.0, worn = 0.0, all = 0.0001;
	for (int i = 0; i < min(impact_count, MOST); i++) {
		float age = impacts[i].w;
		vec3 force = forces[i].xyz;
		float away = acos(clamp(dot(p, impacts[i].xyz), -1.0, 1.0));
		// The rings start fast and slow down as they spread.
		float front = force.z * (1.0 - exp(-age * 1.5));
		float fade = exp(-age * 1.7);
		float lead = away - front;
		float ring = exp(-pow(lead / (0.03 + front * 0.045), 2.0));
		float second = exp(-pow((away - front * 0.62) / (0.025 + front * 0.035), 2.0)) * 0.55;
		float third = exp(-pow((away - front * 0.33) / (0.02 + front * 0.03), 2.0)) * 0.3;
		float wake = (1.0 - smoothstep(-0.02, 0.02, lead)) * 0.06 * exp(-away * 3.0);
		float here = (ring + second + third + wake) * exp(-away * 0.9) * fade * force.x;
		float flash = exp(-away * away / (0.0035 + 0.012 * force.x)) * exp(-age * 7.0) * force.x;
		wave = max(wave, here); // so that rings that cross stay apart
		core += flash;
		worn += (here + flash) * force.y;
		all += here + flash;
	}
	float raising = exp(-pow((p.z - sweep) / 0.09, 2.0)) * 0.35;
	wave += raising;
	float idle = rim * strength;

	float lines = 0.0, spark = 0.0;
	if (wave + core > 0.003 || idle > 0.05) {
		vec2 cell = cell_at(p);
		float sharp = max(fwidth(dot(p, vec3(1.0))) * 1.5, 0.005);
		// Far away the lattice is finer than a pixel, so it melts into a glow.
		float clear = 1.0 - smoothstep(0.015, 0.04, sharp);
		lines = mix(0.25, 1.0 - smoothstep(0.0, sharp, cell.x), clear);
		float own = hash13(vec3(cell.y, 3.7, 11.3));
		spark = own * own * (0.6 + 0.4 * sin(TIME * (3.0 + own * 9.0) + own * 40.0));
	}
	vec3 color = mix(tint, ember, clamp(worn / all, 0.0, 1.0) * 0.8);
	float near_side = FRONT_FACING ? 1.0 : 0.4;
	vec3 light = color * wave * (0.22 + lines * 1.5 + spark * 0.6);
	light += mix(color, vec3(1.0), 0.55) * core * (1.3 + lines * 1.5);
	light += tint * idle * (0.022 + lines * 0.03);
	ALBEDO = light * near_side;
	ALPHA = 1.0;
}

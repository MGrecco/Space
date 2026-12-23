// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

shader_type spatial;
render_mode blend_add, cull_disabled, shadows_disabled, unshaded;

#include "res://space/noise.gdshaderinc"

// A shield is a restless field of energy, not a wall. At rest only faint wisps
// of it drift by. A strike flashes where it lands and sends ragged waves out
// through the field, which light up the filaments it is made of.
const int MOST = 14;

uniform vec3 tint : source_color = vec3(0.37, 0.82, 0.77);
uniform vec3 ember : source_color = vec3(1.0, 0.36, 0.12);
uniform float strength = 0.0; // 1 while the shield is up
uniform float sweep = 2.0;    // runs from -1.3 to 1.3 as the shield is raised
uniform vec4 impacts[14];     // where on the shell, and seconds ago
uniform vec4 forces[14];      // how hard, how worn that side is, and how far the waves go
uniform int impact_count = 0;

varying vec3 place;

void vertex() {
	place = VERTEX;
	// The whole field breathes a little.
	VERTEX *= 1.0 + 0.012 * sin(TIME * 1.7 + place.z * 5.0) + 0.008 * sin(TIME * 2.9 + place.x * 7.0 + place.y * 4.0);
}

// Thin bright threads where the noise crosses its middle value.
float threads(vec3 p, float thin) {
	return pow(1.0 - abs(noise3(p) * 2.0 - 1.0), thin);
}

void fragment() {
	vec3 p = normalize(place);
	float t = TIME;
	// Everything is drawn in a space that is itself stirred, so nothing is
	// straight or stays still.
	vec3 stir = vec3(noise3(p * 2.6 + vec3(0.0, 0.0, t * 0.35)), noise3(p * 2.6 + vec3(31.0, t * 0.31, 0.0)), noise3(p * 2.6 + vec3(t * 0.27, 57.0, 0.0))) - 0.5;
	vec3 q = p + stir * 0.55;
	float rough = noise3(q * 6.0 + vec3(0.0, t * 0.9, 0.0)) - 0.5;
	float rim = pow(1.0 - abs(dot(normalize(NORMAL), VIEW)), 2.5);

	float wave = 0.0, core = 0.0, worn = 0.0, all = 0.0001;
	for (int i = 0; i < min(impact_count, MOST); i++) {
		float age = impacts[i].w;
		vec3 force = forces[i].xyz;
		float straight = acos(clamp(dot(p, impacts[i].xyz), -1.0, 1.0));
		// The further a wave has come, the more ragged it is.
		float away = straight + rough * (0.05 + min(straight, 1.0) * 0.34) + stir.x * 0.16 * min(straight * 2.0, 1.0);
		float front = force.z * (1.0 - exp(-age * 1.5));
		float fade = exp(-age * 1.6);
		float width = 0.05 + front * 0.10;
		float lead = away - front;
		// Sharp ahead, with a soft trail behind that swings back and forth.
		float ring = exp(-pow(lead / (lead > 0.0 ? width * 0.45 : width * 1.5), 2.0));
		float trail = (1.0 - smoothstep(-0.03, 0.03, lead)) * (0.5 + 0.5 * sin(away * 26.0 - age * 15.0 + rough * 5.0)) * 0.36 * exp(-straight * 1.6);
		float here = (ring + trail) * exp(-straight * 0.9) * fade * force.x;
		float spot = straight * (1.0 + rough * 1.3);
		float flash = exp(-spot * spot / (0.004 + 0.013 * force.x)) * exp(-age * 6.0) * force.x;
		wave = max(wave, here); // so that waves that cross stay apart
		core += flash;
		worn += (here + flash) * force.y;
		all += here + flash;
	}
	wave += exp(-pow((p.z + stir.y * 0.5 - sweep) / 0.13, 2.0)) * 0.4; // being raised

	// What the field is made of: slow large threads, and quick fine ones.
	float web = threads(q * 5.0 + vec3(t * 0.22, 0.0, -t * 0.3), 7.0);
	float fine = 0.0;
	if (wave + core > 0.004) fine = threads(q * 15.0 + stir * 5.0 + vec3(-t * 0.9, t * 0.7, 0.0), 5.0) * (0.55 + 0.45 * noise3(p * 9.0 + t * 3.0));
	float haze = noise3(q * 3.2 - vec3(0.0, t * 0.25, t * 0.18));
	float flicker = 0.86 + 0.14 * noise3(vec3(t * 7.0, p.x * 3.0, p.z * 3.0));

	// A side that is wearing out burns redder and breaks up.
	float tired = clamp(worn / all, 0.0, 1.0);
	vec3 color = mix(tint, ember, tired * 0.8);
	float holes = mix(1.0, smoothstep(0.25, 0.6, haze), tired * 0.6);
	vec3 light = color * wave * flicker * holes * (0.10 + haze * 0.38 + web * 0.85 + fine * 0.95);
	light += mix(color, vec3(1.0), 0.5) * core * (0.9 + web * 0.8 + fine * 1.2);
	light += tint * strength * flicker * (rim * haze * haze * 0.05 + web * haze * haze * (0.012 + rim * 0.05));
	ALBEDO = light * (FRONT_FACING ? 1.0 : 0.4);
	ALPHA = 1.0;
}

// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

shader_type spatial;
render_mode unshaded, blend_add, shadows_disabled, cull_disabled, depth_draw_never;

#include "res://space/noise.gdshaderinc"

// A tractor beam: a wide, faint cone of force with ripples that run back toward
// the ship that pulls.
uniform vec3 tint : source_color = vec3(0.55, 0.75, 1.0);
uniform float reach = 10.0; // its length on screen
varying vec3 place;

void vertex() {
	place = VERTEX;
}

void fragment() {
	float along = place.y + 0.5; // 0 at the ship that pulls, 1 at the one it holds
	float middle = pow(abs(dot(normalize(NORMAL), VIEW)), 1.5);
	float around = atan(place.x, place.z);
	float rough = noise3(vec3(sin(around) * 2.0, along * reach * 0.8 + TIME * 1.6, cos(around) * 2.0));
	float ripple = pow(0.5 + 0.5 * sin((along * reach * 1.6 + TIME * 5.0) + rough * 3.0), 6.0);
	float strand = pow(1.0 - abs(rough * 2.0 - 1.0), 6.0);
	float ends = smoothstep(0.0, 0.04, along) * (1.0 - smoothstep(0.9, 1.0, along) * 0.6);
	ALBEDO = tint * middle * ends * (0.05 + ripple * 0.22 + strand * 0.28);
	ALPHA = 1.0;
}

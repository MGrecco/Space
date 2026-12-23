// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

shader_type spatial;
render_mode cull_disabled;

// Ship plating, and what fighting does to it. Vertex colors carry the paint;
// UV2.x is how strongly a surface glows, UV2.y how much it is plated.
// A hit scorches the hull around it, burns through in the middle and shows the
// glowing structure inside.
#include "noise.gdshaderinc"

const int MOST_HITS = 24;
uniform vec4 hits[24]; // place in the ship's own units, and radius
uniform float heat[24]; // 1 when fresh, cooling to 0
uniform int hit_count = 0;
uniform float glow = 1.0;
uniform float plate = 0.34;
uniform float windows = 0.10;
uniform bool textured = false; // painted with images instead of plates
uniform sampler2D skin : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D lights : source_color, hint_default_black, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D finish : hint_default_white, filter_linear_mipmap_anisotropic, repeat_enable; // green is roughness, blue is metal
uniform vec3 window_light : source_color = vec3(1.0, 0.86, 0.6);

varying vec3 at;
varying vec3 out_way;

void vertex() {
	at = VERTEX;
	out_way = NORMAL;
}

void fragment() {
	// The nearest damage: how far into it this point is, and how hot it is.
	float burn = 0.0, hole = 0.0, ember = 0.0;
	float rough = noise3(at * 9.0) * 0.6 + noise3(at * 23.0) * 0.4;
	for (int i = 0; i < hit_count; i++) {
		float d = distance(at, hits[i].xyz) / max(hits[i].w, 0.001) + (rough - 0.5) * 0.75;
		burn = max(burn, 1.0 - smoothstep(0.45, 1.7, d));
		hole = max(hole, 1.0 - step(0.42, d));
		ember = max(ember, (1.0 - smoothstep(0.42, 0.62 + heat[i] * 0.35, d)) * (0.25 + 0.75 * heat[i]));
	}

	if (!FRONT_FACING) {
		// Inside: dark ribs and decks, lit by what is still burning.
		vec3 rib = abs(fract(at * vec3(5.0, 6.0, 7.0)) - 0.5);
		float frame = step(0.40, max(rib.x, max(rib.y, rib.z)));
		ALBEDO = vec3(0.05, 0.045, 0.04) + frame * 0.05;
		METALLIC = 0.2;
		ROUGHNESS = 0.9;
		float fire = smoothstep(0.45, 0.85, noise3(at * 6.0 + vec3(0.0, TIME * 0.5, 0.0)));
		EMISSION = vec3(1.0, 0.26, 0.05) * (0.06 + fire * 0.9) * (0.25 + burn * 0.8);
	} else {
		if (hole > 0.5) discard;
		vec3 paint = COLOR.rgb;
		float plated = UV2.y;

		// Plates laid like bricks on whichever way the surface faces.
		vec3 facing = abs(normalize(out_way));
		vec2 p = facing.x > facing.y && facing.x > facing.z ? at.zy : facing.y > facing.z ? at.zx : at.xy;
		p /= vec2(plate * 2.6, plate); // long plates, running fore and aft
		p.x += hash13(vec3(floor(p.y), 2.0, 9.0));
		vec2 cell = floor(p), f = fract(p);
		float tone = hash13(vec3(cell, 3.0));
		// Some plates are divided again.
		if (tone > 0.62) {
			vec2 q = p * vec2(3.0, 2.0);
			cell = floor(q) + 91.0;
			f = fract(q);
			tone = hash13(vec3(cell, 7.0));
		}
		vec2 rim = min(f, 1.0 - f) * vec2(2.6, 1.0);
		float soft = max(fwidth(p.x) + fwidth(p.y), 0.0001);
		float far = clamp(1.0 - soft * 2.2, 0.0, 1.0); // fades fine detail in the distance
		float seam = (1.0 - smoothstep(0.012, 0.03 + soft * 0.7, min(rim.x, rim.y))) * plated * far;
		// Small fittings everywhere, close to the limit of what can be seen: this is
		// most of what makes a hull look large.
		vec2 s = p * vec2(9.0, 5.0);
		float fitting = hash13(vec3(floor(s), 13.0));
		vec2 sr = min(fract(s), 1.0 - fract(s));
		float near_enough = clamp(1.0 - soft * 11.0, 0.0, 1.0) * plated;
		float small = step(0.72, fitting) * step(0.12, min(sr.x, sr.y)) * near_enough;
		float wear = noise3(at * vec3(6.0, 6.0, 1.6)) * 0.6 + noise3(at * 31.0) * 0.4;

		vec3 color = paint * (1.0 + (tone - 0.5) * 0.20 * plated * far) * (0.82 + wear * 0.32);
		color *= 1.0 - seam * 0.30;
		color *= 1.0 + small * (fitting - 0.86) * 1.5;

		// Rows of lit windows on some plates.
		vec2 w = vec2(p.x * 22.0, p.y * 4.0);
		float row = step(1.0 - windows, hash13(vec3(floor(w.y), floor(p.x * 0.8), 5.0)));
		vec2 pane = abs(fract(w) - 0.5);
		float lit = row * step(pane.x, 0.26) * step(pane.y, 0.17) * step(0.35, hash13(vec3(floor(w), 11.0))) * step(0.5, plated) * far;

		vec3 shine = vec3(0.0);
		if (textured) {
			color = texture(skin, UV).rgb;
			shine = texture(lights, UV).rgb * 2.2;
			lit = 0.0;
		}
		ALBEDO = mix(color, vec3(0.018, 0.016, 0.015), burn * 0.93);
		METALLIC = mix(0.55, 0.1, burn);
		ROUGHNESS = clamp(0.36 + tone * 0.22 * plated + wear * 0.16 + burn * 0.5, 0.05, 1.0);
		if (textured) {
			vec2 coat = texture(finish, UV).gb;
			ROUGHNESS = clamp(coat.x + burn * 0.5, 0.05, 1.0);
			METALLIC = mix(coat.y, 0.1, burn);
		}
		EMISSION = (textured ? shine : paint * UV2.x) * glow * (1.0 - burn)
			+ window_light * lit * 1.5 * glow * (1.0 - step(0.12, burn))
			+ mix(vec3(0.75, 0.10, 0.015), vec3(1.0, 0.42, 0.10), ember) * ember * ember * 3.0;
	}
}

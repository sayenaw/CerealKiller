shader_type canvas_item;

uniform sampler2D screen_texture : hint_screen_texture, repeat_disable, filter_linear_mipmap;

uniform float curvature : hint_range(0.0, 0.3) = 0.09;
uniform float scanline_count : hint_range(60.0, 600.0) = 240.0;
uniform float scanline_intensity : hint_range(0.0, 0.8) = 0.28;
uniform float noise_intensity : hint_range(0.0, 0.35) = 0.08;
uniform float aberration : hint_range(0.0, 0.01) = 0.0025;
uniform float vignette_strength : hint_range(0.0, 1.5) = 0.65;
uniform vec4 cctv_tint : source_color = vec4(0.82, 1.0, 0.86, 1.0);

float hash(vec2 p) {
	p = fract(p * vec2(123.34, 456.21));
	p += dot(p, p + 45.32);
	return fract(p.x * p.y);
}

vec2 barrel_warp(vec2 uv, float amount) {
	vec2 centered = uv * 2.0 - 1.0;
	vec2 offset = centered.yx * centered.yx;
	centered += centered * offset * amount;
	return centered * 0.5 + 0.5;
}

void fragment() {
	vec2 warped_uv = barrel_warp(SCREEN_UV, curvature);

	if (warped_uv.x < 0.0 || warped_uv.x > 1.0 || warped_uv.y < 0.0 || warped_uv.y > 1.0) {
		COLOR = vec4(0.02, 0.03, 0.02, 1.0);
	} else {
		float r = texture(screen_texture, warped_uv + vec2(aberration, 0.0)).r;
		float g = texture(screen_texture, warped_uv).g;
		float b = texture(screen_texture, warped_uv - vec2(aberration, 0.0)).b;
		vec3 col = vec3(r, g, b);

		// Desaturate 65% toward luminance and apply retro CCTV tint + slight contrast boost
		float lum = dot(col, vec3(0.299, 0.587, 0.114));
		col = mix(col, vec3(lum), 0.65);
		col = clamp((col - 0.5) * 1.18 + 0.52, 0.0, 1.0);
		col *= cctv_tint.rgb;

		// Horizontal CRT scanlines
		float scanline = 0.5 + 0.5 * sin(warped_uv.y * scanline_count * 3.14159265);
		col *= 1.0 - scanline_intensity * (1.0 - scanline);

		// Slow rolling sync bar
		float bar_pos = fract(warped_uv.y - TIME * 0.18);
		float sync_bar = smoothstep(0.0, 0.06, bar_pos) * (1.0 - smoothstep(0.06, 0.14, bar_pos));
		col += sync_bar * 0.06 * cctv_tint.rgb;

		// Animated static grain
		float noise = (hash(warped_uv * vec2(640.0, 360.0) + vec2(TIME * 37.0, TIME * 19.0)) - 0.5) * 2.0;
		col += noise * noise_intensity;

		// CRT edge vignette
		vec2 vig_uv = warped_uv * 2.0 - 1.0;
		float vig = clamp(1.0 - dot(vig_uv, vig_uv) * 0.42 * vignette_strength, 0.0, 1.0);
		col *= vig;

		COLOR = vec4(clamp(col, 0.0, 1.0), 1.0);
	}
}

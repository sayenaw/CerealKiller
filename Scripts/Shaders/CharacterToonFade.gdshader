shader_type spatial;
render_mode cull_back, blend_mix, depth_draw_opaque, diffuse_toon, specular_disabled;

uniform vec4 albedo_color : source_color = vec4(1.0, 1.0, 1.0, 1.0);
uniform sampler2D albedo_texture : source_color, filter_linear_mipmap, repeat_enable;
uniform bool use_texture = false;

uniform vec3 emission_color = vec3(0.0);
uniform float emission_strength : hint_range(0.0, 2.0) = 0.04;

// Standard 3-band matte toon shading (transparent fade variant for HideSpot smoke)
uniform float mid_threshold : hint_range(0.0, 1.0) = 0.14;
uniform float lit_threshold : hint_range(0.0, 1.0) = 0.52;
uniform float band_smoothness : hint_range(0.005, 0.15) = 0.025;
uniform float mid_level : hint_range(0.0, 1.0) = 0.52;
uniform vec4 shadow_tint : source_color = vec4(0.76, 0.75, 0.86, 1.0);

void fragment() {
	vec4 base = albedo_color;
	if (use_texture) {
		base *= texture(albedo_texture, UV);
	}
	ALBEDO = base.rgb;
	ALPHA = base.a;
	ROUGHNESS = 1.0;
	METALLIC = 0.0;
	SPECULAR = 0.0;
	EMISSION = emission_color * emission_strength;
}

void light() {
	float ndotl = clamp(dot(NORMAL, LIGHT), 0.0, 1.0);
	float lit_val = ndotl * ATTENUATION;

	float mid_band = smoothstep(mid_threshold - band_smoothness, mid_threshold + band_smoothness, lit_val);
	float lit_band = smoothstep(lit_threshold - band_smoothness, lit_threshold + band_smoothness, lit_val);

	float shade = mix(0.0, mid_level, mid_band);
	shade = mix(shade, 1.0, lit_band);

	vec3 tint = mix(shadow_tint.rgb, vec3(1.0), lit_band);
	DIFFUSE_LIGHT += (LIGHT_COLOR / PI) * shade * tint;
}

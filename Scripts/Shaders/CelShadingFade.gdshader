shader_type spatial;
render_mode blend_mix, depth_draw_never, cull_back;

uniform vec4 albedo_color : source_color = vec4(1.0);
uniform sampler2D albedo_texture : source_color, hint_default_white;
uniform bool use_texture = false;
uniform vec3 uv_scale = vec3(1.0);
uniform vec3 emission_color : source_color = vec3(0.0);
uniform float emission_strength = 0.04;
uniform float alpha_fade : hint_range(0.0, 1.0) = 1.0;

uniform float shadow_threshold : hint_range(-0.5, 0.5) = 0.06;
uniform float mid_threshold : hint_range(0.0, 1.0) = 0.52;
uniform float band_smoothness : hint_range(0.005, 0.2) = 0.04;
uniform vec3 shadow_tint : source_color = vec3(0.45, 0.43, 0.56);

uniform float specular_strength : hint_range(0.0, 1.0) = 0.14;
uniform float rim_strength : hint_range(0.0, 1.0) = 0.22;
uniform float rim_threshold : hint_range(0.1, 0.95) = 0.65;

void fragment() {
	vec2 uv = UV * uv_scale.xy;
	vec4 tex = use_texture ? texture(albedo_texture, uv) : vec4(1.0);
	ALBEDO = albedo_color.rgb * tex.rgb;
	ALPHA = alpha_fade;
	ROUGHNESS = 0.82;
	METALLIC = 0.0;
	EMISSION = emission_color * emission_strength;
}

void light() {
	float ndl = dot(NORMAL, LIGHT);
	float lit = ndl * ATTENUATION;
	float light_presence = smoothstep(0.01, 0.12, ATTENUATION);

	float band1 = smoothstep(shadow_threshold - band_smoothness, shadow_threshold + band_smoothness, lit);
	float band2 = smoothstep(mid_threshold - band_smoothness, mid_threshold + band_smoothness, lit);
	vec3 band_col = mix(shadow_tint * 0.42, vec3(0.88), band1) + vec3(0.22) * band2;

	DIFFUSE_LIGHT += ALBEDO * band_col * (LIGHT_COLOR / 3.14159265) * light_presence;

	vec3 h = normalize(VIEW + LIGHT);
	float spec = smoothstep(0.92, 0.95, max(dot(NORMAL, h), 0.0)) * specular_strength * band1 * light_presence;
	float rim = smoothstep(rim_threshold, rim_threshold + 0.08, 1.0 - max(dot(NORMAL, VIEW), 0.0)) * rim_strength * band1 * light_presence;
	SPECULAR_LIGHT += (spec + rim) * LIGHT_COLOR / 3.14159265;
}

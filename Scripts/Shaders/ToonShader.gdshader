/*
	Toon Shader by Firerabbit
	
	MIT License
*/

shader_type spatial;
render_mode ambient_light_disabled;

uniform vec4 color : source_color = vec4(1.0);
uniform sampler2D tex : source_color, hint_default_white;
uniform int uv_mode = 0;
uniform vec2 uv_size = vec2(1);

uniform float shadow : hint_range(0.0, 1.0) = 0.5;
uniform float shadow_width : hint_range(0.001, 0.5) = 0.0;
uniform vec3 shadow_color: source_color = vec3(0.705);

uniform float _specular_smoothness : hint_range(0.0,0.5) = 0.01;
uniform float _specular_strength : hint_range(0.0,0.25) = 0.075;
uniform float _glossiness : hint_range(0.0,0.5) = 0.1;

uniform float _rim_size : hint_range(0,1) = 0.5;
uniform float _rim_smoothness : hint_range(0.0,0.5) = 0.01;

varying vec2 uv_map;

void vertex()
{
	switch (uv_mode)
    {
		case 0:
			uv_map = UV;
			break;
		case 1:
			uv_map = UV2;
			break;
		case 2:
    		uv_map = VERTEX.xy * 0.5 + vec2(0.5, 0.5);
			break;
		default:
			break;
	}
	
	//uv_map = fract(uv_map * uv_size);
	uv_map = uv_map * uv_size;
}

void fragment() {
	vec2 cur_uv = uv_map;
	if(uv_mode == 3)
	{
		cur_uv = reflect(-VIEW, NORMAL).xy * uv_size;
	}
	ALBEDO = vec3(texture(tex, cur_uv).r > 0.5 ? 1.0 : 0.0) * color.rgb;
	//ALBEDO = vec3(uv_map,0);
}


void light() {
	float NdotL = dot(NORMAL, LIGHT) * ATTENUATION;
	NdotL = smoothstep(shadow - shadow_width, shadow + shadow_width, NdotL);
	
	// specular
	vec3 H = normalize(VIEW + LIGHT);
	float NdotH = max(0, dot(NORMAL, H));
	float specular_intensity = pow(NdotH, 1.0 / _glossiness);
	vec3 specular = vec3(smoothstep(0.5 - _specular_smoothness, 0.5 + _specular_smoothness, specular_intensity));
	
	// rim
	float rimDot = 1.0 - dot(VIEW, NORMAL);
	float rim_intensity = rimDot * NdotL;
	vec3 rim = vec3(smoothstep(1.0 -_rim_size - _rim_smoothness, 1.0 -_rim_size + _rim_smoothness, rim_intensity));
	
	//DIFFUSE_LIGHT = mix(ALBEDO * shadow_color * 0.33, (ALBEDO + (rim + specular) * _specular_strength) * LIGHT_COLOR.rgb * 0.33, NdotL + 0.33 * (smoothstep(1.0 -_rim_size - _rim_smoothness, 1.0 -_rim_size + _rim_smoothness, rimDot)));
	DIFFUSE_LIGHT += mix(ALBEDO * shadow_color * 0.33, (ALBEDO + (rim + specular) * _specular_strength) * LIGHT_COLOR.rgb * 0.33, NdotL + 0.33 * (smoothstep(1.0 -_rim_size - _rim_smoothness, 1.0 -_rim_size + _rim_smoothness, rimDot)));
}
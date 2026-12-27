// Teammate silhouette outline (inverted hull): drawn as a MaterialOverlay on the
// third-person body meshes. Front faces are culled so only the inflated "shell"
// shows around the model's silhouette. Depth testing stays ON, so the outline is
// occluded by walls — teammates are only highlighted when actually visible.
shader_type spatial;
render_mode unshaded, cull_front;

uniform vec4 outline_color : source_color = vec4(0.15, 1.0, 0.35, 1.0);

// Shell thickness in meters (model space). 0.02-0.05 reads well at typical ranges.
uniform float outline_width : hint_range(0.0, 0.2) = 0.03;

void vertex() {
    VERTEX += NORMAL * outline_width;
}

void fragment() {
    ALBEDO = outline_color.rgb;
}

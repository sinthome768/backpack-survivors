shader_type canvas_item;
render_mode unshaded;
uniform float grid_strength : hint_range(0.0, 1.0) = 1.0;

varying vec2 panel_pixel;

void vertex() {
    panel_pixel = VERTEX;
}

void fragment() {
    vec2 pixel = floor(panel_pixel);
    vec2 grid = mod(pixel, 32.0);
    float wire = 1.0 - step(1.0, min(grid.x, grid.y));
    float junction = (1.0 - step(3.0, grid.x)) * (1.0 - step(3.0, grid.y));
    float scan_y = (mod(TIME, 7.0) - 5.5) * 520.0;
    float distance_behind = scan_y - UV.y * 720.0;
    float trail = step(0.0, distance_behind) * (1.0 - smoothstep(0.0, 16.0, distance_behind));
    float beam = 1.0 - step(1.0, abs(distance_behind));
    COLOR = vec4(0.78, 0.85, 0.77, grid_strength * (0.045 * wire + 0.04 * junction) + 0.07 * trail + 0.12 * beam);
}

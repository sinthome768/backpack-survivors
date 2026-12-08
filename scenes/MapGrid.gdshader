shader_type canvas_item;
render_mode unshaded;

varying vec2 map_pixel;

void vertex() {
    map_pixel = VERTEX;
}

void fragment() {
    vec2 cell = mod(floor(map_pixel), 56.0);
    COLOR.a *= 1.0 - step(1.0, min(cell.x, cell.y));
}

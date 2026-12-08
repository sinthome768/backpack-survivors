shader_type canvas_item;
render_mode unshaded;

uniform sampler2D silhouette : hint_screen_texture, repeat_disable, filter_nearest;
uniform vec4 amber : source_color = vec4(1.0, 0.68, 0.23, 1.0);
varying vec2 pixel_width;

void vertex() {
    mat4 world_to_screen = CANVAS_MATRIX * MODEL_MATRIX;
    pixel_width = vec2(length(world_to_screen[0].xy), length(world_to_screen[1].xy)) * 2.0;
}

void fragment() {
    vec4 body = textureLod(silhouette, SCREEN_UV, 0.0);
    vec2 step_uv = SCREEN_PIXEL_SIZE * max(round(pixel_width), vec2(1.0));
    float edge = 0.0;
    for (int y = -1; y <= 1; y++) {
        for (int x = -1; x <= 1; x++) {
            edge = max(edge, textureLod(silhouette, SCREEN_UV + vec2(float(x), float(y)) * step_uv, 0.0).a);
        }
    }
    if (body.a > 0.001) {
        COLOR = vec4(body.rgb / body.a, body.a);
    } else {
        COLOR = vec4(amber.rgb, edge * amber.a);
    }
}

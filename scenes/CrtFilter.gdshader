shader_type canvas_item;
render_mode unshaded, blend_disabled;

uniform sampler2D screen : hint_screen_texture, repeat_disable, filter_linear_mipmap;

void fragment() {
    // Keep the original pixel under each glyph. Only the glow uses blurred levels.
    vec3 base = textureLod(screen, SCREEN_UV, 0.0).rgb;
    vec3 near_light = textureLod(screen, SCREEN_UV, 1.25).rgb;
    vec3 far_light = textureLod(screen, SCREEN_UV, 2.75).rgb;
    vec3 glow = 0.18 * max(near_light - 0.22, vec3(0.0))
              + 0.14 * max(far_light - 0.15, vec3(0.0));
    vec3 lit = base + glow * (1.0 - base);

    // Whole display pixels keep the mask stationary at fractional UI scales.
    vec2 pixel = floor(FRAGCOORD.xy);
    float pitch = clamp(round(1.0 / (SCREEN_PIXEL_SIZE.y * 260.0)), 2.0, 6.0);
    float row = floor(pixel.y / pitch);
    float beam = cos(TAU * pixel.y / pitch);
    float column = mod(pixel.x + mod(row, 2.0), 3.0);
    vec3 phosphor = 1.0 - step(vec3(0.5), abs(vec3(0.0, 1.0, 2.0) - column));
    vec3 mask = vec3(0.96) + 0.12 * phosphor;
    COLOR = vec4(lit * mask * (1.01 - 0.18 * beam), 1.0);
}

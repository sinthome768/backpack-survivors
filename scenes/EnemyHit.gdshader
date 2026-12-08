shader_type canvas_item;
render_mode unshaded;

uniform vec4 hit_color : source_color = vec4(0.52, 0.94, 0.95, 1.0);
uniform float strength : hint_range(0, 1) = 0.0;

uniform bool stasis = false;
uniform bool empowered = false;
uniform bool resonating = false;

void fragment() {
    vec4 body = texture(TEXTURE, UV);
    vec2 texel = TEXTURE_PIXEL_SIZE;
    float across = min(texture(TEXTURE, UV - vec2(texel.x, 0)).a, texture(TEXTURE, UV + vec2(texel.x, 0)).a);
    float down = min(texture(TEXTURE, UV - vec2(0, texel.y)).a, texture(TEXTURE, UV + vec2(0, texel.y)).a);
    // Light catches the interior gaps in the otherwise warm-white line art.
    float lit_alpha = max(body.a, max(across, down) * strength);
    vec2 pixel = floor(UV / texel);
    float band = stasis && mod(pixel.x + pixel.y + floor(TIME * 5.0), 8.0) < 3.0 ? 0.85 : 0.0;
    vec3 surface = empowered ? mix(body.rgb, vec3(1.0, 0.64, 0.24), 0.45) : body.rgb;
    if (resonating) surface = mix(surface, vec3(0.32, 0.91, 0.68), 0.45);
    surface = mix(surface, vec3(0.28, 0.66, 1.0), band);
    COLOR = vec4(mix(surface, hit_color.rgb, strength), lit_alpha);
}

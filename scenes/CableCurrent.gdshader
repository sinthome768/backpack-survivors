shader_type canvas_item;

uniform float path_length = 64.0;
uniform vec4 winding_color : source_color = vec4(0.24, 0.48, 0.76, 1.0);
uniform vec4 pulse_color : source_color = vec4(0.49, 0.77, 1.0, 1.0);

void fragment() {
    float along = UV.x * path_length;
    float across = (UV.y - 0.5) * 8.0;
    float angle = TAU * (along - TIME * 8.0) / 12.0;
    // Project a winding around the jacket. Its far side disappears behind the cable.
    float turn = 1.0 - smoothstep(0.55, 1.05, abs(across - 2.95 * sin(angle)));
    float front = smoothstep(-0.18, 0.18, cos(angle));
    turn *= max(front, smoothstep(2.0, 2.7, abs(across)));

    float trail = mod(TIME * 40.0 - along, 60.0);
    float pulse = smoothstep(0.0, 2.0, trail) * (1.0 - smoothstep(9.0, 27.0, trail));
    float core = 1.0 - smoothstep(0.75, 1.35, abs(across));
    COLOR.rgb = mix(COLOR.rgb, mix(winding_color.rgb, pulse_color.rgb, pulse), turn);
    COLOR.a *= max(core, turn);
}

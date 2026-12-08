shader_type canvas_item;

uniform sampler2D barrel_texture : filter_nearest, repeat_disable;
uniform vec2 basis_x;
uniform vec2 basis_y;
uniform vec2 origin;
varying vec2 mount_position;

void vertex() {
    mount_position = VERTEX;
}

void fragment() {
    ivec2 pixel = ivec2(floor(origin + basis_x * mount_position.x + basis_y * mount_position.y));
    ivec2 frame_size = textureSize(barrel_texture, 0);
    // Keep one source pixel of ground visible around the moving gun.
    for (int y = -1; y <= 1; y++) {
        for (int x = -1; x <= 1; x++) {
            ivec2 p = pixel + ivec2(x, y);
            if (all(greaterThanEqual(p, ivec2(0))) && all(lessThan(p, frame_size))) {
                if (texelFetch(barrel_texture, p, 0).a > 0.5) {
                    discard;
                }
            }
        }
    }
}

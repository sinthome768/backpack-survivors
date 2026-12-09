shader_type canvas_item;
render_mode unshaded;

void fragment() {
	vec2 size = vec2(textureSize(TEXTURE, 0));
	vec2 pixel = floor(UV * size);
	vec2 pixel_center = (pixel + 0.5) / size;
	vec4 source = texture(TEXTURE, pixel_center);
	float luminance = dot(source.rgb, vec3(0.2126, 0.7152, 0.0722));

	// The 2×2 ordered pattern is locked to the low-resolution grid.
	vec2 cell = mod(pixel, 2.0);
	float pattern = cell.x * 0.5 + cell.y * 0.75 - cell.x * cell.y;
	float midtones = smoothstep(0.17, 0.30, luminance) * (1.0 - smoothstep(0.67, 0.85, luminance));
	float threshold = 0.5 + (pattern - 0.375) * 0.48 * midtones;
	float tone = clamp(pow(luminance, 0.90) * 1.04, 0.0, 1.0);
	float shade = floor(tone * 6.0 + threshold) / 6.0;
	COLOR = vec4(mix(vec3(0.031, 0.029, 0.027), vec3(0.949, 0.929, 0.891), shade), source.a);
}

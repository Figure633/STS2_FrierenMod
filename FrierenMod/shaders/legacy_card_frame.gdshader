shader_type canvas_item;

// 保留一代原图像素与配色；用二代原生轮廓露出插画，适配其卡面分层。
uniform sampler2D frame_atlas : source_color, filter_linear, repeat_disable;
uniform vec4 source_region;
uniform vec4 frame_region;
uniform bool golden_frame = false;
varying vec4 item_color;

void vertex() {
    item_color = COLOR;
}

void fragment() {
    vec2 local_uv = (UV - source_region.xy) / source_region.zw;
    vec4 original = texture(TEXTURE, UV);
    float frame_alpha = texture(frame_atlas, frame_region.xy + local_uv * frame_region.zw).a;
    if (golden_frame) {
        float lightness = dot(original.rgb, vec3(0.299, 0.587, 0.114));
        vec3 gold = mix(vec3(0.14, 0.07, 0.025), vec3(1.0, 0.84, 0.41), sqrt(lightness));
        float text_panel = smoothstep(0.47, 0.54, local_uv.y) * (1.0 - smoothstep(0.90, 0.96, local_uv.y));
        text_panel *= smoothstep(0.05, 0.12, local_uv.x) * (1.0 - smoothstep(0.88, 0.95, local_uv.x));
        vec3 dark_gold = mix(vec3(0.13, 0.075, 0.035), vec3(0.34, 0.23, 0.11), lightness);
        original.rgb = mix(gold, dark_gold, text_panel);
    }
    COLOR = vec4(original.rgb, original.a * frame_alpha) * item_color;
}

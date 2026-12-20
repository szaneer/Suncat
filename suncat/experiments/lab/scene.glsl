#version 300 es
precision highp float;
out vec4 pixel;
uniform sampler2D landscape;
uniform float heading;
uniform float sc_yaw;
const float sc_pitch = 0.0;
const float sc_half_tan = 1.0;
const vec2 HOOKED_size = vec2(864.0,504.0);
#define HOOKED_pos (vec2(gl_FragCoord.x, HOOKED_size.y - gl_FragCoord.y) / HOOKED_size)
vec4 HOOKED_tex(vec2 uv) {
    vec2 plane = uv * 2.0 - 1.0;
    float bearing = heading + atan(plane.x);
    float altitude = plane.y * (HOOKED_size.y / HOOKED_size.x) * inversesqrt(1.0 + plane.x * plane.x);
    return texture(landscape, vec2(.5) + vec2(bearing, altitude * 4.) / 6.28318530718);
}
@@HOOK@@
void main() { pixel = hook(); }

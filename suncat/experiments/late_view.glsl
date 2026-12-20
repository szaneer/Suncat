//!PARAM sc_yaw
//!TYPE DYNAMIC float
//!MINIMUM -0.053
//!MAXIMUM 0.053
0.0

//!PARAM sc_pitch
//!TYPE DYNAMIC float
//!MINIMUM -0.053
//!MAXIMUM 0.053
0.0

//!PARAM sc_half_tan
//!TYPE DYNAMIC float
//!MINIMUM 0.5
//!MAXIMUM 1.75
1.0

//!HOOK MAIN
//!BIND HOOKED
//!DESC Suncat bounded turn preview

// The source frame stays authoritative. Reproject its existing rays for a small
// rotation. The reticle area and outer border use exact source coordinates.
vec4 hook() {
    vec2 uv = HOOKED_pos;
    vec2 clip = uv * 2.0 - 1.0;
    float aspect = HOOKED_size.x / HOOKED_size.y;
    vec2 halfTan = vec2(sc_half_tan, sc_half_tan / aspect);
    vec3 ray = vec3(clip * halfTan, 1.0);

    // Map a ray in the preview camera to the older, received camera.
    float cy = cos(sc_yaw), sy = sin(sc_yaw);
    float cp = cos(sc_pitch), sp = sin(sc_pitch);
    vec3 pitch = vec3(ray.x, cp * ray.y + sp, cp - sp * ray.y);
    vec3 old = vec3(cy * pitch.x + sy * pitch.z, pitch.y, cy * pitch.z - sy * pitch.x);
    vec2 wanted = .5 * (old.xy / (max(old.z, .2) * halfTan) + 1.0);

    // No newly revealed scenery is invented, no cropping and no edge filling.
    // A smooth guard reduces stretching. There is no general-purpose HUD detector.
    float border = 1.0 - smoothstep(.62, .94, max(abs(clip.x), abs(clip.y)));
    float center = smoothstep(.055, .38, length(clip * vec2(aspect, 1.0)));
    vec2 shift = clamp(wanted - uv, vec2(-.025), vec2(.025));
    return HOOKED_tex(uv + shift * border * center);
}

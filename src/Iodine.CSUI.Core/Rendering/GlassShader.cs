namespace Iodine.CSUI.Rendering;

/// <summary>
/// WGSL for glass. One rectangle is drawn for a group. Each of its pixels works out how far it is from the group's outline,
/// every piece's distance smoothly joined with the others', and from that alone the bend of the rim, the light along the edge
/// and the shadow outside it. The numbers come from measuring the system's own glass; docs/design/glass.md says how.
/// </summary>
static class GlassShader
{
    public const string Source = Shaders.Common + """
@group(1) @binding(1) var frost_tex: texture_2d<f32>;
@group(1) @binding(2) var wide_tex: texture_2d<f32>;

const CLEAR: u32 = 1u;
const DARK: u32 = 2u;
const SOLID: u32 = 4u;
const CONTRAST: u32 = 8u;

struct GlassOut { @builtin(position) pos: vec4<f32>, @location(0) @interpolate(flat) id: u32 };

@vertex fn vs_glass(@builtin(vertex_index) vid: u32, @builtin(instance_index) iid: u32) -> GlassOut {
    let q = quads[iid];
    var o: GlassOut;
    o.pos = to_clip(q.bounds.xy + unit_vertex(vid) * q.bounds.zw);
    o.id = iid;
    return o;
}

// What the pieces near a pixel make of it together: how far it is from their outline in window pixels (less than 0 inside),
// which way out is, and what they share out between them where they flow into one another.
struct Body {
    d: f32,
    n: vec2<f32>,
    alpha: f32,
    side: f32,
    tint: vec4<f32>,
    // How far the piece is pressed, the same near the finger alone, and the same weighed by how small the piece is.
    press: vec3<f32>,
};

fn piece(q: Quad, w: vec2<f32>, px: f32) -> Body {
    let l = layers[q.layer];
    let s = layer_scale(l);
    let half_size = q.bounds.zw * 0.5;
    let p = pixel_in_layer(l, w);
    let rel = p - (q.bounds.xy + half_size);
    let small = min(half_size.x, half_size.y);
    let r = corner_at(rel, q.radii, half_size);
    var b: Body;
    b.d = rrect_sdf(rel, half_size, r) * s;
    // The way out turns the corner over at least the rim's own width, or a sharp corner would crease what it bends.
    let round = min(max(max(r, -r * CURVE_REACH), 20.0 * px / s), small);
    var c = max(abs(rel) - half_size + vec2<f32>(round, round), vec2<f32>(1e-4, 1e-4));
    if (r < 0.0) {
        let bend = curve_power(max(min(-r * CURVE_REACH, small), -r), -r) - 1.0;
        c = pow(c / round, vec2<f32>(bend, bend));
    }
    let out = c * vec2<f32>(select(-1.0, 1.0, rel.x >= 0.0), select(-1.0, 1.0, rel.y >= 0.0));
    b.n = normalize(vec2<f32>(out.x * l.m.x + out.y * l.m.z, out.x * l.m.y + out.y * l.m.w));
    b.alpha = layer_alpha(l, w, q.mask);
    b.side = 2.0 * small * s / px;
    b.tint = q.bg;
    let area = q.bounds.z * q.bounds.w * s * s / (px * px);
    let near = (p - q.border_color.xy) * s / px;
    b.press = q.border_color.z * vec3<f32>(1.0, exp(-dot(near, near) / 1800.0), min(1.0, 1936.0 / area));
    return b;
}

// Two bodies as one. They reach for each other as they come nearer than the group's spacing, the more so the more squarely
// they face: beside each other in a row they join at the gap and leave the row's top straight. One that is fading reaches less.
fn join(a: Body, b: Body, spacing: f32) -> Body {
    let k = spacing * 0.5 * (1.0 - dot(a.n, b.n)) * min(1.0, 2.0 * min(a.alpha, b.alpha));
    let h = max(k - abs(a.d - b.d), 0.0) / max(k, 1e-3);
    let t = select(1.0 - 0.5 * h, 0.5 * h, a.d <= b.d);
    var o: Body;
    o.d = min(a.d, b.d) - h * h * k * 0.25;
    o.n = normalize(mix(a.n, b.n, t) + vec2<f32>(1e-5, 0.0));
    o.alpha = mix(a.alpha, b.alpha, t);
    o.side = mix(a.side, b.side, t);
    o.tint = mix(a.tint, b.tint, t);
    o.press = mix(a.press, b.press, t);
    return o;
}

fn body(g: Quad, w: vec2<f32>) -> Body {
    var o = piece(quads[g.gradient], w, g.border.y);
    for (var i = 1u; i < g.sides; i = i + 1u) { o = join(o, piece(quads[g.gradient + i], w, g.border.y), g.border.x); }
    return o;
}

// How far the outline is from a point the shadow is asked for, which needs none of the rest.
fn outline(g: Quad, w: vec2<f32>) -> f32 {
    var d = 1e9;
    for (var i = 0u; i < g.sides; i = i + 1u) {
        let q = quads[g.gradient + i];
        let l = layers[q.layer];
        let half_size = q.bounds.zw * 0.5;
        let rel = pixel_in_layer(l, w) - (q.bounds.xy + half_size);
        d = min(d, rrect_sdf(rel, half_size, corner_at(rel, q.radii, half_size)) * layer_scale(l));
    }
    return d;
}

fn luminance(c: vec3<f32>) -> f32 { return dot(c, vec3<f32>(0.2126, 0.7152, 0.0722)); }

// Where nothing opaque was drawn, a window shows what is behind it: glass there takes a middle tone of its own theme.
fn seen(c: vec4<f32>, dark: bool) -> vec3<f32> { return c.rgb + (1.0 - c.a) * select(0.85, 0.15, dark); }

fn bent(at: vec2<f32>, g: Quad, dark: bool) -> vec3<f32> {
    return seen(textureSampleLevel(image_tex, atlas_sampler, (at - g.bg.xy) / g.bg.zw, 0.0), dark);
}

fn saturated(c: vec3<f32>, by: f32) -> vec3<f32> { return mix(vec3<f32>(luminance(c)), c, by); }

// The tones glass keeps what is under it within, so what is on it can be read: near white in a light theme, held under the
// middle in a dark one, the more the larger the glass.
fn toned(c: vec3<f32>, look: u32, side: f32, large: f32) -> vec3<f32> {
    let y = saturate(luminance(c));
    let y1 = pow(y, 1.15);
    if ((look & CLEAR) != 0u) { return 0.125 + 0.955 * vec3<f32>(y) + 1.06 * (c - y); }
    if ((look & DARK) != 0u) { return max(0.125 + saturated(c, 1.3), vec3<f32>(0.0)) * (1.0 - (0.355 + 0.22 * saturate((side - 64.0) / 42.0)) * y1); }
    return (0.522 + 0.504 * saturated(c, 1.9)) * (1.0 - 0.031 * y1) + large * (1.0 - y) * (0.012 + 0.1 * y);
}

// A tint as it looks over something as light as `under`. A color grows deeper over the dark, as colored glass does; a grey
// follows what is under it a little instead.
fn tinted(t: vec3<f32>, under: f32, look: u32) -> vec3<f32> {
    let color = min(1.0, 1.25 * (max(t.r, max(t.g, t.b)) - min(t.r, min(t.g, t.b))));
    let y = luminance(t);
    if ((look & CLEAR) != 0u) { return t + 0.06 * under * (1.0 - color) - (1.0 - under) * color * (0.29 * t + 0.06); }
    if ((look & DARK) != 0u) { return mix(t, max(t, vec3<f32>(0.8)), 0.14 * under * min(1.0, 3.0 * y)) - 0.12 * (1.0 - color) * min(1.0, 2.0 - 2.0 * y) * (1.0 - under) * (1.0 - under); }
    return t + 0.14 * under * (1.0 - color) * min(1.0, 0.45 + 1.1 * y) - (1.0 - under) * color * (0.1 * t + 0.07);
}

@fragment fn fs_glass(i: GlassOut) -> @location(0) vec4<f32> {
    let g = quads[i.id];
    let w = i.pos.xy;
    let px = g.border.y;
    let b = body(g, w);
    if (b.alpha <= 0.0) { return vec4<f32>(0.0); }
    let look = g.shape;
    let dark = (look & DARK) != 0u;
    let clear = (look & CLEAR) != 0u;
    let cover = saturate(0.5 - b.d);
    let large = saturate((b.side - 64.0) / 96.0);
    let up = b.n.y * b.n.y;

    // Outside: a soft shadow below, a dark line where the edge faces sideways and, in a light theme, a thin one all round.
    var shade = 0.0;
    if (cover < 1.0) {
        let out = max(b.d, 0.0) / px;
        if (!clear) {
            let below = outline(g, w - vec2<f32>(0.0, 8.0 * px)) / px;
            let deep = select(0.095, 0.155, dark) * large + 0.015;
            shade = deep * (1.0 - smoothstep(-2.2, 2.2, below / (3.0 + 12.0 * large)));
            if (!dark) { shade = shade + 0.12 * saturate(1.0 - out / 0.83); }
        }
        shade = shade + select(0.375, 0.75, dark && !clear) * (1.0 - up) * saturate(1.0 - out / 0.83);
        shade = min(shade, 1.0);
        if (cover <= 0.0) { return vec4<f32>(0.0, 0.0, 0.0, shade * b.alpha); }
    }

    let deep = max(-b.d / px, 0.0);
    var c = vec3<f32>(select(0.96, 0.17, dark));
    var under = select(1.0, 0.0, dark);
    if ((look & SOLID) == 0u) {
        // The rim is a quarter circle seen from above: it shows what lies further in, up to the bend's whole length at the edge.
        let rim = select(min(b.side * 0.25, 20.0), 20.0, clear);
        let bend = min(b.side * select(0.5, 0.65, clear), 60.0);
        let u = saturate(deep / rim);
        if (u < 1.0) {
            let by = -b.n * (bend * (1.0 - sqrt(1.0 - (1.0 - u) * (1.0 - u))) * px);
            c = bent(w + by, g, dark);
            c.r = bent(w + by * 0.98, g, dark).r;
            c.b = bent(w + by * 1.02, g, dark).b;
            if (deep < 1.0) { c = mix(bent(w, g, dark), c, 0.6 + 0.4 * deep); }
        } else {
            c = bent(w, g, dark);
        }
        if (!clear) {
            // Half of it frosted. Then what is darker than the frost around it is all but gone in a light theme, where text on
            // glass is dark, and what is lighter in a dark one: writing under glass doesn't mix with writing on it.
            let frost = seen(textureSampleLevel(frost_tex, atlas_sampler, (w - g.bg.xy) / g.bg.zw, 0.0), dark);
            c = mix(c, frost, 0.5);
            c = mix(c, select(max(c, frost), min(c, frost), dark), 0.9);
        }
        under = saturate(luminance(c));
        c = toned(c, look, b.side, large);
        if (large > 0.0 && !clear) {
            // Large glass takes on what is far around in it. In a light theme that thins its colors out, and never lightens it;
            // in a dark one it lifts what is darker than its surroundings.
            let wide = seen(textureSampleLevel(wide_tex, atlas_sampler, (w - g.bg.xy) / g.bg.zw, 0.0), dark);
            let far = luminance(wide);
            if (dark) { c = c + 0.2 * large * max(0.0, far - under); }
            else { c = mix(c, min(luminance(c), 0.9 + 0.1 * far) + 1.05 * (wide - far), 0.41 * large); }
        }
        if ((look & CONTRAST) != 0u) { c = mix(c, vec3<f32>(select(1.0, 0.08, dark)), 0.8); }
    }
    if (b.tint.a > 0.0) { c = mix(c, tinted(saturate(b.tint.rgb), under, look), b.tint.a); }
    c = saturate(c) + (0.047 * b.press.x + 0.016 * b.press.y + b.press.z * (0.16 + 0.17 * b.press.y / max(b.press.x, 1e-3))) * select(0.75, 1.0, dark);

    // Light from above and below runs along the edge: a bright line a point wide, and a sheen that fades within a few.
    let line = 0.171 * max(0.0, 1.0 - deep / 1.2) * pow(up, 1.7) + 0.09 * exp(-deep / 1.6) * pow(up, 2.5);
    if (clear) { c = c + 1.75 * line; } else { c = c + 1.086 * line * (1.0 - 0.635 * luminance(saturate(c))); }
    if ((look & CONTRAST) != 0u) { c = mix(c, vec3<f32>(select(0.25, 0.85, dark)), saturate(1.5 - deep)); }
    let color = saturate(c) * cover;
    return vec4<f32>(color, cover + (1.0 - cover) * shade) * b.alpha;
}
""";
}

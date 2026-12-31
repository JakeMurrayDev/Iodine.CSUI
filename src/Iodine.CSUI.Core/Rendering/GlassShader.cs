namespace Iodine.CSUI.Rendering;

/// <summary>
/// WGSL for glass. One rectangle is drawn for a group. Each of its pixels works out how far it is from the group's outline,
/// every piece's distance smoothly joined with the others', and from that alone the bend of the rim, the light along the edge
/// and the shadow outside it. A piece that no other reaches is drawn in three parts instead, each by a shader with no more in
/// it than that part shows. The numbers come from measuring the system's own glass; docs/design/glass.md says how.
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

// What a pixel needs of its group and of the group's first piece, read once for all of them. Any other piece is read where it
// is drawn.
struct GlassOut {
    @builtin(position) pos: vec4<f32>,
    // The part of the window the pictures show.
    @location(0) @interpolate(flat) region: vec4<f32>,
    // The group's spacing, and the window's pixels to a point.
    @location(1) @interpolate(flat) scale: vec2<f32>,
    // The group's first piece, how many it has, and its look.
    @location(2) @interpolate(flat) pieces: vec3<u32>,
    @location(3) @interpolate(flat) bounds: vec4<f32>,
    @location(4) @interpolate(flat) mask: vec4<f32>,
    @location(5) @interpolate(flat) tint: vec4<f32>,
    @location(6) @interpolate(flat) press: vec3<f32>,
    @location(7) @interpolate(flat) radii: vec4<f32>,
    @location(8) @interpolate(flat) m: vec4<f32>,
    // The rest of the piece's layer: where it is moved to, and its opacity.
    @location(9) @interpolate(flat) t: vec3<f32>,
    @location(10) @interpolate(flat) clip: u32,
};

fn glass_vertex(g: Quad, w: vec2<f32>) -> GlassOut {
    let q = quads[g.gradient];
    let l = layers[q.layer];
    var o: GlassOut;
    o.pos = to_clip(w);
    o.region = g.bg;
    o.scale = g.border.xy;
    o.pieces = vec3<u32>(g.gradient, g.sides, g.shape);
    o.bounds = q.bounds;
    o.mask = q.mask;
    o.tint = q.bg;
    o.press = q.border_color.xyz;
    o.radii = q.radii;
    o.m = l.m;
    o.t = vec3<f32>(l.t, l.opacity);
    o.clip = l.clip;
    return o;
}

@vertex fn vs_glass(@builtin(vertex_index) vid: u32, @builtin(instance_index) iid: u32) -> GlassOut {
    let g = quads[iid];
    return glass_vertex(g, g.bounds.xy + unit_vertex(vid) * g.bounds.zw);
}

// The part of a piece of glass whose pixels are further in than its rim and beside no corner, from its least corner to its
// greatest: they show the pictures as they lie. A point if there is none, as in a piece that is turned, pressed, or stretched more
// one way than the other, whose rim isn't as wide across as down.
fn middle_of(g: Quad) -> vec4<f32> {
    let around = g.mask;
    let q = quads[g.gradient];
    let l = layers[q.layer];
    let nowhere = 0.5 * (around.xyxy + around.zwzw);
    if (l.m.y != 0.0 || l.m.z != 0.0 || abs(l.m.x) != abs(l.m.w) || q.border_color.z != 0.0) { return nowhere; }
    let s = layer_scale(l);
    let px = g.border.y;
    let half_size = q.bounds.zw * 0.5;
    let small = min(half_size.x, half_size.y) * s;
    let rim = select(min(small * 0.5, 20.0 * px), 20.0 * px, (g.shape & CLEAR) != 0u);
    let across = max(corners_reach(q.radii, half_size) * s, min(20.0 * px, small)) + 1.0;
    let down = max(rim, 1.5 * px) + 1.0;
    let a = layer_point(l, q.bounds.xy);
    let b = layer_point(l, q.bounds.xy + q.bounds.zw);
    let whole = whole_area(l, q.mask);
    let inset = vec2<f32>(across, down);
    let low = ceil(max(max(min(a, b) + inset, whole.xy), around.xy));
    let high = floor(min(min(max(a, b) - inset, whole.zw), around.zw));
    if (low.x >= high.x || low.y >= high.y) { return nowhere; }
    return vec4<f32>(low, high);
}

// A corner of the frame between two boxes.
fn framed(vid: u32, outer: vec4<f32>, inner: vec4<f32>) -> vec2<f32> {
    let box = select(inner, outer, (vid & 1u) == 0u);
    return mix(box.xy, box.zw, frame_vertex(vid));
}

// The three parts of a piece alone: from its shadow's reach to the box around its edge, which the quad's mask holds, from there
// to its middle, and the middle.
@vertex fn vs_glass_shadow(@builtin(vertex_index) vid: u32, @builtin(instance_index) iid: u32) -> GlassOut {
    let g = quads[iid];
    return glass_vertex(g, framed(vid, vec4<f32>(g.bounds.xy, g.bounds.xy + g.bounds.zw), g.mask));
}

@vertex fn vs_glass_edge(@builtin(vertex_index) vid: u32, @builtin(instance_index) iid: u32) -> GlassOut {
    let g = quads[iid];
    return glass_vertex(g, framed(vid, g.mask, middle_of(g)));
}

@vertex fn vs_glass_middle(@builtin(vertex_index) vid: u32, @builtin(instance_index) iid: u32) -> GlassOut {
    let g = quads[iid];
    let middle = middle_of(g);
    return glass_vertex(g, mix(middle.xy, middle.zw, unit_vertex(vid)));
}

struct Piece { bounds: vec4<f32>, mask: vec4<f32>, tint: vec4<f32>, press: vec3<f32>, radii: vec4<f32>, l: Layer };

fn first_piece(g: GlassOut) -> Piece {
    return Piece(g.bounds, g.mask, g.tint, g.press, g.radii, Layer(g.m, g.t.xy, g.t.z, g.clip));
}

fn other_piece(g: GlassOut, i: u32) -> Piece {
    let q = quads[g.pieces.x + i];
    return Piece(q.bounds, q.mask, q.bg, q.border_color.xyz, q.radii, layers[q.layer]);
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

fn piece(q: Piece, w: vec2<f32>, px: f32) -> Body {
    let l = q.l;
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
    b.tint = q.tint;
    let area = q.bounds.z * q.bounds.w * s * s / (px * px);
    let near = (p - q.press.xy) * s / px;
    b.press = q.press.z * vec3<f32>(1.0, exp(-dot(near, near) / 1800.0), min(1.0, 1936.0 / area));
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

fn body(g: GlassOut, w: vec2<f32>) -> Body {
    var o = piece(first_piece(g), w, g.scale.y);
    for (var i = 1u; i < g.pieces.y; i = i + 1u) { o = join(o, piece(other_piece(g, i), w, g.scale.y), g.scale.x); }
    return o;
}

// How far a piece is from a point its shadow is asked for, which needs none of the rest.
fn distance_to(q: Piece, w: vec2<f32>) -> f32 {
    let half_size = q.bounds.zw * 0.5;
    let rel = pixel_in_layer(q.l, w) - (q.bounds.xy + half_size);
    return rrect_sdf(rel, half_size, corner_at(rel, q.radii, half_size)) * layer_scale(q.l);
}

fn luminance(c: vec3<f32>) -> f32 { return dot(c, vec3<f32>(0.2126, 0.7152, 0.0722)); }

// Where nothing opaque was drawn, a window shows what is behind it: glass there takes a middle tone of its own theme.
fn seen(c: vec4<f32>, dark: bool) -> vec3<f32> { return c.rgb + (1.0 - c.a) * select(0.85, 0.15, dark); }

fn bent(at: vec2<f32>, g: GlassOut, dark: bool) -> vec3<f32> {
    return seen(textureSampleLevel(image_tex, atlas_sampler, (at - g.region.xy) / g.region.zw, 0.0), dark);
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

fn large_by(side: f32) -> f32 { return saturate((side - 64.0) / 96.0); }

// Where the shadow of regular glass lies: `below` is how far the outline is from eight points above.
fn shadow(below: f32, large: f32, dark: bool) -> f32 {
    let deep = select(0.095, 0.155, dark) * large + 0.015;
    return deep * (1.0 - smoothstep(-2.2, 2.2, below / (3.0 + 12.0 * large)));
}

// What shows through glass, of what lies under the pixel or, in the rim, further in: its color, and how light that was before
// the glass gave it a tone.
fn through(sharp: vec3<f32>, g: GlassOut, side: f32) -> vec4<f32> {
    let look = g.pieces.z;
    let dark = (look & DARK) != 0u;
    let clear = (look & CLEAR) != 0u;
    let large = large_by(side);
    let uv = (g.pos.xy - g.region.xy) / g.region.zw;
    var c = sharp;
    if (!clear) {
        // Half of it frosted. Then what is darker than the frost around it is all but gone in a light theme, where text on
        // glass is dark, and what is lighter in a dark one: writing under glass doesn't mix with writing on it.
        let frost = seen(textureSampleLevel(frost_tex, atlas_sampler, uv, 0.0), dark);
        c = mix(c, frost, 0.5);
        c = mix(c, select(max(c, frost), min(c, frost), dark), 0.9);
    }
    let under = saturate(luminance(c));
    c = toned(c, look, side, large);
    if (large > 0.0 && !clear) {
        // Large glass takes on what is far around in it. In a light theme that thins its colors out, and never lightens it;
        // in a dark one it lifts what is darker than its surroundings.
        let wide = seen(textureSampleLevel(wide_tex, atlas_sampler, uv, 0.0), dark);
        let far = luminance(wide);
        if (dark) { c = c + 0.2 * large * max(0.0, far - under); }
        else { c = mix(c, min(luminance(c), 0.9 + 0.1 * far) + 1.05 * (wide - far), 0.41 * large); }
    }
    if ((look & CONTRAST) != 0u) { c = mix(c, vec3<f32>(select(1.0, 0.08, dark)), 0.8); }
    return vec4<f32>(c, under);
}

// Light from above and below runs along the edge: a bright line a point wide, and a sheen that fades within a few. `up` is how
// squarely the edge faces it.
fn lit(c: vec3<f32>, deep: f32, up: f32, clear: bool) -> vec3<f32> {
    let line = 0.171 * max(0.0, 1.0 - deep / 1.2) * pow(up, 1.7) + 0.09 * exp(-deep / 1.6) * pow(up, 2.5);
    if (clear) { return c + 1.75 * line; }
    return c + 1.086 * line * (1.0 - 0.635 * luminance(saturate(c)));
}

// All that glass is where a pixel is `b`, with its shadow there.
fn glass(b: Body, g: GlassOut, below: f32) -> vec4<f32> {
    let w = g.pos.xy;
    let px = g.scale.y;
    let look = g.pieces.z;
    let dark = (look & DARK) != 0u;
    let clear = (look & CLEAR) != 0u;
    let cover = saturate(0.5 - b.d);
    let up = b.n.y * b.n.y;

    // Outside: a soft shadow below, a dark line where the edge faces sideways and, in a light theme, a thin one all round.
    var shade = 0.0;
    if (cover < 1.0) {
        let out = max(b.d, 0.0) / px;
        if (!clear) {
            shade = shadow(below, large_by(b.side), dark);
            if (!dark) { shade = shade + 0.12 * saturate(1.0 - out / 0.83); }
        }
        shade = shade + select(0.375, 0.75, dark && !clear) * (1.0 - up) * saturate(1.0 - out / 0.83);
        shade = min(shade, 1.0);
        if (cover <= 0.0) { return vec4<f32>(0.0, 0.0, 0.0, shade * b.alpha); }
    }

    let deep = max(-b.d / px, 0.0);
    var c = vec4<f32>(vec3<f32>(select(0.96, 0.17, dark)), select(1.0, 0.0, dark));
    if ((look & SOLID) == 0u) {
        // The rim is a quarter circle seen from above: it shows what lies further in, up to the bend's whole length at the edge.
        let rim = select(min(b.side * 0.25, 20.0), 20.0, clear);
        let bend = min(b.side * select(0.5, 0.65, clear), 60.0);
        let u = saturate(deep / rim);
        var sharp = vec3<f32>(0.0);
        if (u < 1.0) {
            let by = -b.n * (bend * (1.0 - sqrt(1.0 - (1.0 - u) * (1.0 - u))) * px);
            sharp = bent(w + by, g, dark);
            sharp.r = bent(w + by * 0.98, g, dark).r;
            sharp.b = bent(w + by * 1.02, g, dark).b;
            if (deep < 1.0) { sharp = mix(bent(w, g, dark), sharp, 0.6 + 0.4 * deep); }
        } else {
            sharp = bent(w, g, dark);
        }
        c = through(sharp, g, b.side);
    }
    if (b.tint.a > 0.0) { c = vec4<f32>(mix(c.rgb, tinted(saturate(b.tint.rgb), c.a, look), b.tint.a), c.a); }
    var o = saturate(c.rgb) + (0.047 * b.press.x + 0.016 * b.press.y + b.press.z * (0.16 + 0.17 * b.press.y / max(b.press.x, 1e-3))) * select(0.75, 1.0, dark);
    o = lit(o, deep, up, clear);
    if ((look & CONTRAST) != 0u) { o = mix(o, vec3<f32>(select(0.25, 0.85, dark)), saturate(1.5 - deep)); }
    return vec4<f32>(saturate(o) * cover, cover + (1.0 - cover) * shade) * b.alpha;
}

@fragment fn fs_glass(g: GlassOut) -> @location(0) vec4<f32> {
    let b = body(g, g.pos.xy);
    if (b.alpha <= 0.0) { return vec4<f32>(0.0); }
    var below = 0.0;
    if (b.d > -0.5 && (g.pieces.z & CLEAR) == 0u) {
        let above = g.pos.xy - vec2<f32>(0.0, 8.0 * g.scale.y);
        below = distance_to(first_piece(g), above);
        for (var i = 1u; i < g.pieces.y; i = i + 1u) { below = min(below, distance_to(other_piece(g, i), above)); }
    }
    return glass(b, g, below / g.scale.y);
}

@fragment fn fs_glass_edge(g: GlassOut) -> @location(0) vec4<f32> {
    let q = first_piece(g);
    let b = piece(q, g.pos.xy, g.scale.y);
    if (b.alpha <= 0.0) { return vec4<f32>(0.0); }
    var below = 0.0;
    if (b.d > -0.5) { below = distance_to(q, g.pos.xy - vec2<f32>(0.0, 8.0 * g.scale.y)); }
    return glass(b, g, below / g.scale.y);
}

@fragment fn fs_glass_shadow(g: GlassOut) -> @location(0) vec4<f32> {
    let q = first_piece(g);
    let px = g.scale.y;
    let side = min(q.bounds.z, q.bounds.w) * layer_scale(q.l) / px;
    let below = distance_to(q, g.pos.xy - vec2<f32>(0.0, 8.0 * px)) / px;
    return vec4<f32>(0.0, 0.0, 0.0, shadow(below, large_by(side), (g.pieces.z & DARK) != 0u) * layer_alpha(q.l, g.pos.xy, q.mask));
}

@fragment fn fs_glass_middle(g: GlassOut) -> @location(0) vec4<f32> {
    let px = g.scale.y;
    let look = g.pieces.z;
    let dark = (look & DARK) != 0u;
    let l = Layer(g.m, g.t.xy, g.t.z, g.clip);
    let s = layer_scale(l);
    let half_size = g.bounds.zw * 0.5;
    var c = vec4<f32>(vec3<f32>(select(0.96, 0.17, dark)), select(1.0, 0.0, dark));
    if ((look & SOLID) == 0u) { c = through(bent(g.pos.xy, g, dark), g, 2.0 * min(half_size.x, half_size.y) * s / px); }
    if (g.tint.a > 0.0) { c = vec4<f32>(mix(c.rgb, tinted(saturate(g.tint.rgb), c.a, look), g.tint.a), c.a); }
    // Halfway between the top and the bottom edge no way out is up, and `piece` takes the one between up and sideways.
    let off = abs(pixel_in_layer(l, g.pos.xy).y - g.bounds.y - half_size.y);
    let up = select(1.0, 0.5, off <= 1e-4);
    return vec4<f32>(saturate(lit(saturate(c.rgb), (half_size.y - off) * s / px, up, (look & CLEAR) != 0u)), 1.0) * l.opacity;
}
""";
}

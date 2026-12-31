namespace Iodine.CSUI.Rendering;

/// <summary>
/// WGSL for the primitive pipelines. Ported in spirit from GPUI's Metal shaders:
/// SDF rounded rectangles with per-side borders and gradient fills, Evan Wallace's analytic blurred
/// rounded-rect shadows, monochrome glyph sprites sampled from an R8 coverage atlas, colour glyph
/// sprites (emoji) from an RGBA atlas, and images from their pages. Each pipeline draws a 4-vertex strip
/// per instance and fetches its primitive from a storage buffer by instance index; the primitive's layer
/// (from another buffer) transforms it, fades it and clips it exactly.
/// All colors are emitted premultiplied.
/// </summary>
static class Shaders
{
    /// <summary>Gets the source for a glyph atlas, with the shortcuts for pixels well inside a primitive or without them, and with continuous corners or without.</summary>
    /// <param name="subpixel">Whether the glyph atlas has a coverage for each subpixel.</param>
    /// <param name="shortcuts"><see langword="false"/> to work every pixel out in full, which draws the same more slowly:
    /// tests compare the two.</param>
    /// <param name="ranged">Whether a color may lie outside 0 to 1, as in a window that shows more than sRGB's. Without
    /// it, the shader has nothing more to do than one that never knew of such colors.</param>
    /// <param name="curves">Whether a radius below 0 is a continuous corner. Without them the source is what it is for an app that has none.</param>
    /// <returns>The WGSL.</returns>
    public static string For(bool subpixel, bool shortcuts, bool ranged, bool curves)
    {
        var source = subpixel ? Source.Replace("const SUBPIXEL_ATLAS: bool = false;", "const SUBPIXEL_ATLAS: bool = true;") : Source;
        source = shortcuts ? source : source.Replace("const SHORTCUTS: bool = true;", "const SHORTCUTS: bool = false;");
        source = ranged ? source.Replace("const RANGED: bool = false;", "const RANGED: bool = true;") : source;
        return curves ? WithCurves(source) : source;
    }

    /// <summary>Gets a source that starts with <see cref="Common"/>, with its continuous corners.</summary>
    /// <param name="source">The source.</param>
    /// <returns>The WGSL.</returns>
    public static string WithCurves(string source) => source.Replace("const CURVES: bool = false;", "const CURVES: bool = true;");

    /// <summary>What every primitive's shader reads and uses: the bindings, layers and clips. The glass's own module starts with it too.</summary>
    internal const string Common = """
// headroom: how many times as bright as white a color may be drawn now; 1 where nothing is brighter. wide: whether the
// screen has Display P3's colors, or only sRGB's.
struct Globals { viewport: vec2<f32>, headroom: f32, wide: f32 };
@group(0) @binding(0) var<uniform> globals: Globals;

struct Quad { bounds: vec4<f32>, mask: vec4<f32>, bg: vec4<f32>, border_color: vec4<f32>, border: vec4<f32>, radii: vec4<f32>, layer: u32, gradient: u32, sides: u32, shape: u32 };
struct Shadow { bounds: vec4<f32>, mask: vec4<f32>, radii: vec4<f32>, color: vec4<f32>, blur: f32, layer: u32, inset: u32, inset_spread: u32 };
struct Sprite { bounds: vec4<f32>, mask: vec4<f32>, color: vec4<f32>, uv_origin: u32, uv_size: u32, layer: u32, texture: u32 };
struct Layer { m: vec4<f32>, t: vec2<f32>, opacity: f32, clip: u32 };
struct Clip { bounds: vec4<f32>, radii: vec4<f32>, inv: vec4<f32>, inv_t: vec2<f32>, parent: u32, scale: f32 };
// The focal circle's radius is apart from its middle: an Adreno reads a record with a vec3 in it wrongly when it is loaded whole.
struct Gradient { geom: vec4<f32>, focal: vec2<f32>, focal_r: f32, spread: u32, inv: vec4<f32>, inv_t: vec2<f32>, kind: u32, first: u32, count: u32, _p0: u32, _p1: u32, _p2: u32 };
struct Stop { color: vec4<f32>, offset: f32, _p0: u32, _p1: u32, _p2: u32 };

@group(0) @binding(1) var<storage, read> quads: array<Quad>;
@group(0) @binding(2) var<storage, read> shadows: array<Shadow>;
@group(0) @binding(3) var<storage, read> sprites: array<Sprite>;
@group(0) @binding(4) var atlas_tex: texture_2d<f32>;
@group(0) @binding(5) var atlas_sampler: sampler;
@group(0) @binding(6) var<storage, read> stops: array<Stop>;
@group(0) @binding(7) var color_atlas_tex: texture_2d<f32>;
@group(0) @binding(8) var<storage, read> layers: array<Layer>;
@group(0) @binding(9) var<storage, read> clips: array<Clip>;
@group(0) @binding(10) var<storage, read> gradients: array<Gradient>;

@group(1) @binding(0) var image_tex: texture_2d<f32>;

fn unit_vertex(vid: u32) -> vec2<f32> {
    return vec2<f32>(f32(vid & 1u), f32((vid >> 1u) & 1u));
}

fn to_clip(p: vec2<f32>) -> vec4<f32> {
    let n = p / globals.viewport * vec2<f32>(2.0, -2.0) + vec2<f32>(-1.0, 1.0);
    return vec4<f32>(n, 0.0, 1.0);
}

fn in_mask(p: vec2<f32>, m: vec4<f32>) -> f32 {
    if (p.x < m.x || p.y < m.y || p.x >= m.x + m.z || p.y >= m.y + m.w) { return 0.0; }
    return 1.0;
}

// A layer's transform, from its space to the window's.
fn layer_point(l: Layer, p: vec2<f32>) -> vec2<f32> {
    return vec2<f32>(p.x * l.m.x + p.y * l.m.z + l.t.x, p.x * l.m.y + p.y * l.m.w + l.t.y);
}

// The middle of a window pixel in a layer's space. A position interpolated across a quad is off by as much as the GPU rounded
// the quad's corners; this is the same in every quad, so two that meet agree which of them a pixel belongs to.
fn pixel_in_layer(l: Layer, pixel: vec2<f32>) -> vec2<f32> {
    let r = pixel - l.t;
    return vec2<f32>(r.x * l.m.w - r.y * l.m.z, r.y * l.m.x - r.x * l.m.y) / (l.m.x * l.m.w - l.m.y * l.m.z);
}

// Window px per layer unit, for antialiasing edges measured in the layer's space.
fn layer_scale(l: Layer) -> f32 {
    return max(sqrt(abs(l.m.x * l.m.w - l.m.y * l.m.z)), 1e-4);
}

// A transformed primitive's quad grows by a window pixel each side, so its antialiased edge is drawn.
fn layer_pad(layer: u32, l: Layer) -> f32 {
    return select(0.0, 1.0 / layer_scale(l), layer != 0u);
}

// radii = (top_left, top_right, bottom_right, bottom_left)
fn pick_radius(rel: vec2<f32>, r: vec4<f32>) -> f32 {
    if (rel.x < 0.0) {
        if (rel.y < 0.0) { return r.x; }
        return r.w;
    }
    if (rel.y < 0.0) { return r.y; }
    return r.z;
}

// The radius of the corner that rel, a point from the box's middle, is nearest to: no more than half the box's shorter side,
// and less than 0 for a continuous corner.
fn corner_at(rel: vec2<f32>, radii: vec4<f32>, half_size: vec2<f32>) -> f32 {
    let room = min(half_size.x, half_size.y);
    if (!CURVES) { return min(pick_radius(rel, radii), room); }
    return clamp(pick_radius(rel, radii), -room, room);
}

// The same corner on a box that much smaller all round.
fn corner_inside(r: f32, by: f32) -> f32 {
    if (CURVES && r < 0.0) { return min(r + by, 0.0); }
    return max(r - by, 0.0);
}

// A continuous corner is part of the curve x^n + y^n = 1, where 1 is this many radii from the corner, and n CURVE_POWER. Both
// come down to a circle's as the box leaves less room, so a capsule and a circle stay what they are. CornerCurves holds the
// same numbers for the pointer. Without CURVES no radius is below 0, and none of this is compiled.
const CURVES: bool = false;
const CURVE_REACH: f32 = 1.23;
const CURVE_POWER: f32 = 2.58;

fn curve_power(reach: f32, r: f32) -> f32 {
    return 2.0 + (CURVE_POWER - 2.0) * (reach / r - 1.0) / (CURVE_REACH - 1.0);
}

// How far along a box's sides its corners reach, at the most.
fn corners_reach(radii: vec4<f32>, half_size: vec2<f32>) -> f32 {
    var far = radii;
    if (CURVES) { far = max(radii, radii * -CURVE_REACH); }
    return max(min(max(max(far.x, far.y), max(far.z, far.w)), min(half_size.x, half_size.y)), 0.0);
}

fn round_sdf(p: vec2<f32>, half_size: vec2<f32>, r: f32) -> f32 {
    let q = abs(p) - half_size + vec2<f32>(r, r);
    return length(max(q, vec2<f32>(0.0, 0.0))) + min(max(q.x, q.y), 0.0) - r;
}

// most is how many radii the corner may reach.
fn curved_sdf(p: vec2<f32>, half_size: vec2<f32>, r: f32, most: f32) -> f32 {
    let reach = min(r * most, min(half_size.x, half_size.y));
    if (reach <= r) { return round_sdf(p, half_size, r); }
    let q = abs(p) - half_size + vec2<f32>(reach, reach);
    if (q.x <= 0.0 || q.y <= 0.0) { return max(q.x, q.y) - reach; }
    let n = curve_power(reach, r);
    let u = q / reach;
    let c = pow(u, vec2<f32>(n, n));
    let v = pow(c.x + c.y, 1.0 / n);
    // How fast v grows across the edge makes a distance of it.
    return (v - 1.0) * reach / length(pow(u / v, vec2<f32>(n - 1.0, n - 1.0)));
}

// How far p, a point from the box's middle, is from the box's edge: less than 0 inside.
fn rrect_sdf(p: vec2<f32>, half_size: vec2<f32>, r: f32) -> f32 {
    if (CURVES && r < 0.0) { return curved_sdf(p, half_size, -r, CURVE_REACH); }
    return round_sdf(p, half_size, r);
}

// The same for the inside of a border, whose corner bends as the box's own does there, however much more room a side without
// a border leaves it: r is the corner within, and outer that of the box, with outer_half.
fn inside_sdf(p: vec2<f32>, half_size: vec2<f32>, r: f32, outer_half: vec2<f32>, outer: f32) -> f32 {
    if (CURVES && r < 0.0) { return curved_sdf(p, half_size, -r, clamp(min(outer_half.x, outer_half.y) / -outer, 1.0, CURVE_REACH)); }
    return round_sdf(p, half_size, r);
}

// How much of a window position the exact clips leave: each maps it back to its own space and keeps
// what is inside its rounded rectangle, antialiased; then its parent does.
fn clip_coverage(w: vec2<f32>, first: u32) -> f32 {
    var a = 1.0;
    var c = first;
    for (var i = 0; i < 16; i = i + 1) {
        if (c == 0u) { break; }
        let k = clips[c];
        let p = vec2<f32>(w.x * k.inv.x + w.y * k.inv.z + k.inv_t.x, w.x * k.inv.y + w.y * k.inv.w + k.inv_t.y);
        let half_size = k.bounds.zw * 0.5;
        let rel = p - (k.bounds.xy + half_size);
        let r = corner_at(rel, k.radii, half_size);
        a = a * saturate(0.5 - rrect_sdf(rel, half_size, r) * k.scale);
        c = k.parent;
    }
    return a;
}

// Everything a layer does to a fragment besides moving it: the content mask, the exact clips and the opacity.
fn layer_alpha(l: Layer, w: vec2<f32>, mask: vec4<f32>) -> f32 {
    return in_mask(w, mask) * clip_coverage(w, l.clip) * l.opacity;
}

// Whether a color may lie outside 0 to 1: a stronger one than sRGB has, or one brighter than white.
const RANGED: bool = false;

// The light of an encoded color and back, on sRGB's curve, which goes on past 1 and is mirrored below 0.
fn light(c: vec3<f32>) -> vec3<f32> {
    let a = abs(c);
    return sign(c) * select(pow((a + 0.055) / 1.055, vec3<f32>(2.4)), a / 12.92, a <= vec3<f32>(0.04045));
}

fn encoded(c: vec3<f32>) -> vec3<f32> {
    let a = abs(c);
    return sign(c) * select(1.055 * pow(a, vec3<f32>(1.0 / 2.4)) - 0.055, a * 12.92, a <= vec3<f32>(0.0031308));
}

// How bright a light's brightest channel is, in the primaries of the screen: its strongest colors are as bright there as
// white's channels are, 1.
fn brightest(l: vec3<f32>) -> f32 {
    if (globals.wide == 0.0) { return max(l.r, max(l.g, l.b)); }
    return max(dot(l, vec3<f32>(0.82246197, 0.17753803, 0.0)),
        max(dot(l, vec3<f32>(0.0331942, 0.9668058, 0.0)), dot(l, vec3<f32>(0.01708263, 0.07239744, 0.91051993))));
}

// A color as the screen has room for it now. One too bright is dimmed, all its channels alike, so it keeps its hue: with
// each channel cut off by itself, a bright orange would turn yellow. A window of sRGB's colors has the nearest of them,
// before alpha: half of something four times as bright as white would else show brighter than half of white.
fn shown(c: vec3<f32>) -> vec3<f32> {
    if (!RANGED) { return saturate(c); }
    if (max(c.r, max(c.g, c.b)) <= 1.0) { return c; }
    let l = light(c);
    let most = brightest(l);
    if (most <= globals.headroom) { return c; }
    return encoded(l * (globals.headroom / most));
}

fn premul(c: vec4<f32>) -> vec4<f32> { return vec4<f32>(shown(c.rgb) * c.a, c.a); }

const SHORTCUTS: bool = true;

// Most pixels of a box or a glyph lie well inside its mask and its clips, where layer_alpha is the layer's opacity and
// nothing else. This is that part of the window, from its least corner to its greatest: worked out once a primitive, in the
// vertex shader, it saves each of those pixels from reading the primitive, its layer and its clips. It keeps a pixel away
// from every antialiased edge, and is empty under a turned clip.
fn whole_area(l: Layer, mask: vec4<f32>) -> vec4<f32> {
    if (!SHORTCUTS) { return vec4<f32>(0.0); }
    var area = vec4<f32>(mask.xy, mask.xy + mask.zw);
    var c = l.clip;
    for (var i = 0; i < 16; i = i + 1) {
        if (c == 0u) { break; }
        let k = clips[c];
        let half_size = k.bounds.zw * 0.5;
        let inset = corners_reach(k.radii, half_size) + 1.0 / max(k.scale, 1e-4);
        if (k.inv.x == 0.0 || k.inv.w == 0.0 || k.inv.y != 0.0 || k.inv.z != 0.0 || min(half_size.x, half_size.y) <= inset) { return vec4<f32>(0.0); }
        let a = (k.bounds.xy + vec2<f32>(inset, inset) - k.inv_t) / vec2<f32>(k.inv.x, k.inv.w);
        let b = (k.bounds.xy + k.bounds.zw - vec2<f32>(inset, inset) - k.inv_t) / vec2<f32>(k.inv.x, k.inv.w);
        area = vec4<f32>(max(area.xy, min(a, b)), min(area.zw, max(a, b)));
        c = k.parent;
    }
    return area;
}

// A frame between two boxes is a strip of ten points, one of the outer box and one of the inner by turns: which corner of
// its box each is.
fn frame_vertex(vid: u32) -> vec2<f32> {
    let k = (vid >> 1u) & 3u;
    return vec2<f32>(select(0.0, 1.0, k == 1u || k == 2u), select(0.0, 1.0, k >= 2u));
}

""";

    public const string Source = Common + """
// Where along a gradient q (in its own space) lies: 0 at its start, 1 at its end.
fn gradient_t(g: Gradient, q: vec2<f32>) -> f32 {
    if (g.kind == 0u) {
        let d = g.geom.zw - g.geom.xy;
        return dot(q - g.geom.xy, d) / max(dot(d, d), 1e-12);
    }
    if (g.kind == 1u) {
        return length((q - g.geom.xy) / max(g.geom.zw, vec2<f32>(1e-6, 1e-6)));
    }
    // Between two circles: the focal circle (f, fr) at 0 and the end circle (c, r) at 1. q lies on the circle
    // at t, centred f + t (c - f) with radius fr + t (r - fr): the root of a quadratic in t. The focal circle
    // lies inside the end one (set so when the gradient is made), so a < 0 and the root wanted is the larger.
    let cd = g.geom.xy - g.focal;
    let pd = q - g.focal;
    let dr = g.geom.z - g.focal_r;
    let a = dot(cd, cd) - dr * dr;
    let b = dot(pd, cd) + g.focal_r * dr;
    let c = dot(pd, pd) - g.focal_r * g.focal_r;
    if (abs(a) < 1e-6) { return c / max(2.0 * b, 1e-6); }
    return (b - sqrt(max(b * b - a * c, 0.0))) / a;
}

// Past its ends a gradient holds its end colours (pad), starts again (repeat), or runs back (reflect).
fn gradient_spread(t: f32, spread: u32) -> f32 {
    if (spread == 1u) { return 1.0 - abs(fract(t * 0.5) * 2.0 - 1.0); }
    if (spread == 2u) { return fract(t); }
    return saturate(t);
}

// A gradient's colour at p (in the space of the primitive it fills), premultiplied, with a little noise
// against banding.
fn gradient_color(g: Gradient, p: vec2<f32>, pixel: vec2<f32>) -> vec4<f32> {
    let q = vec2<f32>(p.x * g.inv.x + p.y * g.inv.z + g.inv_t.x, p.x * g.inv.y + p.y * g.inv.w + g.inv_t.y);
    let t = gradient_spread(gradient_t(g, q), g.spread);
    var c = premul(stops[g.first].color);
    for (var i = 1u; i < g.count; i = i + 1u) {
        let s0 = stops[g.first + i - 1u];
        if (t > s0.offset) {
            let s1 = stops[g.first + i];
            c = mix(premul(s0.color), premul(s1.color), saturate((t - s0.offset) / max(s1.offset - s0.offset, 1e-6)));
        }
    }
    return dithered(c, pixel);
}

fn dithered(c: vec4<f32>, pixel: vec2<f32>) -> vec4<f32> {
    let noise = fract(52.9829189 * fract(dot(floor(pixel), vec2<f32>(0.06711056, 0.00583715)))) - 0.5;
    if (RANGED) { return vec4<f32>(clamp(c.rgb + noise / 255.0 * c.a, min(c.rgb, vec3<f32>(0.0)), max(c.rgb, vec3<f32>(c.a))), c.a); }
    return clamp(c + vec4<f32>(noise / 255.0, noise / 255.0, noise / 255.0, 0.0) * c.a, vec4<f32>(0.0), vec4<f32>(c.a, c.a, c.a, 1.0));
}

// ---------------------------------------------------------------- quads
struct QuadOut {
    @builtin(position) pos: vec4<f32>,
    @location(0) @interpolate(flat) id: u32,
    @location(1) p: vec2<f32>,
    @location(2) w: vec2<f32>,
    @location(3) @interpolate(flat) plain: vec2<u32>,
    @location(4) @interpolate(flat) fill: vec4<f32>,
};

// The first pixel across and the first down whose middle is not before p, in the low and the high half of a number.
fn first_pixel(p: vec2<f32>) -> u32 {
    let n = vec2<u32>(clamp(ceil(p - vec2<f32>(0.5, 0.5)), vec2<f32>(0.0, 0.0), vec2<f32>(65535.0, 65535.0)));
    return n.x | (n.y << 16u);
}

// Where a box is its background and nothing else: the window pixels from plain's first number up to its second, which
// leave out the box's corners and keep a pixel away from its edge and the inside of its border. There are none for a
// gradient, a canvas's shapes and a turned box. Two numbers and not two rectangles: a graphics card spends time on every
// value a box carries to its pixels.
fn plain_quad(q: Quad, l: Layer, o: ptr<function, QuadOut>) {
    if (q.gradient != 0u && q.gradient < 0x80000000u) { return; }
    (*o).plain = plain_area(q, l);
    (*o).fill = premul(q.bg) * l.opacity;
}

fn plain_area(q: Quad, l: Layer) -> vec2<u32> {
    if (q.shape != 0u || l.m.y != 0.0 || l.m.z != 0.0) { return vec2<u32>(0u, 0u); }
    let half_size = q.bounds.zw * 0.5;
    let border = max(max(max(q.border.x, q.border.y), max(q.border.z, q.border.w)), 0.0);
    let inset = max(border, corners_reach(q.radii, half_size)) + 1.0 / layer_scale(l);
    let center = q.bounds.xy + half_size;
    let a = layer_point(l, min(q.bounds.xy + vec2<f32>(inset, inset), center));
    let b = layer_point(l, max(q.bounds.xy + q.bounds.zw - vec2<f32>(inset, inset), center));
    let area = whole_area(l, q.mask);
    return vec2<u32>(first_pixel(max(area.xy, min(a, b))), first_pixel(min(area.zw, max(a, b))));
}

@vertex fn vs_quad(@builtin(vertex_index) vid: u32, @builtin(instance_index) iid: u32) -> QuadOut {
    let q = quads[iid];
    let l = layers[q.layer];
    let pad = layer_pad(q.layer, l);
    let p = q.bounds.xy - vec2<f32>(pad, pad) + unit_vertex(vid) * (q.bounds.zw + vec2<f32>(2.0 * pad, 2.0 * pad));
    let w = layer_point(l, p);
    var o: QuadOut;
    o.pos = to_clip(w);
    o.id = iid;
    o.p = p;
    o.w = w;
    plain_quad(q, l, &o);
    return o;
}

// The colour of the side of a border that p lies on. Two sides meet along the line from the box's outer corner to its
// inner one: how far in p is from each side, as a part of that side's width, says which side of the line p is on.
fn side_color(q: Quad, p: vec2<f32>, s: f32) -> vec4<f32> {
    let far = q.bounds.xy + q.bounds.zw - p;
    let near = p - q.bounds.xy;
    let d = vec4<f32>(near.y, far.x, far.y, near.x);
    var first = 4u;
    var second = 4u;
    var d1 = 1e9;
    var d2 = 1e9;
    for (var k = 0u; k < 4u; k = k + 1u) {
        if (q.border[k] <= 0.0) { continue; }
        let part = d[k] / q.border[k];
        if (part < d1) { second = first; d2 = d1; first = k; d1 = part; }
        else if (part < d2) { second = k; d2 = part; }
    }
    if (first == 4u) { return vec4<f32>(0.0); }
    let c = premul(stops[q.sides - 1u + first].color);
    if (second == 4u) { return c; }
    let slope = length(vec2<f32>(1.0 / q.border[first], 1.0 / q.border[second]));
    return mix(premul(stops[q.sides - 1u + second].color), c, saturate(0.5 + (d2 - d1) / slope * s));
}

// How far p is from the piece of a line between a and b.
fn piece_distance(p: vec2<f32>, a: vec2<f32>, b: vec2<f32>) -> f32 {
    let d = b - a;
    return distance(p, a + d * saturate(dot(p - a, d) / max(dot(d, d), 1e-12)));
}

// Whether p belongs to the first of two pieces that meet at b: the nearer one, or where both are as near, as round the
// outside of a bend, the one on p's side of it. Both pieces ask this the same way, so one of them draws the pixel.
fn first_of_two(p: vec2<f32>, a: vec2<f32>, b: vec2<f32>, c: vec2<f32>, first: f32, second: f32) -> bool {
    if (abs(first - second) > 0.001) { return first < second; }
    return dot(p - b, normalize(b - a) + normalize(c - b)) < 0.0;
}

// How much of the pixel at p a shape other than a box covers.
fn shape_coverage(q: Quad, p: vec2<f32>, s: f32) -> f32 {
    let a = q.border.xy;
    let b = q.border.zw;
    if (q.shape == 1u) {
        let before = q.radii.xy;
        let after = q.radii.zw;
        let d = piece_distance(p, a, b);
        if (any(before != a) && first_of_two(p, before, a, b, piece_distance(p, before, a), d)) { return 0.0; }
        if (any(after != b) && !first_of_two(p, a, b, after, d, piece_distance(p, b, after))) { return 0.0; }
        return saturate(0.5 + (q.border_color.x - d) * s);
    }
    // Two pieces of an area share a side: a pixel is in the one that holds its centre, and only the ends are smoothed.
    let level = q.radii.x;
    let left = select(step(a.x, p.x), saturate(0.5 + (p.x - a.x) * s), q.radii.y != 0.0);
    let right = select(1.0 - step(b.x, p.x), saturate(0.5 + (b.x - p.x) * s), q.radii.z != 0.0);
    let d = b - a;
    let y = a.y + d.y * saturate((p.x - a.x) / d.x);
    let up = select(-1.0, 1.0, y <= level);
    let edge = saturate(0.5 + (p.y - y) * up * d.x / length(d) * s);
    let foot = saturate(0.5 + (level - p.y) * up * s);
    return left * right * max(edge + foot - 1.0, 0.0);
}

@fragment fn fs_quad(i: QuadOut) -> @location(0) vec4<f32> {
    let at = vec2<u32>(i.pos.xy);
    if (at.x >= (i.plain.x & 0xFFFFu) && at.x < (i.plain.y & 0xFFFFu) && at.y >= (i.plain.x >> 16u) && at.y < (i.plain.y >> 16u)) { return i.fill; }
    let q = quads[i.id];
    let l = layers[q.layer];
    let s = layer_scale(l);
    if (q.shape != 0u) { return premul(q.bg) * (shape_coverage(q, pixel_in_layer(l, i.pos.xy), s) * layer_alpha(l, i.w, q.mask)); }
    let half_size = q.bounds.zw * 0.5;
    let center = q.bounds.xy + half_size;
    let rel = i.p - center;
    let r = corner_at(rel, q.radii, half_size);
    let outer_a = saturate(0.5 - rrect_sdf(rel, half_size, r) * s);
    let shown = layer_alpha(l, i.w, q.mask);
    var color = premul(q.bg);
    if (q.gradient != 0u && q.gradient < 0x80000000u) { color = gradient_color(gradients[q.gradient], i.p, i.pos.xy); }
    let b = q.border; // top, right, bottom, left
    if (b.x > 0.0 || b.y > 0.0 || b.z > 0.0 || b.w > 0.0) {
        let inner_min = q.bounds.xy + vec2<f32>(b.w, b.x);
        let inner_max = q.bounds.xy + q.bounds.zw - vec2<f32>(b.y, b.z);
        let inner_half = max((inner_max - inner_min) * 0.5, vec2<f32>(0.0, 0.0));
        let inner_center = (inner_min + inner_max) * 0.5;
        let ir = corner_inside(r, max(max(b.x, b.y), max(b.z, b.w)));
        let inner_a = saturate(0.5 - inside_sdf(i.p - inner_center, inner_half, ir, half_size, r) * s);
        var edge = premul(q.border_color);
        if (q.sides != 0u) { edge = side_color(q, i.p, s); }
        // The border has what the box covers of the pixel and its inside doesn't. A side with none has nothing, even where
        // the box's edge cuts through the pixel.
        let inside = min(inner_a, outer_a);
        return (color * inside + (edge + color * (1.0 - edge.a)) * (outer_a - inside)) * shown;
    }
    return color * (outer_a * shown);
}

// ---------------------------------------------------------------- backdrops
// A backdrop's blur inside its rounded box. The renderer writes in the quad's bg the region the blur was made from;
// the blur is smaller than the region, and filtering scales it back up. Drawn with vs_quad: backdrop shapes follow
// the quads in their buffer.
@fragment fn fs_backdrop(i: QuadOut) -> @location(0) vec4<f32> {
    let q = quads[i.id];
    let l = layers[q.layer];
    let half_size = q.bounds.zw * 0.5;
    let rel = i.p - (q.bounds.xy + half_size);
    let r = corner_at(rel, q.radii, half_size);
    let a = saturate(0.5 - rrect_sdf(rel, half_size, r) * layer_scale(l));
    let uv = (i.pos.xy - q.bg.xy) / q.bg.zw;
    return textureSampleLevel(image_tex, atlas_sampler, uv, 0.0) * (a * layer_alpha(l, i.w, q.mask));
}

// ---------------------------------------------------------------- shadows
struct ShadowOut {
    @builtin(position) pos: vec4<f32>,
    @location(0) @interpolate(flat) id: u32,
    @location(1) p: vec2<f32>,
    @location(2) w: vec2<f32>,
};

@vertex fn vs_shadow(@builtin(vertex_index) vid: u32, @builtin(instance_index) iid: u32) -> ShadowOut {
    let s = shadows[iid];
    let l = layers[s.layer];
    var margin = 3.0 * s.blur + 1.0;
    if (s.inset_spread >= 0x10000u) { margin = layer_pad(s.layer, l); }
    let origin = s.bounds.xy - vec2<f32>(margin, margin);
    let size = s.bounds.zw + vec2<f32>(2.0 * margin, 2.0 * margin);
    let p = origin + unit_vertex(vid) * size;
    let w = layer_point(l, p);
    var o: ShadowOut;
    o.pos = to_clip(w);
    o.id = iid;
    o.p = p;
    o.w = w;
    return o;
}

fn gaussian(x: f32, sigma: f32) -> f32 {
    return exp(-(x * x) / (2.0 * sigma * sigma)) / (sqrt(2.0 * 3.14159265) * sigma);
}

fn erf2(v: vec2<f32>) -> vec2<f32> {
    let s = sign(v);
    let a = abs(v);
    let r1 = 1.0 + (0.278393 + (0.230389 + (0.000972 + 0.078108 * a) * a) * a) * a;
    let r2 = r1 * r1;
    return s - s / (r2 * r2);
}

fn blur_along_x(x: f32, y: f32, sigma: f32, corner: f32, half_size: vec2<f32>) -> f32 {
    var curved = 0.0;
    let reach = min(-corner * CURVE_REACH, min(half_size.x, half_size.y));
    if (CURVES && corner < 0.0 && reach > -corner) {
        let delta = min(half_size.y - reach - abs(y), 0.0);
        let n = curve_power(reach, -corner);
        curved = half_size.x - reach + reach * pow(max(0.0, 1.0 - pow(-delta / reach, n)), 1.0 / n);
    } else {
        let r = abs(corner);
        let delta = min(half_size.y - r - abs(y), 0.0);
        curved = half_size.x - r + sqrt(max(0.0, r * r - delta * delta));
    }
    let integral = 0.5 + 0.5 * erf2((x + vec2<f32>(-curved, curved)) * (sqrt(0.5) / sigma));
    return integral.y - integral.x;
}

// How much of a blurred rounded box covers a point, from 0 to 1. With next to no blur, its edge is antialiased instead.
fn box_shadow(pt: vec2<f32>, half_size: vec2<f32>, corner: f32, blur: f32, scale: f32) -> f32 {
    if (half_size.x <= 0.0 || half_size.y <= 0.0) { return 0.0; }
    if (blur * scale < 0.5) { return saturate(0.5 - rrect_sdf(pt, half_size, corner) * scale); }
    let sigma = blur * 0.5;
    let low = pt.y - half_size.y;
    let high = pt.y + half_size.y;
    let start = clamp(-3.0 * sigma, low, high);
    let end = clamp(3.0 * sigma, low, high);
    let step = (end - start) / 4.0;
    var y = start + step * 0.5;
    var alpha = 0.0;
    for (var k = 0; k < 4; k = k + 1) {
        alpha = alpha + blur_along_x(pt.x, pt.y - y, sigma, corner, half_size) * gaussian(y, sigma) * step;
        y = y + step;
    }
    return alpha;
}

@fragment fn fs_shadow(i: ShadowOut) -> @location(0) vec4<f32> {
    let s = shadows[i.id];
    let l = layers[s.layer];
    let scale = layer_scale(l);
    let half_size = s.bounds.zw * 0.5;
    let pt = i.p - (s.bounds.xy + half_size);
    let edge = corner_at(pt, s.radii, half_size);
    var alpha = 0.0;
    if (s.inset_spread >= 0x10000u) {
        let spread = unpack2x16float(s.inset_spread).x;
        let hole = half_size - vec2<f32>(spread, spread);
        let at = pt - unpack2x16float(s.inset);
        var corner = pick_radius(at, s.radii);
        if (corner != 0.0) { corner = corner_inside(corner, spread); }
        let room = max(min(hole.x, hole.y), 0.0);
        alpha = saturate(0.5 - rrect_sdf(pt, half_size, edge) * scale) * (1.0 - box_shadow(at, hole, clamp(corner, -room, room), s.blur, scale));
    } else {
        alpha = box_shadow(pt, half_size, edge, s.blur, scale);
    }
    return premul(s.color) * (alpha * layer_alpha(l, i.w, s.mask));
}

// ---------------------------------------------------------------- sprites: glyphs, colour glyphs, images
struct SpriteOut {
    @builtin(position) pos: vec4<f32>,
    @location(0) @interpolate(flat) id: u32,
    @location(1) p: vec2<f32>,
    @location(2) w: vec2<f32>,
    @location(3) uv: vec2<f32>,
    @location(4) @interpolate(flat) tile: vec4<f32>,
    @location(5) @interpolate(flat) color: vec4<f32>,
    @location(6) @interpolate(flat) luminance: f32,
    @location(7) @interpolate(flat) whole: f32,
    @location(8) @interpolate(flat) gradient: u32,
};

fn texels(packed: u32) -> vec2<f32> {
    return vec2<f32>(f32(packed & 0xFFFFu), f32(packed >> 16u));
}

// The tile is where the sprite may be read from: reach texels past its own on each side.
fn sprite_vertex(s: Sprite, vid: u32, iid: u32, dims: vec2<f32>, reach: f32) -> SpriteOut {
    let l = layers[s.layer];
    let pad = layer_pad(s.layer, l);
    // The quad grows by the pad; texture coordinates grow with it, at the sprite's own texel rate.
    let u = unit_vertex(vid);
    let grow = vec2<f32>(pad, pad) / max(s.bounds.zw, vec2<f32>(1e-4, 1e-4));
    let k = u * (1.0 + 2.0 * grow) - grow;
    let p = s.bounds.xy + k * s.bounds.zw;
    let w = layer_point(l, p);
    var o: SpriteOut;
    o.pos = to_clip(w);
    o.id = iid;
    o.p = p;
    o.w = w;
    o.uv = (texels(s.uv_origin) + k * texels(s.uv_size)) / dims;
    o.tile = vec4<f32>(texels(s.uv_origin) - vec2<f32>(reach, reach), texels(s.uv_origin) + texels(s.uv_size) + vec2<f32>(reach, reach)) / vec4<f32>(dims, dims);
    o.color = premul(s.color);
    o.luminance = select(dot(saturate(s.color.rgb), vec3<f32>(0.2126, 0.7152, 0.0722)), 0.0, s.texture != 0u);
    // A path's texture says so in its top bit, and which gradient fills it in the rest.
    o.gradient = s.texture & 0x7FFFFFFFu;
    o.whole = -1.0;
    if (l.m.y == 0.0 && l.m.z == 0.0) {
        let a = layer_point(l, s.bounds.xy - vec2<f32>(pad, pad));
        let b = layer_point(l, s.bounds.xy + s.bounds.zw + vec2<f32>(pad, pad));
        let area = whole_area(l, s.mask);
        if (all(min(a, b) >= area.xy) && all(max(a, b) <= area.zw)) { o.whole = l.opacity; }
    }
    return o;
}

// Glyph coverage is blended in gamma space (the target is not sRGB), which draws dark text on a light
// ground at about its designed weight but light text on a dark ground thinner. Light text's coverage is
// raised toward what blending in linear light would give against black (coverage^(1/gamma)), in
// proportion to the text's luminance; dark text keeps its coverage.
const TEXT_GAMMA: f32 = 1.6;

fn text_coverage(coverage: f32, luminance: f32) -> f32 {
    return mix(coverage, pow(coverage, 1.0 / TEXT_GAMMA), luminance);
}

@vertex fn vs_sprite(@builtin(vertex_index) vid: u32, @builtin(instance_index) iid: u32) -> SpriteOut {
    return sprite_vertex(sprites[iid], vid, iid, vec2<f32>(textureDimensions(atlas_tex)), 0.5);
}

// A coverage atlas texel as one coverage. The atlas is R8, or RGBA with a subpixel coverage in each colour
// channel (grey in all three for paths), when SUBPIXEL_ATLAS below is true.
const SUBPIXEL_ATLAS: bool = false;

fn flat_coverage(t: vec4<f32>) -> f32 {
    if (SUBPIXEL_ATLAS) { return (t.r + t.g + t.b) / 3.0; }
    return t.r;
}

// Where to read a tile of an atlas. A transformed sprite's quad is larger than its tile: past the tile it reads the
// middle of the empty texel that is left around each one, and never the tile next to it.
fn tile_uv(i: SpriteOut) -> vec2<f32> {
    return clamp(i.uv, i.tile.xy, i.tile.zw);
}

// A sprite's opacity at a pixel: its layer's, where the whole sprite is inside its mask and clips.
fn sprite_alpha(i: SpriteOut) -> f32 {
    if (i.whole >= 0.0) { return i.whole; }
    let s = sprites[i.id];
    return layer_alpha(layers[s.layer], i.w, s.mask);
}

@fragment fn fs_sprite(i: SpriteOut) -> @location(0) vec4<f32> {
    return sprite_fragment(i, flat_coverage(textureSampleLevel(atlas_tex, atlas_sampler, tile_uv(i), 0.0)));
}

// Subpixel text is drawn in three passes, each writing one colour channel of the target and blending it by that
// channel's coverage, so each subpixel gets its own antialiasing (paths, grey in all three, come out as in one
// pass). A turned or skewed glyph's subpixels no longer line up with the display's, so it is drawn in grey.
fn subpixel_coverage(i: SpriteOut) -> vec3<f32> {
    let t = textureSampleLevel(atlas_tex, atlas_sampler, tile_uv(i), 0.0);
    let m = layers[sprites[i.id].layer].m;
    if (abs(m.y) > 1e-4 || abs(m.z) > 1e-4) { return vec3<f32>(flat_coverage(t)); }
    return t.rgb;
}

@fragment fn fs_sprite_r(i: SpriteOut) -> @location(0) vec4<f32> { return sprite_fragment(i, subpixel_coverage(i).r); }
@fragment fn fs_sprite_g(i: SpriteOut) -> @location(0) vec4<f32> { return sprite_fragment(i, subpixel_coverage(i).g); }
@fragment fn fs_sprite_b(i: SpriteOut) -> @location(0) vec4<f32> { return sprite_fragment(i, subpixel_coverage(i).b); }

fn sprite_fragment(i: SpriteOut, coverage: f32) -> vec4<f32> {
    if (coverage <= 0.0) { return vec4<f32>(0.0); }
    if (i.gradient != 0u) {
        return gradient_color(gradients[i.gradient], i.p, i.pos.xy) * i.color.a * (coverage * sprite_alpha(i));
    }
    // A path's coverage is taken as it is (a mask or clip can leave any amount): its luminance is given as none.
    return i.color * (text_coverage(coverage, i.luminance) * sprite_alpha(i));
}

@vertex fn vs_color_sprite(@builtin(vertex_index) vid: u32, @builtin(instance_index) iid: u32) -> SpriteOut {
    return sprite_vertex(sprites[iid], vid, iid, vec2<f32>(textureDimensions(color_atlas_tex)), 0.5);
}

@fragment fn fs_color_sprite(i: SpriteOut) -> @location(0) vec4<f32> {
    let texel = textureSampleLevel(color_atlas_tex, atlas_sampler, tile_uv(i), 0.0);   // premultiplied
    return texel * (i.color.a * sprite_alpha(i));
}

@vertex fn vs_image(@builtin(vertex_index) vid: u32, @builtin(instance_index) iid: u32) -> SpriteOut {
    return sprite_vertex(sprites[iid], vid, iid, vec2<f32>(textureDimensions(image_tex)), -0.5);
}

// An image samples inside its own texels only (half a texel in from their edge, so a neighbour in a shared
// page never bleeds in), with mipmaps when drawn smaller; a turned image's edge is antialiased.
@fragment fn fs_image(i: SpriteOut) -> @location(0) vec4<f32> {
    let texel = textureSample(image_tex, atlas_sampler, tile_uv(i));   // premultiplied
    let s = sprites[i.id];
    let l = layers[s.layer];
    let half_size = s.bounds.zw * 0.5;
    let edge = saturate(0.5 - rrect_sdf(i.p - (s.bounds.xy + half_size), half_size, 0.0) * layer_scale(l));
    return texel * (s.color.a * edge * layer_alpha(l, i.w, s.mask));
}
""";

    /// <summary>
    /// What follows <see cref="For"/> for a large box, which is drawn in two parts: a frame with its edges and corners, by the
    /// shader of every box, and what is inside it, by one that has nothing in it but the color or the gradient. That one works
    /// a color out by the same sums, from what was read once for the box.
    /// </summary>
    public const string LargeBox = """
// The inside of a box, from its least corner to its greatest, or a point where it has none.
fn inside_of(q: Quad, l: Layer) -> vec4<f32> {
    let plain = plain_area(q, l);
    let inside = vec4<f32>(vec2<f32>(vec2<u32>(plain.x & 0xFFFFu, plain.x >> 16u)), vec2<f32>(vec2<u32>(plain.y & 0xFFFFu, plain.y >> 16u)));
    if (inside.x >= inside.z || inside.y >= inside.w) { return layer_point(l, q.bounds.xy + q.bounds.zw * 0.5).xyxy; }
    return inside;
}

@vertex fn vs_frame(@builtin(vertex_index) vid: u32, @builtin(instance_index) iid: u32) -> QuadOut {
    let q = quads[iid];
    let l = layers[q.layer];
    let u = frame_vertex(vid);
    let pad = layer_pad(q.layer, l);
    var o: QuadOut;
    o.id = iid;
    if ((vid & 1u) == 0u) {
        o.p = q.bounds.xy - vec2<f32>(pad, pad) + u * (q.bounds.zw + vec2<f32>(2.0 * pad, 2.0 * pad));
        o.w = layer_point(l, o.p);
    } else {
        let inside = inside_of(q, l);
        // In a mirrored layer the box's least corner is the window's greatest.
        o.w = mix(inside.xy, inside.zw, select(u, 1.0 - u, vec2<f32>(l.m.x, l.m.w) < vec2<f32>(0.0, 0.0)));
        o.p = pixel_in_layer(l, o.w);
    }
    o.pos = to_clip(o.w);
    return o;
}

struct SolidOut { @builtin(position) pos: vec4<f32>, @location(0) @interpolate(flat) fill: vec4<f32> };

@vertex fn vs_solid(@builtin(vertex_index) vid: u32, @builtin(instance_index) iid: u32) -> SolidOut {
    let q = quads[iid];
    let l = layers[q.layer];
    let inside = inside_of(q, l);
    return SolidOut(to_clip(mix(inside.xy, inside.zw, unit_vertex(vid))), premul(q.bg) * l.opacity);
}

@fragment fn fs_solid(i: SolidOut) -> @location(0) vec4<f32> { return i.fill; }

struct GradientOut {
    @builtin(position) pos: vec4<f32>,
    @location(0) p: vec2<f32>,
    @location(1) @interpolate(flat) geom: vec4<f32>,
    // Which kind it is, and the layer's opacity.
    @location(2) @interpolate(flat) kind: vec2<f32>,
    @location(3) @interpolate(flat) offsets: vec4<f32>,
    @location(4) @interpolate(flat) c0: vec4<f32>,
    @location(5) @interpolate(flat) c1: vec4<f32>,
    @location(6) @interpolate(flat) c2: vec4<f32>,
    @location(7) @interpolate(flat) c3: vec4<f32>,
};

@vertex fn vs_gradient(@builtin(vertex_index) vid: u32, @builtin(instance_index) iid: u32) -> GradientOut {
    let q = quads[iid];
    let l = layers[q.layer];
    let g = gradients[q.gradient];
    let inside = inside_of(q, l);
    let w = mix(inside.xy, inside.zw, unit_vertex(vid));
    var o: GradientOut;
    o.pos = to_clip(w);
    o.p = pixel_in_layer(l, w);
    o.geom = g.geom;
    o.kind = vec2<f32>(f32(g.kind), l.opacity);
    // A stop there isn't is the last one again, past the end, where no pixel is.
    var at = vec4<f32>(2.0);
    var colors = array<vec4<f32>, 4>();
    for (var k = 0u; k < 4u; k = k + 1u) {
        let s = stops[g.first + min(k, g.count - 1u)];
        colors[k] = premul(s.color);
        if (k < g.count) { at[k] = s.offset; }
    }
    o.offsets = at;
    o.c0 = colors[0];
    o.c1 = colors[1];
    o.c2 = colors[2];
    o.c3 = colors[3];
    return o;
}

fn between(a: vec4<f32>, b: vec4<f32>, start: f32, end: f32, t: f32) -> vec4<f32> {
    return mix(a, b, saturate((t - start) / max(end - start, 1e-6)));
}

@fragment fn fs_gradient(i: GradientOut) -> @location(0) vec4<f32> {
    var g: Gradient;
    g.geom = i.geom;
    g.kind = u32(i.kind.x);
    let t = saturate(gradient_t(g, i.p));
    var c = i.c0;
    if (t > i.offsets.x) { c = between(i.c0, i.c1, i.offsets.x, i.offsets.y, t); }
    if (t > i.offsets.y) { c = between(i.c1, i.c2, i.offsets.y, i.offsets.z, t); }
    if (t > i.offsets.z) { c = between(i.c2, i.c3, i.offsets.z, i.offsets.w, t); }
    return dithered(c, i.pos.xy) * i.kind.y;
}
""";

    /// <summary>
    /// What draws an image of colors beyond sRGB's, after <see cref="Source"/>. The sprite's color says how: its red is
    /// the light of the image's brightest pixel, and a texel times its green, less its blue, is the encoded color.
    /// </summary>
    public const string WideImage = """
// The light of a photo's highlights where the screen has less room above white than they need. Up to half of what it has,
// nothing changes; from there on they are drawn closer together, the brightest pixel to all the room there is.
fn rolled(l: vec3<f32>, peak: f32) -> vec3<f32> {
    let m = brightest(l);
    let knee = globals.headroom * 0.5;
    if (m <= knee) { return l; }
    let by = 1.0 / (globals.headroom - knee) - 1.0 / (peak - knee);
    return l * ((knee + (m - knee) / (1.0 + by * (m - knee))) / m);
}

@fragment fn fs_wide_image(i: SpriteOut) -> @location(0) vec4<f32> {
    let texel = textureSample(image_tex, atlas_sampler, tile_uv(i));   // premultiplied
    let s = sprites[i.id];
    let l = layers[s.layer];
    let half_size = s.bounds.zw * 0.5;
    let edge = saturate(0.5 - rrect_sdf(i.p - (s.bounds.xy + half_size), half_size, 0.0) * layer_scale(l));
    var c = texel.rgb * s.color.g - s.color.b;
    if (s.color.r > globals.headroom && texel.a > 0.0) { c = encoded(rolled(light(c / texel.a), s.color.r)) * texel.a; }
    return vec4<f32>(c, texel.a) * (s.color.a * edge * layer_alpha(l, i.w, s.mask));
}
""";
}

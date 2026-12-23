// The charging scenes besides the liquid ball: a tide that fills the screen, a hundred stars, strings of light and an
// eclipse (see Island/ChargeWave.cs for the motion, GlowSceneEffect in GlowEffect.cs for the constants).
//
// Lengths are in units of the screen's shorter side, measured from the middle, y down. The input is the screen behind (or
// nothing) and the result is see-through, with colours already multiplied by alpha.
//
// Pixel shader 3.0: hardware only. One file for all, one .ps for each. Rebuild after editing:
//   foreach ($s in 'Tide','Stars','Strings','Eclipse') { .\tools\compile-shader.ps1 src\WinOrbit\Design\Shaders\GlowScenes.fx -Profile ps_3_0 -Entry $s -Out "Glow$s.ps" }

sampler2D input : register(s0);
float4 screen : register(c0);    // x, y: width and height; z: one pixel; w: 1 when the input shows the screen behind
float4 beat : register(c1);      // x: how far it has come in; y: the level shown now, 0 to 1; z: how far it has left; w: how much it still moves
float4 turn : register(c2);      // x, y: cosine and sine of how far the colours have turned; z: strength of all light; w: seconds
float4 hueA : register(c3);      // the event's colour
float4 hueB : register(c4);      // its neighbour
float4 hueC : register(c5);      // the light on the other side
float4 ring : register(c6);      // x: radius of what stands in the middle; y: how much of the figure shows

static const float TAU = 6.2831853;
static const float3 Smoke = float3(0.016, 0.022, 0.035);

float3 Around(float2 n)
{
    float x = dot(n, turn.xy), y = dot(n, float2(-turn.y, turn.x));
    float3 w = saturate(float3(0.5 + 0.62 * x, 0.42 - 0.5 * x + 0.45 * y, 0.32 - 0.34 * x - 0.62 * y));
    w = w * w + 0.02;
    return (hueA.rgb * w.x + hueB.rgb * w.y + hueC.rgb * w.z) / (w.x + w.y + w.z);
}

float2 Hash(float n) { return frac(sin(float2(n * 12.9898, n * 78.233)) * 43758.5453); }
float Bell(float x) { return exp(-x * x); }
float4 Over(float4 under, float3 colour, float m) { m = saturate(m); return float4(under.rgb * (1 - m) + colour * m, under.a * (1 - m) + m); }

// The screen behind, moved by this much. Nothing where it didn't move, so the picture never shows as a layer of its own.
float4 Seen(float2 uv, float2 bend, float where)
{
    float4 there = tex2D(input, uv + bend / screen.xy);
    float solid = smoothstep(0.3 * screen.z, 2 * screen.z, length(bend)) * where * screen.w * min(there.a, tex2D(input, uv).a);
    return float4(there.rgb * solid, solid);
}

float4 Done(float4 c, float2 uv)
{
    float noise = (frac(52.9829189 * frac(dot(uv / screen.z * screen.xy, float2(0.06711056, 0.00583715)))) - 0.5) / 255;
    return float4(saturate(c.rgb + noise * c.a), saturate(c.a));
}

// The whole screen fills with liquid up to the battery's level. At the end the liquid lifts off through the top.
float4 Tide(float2 uv : TEXCOORD) : COLOR
{
    float2 p = (uv - 0.5) * screen.xy;
    float px = screen.z, t = turn.w, half = screen.y / 2;
    float lift = beat.z * beat.z, follow = smoothstep(0.12, 1, beat.z);
    float level = lerp(half - screen.y * beat.y, -half - 0.16, lift), high = 0.006 + 0.32 * beat.w;
    float front = level + high * (sin(p.x * 3.3 + t * 3.4) + 0.42 * sin(p.x * 7.1 - t * 4.3));
    float rear = level - 0.016 + high * (sin(p.x * 2.7 - t * 2.9 + 1.7) + 0.40 * sin(p.x * 6.1 + t * 3.6));
    float bottom = half + 0.3 - follow * (screen.y + 0.5) + 0.03 * sin(p.x * 5 + t * 5);
    float left = smoothstep(0, 0.22, bottom - p.y);
    float deep = p.y - front, wet = saturate(0.5 + deep / (1.5 * px)) * left, haze = saturate(0.5 + (p.y - rear) / (1.5 * px)) * left;
    float under = max(deep, 0);

    float2 bend = float2(0.0034 * sin(p.y * 29 + t * 3.1 + 2 * sin(p.x * 7 + t)), 0.0026 * cos(p.x * 25 - t * 2.7 + sin(p.y * 9)) - 0.034 * exp(-under / 0.018));
    float4 c = Seen(uv, bend, wet);
    float3 bright = lerp(hueB.rgb, hueA.rgb, saturate(under * 1.5 + 0.25 * sin(p.x * 1.7 + t * 0.6)));
    c = Over(c, bright * 0.75, haze * (1 - wet) * 0.36);
    c = Over(c, bright * (0.20 + 0.70 * exp(-under * 3.4)), wet * (0.50 + 0.16 * saturate(under)));

    // Light from the surface plays in the water.
    float2 q = p + 0.05 * float2(sin(p.y * 9 + t * 1.3), sin(p.x * 8 - t * 1.1));
    // Slanting shafts of it, brightest where they enter.
    float slant = q.x + 0.34 * under, shaft = (0.5 + 0.5 * sin(slant * 9 + t * 0.7 + 1.3 * sin(slant * 3.1 - t * 0.4))) * (0.5 + 0.5 * sin(slant * 21 - t * 1.1));
    c = Over(c, lerp(bright, 1, 0.35), shaft * 0.46 * exp(-under * 3.2) * smoothstep(0, 0.03, under) * wet * turn.z);

    // Fine bubbles on their way up, two rows of columns.
    float shine = 0;
    [unroll] for (int i = 0; i < 2; i++)
    {
        float cell = 0.085 + 0.05 * i, column = floor(p.x / cell);
        float2 h = Hash(column * 1.7 + i * 37 + 3);
        float size = 0.0022 + 0.0085 * h.x * h.x, climb = frac(h.y + t * (0.16 + 0.12 * h.x));
        float2 v = float2(frac(p.x / cell) - 0.5, 0) * cell + float2((h.y - 0.5) * cell * 0.5 + 0.006 * sin(t * 5 + h.x * 9), p.y - half + climb * (screen.y + 0.1));
        shine += Bell((length(v) - size) / (0.0008 + px)) + 0.8 * Bell(length(v + size * 0.4) / (size * 0.28 + 0.5 * px));
    }
    c = Over(c, 1, shine * 0.55 * wet * smoothstep(0.01, 0.05, under) * turn.z);

    c = Over(c, bright, exp(-under / 0.035) * 0.55 * wet * turn.z);
    c = Over(c, 1, (0.95 * Bell(deep / (0.0016 + 1.1 * px)) + 0.3 * Bell((deep - 0.012) / 0.005)) * left * (0.25 + 0.75 * turn.z));
    c = Over(c, Smoke, 0.70 * Bell(length(p * float2(0.75, 1.25)) / 0.16) * ring.y);
    return Done(c, uv);
}

// One star for every percent. They fall in from all round and stand in a circle, the battery's share of them lit and joined
// up like a constellation; at the end they fly out again.
float4 Stars(float2 uv : TEXCOORD) : COLOR
{
    float2 p = (uv - 0.5) * screen.xy;
    float px = screen.z, r = length(p), R = 0.205, t = turn.w;
    float place = frac(atan2(p.x, -p.y) / TAU + 1) * 100, at = floor(place);
    float white = 0, glow = 0, web = 0, count = beat.y * 100;
    float2 before = 0; float wasLit = 0;
    [unroll] for (int i = -2; i <= 3; i++)
    {
        float n = at + i;
        n -= 100 * floor(n / 100);
        float2 h = Hash(n + 1);
        float come = smoothstep(h.x * 0.5, h.x * 0.5 + 0.5, beat.x), go = saturate((beat.z - h.y * 0.3) / 0.7);
        float away = 1 - come, reach = R * (1 + 0.045 * (h.y - 0.5)) + away * away * (0.8 + 0.5 * h.y) + go * go * (1.2 + 0.5 * h.x);
        float2 dir; sincos((n + 0.5) / 100 * TAU, dir.x, dir.y); dir.y = -dir.y;
        float2 star = dir * reach, v = p - star;
        float along = dot(v, dir) / (1 + 14 * away * come * 2 + 16 * go), across = dot(v, float2(-dir.y, dir.x));
        float l = sqrt(along * along + across * across);
        float lit = saturate(count - n), fresh = Bell((count - n - 1) / 2.2) * lit * saturate(1 - 5 * beat.z);
        float size = lerp(0.0011, 0.0016 + 0.0034 * h.x * h.x, lit) * (1 + 0.8 * fresh) * (0.88 + 0.12 * sin(t * 6 + n * 2.4));
        float seen = smoothstep(0, 0.12, come) * (1 - go * go);
        white += Bell(l / (size + 0.45 * px)) * (0.34 + 0.66 * lit) * seen;
        // Only these few stars are looked at for each pixel, so their light must end before the next one would be missed.
        glow += exp(-l / (size * 3.4 + 0.5 * px)) * lit * (0.5 + 0.5 * fresh) * seen * smoothstep(2.4, 1.2, abs(place - at - i - 0.5));
        // The line from the star before.
        float2 link = star - before, w = p - before;
        float part = saturate(dot(w, link) / max(dot(link, link), 0.000001));
        if (i > -2) web += Bell(length(w - link * part) / (0.0005 + 0.55 * px)) * lit * wasLit * smoothstep(0.93, 1, come) * (1 - smoothstep(0, 0.12, beat.z)) * (n > 0.5 ? 1 : 0);
        before = star; wasLit = lit;
    }
    float3 tint = Around(p / max(r, 0.0001));
    float dark = smoothstep(R * 1.55, R * 0.8, r) * saturate(beat.x * 1.6) * (1 - smoothstep(0.25, 0.9, beat.z));
    float inner = Bell((r - R) / 0.045) * dark;
    float4 c = Seen(uv, p * -0.10 * dark * (1 - r / (R * 1.55)), dark);
    c = Over(c, Smoke, 0.66 * dark);
    c = Over(c, tint, inner * 0.20 * turn.z * saturate(count / 8));
    c = Over(c, tint, (glow * 0.9 + web * 0.35) * turn.z);
    c = Over(c, 1, white * (0.2 + 0.8 * turn.z));
    return Done(c, uv);
}

// Strings of light run in from both sides, are plucked and part round the figure. They are lit as far across the screen as
// the battery is full.
float4 Strings(float2 uv : TEXCOORD) : COLOR
{
    float2 p = (uv - 0.5) * screen.xy;
    float px = screen.z, t = turn.w, wide = screen.x / 2 + 0.12, x = abs(p.x);
    float shown = saturate((x + 0.12 - (1 - beat.x) * wide) / 0.12) * saturate(((1 - beat.z) * wide - x) / 0.12);
    float open = Bell(p.x / 0.225) * ring.x / 0.17 * (1 - smoothstep(0.1, 0.8, beat.z));
    float lit = saturate(0.5 + (beat.y * screen.x - uv.x * screen.x) / 0.012);
    float white = 0, glow = 0, head = (beat.y - 0.5) * screen.x, begun = saturate(beat.y * 20);
    float3 light = 0;
    [unroll] for (int i = 0; i < 6; i++)
    {
        float k = i - 2.5, s = k > 0 ? 1 : -1, off = s * (0.46 + 0.27 * (abs(k) - 0.5));
        float braid = 0.026 * sin(p.x * 4.2 + t * 1.5 + i * 1.05) * (1 - 0.86 * saturate(open)) * (1 - beat.z * beat.z);
        float shake = beat.w * 0.5 * sin(p.x * (4 + i * 0.9) + i * 1.7) * cos(t * (13 + i * 2.1)) * (1 - 0.8 * saturate(open));
        float y = off * 0.150 * open + braid + shake, slope = off * 0.150 * open * -2 * p.x / 0.0506;
        float d = abs(p.y - y) / sqrt(1 + slope * slope);
        float run = 0.5 + 0.5 * sin(p.x * 5.5 - t * 8 + i * 2.1);
        run *= run; run *= run;
        // Every string has its own colour, a bright bead at its lit end and light running along it.
        float bead = exp(-length(float2(p.x - head, d)) / 0.0052) * begun;
        white += Bell(d / (0.0008 + 0.55 * px)) * (0.15 + lit * (0.20 + 0.80 * run)) + bead;
        float near = exp(-d / 0.0060) * (0.06 + lit * (0.55 + 0.45 * run)) + exp(-d / 0.022) * lit * 0.22 + bead;
        glow += near;
        light += near * (i % 3 == 0 ? hueA.rgb : i % 3 == 1 ? hueB.rgb : lerp(hueC.rgb, hueB.rgb, 0.35));
    }
    float tall = 0.150 * open, eye = smoothstep(1.35, 0.72, abs(p.y) / max(tall, 0.0001)) * smoothstep(0.015, 0.06, tall);
    float3 tint = light / max(glow, 0.0001);

    float4 c = Seen(uv, float2(0, -p.y * 0.35) * eye, eye * shown);
    c = Over(c, Smoke, 0.40 * Bell(p.y / 0.055) * shown);
    c = Over(c, Smoke, 0.60 * eye * shown);
    c = Over(c, tint, glow * 0.80 * shown * turn.z);
    c = Over(c, 1, white * shown * (0.2 + 0.8 * turn.z));
    return Done(c, uv);
}

// The light goes out behind a black disc. Its corona runs round to the battery's level, with one bright bead at the head.
float4 Eclipse(float2 uv : TEXCOORD) : COLOR
{
    float2 p = (uv - 0.5) * screen.xy;
    float px = screen.z, t = turn.w, r = max(length(p), 0.0001), burst = beat.z * (2 - beat.z);
    float R = max(ring.x * (1 + 0.55 * burst), 0.0001), e = r - R, out_ = saturate(0.5 + e / (1.5 * px)), show = saturate(beat.x * 2.2), fade = 1 - smoothstep(0.1, 1, beat.z);
    float2 dir = p / r;
    float a = frac(atan2(p.x, -p.y) / TAU + 1), w = a * TAU, high = max(e, 0);
    float soft = 0.004 + 0.10 * high, full = smoothstep(0.985, 1, beat.y);
    // Both sides of the top meet at half, so there is no seam where the circle closes.
    float lit = max(smoothstep(-soft, soft, beat.y - a) * lerp(smoothstep(-soft, soft, a), 1, full), smoothstep(-soft, soft, a - 1) * saturate(beat.y * 30));

    // Rays of different lengths that slowly wander.
    float rays = 0.5 + 0.5 * sin(w * 9 + 2.2 * sin(w * 4 + t * 0.7) + t * 0.5);
    rays *= 0.5 + 0.5 * sin(w * 23 - 2.6 * sin(w * 6 - t * 0.5) - t * 0.8) * 0.7 + 0.15;
    float grow = 1 + 2.4 * burst + 1.2 * beat.w;
    float corona = 0.95 * exp(-high / (0.011 * grow)) + 0.62 * exp(-high / ((0.026 + 0.105 * rays) * grow));
    corona *= 1 + 0.9 * Bell((beat.z - 0.22) / 0.16);

    float3 tint = Around(dir);
    float4 c = Seen(uv, -dir * 0.035 * exp(-high / 0.05) * show, out_ * fade);
    c = Over(c, 0, 0.44 * Bell(r / 0.72) * show * fade);
    c = Over(c, tint, corona * (0.07 + 0.93 * lit) * out_ * show * fade * turn.z);
    c = Over(c, lerp(tint, 1, 0.8), exp(-high / (0.0035 + px)) * (0.16 + 0.84 * lit) * out_ * show * fade * (0.25 + 0.75 * turn.z));
    c = Over(c, float3(0.004, 0.006, 0.012), (1 - out_) * 0.96 * show * (1 - smoothstep(0, 0.55, beat.z)));

    float2 bead; sincos(beat.y * TAU, bead.x, bead.y); bead.y = -bead.y;
    float2 v = p - bead * R;
    float flare = exp(-length(v) / 0.0085) * 1.25 + 0.55 * exp(-abs(v.y) / (0.0011 + 0.6 * px)) * exp(-abs(v.x) / 0.075) + 0.22 * exp(-length(v) / 0.035);
    c = Over(c, lerp(tint, 1, 0.72), flare * show * fade * saturate(beat.y * 30) * (0.2 + 0.8 * turn.z));
    return Done(c, uv);
}

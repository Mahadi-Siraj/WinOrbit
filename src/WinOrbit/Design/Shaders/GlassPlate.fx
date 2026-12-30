// The glass's backdrop as drawn by the graphics card itself (Services/GlassPlates.cs), for live glass at rest: the same
// lens as LiquidLens.fx (entry "liquid") and LiquidGlass.fx (entry "curved"), which WPF runs while a glass moves. The two
// ways take turns under one glass, so a change to the look there has to be made here too.
//
// Rebuild after editing (one source, three shaders):
//   .\tools\compile-shader.ps1 src\WinOrbit\Design\Shaders\GlassPlate.fx -Profile vs_4_0 -Entry corners -Out GlassPlateCorners.cso
//   .\tools\compile-shader.ps1 src\WinOrbit\Design\Shaders\GlassPlate.fx -Profile ps_4_0 -Entry liquid -Out GlassPlateLiquid.cso
//   .\tools\compile-shader.ps1 src\WinOrbit\Design\Shaders\GlassPlate.fx -Profile ps_4_0 -Entry curved -Out GlassPlateCurved.cso

Texture2D picture : register(t0);       // the screen behind, blurred
SamplerState smooth : register(s0);     // linear, clamped to the edge

cbuffer Plate : register(b0)
{
    float4 place;    // the glass in its window: left, top, width, height, as fractions of the window
    float4 view;     // the part of the picture behind it, with the padding: left, top, width, height (fractions)
    float4 shape;    // the rest as in LiquidLens.fx / LiquidGlass.fx, whose constants they are
    float4 radii;
    float4 light;
    float4 lens;     // LiquidGlass.fx calls it rim
    float4 pad;
};

struct Corner { float4 at : SV_Position; float2 uv : TEXCOORD0; };

// A strip of two triangles over the glass: no vertices to feed in.
Corner corners(uint id : SV_VertexID)
{
    Corner c;
    c.uv = float2(id & 1, id >> 1);
    float2 at = place.xy + c.uv * place.zw;
    c.at = float4(at.x * 2 - 1, 1 - at.y * 2, 0, 1);
    return c;
}

float3 Behind(float2 fraction) { return picture.Sample(smooth, view.xy + saturate(fraction) * view.zw).rgb; }

// Signed distance to the rounded rectangle (negative inside) and the outward direction of its nearest edge.
float Outline(float2 p, float2 size, out float2 n)
{
    float2 side = step(0, p) * 2 - 1;
    float right = step(0, p.x);
    float r = lerp(lerp(radii.x, radii.y, right), lerp(radii.w, radii.z, right), step(0, p.y));
    float2 q = abs(p) - size * 0.5 + r;
    float2 m = max(q, 0);
    float a = step(q.y, q.x);
    n = lerp(float2(a, 1 - a), m, step(0.001, m.x + m.y));
    n = normalize(n + 0.00001) * side;
    return length(m) + min(max(q.x, q.y), 0) - r;
}

float2 Tex(float2 s) { return (s + pad.xy) / (shape.xy + pad.xy + pad.zw); }

float4 liquid(Corner c) : SV_Target
{
    float2 size = shape.xy;
    float2 pos = c.uv * size;
    float2 n;
    float d = Outline(pos - size * 0.5, size, n);

    float bevel = max(shape.z, 1);
    float edge = 1 - saturate(-d / bevel);
    float curve = edge * edge;

    float2 p = pos - size * 0.5;
    float2 side = step(0, p) * 2 - 1;
    float r = lerp(lerp(radii.x, radii.y, step(0, p.x)), lerp(radii.w, radii.z, step(0, p.x)), step(0, p.y));
    float wide = max(r, min(bevel, min(size.x, size.y) * 0.5));
    float2 qw = abs(p) - size * 0.5 + wide;
    float2 mw = max(qw, 0);
    float2 nw = lerp(n, normalize(mw + 0.00001) * side, step(0.001, mw.x + mw.y));
    float bend = 1 - saturate((wide - length(mw) - min(max(qw.x, qw.y), 0)) / bevel);
    float reach = lens.x * max(0, 1 + lens.y);
    float2 push = nw * reach * bend * bend;
    float split = light.w * bend;
    float3 rgb = float3(Behind(Tex(pos + push * (1 + split))).r, Behind(Tex(pos + push)).g, Behind(Tex(pos + push * (1 - split))).b);

    float inner = 1 - edge;
    float lum = dot(rgb, float3(0.2126, 0.7152, 0.0722));
    float strength = abs(lens.w) * inner;
    float3 calmed = rgb * (1 - strength * smoothstep(0.18, 1.0, lum) * 0.75);
    float3 lifted = lerp(rgb, float3(1, 1, 1), strength * (1 - smoothstep(0.0, 0.85, lum)) * 0.6);
    rgb = lerp(lifted, calmed, step(0, lens.w));

    float facing = dot(n, light.xy);
    float cosTilt = sqrt(saturate(1 - edge * edge));
    float fresnel = 0.04 + 0.96 * pow(1 - cosTilt, 5);
    float sheen = (fresnel - 0.04) * lens.z * (0.6 + 0.4 * saturate(facing));
    rgb = lerp(rgb, float3(1, 1, 1), sheen * 0.6);

    float inside = -d;
    float band = smoothstep(0.5, 2.0, inside) * (1 - smoothstep(2.0, 2.0 + min(bevel * 0.35, 9), inside));
    rgb *= 1 - band * lens.z * (0.12 + 0.38 * saturate(-facing));

    float rim = curve * edge;
    float lit = rim * (0.55 * pow(saturate(facing), 2) + 0.22 * pow(saturate(-facing), 2) + 0.06);
    float outline = saturate(1.0 + d / 1.4);
    lit += outline * (0.18 + 0.42 * saturate(facing) + 0.12 * saturate(-facing));
    rgb += lit * lens.z * (1 + light.z);

    float ign = frac(52.9829189 * frac(dot(pos, float2(0.06711056, 0.00583715))));
    rgb += (ign - 0.5) / 255;

    float alpha = saturate(0.5 - d);
    return float4(saturate(rgb) * alpha, alpha);
}

// Also the plain, unbent backdrop: shape.w, light.z and lens.x at 0. Here the picture arrives as a rectangle, so the
// rounded outline WPF cuts beforehand is cut here.
float4 curved(Corner c) : SV_Target
{
    float2 size = shape.xy;
    float2 n;
    float d = Outline((c.uv - 0.5) * size, size, n);

    float t = saturate(1 + d / max(shape.z, 1));
    float bulge = t * t;
    float2 bend = -n * bulge * shape.w / size;
    float3 rgb = float3(Behind(c.uv + bend * (1 + light.w)).r, Behind(c.uv + bend).g, Behind(c.uv + bend * (1 - light.w)).b);

    float facing = saturate(dot(n, light.xy));
    rgb += bulge * (facing * facing * facing * light.z * 0.32 + bulge * bulge * lens.x * 0.09);

    float alpha = saturate(0.5 - d);
    return float4(saturate(rgb) * alpha, alpha);
}

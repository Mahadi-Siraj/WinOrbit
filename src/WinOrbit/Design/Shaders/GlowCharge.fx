// The charging scene in the middle of the screen: a glass ball filled with liquid to the battery's level, and the bubbles
// that leave it (see Island/ChargeWave.cs for the motion, GlowChargeEffect.cs for the constants).
//
// The ball and the bubbles outside it share one liquid outline, so a bubble stretches a neck as it slips out of the glass.
// Lengths, the input and the see-through result work as in GlowRipple.fx.
//
// Pixel shader 3.0: hardware only. Rebuild after editing:
//   .\tools\compile-shader.ps1 src\WinOrbit\Design\Shaders\GlowCharge.fx -Profile ps_3_0

sampler2D input : register(s0);
float4 screen : register(c0);    // x, y: width and height; z: one pixel; w: 1 when the input shows the screen behind
float4 ball : register(c1);      // x: radius; y: how much of it shows; z: how high the liquid stands, 0 to 1; w: height of its waves
float4 turn : register(c2);      // x, y: cosine and sine of how far the colours have turned; z: strength of all light; w: seconds
float4 hueA : register(c3);      // the event's colour
float4 hueB : register(c4);      // its neighbour
float4 hueC : register(c5);      // the light on the other side
float4 bubbles[10] : register(c6); // x, y: centre; z: radius (0: none); w: how far its neck reaches

float3 Around(float2 n)
{
    float x = dot(n, turn.xy), y = dot(n, float2(-turn.y, turn.x));
    float3 w = saturate(float3(0.5 + 0.62 * x, 0.42 - 0.5 * x + 0.45 * y, 0.32 - 0.34 * x - 0.62 * y));
    w = w * w + 0.02;
    return (hueA.rgb * w.x + hueB.rgb * w.y + hueC.rgb * w.z) / (w.x + w.y + w.z);
}

float4 main(float2 uv : TEXCOORD) : COLOR
{
    float2 p = (uv - 0.5) * screen.xy;
    float px = screen.z, R = max(ball.x, 0.0001), show = ball.y;

    // The outline: the ball joined with every bubble (smooth minimum by Inigo Quilez, iquilezles.org).
    float far = max(length(p), 0.0001);
    float own = far - R + (ball.x > 0.004 ? 0 : 10), d = own, size = R, inner = 10;
    float2 g = p / far;
    [unroll] for (int i = 0; i < 10; i++)
    {
        float2 v = p - bubbles[i].xy;
        float l = max(length(v), 0.0001), k = max(bubbles[i].w, 0.0001);
        float o = l - bubbles[i].z + (bubbles[i].z > 0 ? 0 : 10);
        inner = min(inner, o);
        float h = saturate(0.5 + 0.5 * (o - d) / k);
        d = lerp(o, d, h) - k * h * (1 - h);
        g = lerp(v / l, g, h);
        size = lerp(bubbles[i].z, size, h);
    }
    g = normalize(g + 0.00001);
    size = max(size, 0.004);

    float inside = saturate(0.5 - d / (1.5 * px));
    float depth = saturate(-d / size), rim = 1 - depth, rim2 = rim * rim, rim4 = rim2 * rim2;
    float core = saturate(0.5 - own / (1.5 * px)) * show;   // in the ball itself, not in a bubble

    // Glass: what is behind is drawn in at the rim, with the colours a little apart.
    float2 bend = g * size * 0.42 * rim4 * rim2;
    float2 at = uv + bend / screen.xy, split = bend * 0.09 / screen.xy;
    float4 middle = tex2D(input, at);
    float3 seen = float3(tex2D(input, at + split).r, middle.g, tex2D(input, at - split).b);
    float solid = smoothstep(0.4 * px, 2.5 * px, length(bend)) * inside * show * screen.w * min(middle.a, tex2D(input, uv).a);

    // The liquid: two waves, the far one paler. It is deep in the middle, so white figures stay easy to read on it, and
    // lit where it meets the glass and the air.
    float2 u = p / R;
    float level = 1 - 2 * ball.z, t = turn.w;
    float front = level + ball.w * (sin(u.x * 2.7 + t * 5.2) + 0.45 * sin(u.x * 5.3 - t * 3.7));
    float rear = level - 0.03 + ball.w * (sin(u.x * 2.3 - t * 4.3 + 1.7) + 0.4 * sin(u.x * 4.7 + t * 3.1));
    float soft = 1.5 * px / R;
    float wet = saturate(0.5 + (u.y - front) / soft), haze = saturate(0.5 + (u.y - rear) / soft);
    float under = saturate((u.y - front) * 1.1);
    float3 bright = lerp(hueB.rgb, hueA.rgb, under);
    float3 liquid = bright * (0.26 + 0.74 * max(rim2, exp(-under * 6)));
    float top = exp(-pow((u.y - front) / (0.022 + soft), 2)) * core;

    // Bubbles still in the liquid, and in the air above it, are fine rings, faint behind the figure.
    float ring = exp(-pow((inner + 0.8 * px) / (1.4 * px + 0.0016), 2)) * core * (0.2 + 0.8 * smoothstep(0.55, 0.8, length(u * float2(1, 2.1))));

    float2 side = p / far;
    float3 tint = Around(side);
    float band = inside * saturate(rim4 * 0.9 + rim2 * 0.22);
    float halo = (1 - inside) * exp(-max(d, 0) / (size * 0.16 + 0.004)) * 0.55;
    float outline = exp(-pow((d + 2 * px + size * 0.01) / (size * 0.010 + 1.1 * px), 2));
    float up = dot(g, float2(-0.62, -0.78));
    float glint = (pow(saturate(up), 14) * exp(-pow((depth - 0.13) / 0.05, 2))
                 + pow(saturate(-up), 22) * exp(-pow((depth - 0.10) / 0.035, 2)) * 0.55) * inside;

    // Put together from the back: the screen through the glass, smoke in the ball, far wave, near wave, rim, light.
    float3 rgb = seen * solid;
    float alpha = solid;
    float m = core * 0.62;
    rgb = rgb * (1 - m) + float3(0.016, 0.022, 0.035) * m;  alpha = alpha * (1 - m) + m;
    m = core * haze * 0.5;
    rgb = rgb * (1 - m) + bright * 0.42 * m;                alpha = alpha * (1 - m) + m;
    m = core * wet * 0.92;
    rgb = rgb * (1 - m) + liquid * m;                       alpha = alpha * (1 - m) + m;
    m = saturate(band + halo + (inside - core) * 0.22) * show * turn.z;
    rgb = rgb * (1 - m * 0.86) + tint * m;                  alpha = alpha * (1 - m * 0.86) + m * 0.86;
    m = saturate(outline * (0.62 + 0.38 * abs(up)) + glint + top * 0.75 + ring * 0.6) * show * (0.15 + 0.85 * turn.z);
    rgb = rgb * (1 - m) + m;                                alpha = alpha * (1 - m) + m;

    float noise = (frac(52.9829189 * frac(dot(uv / px * screen.xy, float2(0.06711056, 0.00583715)))) - 0.5) / 255;
    return float4(saturate(rgb + noise * alpha), saturate(alpha));
}

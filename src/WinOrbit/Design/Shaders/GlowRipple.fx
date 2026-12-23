// The ripple that opens in the middle of the screen while the screen glow runs round its edges
// (see Island/RippleWave.cs for the motion, GlowRippleEffect.cs for the constants).
//
// Two rings run out from the middle like water after a drop: a bright one and a fainter one behind it. Each bends what
// it crosses, carries three colours that turn round it and leaves points of light in its wake.
//
// All lengths are in units of the screen's shorter side, measured from the middle of the screen.
// The input is a picture of the screen behind (when there is one); where nothing is bent the result is transparent and
// the real screen shows, so a video keeps playing through the ripple. A see-through part of the picture is a window that
// isn't in it (WinOrbit's own widgets under Live glass): it is never replaced by the picture.
//
// Pixel shader 3.0: hardware only. Rebuild after editing:
//   .\tools\compile-shader.ps1 src\WinOrbit\Design\Shaders\GlowRipple.fx -Profile ps_3_0

sampler2D input : register(s0);
float4 screen : register(c0);   // x, y: width and height; z: one pixel; w: 1 when the input shows the screen behind
float4 wave : register(c1);     // x: radius; y: width; z: strength; w: points of light
float4 rear : register(c2);     // the second ring. x: radius; y: width; z: strength; w: colour left inside
float4 turn : register(c3);     // x, y: cosine and sine of how far the colours have turned; z: strength of all light
float4 hueA : register(c4);     // the event's colour
float4 hueB : register(c5);     // its neighbour
float4 hueC : register(c6);     // the warm or cool light on the other side

float3 Around(float2 n)
{
    // Three lights set round the ring, turning together.
    float x = dot(n, turn.xy), y = dot(n, float2(-turn.y, turn.x));
    float3 w = saturate(float3(0.5 + 0.62 * x, 0.42 - 0.5 * x + 0.45 * y, 0.32 - 0.34 * x - 0.62 * y));
    w = w * w + 0.02;
    return (hueA.rgb * w.x + hueB.rgb * w.y + hueC.rgb * w.z) / (w.x + w.y + w.z);
}

float Hash(float2 p)
{
    float3 q = frac(p.xyx * float3(0.1031, 0.1030, 0.0973));
    q += dot(q, q.yzx + 33.33);
    return frac((q.x + q.y) * q.z);
}

// One ring at this point. x: how high the water stands; y: its slope; z: the bright line on its crest; w: colour round it.
float4 Ring(float far, float3 ring)
{
    float x = (far - ring.x) / ring.y;
    float swell = exp(-x * x) * ring.z;
    float peak = (x - 0.30) * 7.5, glow = (x - 0.34) * 3.4;
    return float4(swell, x * swell, exp(-peak * peak) * ring.z, swell * 0.40 + exp(-glow * glow) * ring.z * 0.42);
}

float4 main(float2 uv : TEXCOORD) : COLOR
{
    float2 p = (uv - 0.5) * screen.xy;
    float far = length(p);
    float2 n = p / max(far, 0.0001);
    float px = screen.z;

    float4 first = Ring(far, wave.xyz), second = Ring(far, rear.xyz);

    // The slope of the water bends the picture one way in front of a crest and the other way behind it, with the colours
    // a little apart.
    float2 bend = -n * (first.y * wave.y + second.y * rear.y) * 0.95;
    float2 at = uv + bend / screen.xy, split = bend * 0.09 / screen.xy;
    float4 middle = tex2D(input, at);
    float3 seen = float3(tex2D(input, at + split).r, middle.g, tex2D(input, at - split).b);
    float solid = smoothstep(0.4 * px, 2.5 * px, length(bend)) * screen.w * min(middle.a, tex2D(input, uv).a);

    // Colour round the rings, and a thin film of it inside that is gone before the ripple is wide. The colours melt into
    // each other towards the middle, where they would otherwise meet in a point like slices of a pie.
    float3 tint = Around(n * smoothstep(0, 0.30, far));
    float film = rear.w * saturate(1 - far / max(wave.x, 0.0001));
    float colour = saturate(first.w + second.w * 0.8 + film);

    // The crests catch the light at the upper left and the lower right.
    float facing = dot(n, float2(-0.62, -0.78));
    float crest = (first.z + second.z * 0.8) * (0.16 + 0.70 * facing * facing);

    // Points of light: one in each small cell, waking as the wave passes and fading behind it.
    float2 cell = p * 26;
    float2 id = floor(cell);
    float seed = Hash(id);
    float2 spot = cell - id - 0.5 - (float2(Hash(id + 17.3), Hash(id + 41.7)) - 0.5) * 0.7;
    float wake = saturate(1 - abs((far - wave.x) / 0.30 + 0.75));
    float star = exp(-dot(spot, spot) * (90 + 900 * frac(seed * 7.7))) * step(0.60, seed) * (0.25 + 0.75 * frac(seed * 13.1)) * wake * wave.w;

    // Put together: colour covers (so it shows on white windows too), white and stars sit on top. The picture and the
    // real screen dim by the same amount, or the places where one takes over from the other would show as rings.
    float m = colour * turn.z;
    float3 rgb = seen * solid * (1 - m * 0.8) + tint * m;
    float alpha = solid * (1 - m * 0.8) + m * 0.8;
    m = saturate(crest + star) * (0.15 + 0.85 * turn.z);
    rgb = rgb * (1 - m) + m;
    alpha = alpha * (1 - m) + m;

    // A whisper of noise hides the steps an 8-bit screen shows in soft gradients.
    float noise = (frac(52.9829189 * frac(dot(uv / px * screen.xy, float2(0.06711056, 0.00583715)))) - 0.5) / 255;
    return float4(saturate(rgb + noise * alpha), saturate(alpha));
}

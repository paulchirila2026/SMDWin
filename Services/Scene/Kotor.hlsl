// The Bay of Kotor scene of the game test. Metres; x = east, y = up, z = south. Colours are linear.
#define SIZE 24576.0
cbuffer Frame : register(b0)
{
    row_major float4x4 VP; row_major float4x4 InvVP; row_major float4x4 ShadowVP[3];
    float4 Cam;        // xyz, time in seconds
    float4 Sun;        // direction to the sun, 1 = full daylight .. 0 = below the horizon
    float4 SunCol; float4 SkyAmb; float4 Horizon;
    float4 Screen;     // w, h, 1/w, 1/h
    float4 Splits;     // cascade radii, tree radius
    float4 Mode;       // x: +1 normal / -1 mirrored under the water, y: tree mesh radius, z: quality 1..4, w: clouds blend
    float4 Extra;      // x: exposure, y: bloom, z: lights in the windows, w: reflection available
    float4 Boat[4];    // the boats under way: x, z, direction
};
cbuffer Obj : register(b1) { float4 O0; float4 O1; };
Texture2D<float> THeight : register(t0);
Texture2DArray TAlb : register(t1); Texture2DArray TNrm : register(t2); Texture2D TNoise : register(t3);
Texture2DArray<float> TShadow : register(t4); Texture2D<float2> TLand : register(t5); Texture2D TSky : register(t6);
Texture2D TCloudA : register(t7); Texture2D TCloudB : register(t8); Texture2D TRefl : register(t9); Texture2D TWave : register(t10);
Texture2D TNormal : register(t13); Texture2D<float2> TFlow : register(t14);
Texture3D<float> TVol : register(t15);
Texture2DArray TImpA : register(t11); Texture2DArray TImpN : register(t12);
SamplerState SW : register(s0); SamplerState SC : register(s1); SamplerComparisonState SH : register(s2); SamplerState SL : register(s3); SamplerState SR : register(s4);
static const float PI = 3.14159265;

float2 WorldUV(float2 xz) { return xz / SIZE + 0.5; }
float Height(float2 xz) { return THeight.SampleLevel(SC, WorldUV(xz), 0); }

// ---------------------------------------------------------------- air
static const float3 BR = float3(5.8e-6, 13.5e-6, 33.1e-6);
static const float BM = 9e-6;
float2 DirUV(float3 d) { return float2(atan2(d.x, -d.z) / (2 * PI) + 0.5, 0.5 + 0.5 * sign(d.y) * sqrt(abs(asin(clamp(d.y, -1, 1))) / (PI * 0.5))); }
float3 SkyCol(float3 d) { return TSky.SampleLevel(SL, DirUV(d), 0).rgb; }
float3 Air(float3 col, float3 pos)
{
    float3 v = pos - Cam.xyz; float d = length(v); v /= max(d, 1e-3);
    float thin = exp(-max(pos.y, 0) / 2600.0);
    float3 t = exp(-(BR * 1.15 + BM * 2.4 * thin) * d);
    float3 fog = SkyCol(normalize(float3(v.x, 0.045 + max(v.y, 0) * 0.5, v.z)));
    return col * t + fog * (1 - t) * 0.92;
}

float CloudShade(float2 xz)
{
    float2 q = (xz - Sun.xz / max(Sun.y, 0.2) * 1900 + Cam.w * float2(5, 2)) / 7000;
    float n = TNoise.SampleLevel(SR, q, 4.5).r + (TNoise.SampleLevel(SR, q * 2.3, 5).b - .5) * .55;
    return lerp(1, .42, smoothstep(.55, .70, n));
}

float ShadowNear(float3 p, float3 n)
{
    float d = length(p.xz - Cam.xz); int c = d < Splits.x * .9 ? 0 : d < Splits.y * .9 ? 1 : 2; if (d > Splits.z * .95) return 1;
    float bias = c == 0 ? .12 : c == 1 ? .45 : 1.6; float3 q = p + n * bias;
    float4 s = mul(float4(q, 1), ShadowVP[c]); float2 uv = s.xy * float2(.5, -.5) + .5;
    float w, h, e; TShadow.GetDimensions(w, h, e); float px = 1 / w; float r = 0;
    [unroll] for (int y = -1; y <= 1; y++) [unroll] for (int x = -1; x <= 1; x++) r += TShadow.SampleCmpLevelZero(SH, float3(uv + float2(x, y) * px * 1.25, c), s.z - .0006);
    return lerp(r / 9, 1, smoothstep(Splits.z * .8, Splits.z * .95, d));
}
float SunAt(float3 p, float3 n) { return TLand.SampleLevel(SC, WorldUV(p.xz), 0).x * CloudShade(p.xz) * ShadowNear(p, n); }
float3 Ambient(float3 n, float ao) { return (SkyAmb.rgb * (.62 + .38 * n.y) + SunCol.rgb * Sun.w * float3(.058, .053, .042) * (1 - n.y * .5)) * ao; }

// ---------------------------------------------------------------- land
struct VTerr { float4 p : SV_Position; float3 w : W; float clip : SV_ClipDistance0; };
VTerr TerrVS(float2 g : POSITION, float4 node : NODE)   // node: x, z, size, range
{
    float2 xz = node.xy + g * node.z; float h = Height(xz);
    float d = distance(xz, Cam.xz); float k = saturate((d / node.w - .72) / .26);   // measured on the map, as the squares are chosen: otherwise gaps open on high slopes
    float2 f = frac(g * 16) / 16; xz -= f * node.z * k; h = Height(xz);
    VTerr o; o.w = float3(xz.x, h, xz.y); o.p = mul(float4(o.w.x, o.w.y * Mode.x, o.w.z, 1), VP); o.clip = Mode.x < 0 ? h + .2 : 1; return o;
}
float3 Nm(float3 t) { float2 q = t.xy * 2 - 1; return float3(q, sqrt(saturate(1 - dot(q, q)))); }
float3 Mat3(float2 uv, float k, inout float3 n, float w) { float3 t = TNrm.Sample(SW, float3(uv, k)).xyz; n += float3(t.xy * 2 - 1, 0) * w; return TAlb.Sample(SW, float3(uv, k)).rgb * lerp(1, t.z, .8); }
float4 TerrPS(VTerr i) : SV_Target
{
    float3 p = i.w; float d = distance(p, Cam.xyz); float2 uv = WorldUV(p.xz);
    float4 tn = TNormal.Sample(SL, uv); float3 N; N.xz = tn.xy * 2 - 1; N.y = sqrt(saturate(1 - dot(N.xz, N.xz))); float3 G = N;
    float steep = 1 - N.y; float2 ft = TFlow.Sample(SL, uv); float flow = ft.x, town = ft.y;
    float4 n1 = TNoise.Sample(SW, p.xz / 610); float4 n2 = lerp(TNoise.Sample(SW, p.xz / 97 + .37), TNoise.Sample(SW, float2(p.x * .8 + p.z * .6, p.z * .8 - p.x * .6) / 431), saturate((d - 900) / 2200)); float4 n3 = lerp(TNoise.Sample(SW, p.xz / 19 + .11), TNoise.Sample(SW, float2(p.x * .6 - p.z * .8, p.z * .6 + p.x * .8) / 157), saturate((d - 1500) / 2500));
    // photographed limestone on the cliffs, each side textured from where it faces; three sizes together, so no repetition is seen
    float3 bw = pow(abs(N), 4); bw /= bw.x + bw.y + bw.z; float side = abs(N.x) > abs(N.z) ? 1 : 0; float2 ry = lerp(float2(p.x, -p.y), float2(p.z, -p.y), side) + (n2.rb - .5) * 3;
    float3 rn = 0; float pick = smoothstep(.40, .60, n2.g * .6 + n1.b * .4); float3 rc = lerp(Mat3(ry / 13, 6, rn, 1 - pick), Mat3(ry / 21, 7, rn, pick), pick);
    float3 big = TAlb.Sample(SW, float3(ry / 118 + .2, 7)).rgb, huge = TAlb.Sample(SW, float3(ry / 410 + .6, 6)).rgb; float3 bn = TNrm.Sample(SW, float3(ry / 118 + .2, 7)).xyz * 2 - 1, hn = TNrm.Sample(SW, float3(ry / 410 + .6, 7)).xyz * 2 - 1;
    rc *= lerp(1, saturate(dot(big, .333) / .30) * .9 + .25, .75) * lerp(1, dot(huge, .333) / .34, .55); rn.xy += bn.xy * 1.3 + hn.xy * 1.1 * saturate(d / 1200);
    rc *= lerp(1, .66, saturate(flow * 1.5 - .3)) * lerp(float3(.90, .87, .82), float3(1.04, 1.03, 1.02), n1.r);   // water marks in the gullies, warmer and greyer zones
    // the karst: slabs of stone with grass between them, then earth and dry grass where it is flat
    float3 sn = 0; float3 slab = Mat3(p.xz / 27 + n3.rg * .02, 8, sn, 1); slab = lerp(slab, slab * float3(1.35, 1.38, 1.6), smoothstep(.10, .22, slab.r)); float3 gn = 0; float3 grass = Mat3(p.xz / 6.5, 10, gn, .7) * lerp(float3(.50, .56, .42), float3(.98, .86, .66), n1.b * .5 + n2.b * .5); float3 scree = Mat3(p.xz / 7.5, 9, gn, .4); float3 soil = Mat3(p.xz / 5, 11, gn, .3);
    float3 flat_ = lerp(grass, scree * .85, smoothstep(.46, .64, n2.a * .5 + n3.b * .5)); float kslab = smoothstep(.035, .12, steep + (n2.r - .5) * .12); float3 gc = lerp(flat_, slab, kslab); gc = lerp(gc, scree, smoothstep(.55, .8, flow) * smoothstep(.10, .2, steep) * .7);
    float rock = smoothstep(.16, .33, steep + (n2.g - .5) * .20 + (n3.r - .5) * .10 + (n1.r - .5) * .12 + saturate((p.y - 750) / 1400) * .14); float3 alb = lerp(gc, rc, rock);
    float3 tx = side > .5 ? float3(0, 0, 1) : float3(1, 0, 0); float3 det = (1 - rock) * float3(lerp(gn.x, sn.x, kslab), 0, lerp(gn.y, sn.y, kslab)) * .55 * saturate(1.15 - d / 2200) + rock * (tx * rn.x - float3(0, 1, 0) * rn.y) * .50; N = normalize(N + det);
    // villages: trodden earth, gravel and gardens instead of meadow
    float3 yard = lerp(lerp(soil * 1.5, scree, .5), grass * .8, smoothstep(.42, .62, n3.r * .6 + n2.r * .4)); alb = lerp(alb, yard, saturate(town * 1.6) * (1 - rock) * .9);
    // the woods: near they are pictures of real trees over dark ground, further away the shader draws their crowns
    float dens = tn.a; float far = smoothstep(Splits.w * .70, Splits.w, d); float cover = saturate((dens - (1 - n3.a) * .42 - (1 - n2.b) * .25) * 3.2);
    float crown = TNoise.Sample(SW, p.xz / 58).b; float crown2 = TNoise.Sample(SW, p.xz / 31 + .5).b; float blend = saturate((d - 2600) / 3500); crown = lerp(crown, n1.b * .5 + n2.b * .5, blend); crown2 = lerp(crown2, n2.g * .5 + n1.r * .5, blend);
    float3 leaf = lerp(float3(.036, .045, .018), float3(.086, .092, .038), saturate(n2.r * 1.4 - .3 + (crown - .5))) * (.45 + 1.0 * crown2);
    alb = lerp(alb, lerp(soil * float3(.50, .52, .40), leaf, max(far, .45)), cover * lerp(.82, .95, far)); N = normalize(N + far * cover * float3((n3.r - .5) * .9, .1, (n3.g - .5) * .9) * (1 - blend * .8)); N = normalize(lerp(N, G, cover * (1 - far) * .6));
    // the waterline: dark and wet, a pale band above
    float wet = smoothstep(.9, .1, p.y + (n3.r - .5) * .5); alb = lerp(alb, scree * .40, wet * .8); alb = lerp(alb, scree * 1.05, smoothstep(2.6, 1.1, p.y) * (1 - wet) * .75);
    float ao = tn.z * lerp(1, .74 + .5 * crown2, far * cover) * lerp(1, .62, cover * (1 - far)); float sun = TLand.SampleLevel(SC, uv, 0).x * CloudShade(p.xz) * ShadowNear(p, G) * Sun.w; float nl = saturate(dot(N, Sun.xyz)) * saturate(dot(G, Sun.xyz) * 6);
    return float4(Air(alb * (SunCol.rgb * sun * nl + Ambient(N, ao)), p), 1);
}

// ---------------------------------------------------------------- trees, houses, boats
struct VIn { float3 p : POSITION; float3 n : NORMAL; float2 uv : TEXCOORD; float mat : MAT; float ao : AO; float4 a : INSTA; float4 b : INSTB; };  // a: xyz, scale; b: rotation, tint, kind, spare
struct VObj { float4 p : SV_Position; float3 w : W; float3 n : N; float2 uv : UV; nointerpolation float mat : MAT; float ao : AO; nointerpolation float2 tint : TINT; nointerpolation float base : BASE; float clip : SV_ClipDistance0; };
float3 RotY(float3 v, float a) { float s, c; sincos(a, s, c); return float3(v.x * c + v.z * s, v.y, -v.x * s + v.z * c); }
float3 Place(VIn i)
{
    float3 q = RotY(i.p * i.a.w, i.b.x);
    if (i.b.z > 1.5 && i.b.z < 2.5) { float t = Cam.w; q.y += sin(t * 1.3 + i.a.x) * .07 + .05; q.xy += q.yx * float2(1, -1) * sin(t * .9 + i.a.z) * .022; }
    return q + i.a.xyz;
}
VObj ObjVS(VIn i)
{
    VObj o; o.w = Place(i); o.p = mul(float4(o.w.x, o.w.y * Mode.x, o.w.z, 1), VP); o.n = RotY(i.n, i.b.x); o.uv = i.uv; o.mat = i.mat; o.ao = i.ao; o.tint = i.b.yz; o.base = i.a.y; o.clip = Mode.x < 0 ? o.w.y + .1 : 1; return o;
}
float3 Shutter(float t) { return t < .45 ? float3(.055, .13, .075) : t < .62 ? float3(.16, .085, .045) : t < .78 ? float3(.10, .16, .17) : float3(.42, .40, .34); }
struct Mat { float3 alb; float3 n; float gloss; float glass; float leaf; float a; };
Mat Material(VObj i, bool front)
{
    Mat m; int k = (int)(i.mat + .5); m.a = 1; m.leaf = 0; m.glass = 0; m.gloss = 0; m.n = normalize(i.n); float t = i.tint.x;
    if (k == 20) { m.alb = float3(.012, .015, .018); m.glass = 1; return m; }
    if (k == 21) { float v = TNoise.Sample(SW, i.uv * .7).r; m.alb = lerp(float3(.13, .20, .22), float3(.25, .31, .31), v); m.gloss = .25; return m; }
    if (k == 22) { if ((i.tint.y > .5 && i.tint.y < 1.5) || i.tint.y > 2.5) { m.alb = float3(.30, .29, .26); return m; } m.alb = t < .6 ? float3(.72, .72, .70) : t < .8 ? float3(.10, .20, .36) : float3(.45, .10, .07); m.gloss = .4; return m; }
    if (k == 23) { float st = step(.5, frac(i.uv.x * 1.25)); float3 c1 = t < .35 ? float3(.42, .10, .07) : t < .6 ? float3(.10, .19, .30) : t < .8 ? float3(.16, .27, .15) : float3(.60, .42, .16); m.alb = lerp(c1, float3(.66, .63, .55), st) * (.8 + .3 * TNoise.Sample(SW, i.uv * .4).r); return m; }
    if (k == 10) { m.alb = lerp(float3(.05, .09, .03), t < .5 ? float3(.42, .05, .08) : float3(.45, .16, .22), step(.60, TNoise.Sample(SW, i.uv * .9 + t).b)); return m; }
    float house = i.tint.y > .5 && i.tint.y < 1.5 ? 1 : 0; int layer = k; float sc = k == 0 ? 1.75 : k == 1 ? 1.4 : 1; if (k == 3 && frac(t * 13) > .72) layer = 4; if (k == 2 && house > .5 && frac(t * 17) > .80) layer = 13;
    float2 uv = i.uv * sc + (house > .5 && k != 5 ? float2(frac(t * 7.3), frac(t * 3.1)) : 0); float3 nt = TNrm.Sample(SW, float3(uv, layer)).xyz; float2 q = nt.xy * 2 - 1; m.alb = TAlb.Sample(SW, float3(uv, layer)).rgb;
    float3 up = abs(m.n.y) < .98 ? float3(0, 1, 0) : float3(0, 0, 1); float3 u = normalize(cross(up, m.n)); float3 v = cross(m.n, u); m.n = normalize(m.n + (u * q.x - v * q.y) * .9); m.alb *= .35 + .65 * nt.z;
    float3 wn = TNoise.Sample(SW, float2(i.w.x + i.w.z, i.w.y) / 23 + t).rgb;
    if (k == 0) { float g = dot(m.alb, float3(.35, .5, .15)); m.alb = lerp(m.alb, g, .45); m.alb = lerp(m.alb, float3(.37, .32, .25), .34) * lerp(float3(.98, .98, .97), float3(1.28, 1.19, 1.05), frac(t * 7)); }
    if (k == 2) { float s = frac(t * 5); m.alb *= 1.5 * (s < .55 ? float3(1.05, 1.0, .92) : s < .75 ? float3(1.10, .88, .62) : s < .88 ? float3(1.05, .78, .64) : float3(.92, .95, .96)); }
    if (k == 3 || k == 4) m.alb = lerp(m.alb, dot(m.alb, .333), .22) * float3(.90, .88, .90); if (k == 3) m.alb *= lerp(float3(.70, .74, .78), float3(1.12, 1.02, .96), frac(t * 11)) * lerp(.72, 1.15, wn.r);
    if (k == 5) m.alb *= Shutter(frac(t * 3)) * 1.5; if (k == 12) m.alb *= 1.45;
    if (k <= 2) { m.alb *= lerp(.80, 1.10, wn.r); float g = saturate(1 - (i.w.y - i.base) / 1.6); m.alb *= lerp(1, .72, g * house * (.5 + wn.b)); }   // rain marks, damp at the foot of the wall
    if (i.w.y < 1.1 && i.tint.y > 1.5 && k != 5 || i.w.y < 1.1 && k == 0 && house < .5) { float wl = smoothstep(.95, .25, i.w.y + (wn.g - .5) * .5); m.alb = lerp(m.alb, m.alb * float3(.36, .42, .30), wl); m.gloss = max(m.gloss, wl * .3); }   // the sea leaves a dark, green line on the stones
    return m;
}
float3 Lit(VObj i, Mat m, bool front)
{
    float3 V = normalize(Cam.xyz - i.w); float3 N = m.n; float sh = SunAt(i.w, m.leaf > .5 ? Sun.xyz * .4 : N) * Sun.w; float nl = dot(N, Sun.xyz); float3 c;
    if (m.leaf > .5)
    {
        float w = saturate(nl * .62 + .38); w *= w; float back = pow(saturate(dot(-V, Sun.xyz) * .5 + .5), 3);
        c = m.alb * (SunCol.rgb * sh * (w * .95 + back * .55 * float3(1.0, 1.15, .45)) * lerp(.45, 1, i.ao) + Ambient(N, i.ao * i.ao) * 1.05);
    }
    else
    {
        float ground = saturate(.62 + .38 * saturate((i.w.y - i.tint.y * 0 - 0) * .2)); c = m.alb * (SunCol.rgb * sh * saturate(nl) + Ambient(N, i.ao * ground));
        if (m.glass > .5)
        {
            float3 R = reflect(-V, N); float f = .05 + .95 * pow(1 - saturate(dot(N, V)), 5); c += SkyCol(normalize(float3(R.x, abs(R.y) * .6 + .08, R.z))) * f * 1.6;
            float lit = step(.52, frac(i.tint.x * 91.7 + floor(i.w.y / 2.9) * .37 + floor((i.w.x + i.w.z) / 2.6) * .61)); c += lit * Extra.z * float3(1.0, .55, .20) * .55;
        }
        if (m.gloss > 0) { float3 H = normalize(V + Sun.xyz); c += SunCol.rgb * sh * pow(saturate(dot(N, H)), 60) * m.gloss * .5; }
    }
    return c;
}
float4 ObjPS(VObj i, bool front : SV_IsFrontFace) : SV_Target
{
    Mat m = Material(i, front); float a = m.a;
    return float4(Air(Lit(i, m, front), i.w), a);
}
struct VSh { float4 p : SV_Position; };
VSh ShadowVS(VIn i) { VSh o; o.p = mul(float4(Place(i), 1), VP); return o; }

// ---------------------------------------------------------------- pictures of trees for the distance: 8 directions x 8 kinds
// the far land is drawn with fewer points, so its ridges are a little lower than the real ones: far trees stand on the land as it is drawn
float Coarse(float2 xz, float s) { float2 q = (xz + SIZE * .5) / s; float2 i = floor(q), f = q - i; float2 o = i * s - SIZE * .5; return lerp(lerp(Height(o), Height(o + float2(s, 0)), f.x), lerp(Height(o + float2(0, s)), Height(o + s), f.x), f.y); }
float Drawn(float2 xz) { float d = distance(xz, Cam.xz) / Horizon.x; float l = max(0, ceil(log2(max(d, 1e-3)))); float s = 12 * exp2(l); return lerp(Coarse(xz, s), Coarse(xz, s * 2), saturate((d / exp2(l) - .72) / .26)); }
struct VImp { float4 p : SV_Position; float3 w : W; float2 uv : UV; nointerpolation float4 f : F; nointerpolation float2 t : T; nointerpolation float s : S; float clip : SV_ClipDistance0; };
VImp ImpVS(uint id : SV_VertexID, float4 a : INSTA, float4 b : INSTB)
{
    static const float2 Q[6] = { float2(-1, 0), float2(1, 0), float2(1, 1), float2(-1, 0), float2(1, 1), float2(-1, 1) };
    float2 q = Q[id]; int k = (int)(b.w + .5); float3 to = Cam.xyz - a.xyz; to.y = 0; to = normalize(to); float3 side = float3(to.z, 0, -to.x);
    // the picture is a square: half its side is b.z (for scale 1), the tree stands on its lower edge
    float size = b.z * a.w; if (b.x < 50) a.y += Drawn(a.xz) - Height(a.xz); else b.x -= 100; float3 w = a.xyz + side * q.x * size + float3(0, 1, 0) * (q.y * size * 2) + to * size * .30; float sway = sin(Cam.w * 1.1 + a.x * .11 + a.z * .07) * .6 + sin(Cam.w * 2.7 + a.x * .4) * .25; w += side * sway * q.y * q.y * .012 * size;
    VImp o; o.w = w; o.p = mul(float4(w.x, w.y * Mode.x, w.z, 1), VP); float ang = atan2(to.x, to.z) - b.x; float fr = frac(ang / (2 * PI) + 1) * 8; float i0 = floor(fr);
    o.uv = float2(q.x * .5 + .5, 1 - q.y); o.f = float4(i0, fmod(i0 + 1, 8), fr - i0, k); o.t = float2(b.y, atan2(to.x, to.z)); o.s = size; o.clip = Mode.x < 0 ? w.y + .1 : 1; return o;
}
float4 ImpPS(VImp i) : SV_Target
{
    float2 q = float2(clamp(i.uv.x, .006, .994) / 8, clamp(i.uv.y, .004, .996)); float3 u0 = float3(q.x + i.f.x / 8, q.y, i.f.w), u1 = float3(q.x + i.f.y / 8, q.y, i.f.w); float k = smoothstep(.25, .75, i.f.z);
    float4 a = lerp(TImpA.Sample(SL, u0), TImpA.Sample(SL, u1), k), n = lerp(TImpN.Sample(SL, u0), TImpN.Sample(SL, u1), k); float2 px = i.uv * float2(512, 512); float mip = max(0, .5 * log2(max(dot(ddx(px), ddx(px)), dot(ddy(px), ddy(px))))); float al = saturate(a.a * (1 + mip * .22)); clip(al - .10);
    float3 alb = a.rgb * a.rgb; float ao = n.a; float3 N = normalize(RotY(normalize(n.xyz * 2 - 1 + 1e-4), i.t.y)); float3 V = normalize(Cam.xyz - i.w);
    alb *= lerp(.52, .98, i.t.x); alb = lerp(dot(alb, float3(.3, .6, .1)), alb, .80) * float3(1.0, .90, .92); if (i.f.w > 2.5 && i.f.w < 3.5 || i.f.w > 9.5 && i.f.w < 10.5) alb *= float3(.52, .48, .62); alb = lerp(alb, dot(alb, .333) * float3(1.30, 1.06, .60), saturate(i.t.x - .80) * 1.6);
    float sh = SunAt(i.w + Sun.xyz * i.s * .55, Sun.xyz) * Sun.w; float w = saturate(dot(N, Sun.xyz) * .70 + .30); float back = pow(saturate(dot(-V, Sun.xyz) * .5 + .5), 3);
    float3 c = alb * (SunCol.rgb * sh * (w * 1.05 + back * .42 * float3(1, 1.08, .45)) * smoothstep(.05, .75, ao) + Ambient(N, ao * .92) * 1.05);
    return float4(Air(c, i.w), saturate((al - .40) / max(fwidth(al), .05) + .5));
}
struct VIs { float4 p : SV_Position; float2 uv : UV; nointerpolation float2 f : F; };
VIs ImpShVS(uint id : SV_VertexID, float4 a : INSTA, float4 b : INSTB)   // the same picture turned to the sun throws the shadow
{
    static const float2 Q[6] = { float2(-1, 0), float2(1, 0), float2(1, 1), float2(-1, 0), float2(1, 1), float2(-1, 1) }; float2 q = Q[id]; float3 to = normalize(float3(Sun.x, 0, Sun.z) + 1e-4); float3 side = float3(to.z, 0, -to.x); if (b.x > 50) b.x -= 100; float size = b.z * a.w; float3 w = a.xyz + side * q.x * size + float3(0, 1, 0) * q.y * size * 2;
    VIs o; o.p = mul(float4(w, 1), VP); o.uv = float2(q.x * .5 + .5, 1 - q.y); o.f = float2(floor(frac((atan2(to.x, to.z) - b.x) / (2 * PI) + 1) * 8), b.w); return o;
}
void ImpShPS(VIs i) { clip(TImpA.Sample(SL, float3((clamp(i.uv.x, .006, .994) + i.f.x) / 8, i.uv.y, i.f.y)).a - .35); }

// ---------------------------------------------------------------- full-screen passes
struct VFs { float4 p : SV_Position; float2 uv : UV; };
VFs FsVS(uint id : SV_VertexID) { VFs o; o.uv = float2((id << 1) & 2, id & 2); o.p = float4(o.uv * float2(2, -2) + float2(-1, 1), 0, 1); return o; }

float2 Dens(float3 p) { float h = length(p + float3(0, 6371e3, 0)) - 6371e3; return exp(-max(h, 0) / float2(8000, 1300)); }
float2 Depth(float3 p, float3 d) { float b = dot(p + float3(0, 6371e3, 0), d); float c = dot(p + float3(0, 6371e3, 0), p + float3(0, 6371e3, 0)) - 6431e3 * 6431e3; float t = -b + sqrt(max(b * b - c, 0)); float2 s = 0; [unroll] for (int i = 0; i < 6; i++) s += Dens(p + d * t * ((i + .5) / 6)); return s * t / 6; }
float4 SkyPS(VFs i) : SV_Target   // the whole sky around, a small picture: sunlight scattered by air and haze
{
    float az = (i.uv.x - .5) * 2 * PI; float v = i.uv.y * 2 - 1; float el = sign(v) * v * v * PI * .5; float3 d = float3(sin(az) * cos(el), sin(el), -cos(az) * cos(el));
    d.y = max(d.y, -.02); float3 o = float3(0, 60, 0); float b = dot(o + float3(0, 6371e3, 0), d), c = dot(o + float3(0, 6371e3, 0), o + float3(0, 6371e3, 0)) - 6431e3 * 6431e3; float t = -b + sqrt(b * b - c); t = min(t, 260e3);
    float mu = dot(d, Sun.xyz); float pr = .0597 * (1 + mu * mu); float g = .76; float pm = .1194 * (1 - g * g) * (1 + mu * mu) / ((2 + g * g) * pow(max(1 + g * g - 2 * g * mu, 1e-3), 1.5));
    float3 sr = 0, sm = 0, ms = 0; float2 od = 0; float last = 0;
    [loop] for (int k = 0; k < 24; k++) { float f = (k + .5) / 24; f *= f; float x = t * f; float3 p = o + d * x; float2 r = Dens(p); float w = x - last; last = x; od += r * w; float2 l = Depth(p, Sun.xyz); float3 e = BR * (od.x + l.x) + BM * 1.1 * (od.y + l.y); float3 a = exp(-e); sr += a * r.x * w; sm += a * r.y * w; ms += exp(-(BR * od.x + BM * od.y)) * (r.x * BR + r.y * BM * .5) * w * exp(-BR * l.x * .32); }
    float3 L = 20 * (sr * BR * pr + sm * BM * .8 * pm) + ms * .42 * saturate(Sun.y * 4 + .25);
    return float4(L * float3(1, 1, 1), 1);
}
float Vol(float3 u) { return TVol.SampleLevel(SR, u, 0); }
float CloudDens(float3 p, bool fine)
{
    float h = (p.y - 1450) / 1100; if (h < 0 || h > 1) return 0; float2 w = p.xz + Cam.w * float2(5, 2) + h * h * float2(260, 90);
    float cov = TNoise.SampleLevel(SR, w / 7000, 4.5).r + (TNoise.SampleLevel(SR, w / 7000 * 2.3, 5).b - .5) * .55; cov = saturate((cov - .50) * 3.4);
    float n = Vol(float3(w.x, p.y * 1.1, w.y) / 2300), n2 = Vol(float3(w.y, p.y * 1.2, w.x) / 940); float bil = n * .60 + n2 * .40;   // heaps: big ones, smaller ones on them
    float top = cov * (.40 + 1.05 * bil); float d = saturate(h * 9) * saturate((top - h) * 3.2) * saturate((bil + cov * .55 - .62) * 3.4);
    if (fine && d > 0) { float e = Vol(float3(w.x, p.y * 1.3, w.y) / 430) * .50 + Vol(float3(w.y, p.y * 1.2, w.x) / 170) * .32 + Vol(float3(w.x, p.y, w.y) / 71) * .18; d = saturate(d * 1.25 - smoothstep(.85, .20, e) * .80 * (1 - d * .55)); } return d * .020;
}
float4 CloudPS(VFs i) : SV_Target   // clouds around the camera, drawn a slice at a time; they drift slowly
{
    float az = (i.uv.x - .5) * 2 * PI; float el = i.uv.y * i.uv.y * PI * .5; float3 d = float3(sin(az) * cos(el), sin(el), -cos(az) * cos(el)); if (d.y < .018) return float4(0, 0, 0, 1);
    float a = 1450 / d.y, b = min(2550 / d.y, a + 9500); if (a > 60000) return float4(0, 0, 0, 1); const int N = 110; float st = (b - a) / N; float3 p0 = float3(0, 0, 0); float T = 1; float3 C = 0;
    float mu = dot(d, Sun.xyz); float ph = lerp(.0796 * (1 - .36) / pow(1.36 - 1.2 * mu, 1.5) * 1.0, .0796 * .75 / pow(max(1.25 + 1.0 * mu, .02), 1.5), .35) * 1.9 + .035; float avg = 0, wt = 0;
    [loop] for (int k = 0; k < N; k++)
    {
        float t = a + (k + .5) * st; float3 p = p0 + d * t; float s = CloudDens(p, true); if (s <= 0) continue; float od = 0; [unroll] for (int q = 1; q <= 5; q++) od += CloudDens(p + Sun.xyz * q * q * 22, false) * (q * 2 - 1) * 22; float h = saturate((p.y - 1450) / 1100);
        float li = exp(-od) * .72 + exp(-od * .22) * .26; float pw = 1 - exp(-s * 240); float3 S = SunCol.rgb * Sun.w * li * lerp(.55, 1, pw) * ph * 11 + SkyAmb.rgb * lerp(.42, 1.05, h) * .85; float e = exp(-s * st); C += T * (1 - e) * S; avg += T * (1 - e) * t; wt += T * (1 - e); T *= e; if (T < .01) break;
    }
    // thin ice clouds high above
    { float2 q = d.xz * 7600 / max(d.y, .05) + Cam.w * float2(9, 3); float2 r = float2(q.x * .8 + q.y * .6, q.y * .8 - q.x * .6) / float2(5200, 17000); float ci = TNoise.SampleLevel(SR, r, 1).r * .55 + TNoise.SampleLevel(SR, r * 2.7 + .3, 1).g * .25 + TNoise.SampleLevel(SR, r * float2(7, 5), 1).b * .20; float al = smoothstep(.50, .80, ci) * smoothstep(.05, .35, d.y) * .42; C += T * al * (SunCol.rgb * Sun.w * (.16 + .22 * pow(saturate(mu * .5 + .5), 6)) + SkyAmb.rgb * .55); T *= 1 - al; }
    float dist = wt > 0 ? avg / wt : 0; float3 tr = exp(-(BR * 1.1 + BM * .7) * dist); float3 fog = SkyCol(normalize(float3(d.x, max(d.y, .03), d.z))); C = C * tr + fog * (1 - tr) * (1 - T); return float4(C, T);
}
float4 BackPS(VFs i) : SV_Target   // sky behind everything
{
    float4 q = mul(float4(i.uv * float2(2, -2) + float2(-1, 1), 1, 1), InvVP); float3 d = normalize(q.xyz / q.w - Cam.xyz); d.y *= Mode.x; float3 c = SkyCol(float3(d.x, max(d.y, .0), d.z));
    float mu = dot(d, Sun.xyz); c += SunCol.rgb * Sun.w * (smoothstep(.99993, .99997, mu) * 24 + pow(saturate(mu), 900) * .35);
    if (d.y > .0) { float2 uv = float2(atan2(d.x, -d.z) / (2 * PI) + .5, sqrt(asin(saturate(d.y)) / (PI * .5))); float2 cp; TCloudA.GetDimensions(cp.x, cp.y); cp = .5 / cp; float4 k = 0; [unroll] for (int q = 0; q < 4; q++) { float2 o = uv + cp * float2((q & 1) * 2 - 1, (q >> 1) * 2 - 1); k += lerp(TCloudA.SampleLevel(SL, o, 0), TCloudB.SampleLevel(SL, o, 0), Mode.w) * .25; } c = c * k.a + k.rgb; }
    return float4(c, 1);
}
float4 LandPS(VFs i) : SV_Target   // where the mountains keep the sun away, with a soft edge
{
    float2 xz = (i.uv - .5) * SIZE; float h = max(THeight.SampleLevel(SC, i.uv, 0), 0) + 6; float3 s = Sun.xyz; float hl = max(length(s.xz), .05); float2 dir = s.xz / hl; float k = max(s.y, .01) / hl; float t = 30, m = 1;
    [loop] for (int n = 0; n < 90; n++) { float2 q = xz + dir * t; if (any(abs(q) > SIZE * .5)) break; float y = h + k * t; if (y > 1850) break; float e = y - THeight.SampleLevel(SC, WorldUV(q), 0); m = min(m, e / (t * .018 + 8) + .5); if (m <= 0) break; t += max(18, e * .7); }
    return float4(saturate(m), 1, 0, 1);
}

// ---------------------------------------------------------------- water
struct VWat { float4 p : SV_Position; float3 w : W; };
VWat WaterVS(uint id : SV_VertexID) { static const float2 Q[6] = { float2(-1, -1), float2(1, -1), float2(1, 1), float2(-1, -1), float2(1, 1), float2(-1, 1) }; VWat o; o.w = float3(Q[id].x * 30000 + Cam.x, 0, Q[id].y * 30000 + Cam.z); o.p = mul(float4(o.w, 1), VP); return o; }
float4 Wave(float2 p, float size, float2x2 r) { float4 w = TWave.Sample(SW, mul(p, r) / size); w.xy = mul(r, w.xy); return w; }
float4 WaterPS(VWat i) : SV_Target
{
    float3 p = i.w; float3 V = Cam.xyz - p; float d = length(V); V /= d; float bed = -Height(p.xz); clip(bed + .4);
    // the wind does not blow the same everywhere: smooth patches and rippled ones, as on any calm bay
    float gust = TNoise.Sample(SW, p.xz / 1900 + Cam.w * float2(.0007, .0003)).r * .65 + TNoise.Sample(SW, p.xz * float2(1, 1.6) / 520 - Cam.w * float2(.0012, .0008)).r * .35; gust = smoothstep(.34, .66, gust); float shore = saturate(bed / 5 + .25);
    float amp = lerp(.34, 1.0, gust) * shore; float2x2 r1 = float2x2(.8, .6, -.6, .8), r2 = float2x2(-.35, .937, -.937, -.35), r0 = float2x2(1, 0, 0, 1);
    float4 a = Wave(p.xz, 61, r0), b = Wave(p.xz, 17.3, r1), c = Wave(p.xz, 5.1, r2); float wake = 0; float2 ws = 0; [unroll] for (int bi = 0; bi < 4; bi++) { float2 e = p.xz - Boat[bi].xy, dr = Boat[bi].zw, pr = float2(-dr.y, dr.x); float bk = -dot(e, dr) + 1.5, sd = dot(e, pr); if (bk > 0 && bk < 190) { float m = abs(sd) - bk * .30, wd = .8 + bk * .022; float g = exp(-m * m / (wd * wd)) * exp(-bk / 70) * saturate(bk / 3); float tr = exp(-sd * sd / pow(.8 + bk * .02, 2)) * exp(-bk / 45); wake += g * .55 + tr * .5; ws += pr * sign(sd) * (g * .30 * sin(m * 2.6 / wd)) + dr * tr * .05 * sin(bk * 2.2); } }
    float2 s = ws + (a.xy * .85 + b.xy * .62 + c.xy * .55 * gust) * amp;
    // what a pixel cannot show any more becomes roughness: without this the distance turns into glitter
    float var = ((a.z + a.w - dot(a.xy, a.xy)) * .72 + (b.z + b.w - dot(b.xy, b.xy)) * .38 + (c.z + c.w - dot(c.xy, c.xy)) * .30 * gust) * amp * amp; var = max(var, 0) + .00025 + .0009 * gust;
    float3 N = normalize(float3(-s.x, 1, -s.y)); float nv = saturate(dot(N, V)); float sig = sqrt(var);
    float f = .02 + .98 * pow(1 - max(nv, .02), 5 * exp(-2.69 * sig)) / (1 + 22.7 * pow(sig, 1.5));
    // the mirror picture, pulled along by the waves; long vertical smear at low angles
    float2 uv = i.p.xy * Screen.zw; float3 vd = float3(-V.x, 0, -V.z); vd /= max(length(vd), 1e-3); float2 along = float2(dot(s, vd.xz), dot(s, float2(-vd.z, vd.x))); float low = saturate(V.y * 3);
    float2 off = float2(along.y * .05, abs(along.x) * .13 + along.x * .03); float3 R = 0; float sp = min(sig * .55 + .0015, .14); float wsum = 0;
    [unroll] for (int k = -3; k <= 3; k++) { float g = exp(-k * k * .16); float2 q = uv + off + float2(along.y * .012 * k, (k + 2.6) * sp * .24); q = clamp(q, .002, .998); R += TRefl.SampleLevel(SC, q, clamp(log2(sig * 26 + 1), 0, 4)).rgb * g; wsum += g; }
    R /= wsum; if (Extra.w < .5) { float3 rr = reflect(-V, N); R = SkyCol(normalize(float3(rr.x, abs(rr.y) + .06, rr.z))); }
    // under the surface: light scattered back by the water, and the bottom where it is shallow
    float shade = TLand.SampleLevel(SC, WorldUV(p.xz), 0).x * CloudShade(p.xz) * lerp(1, ShadowNear(p + float3(0, .3, 0), float3(0, 1, 0)), .8) * Sun.w; float3 down = SunCol.rgb * shade * saturate(Sun.y) * .9 + SkyAmb.rgb;
    float path = max(bed, 0) * (1 + .7 / max(V.y + .35, .35)); float3 T = exp(-path * float3(.50, .17, .15)); float3 deep = float3(.0048, .0185, .0265); float3 sand = TAlb.Sample(SW, float3(p.xz / 9 + s * .4, 10)).rgb * float3(.75, .85, .75) + .03;
    float3 body = (deep * (1 - T) * (1 + (dot(s, -vd.xz)) * .8) * 1.15 + sand * T * .36) * down;
    // the sun on the water: many small mirrors, spread as wide as the waves really are
    float3 H = normalize(V + Sun.xyz); float hn = max(H.y, .05); float2 h2 = H.xz / hn + s; float D = exp(-dot(h2, h2) / (2 * var * 1.0 + .0012)) / (2 * PI * (var * 1.0 + .0006) * hn * hn * hn * hn); float Fs = .02 + .98 * pow(1 - saturate(dot(V, H)), 5); float3 glint = SunCol.rgb * shade * min(Fs * D / (4 * max(nv, .12)), 7);
    float edge = saturate(1 - bed / .55); float foam = edge * smoothstep(.45, .75, TNoise.Sample(SW, p.xz / 3.3 + Cam.w * .012).b + .22 * sin(Cam.w * .8 + bed * 9)) * .5; foam = saturate(foam + wake * smoothstep(.30, .62, TNoise.Sample(SW, p.xz / 4.1).b * .6 + TNoise.Sample(SW, p.xz / 1.3).b * .4) * .75);
    float3 col = body * (1 - f) + R * f + glint; col = lerp(col, down * .55, foam); return float4(Air(col, p), saturate(bed / .25 + .6));
}

// ---------------------------------------------------------------- the picture on the screen
#ifdef MS
Texture2DMS<float> TDepth : register(t0); float DepthAt(int2 q) { return TDepth.Load(clamp(q, 0, (int2)O1.xy - 1), 0); }
#else
Texture2D<float> TDepth : register(t0); float DepthAt(int2 q) { return TDepth.Load(int3(clamp(q, 0, (int2)O1.xy - 1), 0)); }
#endif
float3 PosAt(float2 uv, out float z) { float d = DepthAt((int2)(uv * O1.xy)); z = .600006 / (d + 1.00001e-5); float4 q = mul(float4(uv * float2(2, -2) + float2(-1, 1), d, 1), InvVP); return q.xyz / q.w; }
float4 AoPS(VFs i) : SV_Target   // how open every point is to its surroundings, from the depth of the picture
{
    float z, zz; float2 px = 1 / O1.xy; float3 p = PosAt(i.uv, z); if (z > 1800) return 1; float3 a = PosAt(i.uv + float2(px.x * 2, 0), zz), a2 = PosAt(i.uv - float2(px.x * 2, 0), zz), b = PosAt(i.uv + float2(0, px.y * 2), zz), b2 = PosAt(i.uv - float2(0, px.y * 2), zz);
    float3 ex = distance(a, p) < distance(a2, p) ? a - p : p - a2, ey = distance(b, p) < distance(b2, p) ? b - p : p - b2; float3 n = normalize(cross(ey, ex)); if (dot(n, p - Cam.xyz) > 0) n = -n;
    float R = lerp(2.2, 9, saturate(z / 700)); float rs = min(R * O1.y / (z * .85), O1.y * .09); if (rs < 1.5) return 1; float ph = frac(sin(dot(floor(i.p.xy) % 4, float2(12.9898, 78.233))) * 43758.5) * 6.283; float o = 0;
    [unroll] for (int k = 0; k < 14; k++) { float f = (k + .5) / 14; float an = ph + k * 2.39996; float3 v = PosAt(i.uv + float2(cos(an), sin(an)) * rs * sqrt(f) * px, zz) - p; float vv = dot(v, v); o += max(0, dot(v, n) - .0016 * z - .03 * R) / (vv + .05 * R * R) * saturate(1.6 - vv / (R * R)) * R; }
    return pow(saturate(1 - o * 1.55 / 14), 1.3);
}
Texture2D TSrc : register(t0); Texture2D TAo : register(t2); Texture2D TBloom : register(t1);
float4 DownPS(VFs i) : SV_Target { float2 t = O0.xy; float3 c = 0; c += TSrc.SampleLevel(SC, i.uv + t * float2(-1, -1), 0).rgb; c += TSrc.SampleLevel(SC, i.uv + t * float2(1, -1), 0).rgb; c += TSrc.SampleLevel(SC, i.uv + t * float2(-1, 1), 0).rgb; c += TSrc.SampleLevel(SC, i.uv + t * float2(1, 1), 0).rgb; c = min(c * .25, 30); return float4(O0.z > .5 ? max(c - .85 / max(O0.w, 1e-3), 0) : c, 1); }
float4 UpPS(VFs i) : SV_Target { float2 t = O0.xy; float3 c = TSrc.SampleLevel(SC, i.uv, 0).rgb * 4; c += (TSrc.SampleLevel(SC, i.uv + t * float2(1, 0), 0) + TSrc.SampleLevel(SC, i.uv - t * float2(1, 0), 0) + TSrc.SampleLevel(SC, i.uv + t * float2(0, 1), 0) + TSrc.SampleLevel(SC, i.uv - t * float2(0, 1), 0)).rgb * 2; c += (TSrc.SampleLevel(SC, i.uv + t, 0) + TSrc.SampleLevel(SC, i.uv - t, 0) + TSrc.SampleLevel(SC, i.uv + t * float2(1, -1), 0) + TSrc.SampleLevel(SC, i.uv + t * float2(-1, 1), 0)).rgb; return float4(c / 16, 1); }
float3 Film(float3 x) { x = max(x, 0); float3 a = x * (2.51 * x + .03), b = x * (2.43 * x + .59) + .14; return saturate(a / b); }
float4 TonePS(VFs i) : SV_Target
{
    float3 c = TSrc.SampleLevel(SC, i.uv, 0).rgb + TBloom.SampleLevel(SC, i.uv, 0).rgb * Extra.y; { float o = 0; [unroll] for (int q = 0; q < 9; q++) o += TAo.SampleLevel(SC, i.uv + float2(q % 3 - 1, q / 3 - 1) * O0.xy * 1.34, 0).r; c *= lerp(1, o / 9, .82); } c *= Extra.x; float l = dot(c, float3(.2126, .7152, .0722)); c = lerp(l, c, 1.06);
    float3 m = Film(c * .62); float2 q = i.uv - .5; m *= 1 - dot(q, q) * .22; m = m < .0031308 ? m * 12.92 : 1.055 * pow(m, 1 / 2.4) - .055; float n = frac(sin(dot(i.p.xy, float2(12.9898, 78.233))) * 43758.5453); return float4(m + (n - .5) / 255, 1);
}
struct VHud { float4 p : SV_Position; float2 uv : UV; float4 c : C; };
VHud HudVS(uint id : SV_VertexID) { static const float2 Q[6] = { float2(0, 0), float2(1, 0), float2(1, 1), float2(0, 0), float2(1, 1), float2(0, 1) }; float2 q = Q[id]; VHud o; o.p = float4((O0.xy + q * O0.zw) * Screen.zw * float2(2, -2) + float2(-1, 1), 0, 1); o.uv = lerp(O1.xy, O1.zw, q); o.c = 1; return o; }
float4 HudPS(VHud i) : SV_Target { return TSrc.SampleLevel(SC, i.uv, 0); }

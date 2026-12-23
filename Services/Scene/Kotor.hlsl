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
};
cbuffer Obj : register(b1) { float4 O0; float4 O1; };
Texture2D<float> THeight : register(t0);
Texture2DArray TAlb : register(t1); Texture2DArray TNrm : register(t2); Texture2D TNoise : register(t3);
Texture2DArray<float> TShadow : register(t4); Texture2D<float2> TLand : register(t5); Texture2D TSky : register(t6);
Texture2D TCloudA : register(t7); Texture2D TCloudB : register(t8); Texture2D TRefl : register(t9); Texture2D TWave : register(t10);
Texture2D TImpA : register(t11); Texture2D TImpN : register(t12); Texture2D TNormal : register(t13); Texture2D<float> TFlow : register(t14);
Texture3D<float> TVol : register(t15);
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
float4 TerrPS(VTerr i) : SV_Target
{
    float3 p = i.w; float d = distance(p, Cam.xyz); float2 uv = WorldUV(p.xz);
    float4 tn = TNormal.Sample(SL, uv); float3 N; N.xz = tn.xy * 2 - 1; N.y = sqrt(saturate(1 - dot(N.xz, N.xz)));
    float steep = 1 - N.y; float flow = TFlow.Sample(SL, uv);
    float4 n1 = TNoise.Sample(SW, p.xz / 610); float4 n2 = TNoise.Sample(SW, p.xz / 97 + .37); float4 n3 = TNoise.Sample(SW, p.xz / 19 + .11);
    float rock = smoothstep(.17, .40, steep + (n2.g - .5) * .30 + (n1.r - .5) * .22 + saturate((p.y - 750) / 1400) * .22);
    // the cliffs are textured from the side they face, the flat ground from above; two sizes each, so nothing repeats visibly
    float2 ry = float2(abs(N.x) > abs(N.z) ? p.z : p.x, -p.y * 1.0);
    float3 rc = TAlb.Sample(SW, float3(ry / 11, 9)).rgb * .55 + TAlb.Sample(SW, float3(ry / 47 + .3, 9)).rgb * .60;
    float3 rn = Nm(TNrm.Sample(SW, float3(ry / 11, 9)).xyz) + Nm(TNrm.Sample(SW, float3(ry / 47 + .3, 9)).xyz) * 1.3 + Nm(TNrm.Sample(SW, float3(ry / 260, 9)).xyz) * 1.2 * saturate(d / 900);
    float ridge = TNoise.Sample(SW, ry / 170 + n1.rb * .05).g * .6 + TNoise.Sample(SW, ry / 61).g * .4; rc *= lerp(.42, 1.12, smoothstep(.30, .62, ridge)); float strata = TNoise.Sample(SW, float2(p.y / 46 + n1.r * .7, ry.x / 900)).r; rc = pow(rc, 1.25) * lerp(float3(.62, .60, .56), float3(1.02, 1.0, .96), strata); rc *= lerp(1, .62, saturate(flow * 1.6 - .25)) * lerp(.74, 1.12, n2.r);
    float3 gc = TAlb.Sample(SW, float3(p.xz / 7, 10)).rgb * .5 + TAlb.Sample(SW, float3(p.xz / 38, 10)).rgb * .5; float3 gn = Nm(TNrm.Sample(SW, float3(p.xz / 7, 10)).xyz);
    gc = pow(gc, 1.15) * lerp(float3(.40, .46, .35), float3(.80, .72, .58), n1.b * .6 + n2.b * .4);
    float3 alb = lerp(gc, rc, rock);
    float3 tx = abs(N.x) > abs(N.z) ? float3(0, 0, 1) : float3(1, 0, 0);
    N = normalize(N + (1 - rock) * float3(gn.x, 0, gn.y) * .35 * saturate(1 - d / 700) + rock * (tx * rn.x - float3(0, 1, 0) * rn.y) * .34);
    // the maquis: single trees near (drawn as meshes and pictures), further away the shader draws their crowns
    float dens = tn.a; float far = smoothstep(Splits.w * .72, Splits.w, d);
    float cover = saturate((dens - (1 - n3.a) * .55 - (1 - n2.b) * .25) * 3.2);
    float crown = TNoise.Sample(SW, p.xz / 58).b; float crown2 = TNoise.Sample(SW, p.xz / 31 + .5).b; float blend = saturate((d - 2600) / 3500); crown = lerp(crown, n1.b * .5 + n2.b * .5, blend); crown2 = lerp(crown2, n2.g * .5 + n1.r * .5, blend);
    float3 leaf = lerp(float3(.026, .034, .015), float3(.058, .062, .026), saturate(n2.r * 1.4 - .3 + (crown - .5))) * (.45 + 1.0 * crown2);
    leaf = lerp(leaf, float3(.085, .080, .035), saturate((n1.a - .56) * 4) * .5);
    float3 under = alb * float3(.50, .50, .42);
    alb = lerp(alb, lerp(under, leaf, max(far, .35)), cover * lerp(.8, .96, far));
    float2 cg = float2(ddx(crown), ddy(crown)); N = normalize(N + far * cover * float3((n3.r - .5) * .9, .1, (n3.g - .5) * .9) * (1 - blend * .8));
    // the waterline: dark and wet, a pale band above
    float wet = smoothstep(.9, .1, p.y + (n3.r - .5) * .5); alb = lerp(alb, rc * .34, wet * .8); alb = lerp(alb, rc * .85, smoothstep(2.4, 1.1, p.y) * (1 - wet) * .7);
    float ao = tn.z * lerp(1, .74 + .5 * crown2, far * cover);
    float sun = TLand.SampleLevel(SC, uv, 0).x * CloudShade(p.xz) * ShadowNear(p, N) * Sun.w;
    float nl = saturate(dot(N, Sun.xyz));
    float3 c = alb * (SunCol.rgb * sun * nl + Ambient(N, ao));
    return float4(Air(c, p), 1);
}

// ---------------------------------------------------------------- trees, houses, boats
struct VIn { float3 p : POSITION; float3 n : NORMAL; float2 uv : TEXCOORD; float mat : MAT; float ao : AO; float4 a : INSTA; float4 b : INSTB; };  // a: xyz, scale; b: rotation, tint, kind, spare
struct VObj { float4 p : SV_Position; float3 w : W; float3 n : N; float2 uv : UV; nointerpolation float mat : MAT; float ao : AO; nointerpolation float2 tint : TINT; float clip : SV_ClipDistance0; };
float3 RotY(float3 v, float a) { float s, c; sincos(a, s, c); return float3(v.x * c + v.z * s, v.y, -v.x * s + v.z * c); }
float3 Place(VIn i)
{
    float3 q = RotY(i.p * i.a.w, i.b.x);
    if (i.b.z < 1) { float t = Cam.w; float s = sin(t * 1.1 + i.a.x * .11 + i.a.z * .07) * .6 + sin(t * 2.7 + i.a.x * .4) * .25; q.xz += float2(.8, .5) * s * .0016 * q.y * q.y / max(i.a.w, .4) * (i.mat > 1.5 ? 1.2 : 1); }
    else if (i.b.z > 1.5) { float t = Cam.w; q.y += sin(t * 1.3 + i.a.x) * .07 + .05; q.xy += q.yx * float2(1, -1) * sin(t * .9 + i.a.z) * .022; }
    return q + i.a.xyz;
}
VObj ObjVS(VIn i)
{
    VObj o; o.w = Place(i); o.p = mul(float4(o.w.x, o.w.y * Mode.x, o.w.z, 1), VP); o.n = RotY(i.n, i.b.x); o.uv = i.uv; o.mat = i.mat; o.ao = i.ao; o.tint = i.b.yz; o.clip = Mode.x < 0 ? o.w.y + .1 : 1; return o;
}
float3 Shutter(float t) { return t < .45 ? float3(.055, .13, .075) : t < .62 ? float3(.16, .085, .045) : t < .78 ? float3(.10, .16, .17) : float3(.42, .40, .34); }
struct Mat { float3 alb; float3 n; float gloss; float glass; float leaf; float a; };
Mat Material(VObj i, bool front)
{
    Mat m; int k = (int)(i.mat + .5); m.a = 1; m.leaf = 0; m.glass = 0; m.gloss = 0; m.n = normalize(i.n); float t = i.tint.x;
    if (k == 11) { m.alb = float3(.012, .015, .018); m.glass = 1; return m; }
    if (k == 12) { float v = TNoise.Sample(SW, i.uv * .7).r; m.alb = lerp(float3(.15, .23, .25), float3(.27, .33, .33), v); m.gloss = .25; return m; }
    if (k == 13) { if (i.tint.y > .5 && i.tint.y < 1.5) { m.alb = float3(.34, .33, .30); return m; } m.alb = t < .6 ? float3(.72, .72, .70) : t < .8 ? float3(.10, .20, .36) : float3(.45, .10, .07); m.gloss = .4; return m; }
    float4 c = TAlb.Sample(SW, float3(i.uv, k)); m.alb = c.rgb;
    if (k >= 2 && k <= 4)
    {
        float2 px = i.uv * 512; float mip = max(0, .5 * log2(max(dot(ddx(px), ddx(px)), dot(ddy(px), ddy(px))))); m.a = saturate(c.a * (1 + mip * .28)); m.leaf = 1;
        float3 mute = k == 3 && i.tint.y < .5 ? float3(.60, .56, .58) : float3(.52, .50, .44); m.alb *= mute * lerp(.72, 1.2, t);
        m.alb = lerp(m.alb, dot(m.alb, .333) * float3(1.25, 1.05, .62), saturate(t - .72) * 1.3);
        return m;
    }
    float3 nt = TNrm.Sample(SW, float3(i.uv, k)).xyz; float2 q = nt.xy * 2 - 1;
    if (k >= 5)
    {
        float3 up = abs(m.n.y) < .98 ? float3(0, 1, 0) : float3(0, 0, 1); float3 u = normalize(cross(up, m.n)); float3 v = cross(m.n, u); m.n = normalize(m.n + (u * q.x - v * q.y) * .85); m.alb *= .55 + .45 * nt.z;
        if (k == 5) m.alb *= lerp(float3(.86, .84, .80), float3(1.10, 1.05, .95), frac(t * 7));
        if (k == 6) { float s = frac(t * 5); m.alb *= s < .55 ? float3(1, .97, .9) : s < .75 ? float3(1.05, .86, .62) : s < .88 ? float3(1.0, .74, .60) : float3(.88, .92, .95); }
        if (k == 7) m.alb *= lerp(.72, 1.12, frac(t * 11));
        if (k == 8) m.alb *= Shutter(frac(t * 3)) * 1.5;
    }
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
    if (m.leaf > .5) { a = saturate((a - .42) / max(fwidth(a), 1e-4) + .5); clip(a - .08); }
    return float4(Air(Lit(i, m, front), i.w), a);
}
struct VSh { float4 p : SV_Position; float2 uv : UV; nointerpolation float mat : MAT; };
VSh ShadowVS(VIn i) { VSh o; o.p = mul(float4(Place(i), 1), VP); o.uv = i.uv; o.mat = i.mat; return o; }
void ShadowPS(VSh i) { int k = (int)(i.mat + .5); if (k >= 2 && k <= 4) clip(TAlb.Sample(SW, float3(i.uv, k)).a - .4); }

// ---------------------------------------------------------------- pictures of trees for the distance: 8 directions x 8 kinds
struct POut { float4 a : SV_Target0; float4 n : SV_Target1; };
VObj BakeVS(VIn i) { VObj o; o.w = RotY(i.p, O0.x); o.n = RotY(i.n, O0.x); o.p = float4(o.w.x / O0.y, (o.w.y - O0.z) / O0.w * 2 - 1, .5 - o.w.z / O0.y * .45, 1); o.uv = i.uv; o.mat = i.mat; o.ao = i.ao; o.tint = float2(.5, 0); o.clip = 1; return o; }
POut BakePS(VObj i, bool f : SV_IsFrontFace) { Mat m = Material(i, f); clip(m.a - .4); POut o; float3 n = normalize(i.n); o.a = float4(sqrt(m.alb), 1); o.n = float4(n * .5 + .5, i.ao); return o; }
// the far land is drawn with fewer points, so its ridges are a little lower than the real ones: far trees stand on the land as it is drawn
float Coarse(float2 xz, float s) { float2 q = (xz + SIZE * .5) / s; float2 i = floor(q), f = q - i; float2 o = i * s - SIZE * .5; return lerp(lerp(Height(o), Height(o + float2(s, 0)), f.x), lerp(Height(o + float2(0, s)), Height(o + s), f.x), f.y); }
float Drawn(float2 xz) { float d = distance(xz, Cam.xz) / Horizon.x; float l = max(0, ceil(log2(max(d, 1e-3)))); float s = 12 * exp2(l); return lerp(Coarse(xz, s), Coarse(xz, s * 2), saturate((d / exp2(l) - .72) / .26)); }
struct VImp { float4 p : SV_Position; float3 w : W; float2 uv : UV; nointerpolation float4 f : F; nointerpolation float2 t : T; float clip : SV_ClipDistance0; };
VImp ImpVS(uint id : SV_VertexID, float4 a : INSTA, float4 b : INSTB)
{
    static const float2 Q[6] = { float2(-1, 0), float2(1, 0), float2(1, 1), float2(-1, 0), float2(1, 1), float2(-1, 1) };
    float2 q = Q[id]; int k = (int)(b.w + .5); float3 to = Cam.xyz - a.xyz; to.y = 0; to = normalize(to); float3 side = float3(to.z, 0, -to.x);
    // the picture is a square: half its side is b.z (for scale 1), the tree stands on its lower edge
    float size = b.z * a.w; a.y += Drawn(a.xz) - Height(a.xz); float3 w = a.xyz + side * q.x * size + float3(0, 1, 0) * (q.y * size * 2) + to * size * .35;
    VImp o; o.w = w; o.p = mul(float4(w.x, w.y * Mode.x, w.z, 1), VP); float ang = atan2(to.x, to.z) - b.x; float fr = frac(ang / (2 * PI) + 1) * 8; float i0 = floor(fr);
    o.uv = float2(q.x * .5 + .5, 1 - q.y); o.f = float4(i0, fmod(i0 + 1, 8), fr - i0, k); o.t = float2(b.y, atan2(to.x, to.z)); o.clip = Mode.x < 0 ? w.y + .1 : 1; return o;
}
float4 ImpPS(VImp i) : SV_Target
{
    float2 q = clamp(i.uv, .012, .988) / 8; float2 u0 = q + float2(i.f.x, i.f.w) / 8, u1 = q + float2(i.f.y, i.f.w) / 8;
    float4 a = lerp(TImpA.Sample(SL, u0), TImpA.Sample(SL, u1), i.f.z), n = lerp(TImpN.Sample(SL, u0), TImpN.Sample(SL, u1), i.f.z);
    float al = a.a; float cut = .36; clip(al - .12); float3 alb = a.rgb / max(al, .05); alb *= alb; float ao = n.a / max(al, .05); float3 N = n.xyz / max(al, .05) * 2 - 1; N = normalize(RotY(normalize(N + 1e-4), i.t.y));
    alb *= lerp(.72, 1.25, i.t.x); alb = lerp(alb, dot(alb, .333) * float3(1.25, 1.05, .62), saturate(i.t.x - .72) * 1.3);
    float3 V = normalize(Cam.xyz - i.w); float sh = SunAt(i.w, Sun.xyz) * Sun.w; float w = saturate(dot(N, Sun.xyz) * .62 + .38); w *= w; float back = pow(saturate(dot(-V, Sun.xyz) * .5 + .5), 3);
    float3 c = alb * (SunCol.rgb * sh * (w * .95 + back * .5 * float3(1, 1.15, .45)) * lerp(.45, 1, ao) + Ambient(N, ao * ao) * 1.05);
    return float4(Air(c, i.w), saturate((al - cut) / max(fwidth(al), .06) + .5));
}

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
    float h = (p.y - 1450) / 850; if (h < 0 || h > 1) return 0; float2 w = p.xz + Cam.w * float2(5, 2);
    float cov = TNoise.SampleLevel(SR, w / 7000, 4.5).r + (TNoise.SampleLevel(SR, w / 7000 * 2.3, 5).b - .5) * .55; cov = saturate((cov - .515) * 4.4);
    float shape = saturate(h * 7) * saturate((cov * 1.15 - h) * 2.6); float n = Vol(float3(w.x, p.y * 1.15, w.y) / 2300);
    float d = saturate(shape * 1.25 - smoothstep(.22, .74, 1 - n) * .95); if (fine && d > 0) { float e = Vol(float3(w.x, p.y * 1.3, w.y) / 1130) * .62 + Vol(float3(w.y, p.y * 1.2, w.x) / 370) * .38; d = saturate(d - smoothstep(.25, .85, e) * .62 * (1 - d * .7)); } return d * .020;
}
float4 CloudPS(VFs i) : SV_Target   // clouds around the camera, drawn a slice at a time; they drift slowly
{
    float az = (i.uv.x - .5) * 2 * PI; float el = i.uv.y * i.uv.y * PI * .5; float3 d = float3(sin(az) * cos(el), sin(el), -cos(az) * cos(el)); if (d.y < .018) return float4(0, 0, 0, 1);
    float a = 1450 / d.y, b = min(2300 / d.y, a + 9000); if (a > 60000) return float4(0, 0, 0, 1); const int N = 110; float st = (b - a) / N; float3 p0 = float3(0, 0, 0); float T = 1; float3 C = 0;
    float mu = dot(d, Sun.xyz); float ph = lerp(.0796 * (1 - .36) / pow(1.36 - 1.2 * mu, 1.5) * 1.0, .0796 * .75 / pow(max(1.25 + 1.0 * mu, .02), 1.5), .35) * 1.9 + .035; float avg = 0, wt = 0;
    [loop] for (int k = 0; k < N; k++)
    {
        float t = a + (k + .5) * st; float3 p = p0 + d * t; float s = CloudDens(p, true); if (s <= 0) continue; float od = 0; [unroll] for (int q = 1; q <= 5; q++) od += CloudDens(p + Sun.xyz * q * q * 22, false) * (q * 2 - 1) * 22; float h = saturate((p.y - 1450) / 850);
        float li = exp(-od) * .72 + exp(-od * .22) * .26; float pw = 1 - exp(-s * 240); float3 S = SunCol.rgb * Sun.w * li * lerp(.55, 1, pw) * ph * 11 + SkyAmb.rgb * lerp(.42, 1.05, h) * .85; float e = exp(-s * st); C += T * (1 - e) * S; avg += T * (1 - e) * t; wt += T * (1 - e); T *= e; if (T < .01) break;
    }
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
    float4 a = Wave(p.xz, 61, r0), b = Wave(p.xz, 17.3, r1), c = Wave(p.xz, 5.1, r2); float2 s = (a.xy * .85 + b.xy * .62 + c.xy * .55 * gust) * amp;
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
    float edge = saturate(1 - bed / .55); float foam = edge * smoothstep(.45, .75, TNoise.Sample(SW, p.xz / 3.3 + Cam.w * .012).b + .22 * sin(Cam.w * .8 + bed * 9)) * .5;
    float3 col = body * (1 - f) + R * f + glint; col = lerp(col, down * .55, foam); return float4(Air(col, p), saturate(bed / .25 + .6));
}

// ---------------------------------------------------------------- the picture on the screen
Texture2D TSrc : register(t0); Texture2D TBloom : register(t1);
float4 DownPS(VFs i) : SV_Target { float2 t = O0.xy; float3 c = 0; c += TSrc.SampleLevel(SC, i.uv + t * float2(-1, -1), 0).rgb; c += TSrc.SampleLevel(SC, i.uv + t * float2(1, -1), 0).rgb; c += TSrc.SampleLevel(SC, i.uv + t * float2(-1, 1), 0).rgb; c += TSrc.SampleLevel(SC, i.uv + t * float2(1, 1), 0).rgb; c = min(c * .25, 30); return float4(O0.z > .5 ? max(c - .85 / max(O0.w, 1e-3), 0) : c, 1); }
float4 UpPS(VFs i) : SV_Target { float2 t = O0.xy; float3 c = TSrc.SampleLevel(SC, i.uv, 0).rgb * 4; c += (TSrc.SampleLevel(SC, i.uv + t * float2(1, 0), 0) + TSrc.SampleLevel(SC, i.uv - t * float2(1, 0), 0) + TSrc.SampleLevel(SC, i.uv + t * float2(0, 1), 0) + TSrc.SampleLevel(SC, i.uv - t * float2(0, 1), 0)).rgb * 2; c += (TSrc.SampleLevel(SC, i.uv + t, 0) + TSrc.SampleLevel(SC, i.uv - t, 0) + TSrc.SampleLevel(SC, i.uv + t * float2(1, -1), 0) + TSrc.SampleLevel(SC, i.uv + t * float2(-1, 1), 0)).rgb; return float4(c / 16, 1); }
float3 Film(float3 x) { x = max(x, 0); float3 a = x * (2.51 * x + .03), b = x * (2.43 * x + .59) + .14; return saturate(a / b); }
float4 TonePS(VFs i) : SV_Target
{
    float3 c = TSrc.SampleLevel(SC, i.uv, 0).rgb + TBloom.SampleLevel(SC, i.uv, 0).rgb * Extra.y; c *= Extra.x; float l = dot(c, float3(.2126, .7152, .0722)); c = lerp(l, c, 1.06);
    float3 m = Film(c * .62); float2 q = i.uv - .5; m *= 1 - dot(q, q) * .22; m = m < .0031308 ? m * 12.92 : 1.055 * pow(m, 1 / 2.4) - .055; float n = frac(sin(dot(i.p.xy, float2(12.9898, 78.233))) * 43758.5453); return float4(m + (n - .5) / 255, 1);
}
struct VHud { float4 p : SV_Position; float2 uv : UV; float4 c : C; };
VHud HudVS(uint id : SV_VertexID) { static const float2 Q[6] = { float2(0, 0), float2(1, 0), float2(1, 1), float2(0, 0), float2(1, 1), float2(0, 1) }; float2 q = Q[id]; VHud o; o.p = float4((O0.xy + q * O0.zw) * Screen.zw * float2(2, -2) + float2(-1, 1), 0, 1); o.uv = lerp(O1.xy, O1.zw, q); o.c = 1; return o; }
float4 HudPS(VHud i) : SV_Target { return TSrc.SampleLevel(SC, i.uv, 0); }

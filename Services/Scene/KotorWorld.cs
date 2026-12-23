using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Threading.Tasks;
using SharpDX;

namespace SMDWin.Services.Scene
{
    /// <summary>One thing standing in the scene: place, size, rotation, colour variation, kind.</summary>
    public struct Item { public float X, Y, Z, Scale, Rot, Tint, Kind, Extra; }

    public sealed class MeshData { public float[] Verts = Array.Empty<float>(); public int[] Index = Array.Empty<int>(); public const int Stride = 10; }

    /// <summary>
    /// The land of the scene, read from the scene file: the real relief of the Bay of Kotor (Copernicus elevation, NASA coast line)
    /// with finer erosion added, the villages in their real places, and the trees, scattered here from the slope, height and soil.
    /// </summary>
    public sealed class KotorWorld
    {
        public const int N = 2048; public const float Size = 24576f, Cell = 12f;
        public const int Kinds = 16;   // 0-10 single trees and bushes, 11-15 groups of them
        public readonly float[] Height = new float[N * N];
        public readonly byte[] Flow, Cloud;
        /// <summary>1024 x 1024, two values: how much water runs over the place, how near the houses are.</summary>
        public readonly byte[] FlowTown = new byte[N * N / 2];
        /// <summary>Half the side of the picture of every kind of tree, in metres.</summary>
        public readonly float[] HalfSize = new float[Kinds];
        public readonly byte[] NormalMap = new byte[N * N * 4];
        public readonly Dictionary<string, MeshData> Meshes = new Dictionary<string, MeshData>();
        public readonly Dictionary<string, byte[]> Pictures = new Dictionary<string, byte[]>();
        public Item[] Houses = Array.Empty<Item>(), Boats = Array.Empty<Item>();
        public Vector4 Tower;
        /// <summary>Trees by square of 96 m, with the square's middle and radius.</summary>
        public sealed class Patch { public Vector3 Center; public float Radius; public Item[] Trees = Array.Empty<Item>(); }
        public readonly List<Patch> Forest = new List<Patch>();

        private static float F(double x) => (float)x;
        public static float Smooth(float a, float b, float x) { float t = Math.Max(0, Math.Min(1, (x - a) / (b - a))); return t * t * (3 - 2 * t); }

        public KotorWorld(Stream pack, float forestRadius)
        {
            using (var z = new ZipArchive(pack, ZipArchiveMode.Read))
            {
                byte[] Read(string n) { using (var s = z.GetEntry(n)!.Open()) using (var m = new MemoryStream()) { s.CopyTo(m); return m.ToArray(); } }
                foreach (var e in z.Entries)
                {
                    if (e.FullName.StartsWith("m/", StringComparison.Ordinal))
                    {
                        byte[] b = Read(e.FullName); int v = BitConverter.ToInt32(b, 0), i = BitConverter.ToInt32(b, 4);
                        var md = new MeshData { Verts = new float[v * MeshData.Stride], Index = new int[i] };
                        Buffer.BlockCopy(b, 8, md.Verts, 0, md.Verts.Length * 4); Buffer.BlockCopy(b, 8 + md.Verts.Length * 4, md.Index, 0, i * 4);
                        Meshes[e.FullName.Substring(2)] = md;
                    }
                    else if (e.FullName.StartsWith("x/", StringComparison.Ordinal)) Pictures[Path.GetFileNameWithoutExtension(e.FullName)] = Read(e.FullName);
                }
                byte[] h = Read("height"); int half = N * N;
                Parallel.For(0, N, y => { int acc = 0; for (int x = 0; x < N; x++) { int k = y * N + x; acc = (acc + (h[k] | h[half + k] << 8)) & 0xffff; Height[k] = acc / 24f - 64f; } });
                Flow = Read("flow"); Cloud = Read("cloud"); byte[] ks = Read("kinds"); Buffer.BlockCopy(ks, 0, HalfSize, 0, Kinds * 4);
                Item[] Items(byte[] b, float kind)
                {
                    var f = new float[b.Length / 4]; Buffer.BlockCopy(b, 0, f, 0, b.Length); var r = new Item[f.Length / 8];
                    for (int i = 0; i < r.Length; i++) r[i] = new Item { X = f[i * 8], Y = f[i * 8 + 1], Z = f[i * 8 + 2], Rot = f[i * 8 + 3], Extra = f[i * 8 + 4], Scale = f[i * 8 + 5], Tint = f[i * 8 + 6], Kind = kind };
                    return r;
                }
                Houses = Items(Read("houses"), 1); Boats = Items(Read("boats"), 2);
                byte[] tw = Read("tower"); Tower = new Vector4(BitConverter.ToSingle(tw, 0), BitConverter.ToSingle(tw, 4), BitConverter.ToSingle(tw, 8), BitConverter.ToSingle(tw, 12));
            }
            MakeNormals(); MakeTown();
            Plant(forestRadius);
        }

        public float HeightAt(float x, float z)
        {
            float u = (x + Size / 2) / Cell - .5f, v = (z + Size / 2) / Cell - .5f; int i = (int)Math.Floor(u), j = (int)Math.Floor(v);
            if (i < 0 || j < 0 || i >= N - 1 || j >= N - 1) return 0;
            float fx = u - i, fy = v - j; int k = j * N + i;
            return (Height[k] * (1 - fx) + Height[k + 1] * fx) * (1 - fy) + (Height[k + N] * (1 - fx) + Height[k + N + 1] * fx) * fy;
        }

        // ── soft random numbers over the map ──
        private static float Hash(int x, int y, int s) { unchecked { uint h = (uint)(x * 374761393 + y * 668265263 + s * 974711); h = (h ^ (h >> 13)) * 1274126177u; h ^= h >> 16; return (h & 0xffffff) / 16777216f; } }
        private static float Noise(float x, float y, int s) { int i = (int)Math.Floor(x), j = (int)Math.Floor(y); float u = x - i, v = y - j; u = u * u * (3 - 2 * u); v = v * v * (3 - 2 * v); return (Hash(i, j, s) * (1 - u) + Hash(i + 1, j, s) * u) * (1 - v) + (Hash(i, j + 1, s) * (1 - u) + Hash(i + 1, j + 1, s) * u) * v; }

        private void MakeNormals()
        {
            var blur = new float[N * N];
            Parallel.For(0, N, y => { for (int x = 0; x < N; x++) { float s = 0; int c = 0; for (int d = -6; d <= 6; d += 3) for (int e = -6; e <= 6; e += 3) { int a = Math.Min(N - 1, Math.Max(0, x + d)), b = Math.Min(N - 1, Math.Max(0, y + e)); s += Height[b * N + a]; c++; } blur[y * N + x] = s / c; } });
            Parallel.For(0, N, y =>
            {
                for (int x = 0; x < N; x++)
                {
                    int k = y * N + x; int l = x > 0 ? k - 1 : k, r = x < N - 1 ? k + 1 : k, u = y > 0 ? k - N : k, d = y < N - 1 ? k + N : k; float h = Height[k];
                    float gx = (Height[r] - Height[l]) / (2 * Cell), gz = (Height[d] - Height[u]) / (2 * Cell), len = F(Math.Sqrt(gx * gx + gz * gz + 1)), ny = 1 / len, steep = 1 - ny;
                    float hollow = blur[k] - h; float ao = Math.Max(.35f, Math.Min(1, .92f - hollow * .016f));
                    float px = (x + .5f) * Cell, pz = (y + .5f) * Cell; float n = Noise(px / 330, pz / 330, 1) * .55f + Noise(px / 120, pz / 120, 2) * .30f + Noise(px / 47, pz / 47, 3) * .15f; float fl = Flow[(y / 2) * (N / 2) + x / 2] / 255f;
                    // woods: thick in the gullies and on the gentle slopes, thin on rock and up high
                    float dens = h < 1.2f ? 0 : Math.Max(0, Math.Min(1, (n - .30f) * 1.9f + fl * .55f + .22f - Smooth(.16f, .42f, steep) * .95f - Smooth(420, 1050, h) * .85f)) * Smooth(1.2f, 4, h);
                    NormalMap[k * 4] = (byte)((-gx / len * .5f + .5f) * 255 + .5f); NormalMap[k * 4 + 1] = (byte)((-gz / len * .5f + .5f) * 255 + .5f); NormalMap[k * 4 + 2] = (byte)(ao * 255); NormalMap[k * 4 + 3] = (byte)(dens * 255);
                }
            });
        }

        private static float Sq(float x) => x * x;
        private void MakeTown()
        {
            const int M = N / 2; var t = new float[M * M]; const float C = Size / M;
            foreach (var h in Houses)
            {
                int cx = (int)((h.X + Size / 2) / C), cz = (int)((h.Z + Size / 2) / C);
                for (int y = Math.Max(0, cz - 1); y <= Math.Min(M - 1, cz + 1); y++) for (int x = Math.Max(0, cx - 1); x <= Math.Min(M - 1, cx + 1); x++) { float dx = (x + .5f) * C - Size / 2 - h.X, dz = (y + .5f) * C - Size / 2 - h.Z; t[y * M + x] += Math.Max(0, 1 - F(Math.Sqrt(dx * dx + dz * dz)) / 27) * .55f; }
            }
            for (int k = 0; k < M * M; k++) { FlowTown[k * 2] = Flow[k]; FlowTown[k * 2 + 1] = (byte)(Math.Min(1, t[k]) * 255); }
        }

        private void Plant(float radius)
        {
            const float P = 96; const float Step = 6f; int half = (int)Math.Ceiling(radius / P);
            var built = new HashSet<long>(); long Key(float x, float z) => ((long)(int)Math.Floor(x / 4) << 32) ^ (uint)(int)Math.Floor(z / 4);
            foreach (var h in Houses) { float c = F(Math.Cos(h.Rot)), n = F(Math.Sin(h.Rot)); for (int a = -2; a <= 2; a++) for (int b = -1; b <= 1; b++) { float u = a * 3.4f, v = b * 4f; built.Add(Key(h.X + u * c + v * n, h.Z - u * n + v * c)); } }
            for (int a = -5; a <= 5; a++) for (int b = -5; b <= 5; b++) built.Add(Key(Tower.X + 6 + a * 4, Tower.Z - 4 + b * 4));
            var rows = new Patch?[(2 * half + 1) * (2 * half + 1)];
            Parallel.For(0, 2 * half + 1, j =>
            {
                for (int i = 0; i <= 2 * half; i++)
                {
                    float x0 = (i - half) * P, z0 = (j - half) * P; if (x0 * x0 + z0 * z0 > radius * radius) continue; var list = new List<Item>(); float lo = 9999, hi = -9999; int s = 0;
                    for (float zz = 0; zz < P; zz += Step)
                        for (float xx = 0; xx < P; xx += Step)
                        {
                            s++; float r1 = Hash(i * 397 + s, j, 11), r2 = Hash(i * 397 + s, j, 12), r3 = Hash(i * 397 + s, j, 13), r4 = Hash(i * 397 + s, j, 14), k = Hash(i * 397 + s, j, 15); float x = x0 + xx + r1 * Step, z = z0 + zz + r2 * Step; float y = HeightAt(x, z); if (y < 1.7f) continue;
                            int cx = (int)((x + Size / 2) / Cell), cz = (int)((z + Size / 2) / Cell); float d = NormalMap[(cz * N + cx) * 4 + 3] / 255f, town = FlowTown[((cz / 2) * (N / 2) + cx / 2) * 2 + 1] / 255f; bool near = town > .06f; if (near) d = Math.Max(d * .5f, .30f);
                            float up = 1 - F(Math.Sqrt(Math.Max(0, 1 - Sq(NormalMap[(cz * N + cx) * 4] / 127.5f - 1) - Sq(NormalMap[(cz * N + cx) * 4 + 1] / 127.5f - 1)))); if (r3 > d * 1.12f || built.Contains(Key(x, z))) continue;
                            int kind; float scale;
                            if (near) { kind = k < .12f ? 3 : k < .18f ? 10 : k < .42f ? 4 : k < .52f ? 1 : k < .57f ? 0 : k < .74f ? 5 : k < .86f ? 6 : k < .96f ? 7 : 2; scale = .75f + r4 * .5f; }
                            else if (k < (d > .5f ? .82f : d > .28f ? .45f : .12f)) { float g = r4 * 5; kind = 11 + Math.Min(4, (int)g); if (d < .45f && kind != 14) kind = k * 37 % 1 < .5f ? 11 : 14; scale = .80f + (k * 91 % 1) * .55f; }
                            else { kind = k < .55f ? 5 : k < .68f ? 6 : k < .82f ? 7 : k < .88f ? 1 : k < .93f ? 4 : k < .955f ? 9 : k < .975f ? 2 : k < .99f ? 0 : 3; scale = (kind >= 5 && kind <= 7 ? 1.0f + r4 * 1.0f : .75f + r4 * .5f); }
                            scale *= 1 - .4f * Smooth(300, 900, y); float sink = (kind >= 11 ? .35f + up * 5.5f : .1f + up * 1.6f) * scale;
                            list.Add(new Item { X = x, Y = y - sink, Z = z, Scale = scale, Rot = r1 * 6.283f, Tint = r2, Kind = 0, Extra = kind }); lo = Math.Min(lo, y); hi = Math.Max(hi, y);
                        }
                    if (list.Count > 0) rows[j * (2 * half + 1) + i] = new Patch { Trees = list.ToArray(), Center = new Vector3(x0 + P / 2, (lo + hi) / 2, z0 + P / 2), Radius = F(Math.Sqrt(P * P / 2 + (hi - lo) * (hi - lo) / 4)) + 12 };
                }
            });
            foreach (var r in rows) if (r != null) Forest.Add(r);
            // St George: the cypresses around the monastery; Our Lady of the Rocks: a few low trees
            var isl = new List<Item>(); var rnd = new Random(4);
            for (int i = 0; i < 46; i++) { double a = rnd.NextDouble() * 6.283, q = Math.Sqrt(rnd.NextDouble()); float x = F(Math.Cos(a) * q * 46 + 12), z = F(Math.Sin(a) * q * 17); if (x < 4 && Math.Abs(z - 2) < 7 || x > -18 && x < 6 && z < -7) continue; isl.Add(new Item { X = Djordje.X + x, Y = 2.2f, Z = Djordje.Y + z, Scale = F(.72 + rnd.NextDouble() * .42), Rot = F(100 + rnd.NextDouble() * 6.28), Tint = F(rnd.NextDouble() * .6), Extra = i % 9 == 8 ? 9 : i % 9 == 4 ? 1 : i % 5 == 0 ? 10 : 3 }); }
            foreach (var (x, z, k, s) in new[] { (-20f, 4.5f, 6, 1.1f), (-31f, 3f, 4, .55f), (37f, 1f, 4, .5f), (-4f, 6f, 5, .7f), (-38f, 1f, 3, .38f) }) isl.Add(new Item { X = Gospa.X + x, Y = 1.1f, Z = Gospa.Y + z, Scale = s, Rot = 103 + x * .05f, Tint = .4f, Extra = k });
            Forest.Add(new Patch { Trees = isl.ToArray(), Center = new Vector3((Djordje.X + Gospa.X) / 2, 8, (Djordje.Y + Gospa.Y) / 2), Radius = 230 });
        }

        /// <summary>Four boats going slowly round the bay: place and direction at a moment.</summary>
        public static Vector4 BoatAt(int i, double t)
        {
            double[] cx = { 60, 420, -420, 760 }, cz = { 470, 700, 400, 520 }, rx = { 560, 420, 200, 330 }, rz = { 170, 150, 110, 110 }, v = { 4.2, 3.0, 3.6, 2.4 }; double a = i * 1.9 + t * v[i] / ((rx[i] + rz[i]) * .5) * (i % 2 == 0 ? 1 : -1);
            double x = cx[i] + Math.Cos(a) * rx[i], z = cz[i] + Math.Sin(a) * rz[i], dx = -Math.Sin(a) * rx[i], dz = Math.Cos(a) * rz[i]; if (i % 2 == 1) { dx = -dx; dz = -dz; } double l = Math.Sqrt(dx * dx + dz * dz); return new Vector4(F(x), F(z), F(dx / l), F(dz / l));
        }

        public static readonly Vector2 Gospa = new Vector2(-205, 22), Djordje = new Vector2(57, 128);   // the two islands in front of Perast (x, z)

        // ── the flight: a closed line over the bay, the look point moves on its own line; one full turn takes about a quarter of an hour ──
        private static readonly Vector3[] Way = { new Vector3(-560, 30, 330), new Vector3(-330, 21, 215), new Vector3(-90, 19, 270), new Vector3(180, 24, 300), new Vector3(430, 27, 230), new Vector3(700, 30, 300), new Vector3(1020, 42, 520), new Vector3(1000, 70, 900), new Vector3(560, 78, 1080), new Vector3(40, 62, 960), new Vector3(-420, 44, 760), new Vector3(-690, 34, 520) };
        private static readonly Vector3[] Look = { new Vector3(-60, 30, -60), new Vector3(60, 40, -80), new Vector3(330, 60, -160), new Vector3(560, 70, -200), new Vector3(760, 70, -160), new Vector3(1000, 90, -60), new Vector3(1500, 160, 300), new Vector3(1500, 200, 800), new Vector3(300, 160, 300), new Vector3(-100, 120, 0), new Vector3(-240, 60, 60), new Vector3(-190, 40, 40) };
        public const double TurnSeconds = 960;
        private static Vector3 Spline(Vector3[] p, double t) { int n = p.Length; double x = t * n; int i = (int)Math.Floor(x); float f = (float)(x - i); Vector3 P(int k) => p[((i + k) % n + n) % n]; return Vector3.CatmullRom(P(-1), P(0), P(1), P(2), f); }
        public static void Camera(double seconds, out Vector3 eye, out Vector3 at) { double t = seconds / TurnSeconds; t -= Math.Floor(t); eye = Spline(Way, t); at = Spline(Look, t); }
    }
}

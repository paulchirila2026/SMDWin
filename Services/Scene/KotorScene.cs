using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using SharpDX;
using SharpDX.D3DCompiler;
using SharpDX.Direct3D;
using SharpDX.Direct3D11;
using SharpDX.DXGI;
using Buffer = SharpDX.Direct3D11.Buffer;
using Device = SharpDX.Direct3D11.Device;
using MapFlags = SharpDX.Direct3D11.MapFlags;

namespace SMDWin.Services.Scene
{
    /// <summary>How much detail is drawn; the test is the same at every level, only the picture differs.</summary>
    public sealed class SceneLevel
    {
        public string Name = ""; public int Msaa, Shadow, Texture, CloudW, Tree; public float Mirror, ShadowTrees, Forest; public bool TreesInMirror; public float Scale = 1;
        public static readonly SceneLevel[] All =
        {
            new SceneLevel { Name = "Low",    Msaa = 1, Shadow = 1024, Texture = 256,  Tree = 128, CloudW = 1024, Mirror = .34f, ShadowTrees = 0, Forest = 1300, Scale = .8f },
            new SceneLevel { Name = "Medium", Msaa = 2, Shadow = 1536, Texture = 512,  Tree = 256, CloudW = 2048, Mirror = .5f,  ShadowTrees = 900, Forest = 2200, TreesInMirror = true },
            new SceneLevel { Name = "High",   Msaa = 4, Shadow = 2048, Texture = 1024, Tree = 256, CloudW = 3072, Mirror = .7f,  ShadowTrees = 1500, Forest = 3400, TreesInMirror = true },
            new SceneLevel { Name = "Ultra",  Msaa = 8, Shadow = 4096, Texture = 1024, Tree = 512, CloudW = 4096, Mirror = 1f,   ShadowTrees = 1500, Forest = 4600, TreesInMirror = true, Scale = 1.25f },
        };
    }

    /// <summary>A picture laid over the scene (the card with the data, the digits of the clock). Pixels of the window; the texture has premultiplied alpha.</summary>
    public struct HudQuad { public ShaderResourceView Picture; public Vector4 Place, Part; }

    /// <summary>
    /// Draws the Bay of Kotor with Direct3D 11. One instance belongs to one thread. Everything heavy is made once in the constructor
    /// (call <see cref="Load"/> on any thread first); a frame is: sun and sky → shadows → mirror → land, houses, trees → water → screen.
    /// </summary>
    public sealed class KotorScene : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct Frame { public Matrix VP, InvVP, S0, S1, S2; public Vector4 Cam, Sun, SunCol, SkyAmb, Horizon, Screen, Splits, Mode, Extra, B0, B1, B2, B3; }
        [StructLayout(LayoutKind.Sequential)] private struct Obj { public Vector4 A, B; }
        private sealed class Mesh { public Buffer V = null!, I = null!; public int Count; }
        private sealed class Target : IDisposable
        {
            public Texture2D Tex = null!; public RenderTargetView Rtv = null!; public ShaderResourceView? Srv; public int W, H;
            public void Dispose() { Srv?.Dispose(); Rtv?.Dispose(); Tex?.Dispose(); }
        }

        private readonly Device _d; private readonly DeviceContext _c; private readonly KotorWorld _w; public readonly SceneLevel Level;
        private readonly List<IDisposable> _own = new List<IDisposable>(), _sized = new List<IDisposable>();
        private T Own<T>(T x) where T : IDisposable { _own.Add(x); return x; }
        private T Sized<T>(T x) where T : IDisposable { _sized.Add(x); return x; }

        private readonly Dictionary<string, VertexShader> _vs = new Dictionary<string, VertexShader>(); private readonly Dictionary<string, PixelShader> _ps = new Dictionary<string, PixelShader>();
        private InputLayout _lObj = null!, _lTerr = null!, _lImp = null!;
        private Buffer _cb = null!, _cbObj = null!, _inst = null!, _nodes = null!, _grid = null!, _gridIdx = null!; private int _gridCount; private const int MaxInst = 400000, MaxNodes = 3000;
        private readonly Dictionary<string, Mesh> _mesh = new Dictionary<string, Mesh>();
        private ShaderResourceView _height = null!, _alb = null!, _nrm = null!, _noise = null!, _normal = null!, _flow = null!, _vol = null!, _shadowSrv = null!; private Texture2D _wave = null!; private ShaderResourceView _waveSrv = null!;
        private readonly DepthStencilView[] _shadowDsv = new DepthStencilView[3]; private Target _land = null!, _sky = null!, _cloudA = null!, _cloudB = null!, _ao = null!; private ShaderResourceView _impA = null!, _impN = null!; private ShaderResourceView? _depthSrv; private int _ms = 1;
        private SamplerState[] _samp = null!; private RasterizerState _rs = null!, _rsClip = null!, _rsShadow = null!, _rsSc = null!; private DepthStencilState _dsW = null!, _dsR = null!, _dsNo = null!, _dsSh = null!; private BlendState _bA2C = null!, _bAlpha = null!, _bHud = null!, _bOff = null!, _bAdd = null!;
        private Target? _hdrMs, _hdr, _mirror; private DepthStencilView? _dsv, _mirrorDsv; private readonly List<Target> _bloom = new List<Target>(); private int _winW, _winH, _rw, _rh;
        private readonly float[] _impSize = new float[KotorWorld.Kinds]; private int _cloudStep = -1; private double _cloudBlendFrom; private double _landAt = -1e9; private Vector3 _landSun; private Frame _f;
        private readonly Item[] _scratch = new Item[MaxInst]; private readonly Vector4[] _nodeList = new Vector4[MaxNodes]; private readonly Waves _waves = new Waves();
        public int Triangles, Drawn; public long BytesUsed; public Vector3? EyeOverride, LookOverride;

        /// <summary>The scene file is unpacked and the forest is planted here; it takes a few seconds and uses no graphics card.</summary>
        public static KotorWorld Load(Stream pack, SceneLevel level) => new KotorWorld(pack, level.Forest + 1300);

        /// <param name="decode">Turns a JPG / PNG into RGBA pixels of the wanted square size.</param>
        public KotorScene(Device device, KotorWorld world, SceneLevel level, string hlsl, Func<byte[], int, byte[]> decode)
        {
            _d = device; _c = device.ImmediateContext; _w = world; Level = level;
            try { Shaders(hlsl); States(); Textures(decode); Meshes(); _waves.Start(); }
            catch { Dispose(); throw; }
        }

        // ── making ─────────────────────────────────────────────────────────────────────────────────────────────────────────

        private void Shaders(string src)
        {
            var codes = new Dictionary<string, byte[]>(); object gate = new object();
            string[] v = { "TerrVS", "ObjVS", "ShadowVS", "ImpVS", "ImpShVS", "FsVS", "WaterVS", "HudVS" }, p = { "TerrPS", "ObjPS", "ImpPS", "ImpShPS", "AoPS", "AoMsPS", "SkyPS", "CloudPS", "BackPS", "LandPS", "WaterPS", "DownPS", "UpPS", "TonePS", "HudPS" };
            Parallel.ForEach(v.Concat(p), n =>
            {
                using (var r = ShaderBytecode.Compile(n == "AoMsPS" ? "#define MS 1\n" + src : src, n == "AoMsPS" ? "AoPS" : n, n.EndsWith("VS", StringComparison.Ordinal) ? "vs_5_0" : "ps_5_0", ShaderFlags.OptimizationLevel3, EffectFlags.None))
                {
                    if (r.Bytecode == null) throw new InvalidOperationException(n + ": " + r.Message);
                    lock (gate) codes[n] = r.Bytecode.Data;
                }
            });
            foreach (string n in v) _vs[n] = Own(new VertexShader(_d, codes[n])); foreach (string n in p) _ps[n] = Own(new PixelShader(_d, codes[n]));
            InputElement E(string s, Format f, int off, int slot, bool inst = false) => new InputElement(s, 0, f, off, slot, inst ? InputClassification.PerInstanceData : InputClassification.PerVertexData, inst ? 1 : 0);
            _lObj = Own(new InputLayout(_d, codes["ObjVS"], new[] { E("POSITION", Format.R32G32B32_Float, 0, 0), E("NORMAL", Format.R32G32B32_Float, 12, 0), E("TEXCOORD", Format.R32G32_Float, 24, 0), E("MAT", Format.R32_Float, 32, 0), E("AO", Format.R32_Float, 36, 0), E("INSTA", Format.R32G32B32A32_Float, 0, 1, true), E("INSTB", Format.R32G32B32A32_Float, 16, 1, true) }));
            _lTerr = Own(new InputLayout(_d, codes["TerrVS"], new[] { E("POSITION", Format.R32G32_Float, 0, 0), E("NODE", Format.R32G32B32A32_Float, 0, 1, true) }));
            _lImp = Own(new InputLayout(_d, codes["ImpVS"], new[] { E("INSTA", Format.R32G32B32A32_Float, 0, 1, true), E("INSTB", Format.R32G32B32A32_Float, 16, 1, true) }));
        }

        private void States()
        {
            SamplerState S(Filter f, TextureAddressMode u, TextureAddressMode v, int an = 1, Comparison cmp = Comparison.Never) => Own(new SamplerState(_d, new SamplerStateDescription { Filter = f, AddressU = u, AddressV = v, AddressW = TextureAddressMode.Wrap, MaximumAnisotropy = an, ComparisonFunction = cmp, MaximumLod = float.MaxValue }));
            var W = TextureAddressMode.Wrap; var C = TextureAddressMode.Clamp;
            _samp = new[] { S(Filter.Anisotropic, W, W, Level.Msaa >= 4 ? 8 : 4), S(Filter.MinMagMipLinear, C, C), S(Filter.ComparisonMinMagLinearMipPoint, C, C, 1, Comparison.LessEqual), S(Filter.MinMagMipLinear, W, C), S(Filter.MinMagMipLinear, W, W) };
            RasterizerState R(int bias, bool sc) => Own(new RasterizerState(_d, new RasterizerStateDescription { CullMode = CullMode.None, FillMode = FillMode.Solid, IsDepthClipEnabled = bias == 0, IsMultisampleEnabled = true, DepthBias = bias, SlopeScaledDepthBias = bias > 0 ? 1.6f : 0, IsScissorEnabled = sc }));
            _rs = R(0, false); _rsClip = _rs; _rsShadow = R(400, false); _rsSc = R(0, true);
            DepthStencilState D(bool on, bool write, Comparison c) => Own(new DepthStencilState(_d, new DepthStencilStateDescription { IsDepthEnabled = on, DepthWriteMask = write ? DepthWriteMask.All : DepthWriteMask.Zero, DepthComparison = c }));
            _dsW = D(true, true, Comparison.GreaterEqual); _dsR = D(true, false, Comparison.GreaterEqual); _dsNo = D(false, false, Comparison.Always); _dsSh = D(true, true, Comparison.LessEqual);
            BlendState B(bool a2c, BlendOption? s, BlendOption d) { var x = new BlendStateDescription { AlphaToCoverageEnable = a2c }; x.RenderTarget[0].RenderTargetWriteMask = ColorWriteMaskFlags.All; if (s is BlendOption q) { x.RenderTarget[0].IsBlendEnabled = true; x.RenderTarget[0].SourceBlend = q; x.RenderTarget[0].DestinationBlend = d; x.RenderTarget[0].BlendOperation = BlendOperation.Add; x.RenderTarget[0].SourceAlphaBlend = BlendOption.One; x.RenderTarget[0].DestinationAlphaBlend = BlendOption.Zero; x.RenderTarget[0].AlphaBlendOperation = BlendOperation.Add; } return Own(new BlendState(_d, x)); }
            _bA2C = B(Level.Msaa > 1, null, 0); _bAlpha = B(false, BlendOption.SourceAlpha, BlendOption.InverseSourceAlpha); _bHud = B(false, BlendOption.One, BlendOption.InverseSourceAlpha); _bOff = B(false, null, 0); _bAdd = B(false, BlendOption.One, BlendOption.One);
            _cb = Own(new Buffer(_d, Utilities.SizeOf<Frame>(), ResourceUsage.Dynamic, BindFlags.ConstantBuffer, CpuAccessFlags.Write, ResourceOptionFlags.None, 0)); _cbObj = Own(new Buffer(_d, 32, ResourceUsage.Dynamic, BindFlags.ConstantBuffer, CpuAccessFlags.Write, ResourceOptionFlags.None, 0));
            _inst = Own(new Buffer(_d, MaxInst * 32, ResourceUsage.Dynamic, BindFlags.VertexBuffer, CpuAccessFlags.Write, ResourceOptionFlags.None, 0)); _nodes = Own(new Buffer(_d, MaxNodes * 16, ResourceUsage.Dynamic, BindFlags.VertexBuffer, CpuAccessFlags.Write, ResourceOptionFlags.None, 0));
        }

        private static int Mips(int n) { int m = 1; while (n > 1) { n >>= 1; m++; } return m; }
        private Texture2D Raw<T>(T[] data, int w, int h, Format f, int bytes) where T : struct { using (var s = DataStream.Create(data, true, false)) return Own(new Texture2D(_d, new Texture2DDescription { Width = w, Height = h, MipLevels = 1, ArraySize = 1, Format = f, SampleDescription = new SampleDescription(1, 0), Usage = ResourceUsage.Immutable, BindFlags = BindFlags.ShaderResource }, new DataRectangle(s.DataPointer, w * bytes))); }
        private Texture2D Mipped(int w, int h, int layers, Format f, out ShaderResourceView srv)
        {
            var t = Own(new Texture2D(_d, new Texture2DDescription { Width = w, Height = h, MipLevels = Mips(Math.Max(w, h)), ArraySize = layers, Format = f, SampleDescription = new SampleDescription(1, 0), Usage = ResourceUsage.Default, BindFlags = BindFlags.ShaderResource | BindFlags.RenderTarget, OptionFlags = ResourceOptionFlags.GenerateMipMaps }));
            srv = Own(new ShaderResourceView(_d, t)); BytesUsed += (long)w * h * layers * (f == Format.R16G16B16A16_Float ? 8 : 4) * 4 / 3; return t;
        }
        private void Fill<T>(Texture2D t, int layer, T[] data, int pitch) where T : struct { var h = GCHandle.Alloc(data, GCHandleType.Pinned); try { _c.UpdateSubresource(new DataBox(h.AddrOfPinnedObject(), pitch, 0), t, SharpDX.Direct3D11.Resource.CalculateSubResourceIndex(0, layer, t.Description.MipLevels)); } finally { h.Free(); } }
        private Target MakeTarget(int w, int h, Format f, int msaa = 1, bool mips = false, bool sized = false)
        {
            var t = new Target { W = w, H = h }; t.Tex = new Texture2D(_d, new Texture2DDescription { Width = w, Height = h, MipLevels = mips ? Mips(Math.Max(w, h)) : 1, ArraySize = 1, Format = f, SampleDescription = new SampleDescription(msaa, 0), Usage = ResourceUsage.Default, BindFlags = BindFlags.RenderTarget | (msaa == 1 ? BindFlags.ShaderResource : 0), OptionFlags = mips ? ResourceOptionFlags.GenerateMipMaps : 0 });
            t.Rtv = new RenderTargetView(_d, t.Tex); if (msaa == 1) t.Srv = new ShaderResourceView(_d, t.Tex); BytesUsed += (long)w * h * msaa * (f == Format.R16G16B16A16_Float ? 8 : 4); return sized ? Sized(t) : Own(t);
        }

        private void Textures(Func<byte[], int, byte[]> decode)
        {
            const int N = KotorWorld.N;
            _height = Own(new ShaderResourceView(_d, Raw(_w.Height, N, N, Format.R32_Float, 4)));
            var tn = Mipped(N, N, 1, Format.R8G8B8A8_UNorm, out _normal); Fill(tn, 0, _w.NormalMap, N * 4); _c.GenerateMips(_normal);
            var tf = Mipped(N / 2, N / 2, 1, Format.R8G8_UNorm, out _flow); Fill(tf, 0, _w.FlowTown, N); _c.GenerateMips(_flow);
            var no = Mipped(512, 512, 1, Format.R8G8B8A8_UNorm, out _noise); Fill(no, 0, decode(_w.Pictures["noise"], 512), 2048); _c.GenerateMips(_noise);
            using (var s = DataStream.Create(_w.Cloud, true, false)) _vol = Own(new ShaderResourceView(_d, Own(new Texture3D(_d, new Texture3DDescription { Width = 128, Height = 128, Depth = 128, MipLevels = 1, Format = Format.R8_UNorm, Usage = ResourceUsage.Immutable, BindFlags = BindFlags.ShaderResource }, new[] { new DataBox(s.DataPointer, 128, 128 * 128) }))));
            string[] names = { "stone", "rubble", "plaster", "tilesA", "tilesB", "wood", "rockA", "rockB", "slabs", "scree", "grass", "soil", "pave", "old" }; int T = Level.Texture;
            var alb = Mipped(T, T, names.Length, Format.R8G8B8A8_UNorm_SRgb, out _alb); var nrm = Mipped(T, T, names.Length, Format.R8G8B8A8_UNorm, out _nrm);
            var px = new byte[names.Length * 2][]; Parallel.For(0, px.Length, i => { string n = names[i / 2] + (i % 2 == 1 ? "_n" : ""); if (_w.Pictures.TryGetValue(n, out var b)) px[i] = decode(b, T); });
            for (int i = 0; i < names.Length; i++) { Fill(alb, i, px[i * 2], T * 4); if (px[i * 2 + 1] != null) Fill(nrm, i, px[i * 2 + 1], T * 4); }
            _c.GenerateMips(_alb); _c.GenerateMips(_nrm);
            Trees(decode);
            _wave = Mipped(Waves.N, Waves.N, 1, Format.R16G16B16A16_Float, out _waveSrv);
            var sh = Own(new Texture2D(_d, new Texture2DDescription { Width = Level.Shadow, Height = Level.Shadow, MipLevels = 1, ArraySize = 3, Format = Format.R32_Typeless, SampleDescription = new SampleDescription(1, 0), Usage = ResourceUsage.Default, BindFlags = BindFlags.DepthStencil | BindFlags.ShaderResource })); BytesUsed += (long)Level.Shadow * Level.Shadow * 12;
            for (int i = 0; i < 3; i++) _shadowDsv[i] = Own(new DepthStencilView(_d, sh, new DepthStencilViewDescription { Format = Format.D32_Float, Dimension = DepthStencilViewDimension.Texture2DArray, Texture2DArray = new DepthStencilViewDescription.Texture2DArrayResource { ArraySize = 1, FirstArraySlice = i } }));
            _shadowSrv = Own(new ShaderResourceView(_d, sh, new ShaderResourceViewDescription { Format = Format.R32_Float, Dimension = ShaderResourceViewDimension.Texture2DArray, Texture2DArray = new ShaderResourceViewDescription.Texture2DArrayResource { ArraySize = 3, MipLevels = 1 } }));
            _land = MakeTarget(1024, 1024, Format.R8G8_UNorm); _sky = MakeTarget(256, 192, Format.R16G16B16A16_Float); _cloudA = MakeTarget(Level.CloudW, Level.CloudW / 4, Format.R16G16B16A16_Float); _cloudB = MakeTarget(Level.CloudW, Level.CloudW / 4, Format.R16G16B16A16_Float);
        }

        private void Meshes()
        {
            foreach (var kv in _w.Meshes) { var m = new Mesh { Count = kv.Value.Index.Length, V = Own(Buffer.Create(_d, BindFlags.VertexBuffer, kv.Value.Verts)), I = Own(Buffer.Create(_d, BindFlags.IndexBuffer, kv.Value.Index)) }; _mesh[kv.Key] = m; BytesUsed += kv.Value.Verts.Length * 4L + kv.Value.Index.Length * 4L; }
            const int G = 32; var g = new Vector2[(G + 1) * (G + 1)]; for (int y = 0; y <= G; y++) for (int x = 0; x <= G; x++) g[y * (G + 1) + x] = new Vector2(x / (float)G, y / (float)G);
            var ix = new List<ushort>(); for (int y = 0; y < G; y++) for (int x = 0; x < G; x++) { ushort a = (ushort)(y * (G + 1) + x), b = (ushort)(a + 1), c = (ushort)(a + G + 1), d = (ushort)(c + 1); ix.AddRange(new[] { a, c, b, b, c, d }); }
            _grid = Own(Buffer.Create(_d, BindFlags.VertexBuffer, g)); _gridIdx = Own(Buffer.Create(_d, BindFlags.IndexBuffer, ix.ToArray())); _gridCount = ix.Count;
        }

        /// <summary>The photographs of the trees: 16 kinds, each from 8 sides, with the direction of the leaves and how much sky they see.</summary>
        private void Trees(Func<byte[], int, byte[]> decode)
        {
            int R = Level.Tree, W = R * 8, K = KotorWorld.Kinds; var ta = Mipped(W, R, K, Format.R8G8B8A8_UNorm, out _impA); var tn = Mipped(W, R, K, Format.R8G8B8A8_UNorm, out _impN); var gate = new object();
            Parallel.For(0, K, new ParallelOptions { MaxDegreeOfParallelism = 4 }, k =>
            {
                byte[] c = decode(_w.Pictures["imp" + k], -R), n = decode(_w.Pictures["imp" + k + "_n"], -R), a = decode(_w.Pictures["imp" + k + "_a"], -R); for (int i = 0; i < c.Length; i += 4) { c[i + 3] = a[i]; n[i + 3] = a[i + 1]; }
                lock (gate) { Fill(ta, k, c, W * 4); Fill(tn, k, n, W * 4); }
            });
            _c.GenerateMips(_impA); _c.GenerateMips(_impN); for (int k = 0; k < K; k++) _impSize[k] = _w.HalfSize[k];
        }

        public void Resize(int w, int h)
        {
            w = Math.Max(64, w); h = Math.Max(64, h); if (w == _winW && h == _winH) return; foreach (var x in _sized) x.Dispose(); _sized.Clear(); _bloom.Clear(); _winW = w; _winH = h; BytesUsed -= _sizedBytes; long fixedPart = BytesUsed; _rw = (int)(w * Level.Scale); _rh = (int)(h * Level.Scale);
            int ms = Level.Msaa; while (ms > 1 && _d.CheckMultisampleQualityLevels(Format.R16G16B16A16_Float, ms) < 1) ms /= 2;
            _ms = ms; DepthStencilView Dv(int a, int b, int m, bool read = false) { using (var t = new Texture2D(_d, new Texture2DDescription { Width = a, Height = b, MipLevels = 1, ArraySize = 1, Format = Format.R32_Typeless, SampleDescription = new SampleDescription(m, 0), Usage = ResourceUsage.Default, BindFlags = BindFlags.DepthStencil | BindFlags.ShaderResource })) { BytesUsed += (long)a * b * m * 4; if (read) _depthSrv = Sized(new ShaderResourceView(_d, t, new ShaderResourceViewDescription { Format = Format.R32_Float, Dimension = m > 1 ? ShaderResourceViewDimension.Texture2DMultisampled : ShaderResourceViewDimension.Texture2D, Texture2D = new ShaderResourceViewDescription.Texture2DResource { MipLevels = 1 } })); return Sized(new DepthStencilView(_d, t, new DepthStencilViewDescription { Format = Format.D32_Float, Dimension = m > 1 ? DepthStencilViewDimension.Texture2DMultisampled : DepthStencilViewDimension.Texture2D })); } }
            _hdr = MakeTarget(_rw, _rh, Format.R16G16B16A16_Float, 1, false, true); _hdrMs = ms > 1 ? MakeTarget(_rw, _rh, Format.R16G16B16A16_Float, ms, false, true) : null; _dsv = Dv(_rw, _rh, ms, true); _ao = MakeTarget(Math.Max(1, _rw / 2), Math.Max(1, _rh / 2), Format.R8_UNorm, 1, false, true);
            int mw = Math.Max(64, (int)(_rw * Level.Mirror)), mh = Math.Max(64, (int)(_rh * Level.Mirror)); _mirror = MakeTarget(mw, mh, Format.R16G16B16A16_Float, 1, true, true); _mirrorDsv = Dv(mw, mh, 1);
            for (int i = 0, a = _rw / 2, b = _rh / 2; i < 5 && b > 8; i++, a /= 2, b /= 2) _bloom.Add(MakeTarget(a, b, Format.R16G16B16A16_Float, 1, false, true));
            _sizedBytes = BytesUsed - fixedPart;
        }
        private long _sizedBytes;

        // ── small helpers ───────────────────────────────────────────────────────────────────────────────────────────────────

        private void Set(string v, string? p) { _c.VertexShader.Set(_vs[v]); _c.PixelShader.Set(p == null ? null : _ps[p]); }
        private void Put<T>(Buffer b, ref T v) where T : struct { _c.MapSubresource(b, MapMode.WriteDiscard, MapFlags.None, out DataStream s); s.Write(v); _c.UnmapSubresource(b, 0); s.Dispose(); }
        private void ObjCb(Vector4 a, Vector4 b) { var o = new Obj { A = a, B = b }; Put(_cbObj, ref o); }
        private void Upload(int n) { _c.MapSubresource(_inst, MapMode.WriteDiscard, MapFlags.None, out DataStream s); s.WriteRange(_scratch, 0, n); _c.UnmapSubresource(_inst, 0); s.Dispose(); }
        private void DrawMesh(Mesh m, int n, int first) { if (n <= 0) return; _c.InputAssembler.PrimitiveTopology = PrimitiveTopology.TriangleList; _c.InputAssembler.SetVertexBuffers(0, new VertexBufferBinding(m.V, 40, 0), new VertexBufferBinding(_inst, 32, 0)); _c.InputAssembler.SetIndexBuffer(m.I, Format.R32_UInt, 0); _c.DrawIndexedInstanced(m.Count, n, 0, 0, first); Triangles += m.Count / 3 * n; }
        private void Full(string ps, Target t, string vs = "FsVS") { _c.OutputMerger.SetRenderTargets(t.Rtv); _c.Rasterizer.SetViewport(0, 0, t.W, t.H); _c.InputAssembler.InputLayout = null; _c.InputAssembler.PrimitiveTopology = PrimitiveTopology.TriangleList; Set(vs, ps); _c.Draw(3, 0); }
        private void Bind()
        {
            _c.VertexShader.SetConstantBuffer(0, _cb); _c.PixelShader.SetConstantBuffer(0, _cb); _c.VertexShader.SetConstantBuffer(1, _cbObj); _c.PixelShader.SetConstantBuffer(1, _cbObj); _c.VertexShader.SetSamplers(0, _samp); _c.PixelShader.SetSamplers(0, _samp);
            _c.VertexShader.SetShaderResources(0, _height); _c.VertexShader.SetShaderResource(3, _noise);
            _c.PixelShader.SetShaderResources(0, _height, _alb, _nrm, _noise, _shadowSrv, _land?.Srv, _sky?.Srv, _cloudA?.Srv, _cloudB?.Srv, null, _waveSrv, _impA, _impN, _normal, _flow, _vol);
        }

        // ── the sun over the day ────────────────────────────────────────────────────────────────────────────────────────────

        /// <summary>Direction to the sun at an hour of a summer day at this latitude (x east, y up, z south).</summary>
        public static Vector3 SunAt(double hour)
        {
            double lat = 42.49 * Math.PI / 180, dec = 21.5 * Math.PI / 180, a = (hour - 12.75) * 15 * Math.PI / 180; double y = Math.Sin(lat) * Math.Sin(dec) + Math.Cos(lat) * Math.Cos(dec) * Math.Cos(a), x = -Math.Cos(dec) * Math.Sin(a), n = Math.Cos(lat) * Math.Sin(dec) - Math.Sin(lat) * Math.Cos(dec) * Math.Cos(a);
            return Vector3.Normalize(new Vector3((float)x, (float)y, (float)-n));
        }
        /// <summary>From noon to sunset in 45 minutes and back, slowly: the light changes over tens of minutes and never jumps.</summary>
        public static double SlowDay(double seconds) { double t = seconds / 2700 % 2; if (t > 1) t = 2 - t; t = t * t * (3 - 2 * t); return 12 + 7.45 * t; }
        /// <summary>The hour for a test with a known length: the sunset is reached shortly before its end. Without an end the light goes there and back.</summary>
        public static double DayAt(double seconds, int minutes) => minutes <= 0 ? SlowDay(seconds) : SlowDay(2700 * Math.Min(1, seconds / (minutes * 60 * .92)));

        // ── a frame ─────────────────────────────────────────────────────────────────────────────────────────────────────────

        public void Render(RenderTargetView screen, double t, double hour, IReadOnlyList<HudQuad>? hud)
        {
            if (_hdr == null) throw new InvalidOperationException("Resize first"); Triangles = 0; Drawn = 0;
            KotorWorld.Camera(t, out var eye, out var at); if (EyeOverride is Vector3 eo) eye = eo; if (LookOverride is Vector3 lo) at = lo; eye.Y = Math.Max(eye.Y, _w.HeightAt(eye.X, eye.Z) + 6);
            var view = Matrix.LookAtRH(eye, at, Vector3.UnitY); float aspect = _winW / (float)_winH, fov = 46f * (float)Math.PI / 180; const float Near = .6f, Far = 60000; var proj = Matrix.PerspectiveFovRH(fov, aspect, Far, Near); var vp = view * proj; var fwd = Vector3.Normalize(at - eye);
            Vector3 sun = SunAt(hour); float up = KotorWorld.Smooth(-.02f, .05f, sun.Y);
            // the colour of the sunlight after its way through the air
            float air = 1 / (Math.Max(sun.Y, 0) + .15f * (float)Math.Pow(93.9 - Math.Acos(Math.Max(0, Math.Min(1, sun.Y))) * 180 / Math.PI, -1.253)); air = Math.Min(air, 38); var sc = new Vector3((float)Math.Exp(-.060 * air), (float)Math.Exp(-.118 * air), (float)Math.Exp(-.265 * air)) * 6.2f;
            float day = KotorWorld.Smooth(-.08f, .5f, sun.Y); var amb = new Vector3(.36f, .56f, .92f) * (.10f + .95f * day) + new Vector3(.34f, .22f, .16f) * (1 - KotorWorld.Smooth(.1f, .5f, sun.Y)) * day;
            _f = new Frame { Cam = new Vector4(eye, (float)(t % 36000)), Sun = new Vector4(sun, up), SunCol = new Vector4(sc, 0), SkyAmb = new Vector4(amb, 0), Horizon = new Vector4(Detail, 0, 0, 0), Splits = new Vector4(60, 260, 1500, Level.Forest), Mode = new Vector4(1, 0, 1, 0), Extra = new Vector4(.62f / (.30f + .70f * day), .10f, 1 - KotorWorld.Smooth(.02f, .22f, sun.Y), 1), Screen = new Vector4(_rw, _rh, 1f / _rw, 1f / _rh) };
            _f.B0 = KotorWorld.BoatAt(0, t); _f.B1 = KotorWorld.BoatAt(1, t); _f.B2 = KotorWorld.BoatAt(2, t); _f.B3 = KotorWorld.BoatAt(3, t); _boatTime = t; Vector4[] planes = Planes(vp);

            // shadows of the near things: three squares around the view, each larger and coarser
            var lightV = Matrix.LookAtRH(Vector3.Zero, -sun, Math.Abs(sun.Y) > .98f ? Vector3.UnitX : Vector3.UnitY); float[] rad = { _f.Splits.X, _f.Splits.Y, _f.Splits.Z }; var smat = new Matrix[3];
            for (int i = 0; i < 3; i++) { var c = eye + fwd * rad[i] * .55f; c.Y = Math.Min(c.Y, 40); var q = Vector3.TransformCoordinate(c, lightV); float tx = 2 * rad[i] / Level.Shadow; q.X = (float)Math.Floor(q.X / tx) * tx; q.Y = (float)Math.Floor(q.Y / tx) * tx; smat[i] = lightV * Matrix.OrthoOffCenterRH(q.X - rad[i], q.X + rad[i], q.Y - rad[i], q.Y + rad[i], -q.Z - 1500, -q.Z + 1500); }
            _f.S0 = smat[0]; _f.S1 = smat[1]; _f.S2 = smat[2];
            _c.ClearState(); Bind(); _c.Rasterizer.State = _rs; _c.OutputMerger.SetDepthStencilState(_dsNo); _c.OutputMerger.SetBlendState(_bOff); _f.VP = vp; _f.InvVP = Matrix.Invert(vp); Put(_cb, ref _f);
            _c.PixelShader.SetShaderResource(6, null); Full("SkyPS", _sky); _c.OutputMerger.SetRenderTargets((RenderTargetView?)null); _c.PixelShader.SetShaderResource(6, _sky.Srv);
            if (t - _landAt > 2 || t < _landAt || (sun - _landSun).Length() > .02f) { _landAt = t; _landSun = sun; _c.PixelShader.SetShaderResource(5, null); Full("LandPS", _land); _c.OutputMerger.SetRenderTargets((RenderTargetView?)null); _c.PixelShader.SetShaderResource(5, _land.Srv); }
            Clouds(t);
            if (up > 0)
            {
                _c.OutputMerger.SetDepthStencilState(_dsSh); _c.Rasterizer.State = _rsShadow; _c.PixelShader.SetShaderResource(4, null);
                for (int i = 0; i < 3; i++) { _f.VP = smat[i]; Put(_cb, ref _f); _c.ClearDepthStencilView(_shadowDsv[i], DepthStencilClearFlags.Depth, 1, 0); _c.OutputMerger.SetRenderTargets(_shadowDsv[i], (RenderTargetView?)null); _c.Rasterizer.SetViewport(0, 0, Level.Shadow, Level.Shadow); _c.InputAssembler.InputLayout = _lObj; Set("ShadowVS", null); Things(eye, Planes(smat[i]), i == 0 ? 200 : i == 1 ? 700 : Level.ShadowTrees, true, i); }
                _c.OutputMerger.SetRenderTargets((RenderTargetView?)null); _c.PixelShader.SetShaderResource(4, _shadowSrv); _c.Rasterizer.State = _rs;
            }
            else for (int i = 0; i < 3; i++) _c.ClearDepthStencilView(_shadowDsv[i], DepthStencilClearFlags.Depth, 1, 0);
            if (_waves.Take(t, out var wv)) { Fill(_wave, 0, wv, Waves.N * 8); _c.GenerateMips(_waveSrv); }

            // the world upside down, as the water shows it
            _f.VP = vp; _f.Mode.X = -1; _f.Screen = new Vector4(_mirror!.W, _mirror.H, 1f / _mirror.W, 1f / _mirror.H); Put(_cb, ref _f); _c.ClearDepthStencilView(_mirrorDsv, DepthStencilClearFlags.Depth, 0, 0); _c.OutputMerger.SetRenderTargets(_mirrorDsv, _mirror.Rtv); _c.Rasterizer.SetViewport(0, 0, _mirror.W, _mirror.H);
            var flip = planes.Select(p => new Vector4(p.X, -p.Y, p.Z, p.W)).ToArray(); World(eye, flip, Level.TreesInMirror ? Level.Forest * .7f : 400, 2.2f); _c.OutputMerger.SetRenderTargets((RenderTargetView?)null); _c.GenerateMips(_mirror.Srv);

            var main = _hdrMs ?? _hdr; _f.Mode.X = 1; _f.Screen = new Vector4(_rw, _rh, 1f / _rw, 1f / _rh); Put(_cb, ref _f); _c.ClearDepthStencilView(_dsv, DepthStencilClearFlags.Depth, 0, 0); _c.OutputMerger.SetRenderTargets(_dsv, main.Rtv); _c.Rasterizer.SetViewport(0, 0, _rw, _rh);
            World(eye, planes, Level.Forest, 1);
            _c.OutputMerger.SetDepthStencilState(_dsR); _c.OutputMerger.SetBlendState(_bAlpha); _c.PixelShader.SetShaderResource(9, _mirror.Srv); _c.InputAssembler.InputLayout = null; Set("WaterVS", "WaterPS"); _c.Draw(6, 0); _c.PixelShader.SetShaderResource(9, null);
            _c.OutputMerger.SetRenderTargets((RenderTargetView?)null); if (_hdrMs != null) _c.ResolveSubresource(_hdrMs.Tex, 0, _hdr.Tex, 0, Format.R16G16B16A16_Float);

            // soft shadows where things meet, then the glow and the picture for the screen
            _c.OutputMerger.SetDepthStencilState(_dsNo); _c.OutputMerger.SetBlendState(_bOff); ObjCb(Vector4.Zero, new Vector4(_rw, _rh, 0, 0)); _c.PixelShader.SetShaderResource(0, _depthSrv); Full(_ms > 1 ? "AoMsPS" : "AoPS", _ao); _c.OutputMerger.SetRenderTargets((RenderTargetView?)null);
            _c.OutputMerger.SetDepthStencilState(_dsNo); _c.OutputMerger.SetBlendState(_bOff); Target src = _hdr;
            for (int i = 0; i < _bloom.Count; i++) { ObjCb(new Vector4(.5f / src.W, .5f / src.H, i == 0 ? 1 : 0, _f.Extra.X), Vector4.Zero); _c.PixelShader.SetShaderResource(0, null); _c.OutputMerger.SetRenderTargets(_bloom[i].Rtv); _c.PixelShader.SetShaderResource(0, src.Srv); Full("DownPS", _bloom[i]); src = _bloom[i]; }
            _c.OutputMerger.SetBlendState(_bAdd); for (int i = _bloom.Count - 1; i > 0; i--) { _c.PixelShader.SetShaderResource(0, null); _c.OutputMerger.SetRenderTargets(_bloom[i - 1].Rtv); ObjCb(new Vector4(1f / _bloom[i].W, 1f / _bloom[i].H, 0, 0), Vector4.Zero); _c.PixelShader.SetShaderResource(0, _bloom[i].Srv); Full("UpPS", _bloom[i - 1]); }
            _c.OutputMerger.SetBlendState(_bOff); _c.OutputMerger.SetRenderTargets(screen); _c.Rasterizer.SetViewport(0, 0, _winW, _winH); _c.PixelShader.SetShaderResource(0, _hdr.Srv); _c.PixelShader.SetShaderResource(1, _bloom[0].Srv); _c.PixelShader.SetShaderResource(2, _ao.Srv); ObjCb(new Vector4(1f / _ao.W, 1f / _ao.H, 0, 0), Vector4.Zero); _c.InputAssembler.InputLayout = null; Set("FsVS", "TonePS"); _c.Draw(3, 0);
            if (hud != null && hud.Count > 0)
            {
                _f.Screen = new Vector4(_winW, _winH, 1f / _winW, 1f / _winH); Put(_cb, ref _f); _c.OutputMerger.SetBlendState(_bHud); Set("HudVS", "HudPS");
                foreach (var q in hud) { ObjCb(q.Place, q.Part); _c.PixelShader.SetShaderResource(0, q.Picture); _c.Draw(6, 0); }
            }
            _c.PixelShader.SetShaderResources(0, null, null); _c.OutputMerger.SetRenderTargets((RenderTargetView?)null);
        }

        /// <summary>The clouds are drawn around the whole sky into a picture, a slice per frame; two pictures are blended, so the slow drift never jumps.</summary>
        private void Clouds(double t)
        {
            const int Slices = 48; const double Period = 6; _c.Rasterizer.State = _rsSc; _c.PixelShader.SetShaderResources(7, null, null);
            void Slice(Target q, int a, int b) { int w = q.W / Slices; _c.Rasterizer.SetScissorRectangle(a * w, 0, b * w + (b == Slices ? q.W : 0), q.H); Full("CloudPS", q); }
            if (_cloudStep < 0 || t < _cloudBlendFrom || t - _cloudBlendFrom > Period * 4) { Slice(_cloudA, 0, Slices); Slice(_cloudB, 0, Slices); _cloudStep = 0; _cloudBlendFrom = t; }
            // A is on its way out, B on its way in; the third state (drawing the next one) uses the one that is no longer visible
            double k = (t - _cloudBlendFrom) / Period; if (k >= 1) { var x = _cloudA; _cloudA = _cloudB; _cloudB = x; _cloudBlendFrom = t; _cloudStep = 0; k = 0; }
            // first half: only A is shown and B is redrawn; second half: B fades in
            int want = (int)Math.Min(Slices, Math.Ceiling(k * 2 * Slices)); if (want > _cloudStep) { Slice(_cloudB, _cloudStep, want); _cloudStep = want; }
            _f.Mode.W = (float)Math.Max(0, k * 2 - 1); _c.OutputMerger.SetRenderTargets((RenderTargetView?)null); _c.PixelShader.SetShaderResources(7, _cloudA.Srv, _cloudB.Srv); _c.Rasterizer.State = _rs;
        }

        private void World(Vector3 eye, Vector4[] planes, float forest, float coarse)
        {
            _c.OutputMerger.SetDepthStencilState(_dsW); _c.OutputMerger.SetBlendState(_bA2C); _c.InputAssembler.InputLayout = _lObj; Set("ObjVS", "ObjPS"); Things(eye, planes, forest, false, 0);
            _c.OutputMerger.SetBlendState(_bOff); Terrain(eye, planes, coarse); _c.InputAssembler.InputLayout = null; Set("FsVS", "BackPS"); _c.OutputMerger.SetDepthStencilState(_dsR); _c.Draw(3, 0);
        }

        private static Vector4[] Planes(Matrix m)
        {
            Vector4 P(float a, float b, float c, float d) { float l = (float)Math.Sqrt(a * a + b * b + c * c); return new Vector4(a / l, b / l, c / l, d / l); }
            return new[] { P(m.M14 + m.M11, m.M24 + m.M21, m.M34 + m.M31, m.M44 + m.M41), P(m.M14 - m.M11, m.M24 - m.M21, m.M34 - m.M31, m.M44 - m.M41), P(m.M14 + m.M12, m.M24 + m.M22, m.M34 + m.M32, m.M44 + m.M42), P(m.M14 - m.M12, m.M24 - m.M22, m.M34 - m.M32, m.M44 - m.M42) };
        }
        private static bool Inside(Vector4[] p, Vector3 c, float r) { foreach (var q in p) if (q.X * c.X + q.Y * c.Y + q.Z * c.Z + q.W < -r) return false; return true; }

        private float Detail => Level.Msaa >= 4 ? 1500 : 900;
        private void Terrain(Vector3 eye, Vector4[] planes, float coarse)
        {
            const float Root = KotorWorld.Size; int n = 0; float baseR = Detail / coarse;   // smallest squares: 384 m, 12 m between points — as fine as the relief itself
            void Node(float x, float z, float size, int lod)
            {
                float r = baseR * (1 << lod); float dx = Math.Max(0, Math.Max(x - eye.X, eye.X - x - size)), dz = Math.Max(0, Math.Max(z - eye.Z, eye.Z - z - size)); float dist = (float)Math.Sqrt(dx * dx + dz * dz);
                if (!Inside(planes, new Vector3(x + size / 2, 600, z + size / 2), (float)Math.Sqrt(size * size / 2 + 1250f * 1250f))) return;
                if (lod == 0 || dist > r * .5f) { if (n < MaxNodes) _nodeList[n++] = new Vector4(x, z, size, r); return; }
                float h = size / 2; Node(x, z, h, lod - 1); Node(x + h, z, h, lod - 1); Node(x, z + h, h, lod - 1); Node(x + h, z + h, h, lod - 1);
            }
            Node(-Root / 2, -Root / 2, Root, 6); if (n == 0) return;
            _c.MapSubresource(_nodes, MapMode.WriteDiscard, MapFlags.None, out DataStream s); s.WriteRange(_nodeList, 0, n); _c.UnmapSubresource(_nodes, 0); s.Dispose();
            _c.InputAssembler.InputLayout = _lTerr; _c.InputAssembler.PrimitiveTopology = PrimitiveTopology.TriangleList; _c.InputAssembler.SetVertexBuffers(0, new VertexBufferBinding(_grid, 8, 0), new VertexBufferBinding(_nodes, 16, 0)); _c.InputAssembler.SetIndexBuffer(_gridIdx, Format.R16_UInt, 0); Set("TerrVS", "TerrPS"); _c.DrawIndexedInstanced(_gridCount, n, 0, 0, 0); Triangles += _gridCount / 3 * n;
        }

        // instances by what they are drawn with; the lists live between frames, so nothing is allocated while flying
        private readonly List<Item>[] _h0 = Lists(30), _h1 = Lists(30), _b = Lists(2); private readonly List<Item> _imp = new List<Item>(); private double _boatTime;
        private static List<Item>[] Lists(int n) => Enumerable.Range(0, n).Select(_ => new List<Item>()).ToArray();

        private void Things(Vector3 eye, Vector4[] planes, float forest, bool shadow, int cascade)
        {
            foreach (var l in _h0) l.Clear(); foreach (var l in _h1) l.Clear(); foreach (var l in _b) l.Clear(); _imp.Clear();
            foreach (var h in _w.Houses)
            {
                float dx = h.X - eye.X, dz = h.Z - eye.Z, d2 = dx * dx + dz * dz; if (shadow && d2 > 2400f * 2400f) continue; if (!Inside(planes, new Vector3(h.X, h.Y + 5, h.Z), 14)) continue; var it = h; it.Kind = 1; (d2 < 520 * 520 && cascade < 2 ? _h0 : _h1)[(int)h.Extra].Add(it);
            }
            foreach (var b in _w.Boats) if (Inside(planes, new Vector3(b.X, 2, b.Z), 12)) _b[(int)b.Extra].Add(b);
            for (int i = 0; i < 4; i++) { var q = KotorWorld.BoatAt(i, _boatTime); if (Inside(planes, new Vector3(q.X, 2, q.Y), 14)) _b[i % 3 == 0 ? 0 : 1].Add(new Item { X = q.X, Z = q.Y, Rot = (float)Math.Atan2(-q.W, q.Z), Scale = i == 0 ? 1.35f : 1.1f, Tint = .2f + i * .2f, Kind = 2 }); }
            if (forest > 0)
                foreach (var p in _w.Forest)
                {
                    float d = (float)Math.Sqrt((p.Center.X - eye.X) * (p.Center.X - eye.X) + (p.Center.Z - eye.Z) * (p.Center.Z - eye.Z)); if (d - p.Radius > forest || !Inside(planes, p.Center, p.Radius)) continue; bool all = d + p.Radius < forest * .8f;
                    foreach (var a in p.Trees)
                    {
                        if (!all) { float dx = a.X - eye.X, dz = a.Z - eye.Z, e = (float)Math.Sqrt(dx * dx + dz * dz) / forest; if (e > .8f + a.Tint * .2f) continue; }   // the wood thins out towards its edge instead of ending in a line
                        int k = (int)a.Extra; var it = a; it.Kind = _impSize[k]; it.Extra = k; _imp.Add(it);
                    }
                }
            int n = 0; int Add(List<Item> l) { int at = n; int c = Math.Min(l.Count, MaxInst - n - 40); if (c > 0) { l.CopyTo(0, _scratch, n, c); n += c; } return at; }
            var order = new List<(Mesh M, int First, int Count)>(); void Q(string name, List<Item> l) { if (l.Count == 0) return; int at = Add(l); order.Add((_mesh[name], at, n - at)); }
            void One(string name, float x, float y, float z, float rot, float r) { if (!Inside(planes, new Vector3(x, y + 8, z), r)) return; _scratch[n] = new Item { X = x, Y = y, Z = z, Scale = 1, Rot = rot, Tint = .31f, Kind = 3 }; order.Add((_mesh[name], n++, 1)); }
            One("gospa", KotorWorld.Gospa.X, 0, KotorWorld.Gospa.Y, 0, 60); One("djordje", KotorWorld.Djordje.X, 0, KotorWorld.Djordje.Y, 0, 90); One("nikola", _w.Tower.X, _w.Tower.Y, _w.Tower.Z, _w.Tower.W, 70); One("quay", 0, 0, 0, 0, 9000);
            for (int i = 0; i < _h0.Length; i++) { Q("h" + i + "_0", _h0[i]); Q("h" + i + "_1", _h1[i]); } for (int i = 0; i < 2; i++) Q("boat" + i, _b[i]);
            int im = Add(_imp), ic = n - im; if (n == 0) return; Upload(n); Drawn += n; foreach (var o in order) DrawMesh(o.M, o.Count, o.First);
            if (ic > 0) { _c.InputAssembler.InputLayout = _lImp; _c.InputAssembler.SetVertexBuffers(1, new VertexBufferBinding(_inst, 32, 0)); if (shadow) Set("ImpShVS", "ImpShPS"); else Set("ImpVS", "ImpPS"); _c.DrawInstanced(6, ic, 0, im); Triangles += ic * 2; }
        }

        public void Dispose() { _waves.Dispose(); foreach (var x in _sized) x?.Dispose(); _sized.Clear(); for (int i = _own.Count - 1; i >= 0; i--) _own[i]?.Dispose(); _own.Clear(); }
    }

    /// <summary>
    /// The surface of the water: a few thousand waves of every length from 60 m patches down to ripples, each moving at the speed real
    /// water gives it, added together on the processor about 30 times a second on its own thread. Slopes only — the bay is calm.
    /// </summary>
    internal sealed class Waves : IDisposable
    {
        public const int N = 256; private const float Patch = 61; private readonly Vector2[] _h0 = new Vector2[N * N]; private readonly float[] _w = new float[N * N]; private readonly Half4[][] _buf = { new Half4[N * N], new Half4[N * N] }; private int _ready = -1; private readonly object _lock = new object(); private Thread? _th; private volatile bool _stop; private double _t; private readonly AutoResetEvent _go = new AutoResetEvent(false);
        public Waves()
        {
            var r = new Random(7); double G() { double a = 1 - r.NextDouble(), b = r.NextDouble(); return Math.Sqrt(-2 * Math.Log(a)) * Math.Cos(6.283185 * b); } double sum = 0;
            for (int y = 0; y < N; y++) for (int x = 0; x < N; x++)
                {
                    int i = x < N / 2 ? x : x - N, j = y < N / 2 ? y : y - N; double kx = i * 2 * Math.PI / Patch, ky = j * 2 * Math.PI / Patch, k = Math.Sqrt(kx * kx + ky * ky); if (k < 1e-6 || Math.Abs(i) > N / 2 - 4 || Math.Abs(j) > N / 2 - 4) continue;
                    double c = (kx * .83 + ky * .56) / k, L = 3.6 * 3.6 / 9.81; double p = Math.Exp(-1 / (k * L * k * L)) / Math.Pow(k, 4) * (.22 + .78 * c * c) * (c < 0 ? .35 : 1) * Math.Exp(-k * k * .0016); double a = Math.Sqrt(p / 2); _h0[y * N + x] = new Vector2((float)(G() * a), (float)(G() * a)); _w[y * N + x] = (float)Math.Sqrt(9.81 * k * (1 + k * k * 7.4e-6)); sum += p * k * k * 2;
                }
            float s = (float)(.105 / Math.Sqrt(sum)); for (int i = 0; i < _h0.Length; i++) _h0[i] *= s;
        }
        public void Start() { _th = new Thread(Loop) { IsBackground = true, Name = "SMDWin-Waves" }; _th.Start(); }
        /// <summary>The newest finished surface, once; asks for the next one.</summary>
        public bool Take(double t, out Half4[] data)
        {
            if (_th == null) Start(); lock (_lock) { _t = t; data = _buf[0]; } int r = Interlocked.Exchange(ref _ready, -1); if (r < 0) { if (_first) { _go.Set(); while (_ready < 0 && !_stop) Thread.Sleep(1); r = Interlocked.Exchange(ref _ready, -1); _first = false; } else return false; }
            data = _buf[Math.Max(r, 0)]; _cur = 1 - Math.Max(r, 0); _go.Set(); return true;
        }
        private bool _first = true; private int _cur;
        private void Loop()
        {
            var a = new Vector2[N * N];
            while (!_stop)
            {
                _go.WaitOne(500); if (_stop) return; if (_ready >= 0) continue; double t; lock (_lock) t = _t; int cur = _cur; var o = _buf[cur];
                for (int y = 0; y < N; y++) for (int x = 0; x < N; x++)
                    {
                        int k = y * N + x, m = ((N - y) % N) * N + (N - x) % N; float w = _w[k]; if (w == 0) { a[k] = Vector2.Zero; continue; } double ph = w * t; float c = (float)Math.Cos(ph), s = (float)Math.Sin(ph); var p = _h0[k]; var q = _h0[m];
                        float hr = p.X * c + p.Y * s + q.X * c + q.Y * s, hi = p.Y * c - p.X * s - q.Y * c + q.X * s;   // h(k,t), its mirror wave added
                        float kx = (x < N / 2 ? x : x - N) * 6.2831853f / Patch, ky = (y < N / 2 ? y : y - N) * 6.2831853f / Patch; a[k] = new Vector2(-hi * kx - hr * ky, hr * kx - hi * ky);   // i·h·(kx + i·ky): both slopes in one transform
                    }
                for (int y = 0; y < N; y++) Fft(a, y * N, 1); for (int x = 0; x < N; x++) Fft(a, x, N);
                for (int i = 0; i < a.Length; i++) { var v = a[i]; o[i] = new Half4(v.X, v.Y, v.X * v.X, v.Y * v.Y); }
                _ready = cur;
            }
        }
        private static readonly Vector2[] Tw = Enumerable.Range(0, N / 2).Select(i => new Vector2((float)Math.Cos(6.283185307179586 * i / N), (float)Math.Sin(6.283185307179586 * i / N))).ToArray();
        private static void Fft(Vector2[] a, int o, int st)
        {
            for (int i = 1, j = 0; i < N; i++) { int bit = N >> 1; for (; (j & bit) != 0; bit >>= 1) j ^= bit; j ^= bit; if (i < j) { var t = a[o + i * st]; a[o + i * st] = a[o + j * st]; a[o + j * st] = t; } }
            for (int len = 2; len <= N; len <<= 1) { int h = len / 2, step = N / len; for (int i = 0; i < N; i += len) for (int k = 0; k < h; k++) { var w = Tw[k * step]; int p = o + (i + k) * st, q = o + (i + k + h) * st; var u = a[p]; var v = a[q]; float x = v.X * w.X - v.Y * w.Y, y = v.X * w.Y + v.Y * w.X; a[p] = new Vector2(u.X + x, u.Y + y); a[q] = new Vector2(u.X - x, u.Y - y); } }
        }
        public void Dispose() { _stop = true; _go.Set(); }
    }
}

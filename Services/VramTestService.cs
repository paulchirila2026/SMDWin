using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using SharpDX.Direct3D;
using SharpDX.Direct3D11;
using SharpDX.DXGI;
using D3D11Device = SharpDX.Direct3D11.Device;

namespace SMDWin.Services
{
    /// <summary>
    /// 21.12: video memory test. On the chosen hardware graphics card it fills blocks of 64 MB of video memory with known
    /// patterns (the block's own offsets, their inverse, alternating 0x55 / 0xAA), has the card copy each block to a second
    /// block inside its memory, reads both back and compares every word. Every wrong word is an error; the first addresses
    /// are kept. Never runs on the software renderer (that would test system RAM).
    /// </summary>
    public static class VramTestService
    {
        public sealed class Result
        {
            public string Adapter = "";
            public long TestedMB;
            public long TargetMB;
            public int Passes;
            public long Errors;
            public List<string> FirstErrors = new();
            public bool Cancelled;
            public string? Unavailable;   // why it could not run
            public bool Passed => Unavailable == null && !Cancelled && Errors == 0 && TestedMB > 0;
        }

        private const int BlockBytes = 64 * 1024 * 1024;
        private const int Words = BlockBytes / 4;

        public static Task<Result> RunAsync(string? adapterName, IProgress<(long DoneMB, long TotalMB)>? progress, CancellationToken ct) =>
            Task.Run(() => Run(adapterName, progress, ct));

        private static Result Run(string? adapterName, IProgress<(long, long)>? progress, CancellationToken ct)
        {
            var res = new Result();
            Adapter1? adapter = null;
            try
            {
                using (var f = new Factory1())
                {
                    for (int i = 0; i < f.GetAdapterCount1(); i++)
                    {
                        var a = f.GetAdapter1(i);
                        var d = a.Description1;
                        bool hw = (d.Flags & AdapterFlags.Software) == 0 && d.VendorId != 0x1414;
                        bool match = adapterName == null || string.Equals(d.Description.Trim(), adapterName, StringComparison.OrdinalIgnoreCase);
                        if (hw && match && (adapter == null || (long)d.DedicatedVideoMemory > (long)adapter.Description1.DedicatedVideoMemory))
                        { adapter?.Dispose(); adapter = a; }
                        else a.Dispose();
                    }
                }
                if (adapter == null) { res.Unavailable = "no hardware graphics card (only the software renderer)"; return res; }
                res.Adapter = adapter.Description1.Description.Trim();
                long dedicatedMB = (long)adapter.Description1.DedicatedVideoMemory / (1024 * 1024);
                // integrated graphics have little or no dedicated memory: test 512 MB of what it uses
                res.TargetMB = dedicatedMB >= 1024 ? (long)(dedicatedMB * 0.7) : 512;

                using var device = new D3D11Device(adapter, DeviceCreationFlags.None, FeatureLevel.Level_11_0, FeatureLevel.Level_10_1, FeatureLevel.Level_10_0);
                var ctx = device.ImmediateContext;
                var defDesc = new BufferDescription { SizeInBytes = BlockBytes, Usage = ResourceUsage.Default, BindFlags = BindFlags.ShaderResource };
                var stDesc = new BufferDescription { SizeInBytes = BlockBytes, Usage = ResourceUsage.Staging, CpuAccessFlags = CpuAccessFlags.Read };
                using var staging = new SharpDX.Direct3D11.Buffer(device, stDesc);

                // the blocks stay allocated together, so the whole target is in video memory at once
                var blocks = new List<SharpDX.Direct3D11.Buffer>();
                try
                {
                    long want = res.TargetMB / 64;
                    for (long b = 0; b < want && !ct.IsCancellationRequested; b++)
                    {
                        try { blocks.Add(new SharpDX.Direct3D11.Buffer(device, defDesc)); }
                        catch (Exception ex) { AppLogger.Info("VRAM test: stopped allocating at {0} MB ({1})", blocks.Count * 64, ex.Message); break; }
                    }
                    if (blocks.Count < 2) { res.Unavailable = "could not reserve video memory"; return res; }
                    long total = blocks.Count * 64L * 3;
                    var pattern = new uint[Words];
                    var gate = new uint[Words];
                    for (int pass = 0; pass < 3 && !ct.IsCancellationRequested; pass++)
                    {
                        for (int b = 0; b < blocks.Count && !ct.IsCancellationRequested; b++)
                        {
                            Fill(pattern, pass, b);
                            var h = GCHandle.Alloc(pattern, GCHandleType.Pinned);
                            try { ctx.UpdateSubresource(new SharpDX.DataBox(h.AddrOfPinnedObject()), blocks[b]); }
                            finally { h.Free(); }
                        }
                        // the card copies every block onto the next one (a write and a read inside video memory), then the
                        // blocks are read back: each must hold the pattern of the block before it
                        int n = blocks.Count;
                        for (int b = n - 1; b >= 1; b--) ctx.CopyResource(blocks[b - 1], blocks[b]);
                        for (int b = 0; b < n && !ct.IsCancellationRequested; b++)
                        {
                            Fill(pattern, pass, b == 0 ? 0 : b - 1);
                            ctx.CopyResource(blocks[b], staging);
                            var box = ctx.MapSubresource(staging, 0, MapMode.Read, SharpDX.Direct3D11.MapFlags.None);
                            try
                            {
                                Marshal.Copy(box.DataPointer, (int[])(object)gate, 0, Words);
                            }
                            finally { ctx.UnmapSubresource(staging, 0); }
                            for (int w = 0; w < Words; w++)
                            {
                                if (gate[w] == pattern[w]) continue;
                                res.Errors++;
                                if (res.FirstErrors.Count < 10)
                                    res.FirstErrors.Add($"block {b} offset 0x{(long)w * 4:X8}: read 0x{gate[w]:X8}, expected 0x{pattern[w]:X8} (pass {pass + 1})");
                            }
                            res.TestedMB += 64;
                            progress?.Report((res.TestedMB, total));
                        }
                        res.Passes = pass + 1;
                    }
                    res.TestedMB /= Math.Max(1, res.Passes);   // memory covered, not MB read
                }
                finally { foreach (var b in blocks) b.Dispose(); }
                res.Cancelled = ct.IsCancellationRequested;
            }
            catch (SharpDX.SharpDXException ex) when (ex.ResultCode == SharpDX.DXGI.ResultCode.DeviceRemoved || ex.ResultCode == SharpDX.DXGI.ResultCode.DeviceReset)
            {
                res.Errors++;
                res.FirstErrors.Add("the graphics driver reset during the test (device removed)");
            }
            catch (Exception ex) { res.Unavailable = ex.Message; AppLogger.Warning(ex, "VRAM test"); }
            finally { adapter?.Dispose(); }
            AppLogger.Info("VRAM test on {0}: {1} MB of {2} MB, {3} passes, {4} errors{5}", res.Adapter, res.TestedMB, res.TargetMB, res.Passes, res.Errors,
                res.FirstErrors.Count > 0 ? " · " + string.Join(" | ", res.FirstErrors) : "");
            return res;
        }

        /// <summary>Pass 1: each word holds its own address (finds swapped or stuck address lines); pass 2: the inverse; pass 3:
        /// alternating 0x55555555 / 0xAAAAAAAA (neighbouring bits in opposite states).</summary>
        private static void Fill(uint[] p, int pass, int block)
        {
            uint baseAddr = (uint)block * (uint)Words;
            for (int w = 0; w < p.Length; w++)
                p[w] = pass switch
                {
                    0 => baseAddr + (uint)w,
                    1 => ~(baseAddr + (uint)w),
                    _ => (w & 1) == 0 ? 0x55555555u : 0xAAAAAAAAu,
                };
        }
    }
}

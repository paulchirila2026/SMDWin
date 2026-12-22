using System;
using System.Runtime.InteropServices;

namespace SMDWin.Services
{
    /// <summary>
    /// A large block for the memory tests, taken straight from Windows and given back the moment the test ends.
    /// As .NET arrays these blocks stayed with the program: after the memory test SMD Win kept 0.7 – 1.8 GB on four of the five
    /// PCs of 22.12, with about 100 MB really in use — on a laptop with 4 GB everything else became slow.
    /// </summary>
    internal sealed unsafe class TestMemory<T> : IDisposable where T : unmanaged
    {
        private T* _p;
        public int Length { get; }

        /// <summary>Throws <see cref="OutOfMemoryException"/> when Windows cannot give the block, like an array.</summary>
        public TestMemory(int length)
        {
            if (length <= 0) throw new ArgumentOutOfRangeException(nameof(length));
            _p = (T*)TestMemoryNative.VirtualAlloc(IntPtr.Zero, (nuint)length * (nuint)sizeof(T), TestMemoryNative.MEM_COMMIT | TestMemoryNative.MEM_RESERVE, TestMemoryNative.PAGE_READWRITE);
            if (_p == null) throw new OutOfMemoryException($"VirtualAlloc: {(long)length * sizeof(T) >> 20} MB, error {Marshal.GetLastWin32Error()}");
            Length = length;
        }

        /// <summary>The block as a span: taken once before a loop, and inside each thread's own lambda.</summary>
        public Span<T> Span => _p == null ? throw new ObjectDisposedException(nameof(TestMemory<T>)) : new Span<T>(_p, Length);

        public void Dispose() { Free(); GC.SuppressFinalize(this); }
        ~TestMemory() => Free();

        private void Free()
        {
            if (_p == null) return;
            TestMemoryNative.VirtualFree((IntPtr)_p, 0, TestMemoryNative.MEM_RELEASE);
            _p = null;
        }

    }

    // DllImport is not allowed inside a generic class
    internal static class TestMemoryNative
    {
        internal const uint MEM_COMMIT = 0x1000, MEM_RESERVE = 0x2000, MEM_RELEASE = 0x8000, PAGE_READWRITE = 0x04;
        [DllImport("kernel32.dll", SetLastError = true)] internal static extern IntPtr VirtualAlloc(IntPtr address, nuint size, uint type, uint protect);
        [DllImport("kernel32.dll", SetLastError = true)] internal static extern bool VirtualFree(IntPtr address, nuint size, uint type);
    }
}

using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

namespace ViloTweaks;

/// Automatic test in its own process: a small shooter-like scene that is limited by the processor, as competitive shooters are.
/// Built like CS2: a main thread reads input and simulates with worker threads, a separate render thread sends the draw calls one frame later,
/// and 64 times per second a game tick adds a block of extra work. Every four seconds: two calm, one with a firefight, one with smokes.
/// A second thread creates input events (movement of zero pixels) and the time until the frame using them is handed over is measured.
public static unsafe class BenchScene
{
    public const int WarmUp = 5, Measure = 36;
    public const int Version = 2;      // results of different versions cannot be compared
    const int Cycle = 4;               // seconds; the measured time is a multiple of it
    const double TickMs = 1000.0 / 64;
    const int Boxes = 2600, Players = 64, Workers = 3, Rays = 146, TickRays = 150, Reads = 3300, TickReads = 4400, MemWords = 6 * 1024 * 1024;   // 48 MB, larger than most caches

    // ---------------------------------------------------------------- Windows
    delegate IntPtr WndProc(IntPtr h, uint m, IntPtr w, IntPtr l);
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct WNDCLASS { public uint Style; public IntPtr Proc; public int A, B; public IntPtr Inst, Icon, Cursor, Back; public string Menu, Name; }
    [StructLayout(LayoutKind.Sequential)] struct MSG { public IntPtr H; public uint M; public IntPtr W, L; public uint T; public int X, Y, P; }
    [StructLayout(LayoutKind.Sequential)] struct RID { public ushort Page, Usage; public uint Flags; public IntPtr H; }
    [StructLayout(LayoutKind.Sequential)] struct RIH { public uint Type, Size; public IntPtr Device, W; }
    [StructLayout(LayoutKind.Sequential)] struct INPUT { public uint Type; int _pad; public int X, Y; public uint Data, Flags, Time; public IntPtr Extra; }
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern ushort RegisterClassW(ref WNDCLASS c);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateWindowExW(uint ex, string cls, string name, uint style, int x, int y, int w, int h, IntPtr p, IntPtr m, IntPtr i, IntPtr l);
    [DllImport("user32.dll")] static extern bool DestroyWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int c);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr DefWindowProcW(IntPtr h, uint m, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] static extern bool PeekMessageW(out MSG m, IntPtr h, uint a, uint b, uint r);
    [DllImport("user32.dll")] static extern IntPtr DispatchMessageW(ref MSG m);
    [DllImport("user32.dll")] static extern bool RegisterRawInputDevices(RID[] d, int n, int s);
    [DllImport("user32.dll")] static extern int GetRawInputData(IntPtr h, uint cmd, void* data, ref int size, int header);
    [DllImport("user32.dll")] static extern uint SendInput(uint n, ref INPUT i, int s);
    [DllImport("user32.dll")] static extern int GetSystemMetrics(int i);
    [DllImport("user32.dll")] static extern int ShowCursor(bool b);
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();

    // ---------------------------------------------------------------- Direct3D 11, called directly
    [StructLayout(LayoutKind.Sequential)] struct SCD { public int W, H, Rn, Rd, Fmt, So, Sc, Sm, Sq, Use, Cnt; public IntPtr Wnd; public int Win, Swap, Flags; }
    [DllImport("d3d11.dll")] static extern int D3D11CreateDeviceAndSwapChain(IntPtr a, int t, IntPtr s, int f, IntPtr l, int n, int v, ref SCD d, out IntPtr sc, out IntPtr dev, IntPtr fl, out IntPtr ctx);
    [DllImport("d3dcompiler_47.dll")] static extern int D3DCompile(byte[] src, nint len, string name, IntPtr def, IntPtr inc, string entry, string target, int f1, int f2, out IntPtr code, out IntPtr err);
    static void* Fn(IntPtr o, int i) => (*(void***)o)[i];
    static void Ok(int hr, string what) { if (hr < 0) throw new InvalidOperationException($"The graphics card could not start the test ({what}, {hr:X8})."); }

    const string Shader = """
        cbuffer C : register(b0) { float4x4 vp; float4 pos; float4 size; float4 col; };
        struct V { float4 p : SV_Position; float3 n : N; float3 w : W; float4 c : C; };
        V vs(uint id : SV_VertexID) {
          static const float3 N[6] = { float3(1,0,0), float3(-1,0,0), float3(0,1,0), float3(0,-1,0), float3(0,0,1), float3(0,0,-1) };
          static const float2 Q[6] = { float2(-1,-1), float2(1,-1), float2(1,1), float2(-1,-1), float2(1,1), float2(-1,1) };
          float3 n = N[id / 6]; float2 q = Q[id % 6]; float3 a = abs(n.y) > .5 ? float3(1,0,0) : float3(0,1,0); float3 b = cross(n, a);
          V o; o.w = pos.xyz + (n + a * q.x + b * q.y) * size.xyz; o.p = mul(vp, float4(o.w, 1)); o.n = n; o.c = col; return o; }
        float4 ps(V i) : SV_Target {
          float l = .25 + .75 * saturate(dot(i.n, normalize(float3(.4, .8, .3)))); float2 g = abs(frac(i.w.xz * .5) - .5);
          float d = saturate(1 - i.p.w / 90); return float4((i.c.rgb * l + (max(g.x, g.y) > .48 ? .08 : 0)) * d + float3(.03, .01, .05), i.c.a); }
        """;

    static IntPtr Compile(string entry, string target, out nint size)
    {
        var src = Encoding.ASCII.GetBytes(Shader);
        Ok(D3DCompile(src, src.Length, null, 0, 0, entry, target, 0, 0, out var blob, out _), "shader " + entry);
        size = ((delegate* unmanaged<IntPtr, nint>)Fn(blob, 4))(blob);
        return ((delegate* unmanaged<IntPtr, IntPtr>)Fn(blob, 3))(blob);
    }

    [StructLayout(LayoutKind.Sequential)] struct Cb { public Matrix4x4 Vp; public Vector4 Pos, Size, Col; }

    struct Drawer
    {
        public IntPtr Ctx, Cb; public void** Mapped; public Matrix4x4 Vp;
        public delegate* unmanaged<IntPtr, IntPtr, uint, int, uint, void**, int> Map;
        public delegate* unmanaged<IntPtr, IntPtr, uint, void> Unmap;
        public delegate* unmanaged<IntPtr, uint, uint, void> Draw;
        public void Box(Vector3 p, Vector3 s, Vector4 c)
        {
            if (Map(Ctx, Cb, 0, 4, 0, Mapped) < 0) return;
            *(BenchScene.Cb*)Mapped[0] = new BenchScene.Cb { Vp = Vp, Pos = new Vector4(p, 1), Size = new Vector4(s, 0), Col = c };
            Unmap(Ctx, Cb, 0); Draw(Ctx, 36, 0);
        }
    }

    // ---------------------------------------------------------------- simulation
    static readonly Vector3[] _min = new Vector3[Boxes], _max = new Vector3[Boxes], _players = new Vector3[Players];
    static readonly long[] _mem = new long[MemWords];
    static readonly float[] _sink = new float[64];
    static double _time;

    /// Line of sight checks and scattered memory reads, the typical work of a game server tick.
    static void Simulate(int part, int parts, bool tick, bool fight)
    {
        int rays = Rays + (tick ? fight ? TickRays * 4 / 3 : TickRays : 0), reads = Reads + (tick ? fight ? TickReads * 4 / 3 : TickReads : 0);
        float hit = 0; long sum = 0; uint r = (uint)(part * 7919 + (int)(_time * 1000)) | 1;
        for (int p = part; p < Players; p += parts)
        {
            var o = _players[p];
            for (int k = 0; k < rays; k++)
            {
                float a = k * 0.2417f + (float)_time + p;
                var inv = new Vector3(1 / (MathF.Cos(a) + 1e-4f), 1 / (0.05f * MathF.Sin(a * 3) + 1e-4f), 1 / (MathF.Sin(a) + 1e-4f));
                float best = 1e9f;
                for (int b = k % 8; b < Boxes; b += 8)
                {
                    var t1 = (_min[b] - o) * inv; var t2 = (_max[b] - o) * inv;
                    var lo = Vector3.Min(t1, t2); var hi = Vector3.Max(t1, t2);
                    float n = MathF.Max(lo.X, MathF.Max(lo.Y, lo.Z)), f = MathF.Min(hi.X, MathF.Min(hi.Y, hi.Z));
                    if (n <= f && f > 0 && n < best) best = n;
                }
                hit += best;
            }
            for (int m = 0; m < reads / 4; m++) { r ^= r << 13; r ^= r >> 17; r ^= r << 5; sum += _mem[r % MemWords]; }
        }
        _sink[part * 16 % 64] = hit + sum;
    }

    static readonly AutoResetEvent[] _go = Enumerable.Range(0, Workers).Select(_ => new AutoResetEvent(false)).ToArray();
    static readonly AutoResetEvent[] _done = Enumerable.Range(0, Workers).Select(_ => new AutoResetEvent(false)).ToArray();
    static volatile bool _stop;
    static bool _tick, _fight;    // valid while the workers run

    /// What the main thread hands to the render thread.
    class Packet { public Matrix4x4 Vp; public readonly Vector3[] Players = new Vector3[BenchScene.Players]; public bool Fight, Smoke; public float Time; public Vector3 Eye, Look; public long Seen; public double At, Main; }
    static long _sent;            // time of the input event on its way, 0 = none
    static long _seen;            // the same event after the frame loop has read it

    static IntPtr OnMessage(IntPtr h, uint m, IntPtr w, IntPtr l)
    {
        if (m == 0x00FF)          // raw input: events made by this test have no device
        {
            var hd = new RIH(); int size = sizeof(RIH);
            if (GetRawInputData(l, 0x10000005, &hd, ref size, sizeof(RIH)) > 0 && hd.Device == IntPtr.Zero && _seen == 0) _seen = Interlocked.Read(ref _sent);
        }
        if (m == 0x0100 && w == 0x1B || m == 0x0010) { _stop = true; _cancelled = true; return 0; }   // Esc or close
        return DefWindowProcW(h, m, w, l);
    }
    static bool _cancelled;
    static Vector3 Eye(float t) => new(MathF.Cos(t) * 28, 1.8f, MathF.Sin(t * 1.3f) * 28);

    /// small = little window for tests that never takes the focus
    public static BenchRun Run(int warmUp, int seconds, bool small)
    {
        SetProcessDPIAware();
        var rnd = new Random(1);
        for (int i = 0; i < Boxes; i++)
        {
            float x, z; bool clear0;
            do
            {
                x = rnd.NextSingle() * 120 - 60; z = rnd.NextSingle() * 120 - 60; clear0 = true;
                for (float q = 0; q < 15 && clear0; q += 0.04f) { var e = Eye(q); clear0 = MathF.Abs(e.X - x) > 2.6f || MathF.Abs(e.Z - z) > 2.6f; }   // keep the camera path clear
            } while (!clear0);
            float s = 0.4f + rnd.NextSingle() * 1.4f, y = s * (i % 7 == 0 ? 3 : 1);
            _min[i] = new Vector3(x - s, 0, z - s); _max[i] = new Vector3(x + s, 2 * y, z + s);
        }
        for (int i = 0; i < MemWords; i++) _mem[i] = i;

        WndProc proc = OnMessage;
        var wc = new WNDCLASS { Proc = Marshal.GetFunctionPointerForDelegate(proc), Name = "ViloBenchScene" };
        RegisterClassW(ref wc);
        int w = small ? 320 : GetSystemMetrics(0), h = small ? 180 : GetSystemMetrics(1);
        var wnd = CreateWindowExW(small ? 0x08000088u : 0x8u, wc.Name, "VILO Benchmark", 0x80000000u, 0, 0, w, h, 0, 0, 0, 0);
        ShowWindow(wnd, 5); ShowWindow(wnd, small ? 8 : 5);
        if (!small) { SetForegroundWindow(wnd); ShowCursor(false); }
        RegisterRawInputDevices(new[] { new RID { Page = 1, Usage = 2, Flags = small ? 0x100u : 0, H = wnd } }, 1, Marshal.SizeOf<RID>());

        var d = new SCD { W = w, H = h, Fmt = 28, Sm = 1, Use = 32, Cnt = 3, Wnd = wnd, Win = 1, Swap = 4, Flags = 2048 };
        bool tearing = true;
        int hr = D3D11CreateDeviceAndSwapChain(0, 1, 0, 0, 0, 0, 7, ref d, out var sc, out var dev, 0, out var ctx);
        if (hr < 0) { tearing = false; d.Flags = 0; Ok(D3D11CreateDeviceAndSwapChain(0, 1, 0, 0, 0, 0, 7, ref d, out sc, out dev, 0, out ctx), "Direct3D"); }

        IntPtr back, rtv, depth, dsv, vs, ps, cb, rs; nint n;
        var tex2d = new Guid("6f15aaf2-d208-4e89-9ab4-489535d34f9c");
        Ok(((delegate* unmanaged<IntPtr, uint, Guid*, IntPtr*, int>)Fn(sc, 9))(sc, 0, &tex2d, &back), "back buffer");
        Ok(((delegate* unmanaged<IntPtr, IntPtr, void*, IntPtr*, int>)Fn(dev, 9))(dev, back, null, &rtv), "target");
        int* td = stackalloc int[] { w, h, 1, 1, 40, 1, 0, 0, 64, 0, 0 };      // depth texture, D32 float
        Ok(((delegate* unmanaged<IntPtr, int*, void*, IntPtr*, int>)Fn(dev, 5))(dev, td, null, &depth), "depth");
        Ok(((delegate* unmanaged<IntPtr, IntPtr, void*, IntPtr*, int>)Fn(dev, 10))(dev, depth, null, &dsv), "depth view");
        var code = Compile("vs", "vs_4_0", out n); Ok(((delegate* unmanaged<IntPtr, IntPtr, nint, IntPtr, IntPtr*, int>)Fn(dev, 12))(dev, code, n, 0, &vs), "vertex shader");
        code = Compile("ps", "ps_4_0", out n); Ok(((delegate* unmanaged<IntPtr, IntPtr, nint, IntPtr, IntPtr*, int>)Fn(dev, 15))(dev, code, n, 0, &ps), "pixel shader");
        int* bd = stackalloc int[] { sizeof(Cb), 2, 4, 0x10000, 0, 0 };        // dynamic constant buffer
        Ok(((delegate* unmanaged<IntPtr, int*, void*, IntPtr*, int>)Fn(dev, 3))(dev, bd, null, &cb), "buffer");
        int* rd = stackalloc int[] { 3, 1, 0, 0, 0, 0, 1, 0, 0, 0 };           // solid, no culling
        Ok(((delegate* unmanaged<IntPtr, int*, IntPtr*, int>)Fn(dev, 22))(dev, rd, &rs), "rasterizer");

        int* bs = stackalloc int[66]; new Span<int>(bs, 66).Clear();
        bs[2] = 1; bs[3] = 5; bs[4] = 6; bs[5] = 1; bs[6] = 2; bs[7] = 1; bs[8] = 1; bs[9] = 15;   // normal transparency for smoke
        IntPtr blend; Ok(((delegate* unmanaged<IntPtr, int*, IntPtr*, int>)Fn(dev, 20))(dev, bs, &blend), "blend");
        var setBlend = (delegate* unmanaged<IntPtr, IntPtr, float*, uint, void>)Fn(ctx, 35);
        var setTargets = (delegate* unmanaged<IntPtr, uint, IntPtr*, IntPtr, void>)Fn(ctx, 33);
        var map = (delegate* unmanaged<IntPtr, IntPtr, uint, int, uint, void**, int>)Fn(ctx, 14);
        var unmap = (delegate* unmanaged<IntPtr, IntPtr, uint, void>)Fn(ctx, 15);
        var draw = (delegate* unmanaged<IntPtr, uint, uint, void>)Fn(ctx, 13);
        var clear = (delegate* unmanaged<IntPtr, IntPtr, float*, void>)Fn(ctx, 50);
        var clearDepth = (delegate* unmanaged<IntPtr, IntPtr, uint, float, byte, void>)Fn(ctx, 53);
        var present = (delegate* unmanaged<IntPtr, uint, uint, int>)Fn(sc, 8);
        float* vpt = stackalloc float[] { 0, 0, w, h, 0, 1 };
        float* bg = stackalloc float[] { 0.03f, 0.01f, 0.05f, 1 };
        ((delegate* unmanaged<IntPtr, IntPtr, IntPtr*, uint, void>)Fn(ctx, 11))(ctx, vs, null, 0);
        ((delegate* unmanaged<IntPtr, IntPtr, IntPtr*, uint, void>)Fn(ctx, 9))(ctx, ps, null, 0);
        ((delegate* unmanaged<IntPtr, uint, uint, IntPtr*, void>)Fn(ctx, 7))(ctx, 0, 1, &cb);
        ((delegate* unmanaged<IntPtr, int, void>)Fn(ctx, 24))(ctx, 4);
        ((delegate* unmanaged<IntPtr, IntPtr, void>)Fn(ctx, 43))(ctx, rs);
        ((delegate* unmanaged<IntPtr, uint, float*, void>)Fn(ctx, 44))(ctx, 1, vpt);

        for (int i = 0; i < Workers; i++)
        {
            int me = i;
            new Thread(() => { while (true) { _go[me].WaitOne(); if (_stop) return; Simulate(me + 1, Workers + 1, _tick, _fight); _done[me].Set(); } }) { IsBackground = true }.Start();
        }
        new Thread(() =>
        {
            var r = new Random(2);
            var ev = new INPUT { Type = 0, Flags = 1 };
            while (!_stop)
            {
                Thread.Sleep(8 + r.Next(12));
                long old = Interlocked.Read(ref _sent);
                if (old != 0 && Stopwatch.GetElapsedTime(old).TotalMilliseconds < 500) continue;
                Interlocked.Exchange(ref _sent, Stopwatch.GetTimestamp());
                SendInput(1, ref ev, sizeof(INPUT));
            }
        }) { IsBackground = true }.Start();

        var ft = new List<double>(400_000); var lat = new List<double>(400_000);
        var mainMs = new List<double>(400_000); var renderMs = new List<double>(400_000); var gpuMs = new List<double>(400_000);

        // Time stamps of the graphics card around every fourth frame. The answers are fetched later, nothing waits for them.
        const int Slots = 16;
        var query = new IntPtr[Slots * 3]; var queryFrame = new int[Slots]; int qHead = 0, qTail = 0, frameNo = 0; bool queries = true;
        int* qd = stackalloc int[2];
        for (int i = 0; i < query.Length && queries; i++)
        {
            qd[0] = i % 3 == 0 ? 3 : 2; qd[1] = 0; IntPtr q1;     // clock rate, begin, end
            queries = ((delegate* unmanaged<IntPtr, int*, IntPtr*, int>)Fn(dev, 24))(dev, qd, &q1) >= 0; query[i] = q1;
        }
        var qBegin = (delegate* unmanaged<IntPtr, IntPtr, void>)Fn(ctx, 27);
        var qEnd = (delegate* unmanaged<IntPtr, IntPtr, void>)Fn(ctx, 28);
        var qData = (delegate* unmanaged<IntPtr, IntPtr, void*, uint, uint, int>)Fn(ctx, 29);
        double ms = 1000.0 / Stopwatch.Frequency;
        long start = Stopwatch.GetTimestamp(); int lost = 0, slot = 0;
        double total = (warmUp + seconds) * 1000.0, nextTick = 0;
        var packets = new[] { new Packet(), new Packet() };
        using var free = new Semaphore(1, 1); using var ready = new Semaphore(0, 1);
        Packet current = null; Exception failed = null;

        IntPtr rtvR = rtv, dsvR = dsv, cbR = cb, blendR = blend;   // copies for the other thread
        // ---- render thread
        void RenderLoop()
        {
            IntPtr target = rtvR; long last = Stopwatch.GetTimestamp();
            void** slotPtr = stackalloc void*[2]; ulong* rate = stackalloc ulong[2];
            while (true)
            {
                ready.WaitOne();
                if (_stop) return;
                var p = current;
                free.Release();   // the main thread may prepare the next frame now
                long began = Stopwatch.GetTimestamp();
                while (qTail != qHead)
                {
                    int k = qTail % Slots * 3; ulong a, b;
                    if (qData(ctx, query[k], rate, 16, 1) != 0 || qData(ctx, query[k + 1], &a, 8, 1) != 0 || qData(ctx, query[k + 2], &b, 8, 1) != 0) break;
                    int fr = queryFrame[qTail % Slots]; qTail++;
                    if (fr >= 0 && fr < gpuMs.Count && (int)rate[1] == 0 && rate[0] > 0 && b > a) gpuMs[fr] = (b - a) * 1000.0 / rate[0];
                }
                bool timed = queries && frameNo++ % 4 == 0 && qHead - qTail < Slots; int qs = qHead % Slots * 3;
                if (timed) { queryFrame[qHead % Slots] = p.At >= warmUp * 1000.0 ? ft.Count : -1; qBegin(ctx, query[qs]); qEnd(ctx, query[qs + 1]); }
                setTargets(ctx, 1, &target, dsvR); clear(ctx, rtvR, bg); clearDepth(ctx, dsvR, 1, 1, 0);
                setBlend(ctx, 0, null, 0xFFFFFFFF);
                var box = new Drawer { Ctx = ctx, Cb = cbR, Mapped = slotPtr, Map = map, Unmap = unmap, Draw = draw, Vp = p.Vp };
                box.Box(new Vector3(0, -0.1f, 0), new Vector3(64, 0.1f, 64), new Vector4(0.13f, 0.09f, 0.2f, 1));
                for (int i = 0; i < Boxes; i++) box.Box((_min[i] + _max[i]) / 2, (_max[i] - _min[i]) / 2, i % 7 == 0 ? new Vector4(0.75f, 0.15f, 1, 1) : new Vector4(0.28f, 0.22f, 0.4f, 1));
                foreach (var q in p.Players) box.Box(q, new Vector3(0.35f, 0.9f, 0.35f), new Vector4(1, 0.18f, 0.53f, 1));
                var side = Vector3.Cross(p.Look, Vector3.UnitY);
                if (p.Fight)      // tracers and sparks
                    for (int i = 0; i < 420; i++)
                    {
                        float a = i * 2.399f, d2 = 4 + (p.Time * 40 + i * 0.37f) % 26;
                        box.Box(p.Eye + p.Look * d2 + side * (MathF.Cos(a) * d2 * 0.3f) + new Vector3(0, MathF.Sin(a) * d2 * 0.18f, 0), new Vector3(0.03f), new Vector4(1, 0.75f, 0.35f, 1));
                    }
                if (p.Smoke)      // large transparent layers, work for the graphics card
                {
                    setBlend(ctx, blendR, null, 0xFFFFFFFF);
                    for (int i = 14; i > 0; i--) box.Box(p.Eye + p.Look * (6 + i * 0.8f) + side * MathF.Sin(p.Time + i) * 1.5f, new Vector3(3.2f, 2.4f, 3.2f), new Vector4(0.55f, 0.5f, 0.62f, 0.16f));
                }
                if (timed) { qEnd(ctx, query[qs + 2]); qEnd(ctx, query[qs]); qHead++; }
                long seen = p.Seen; double at = p.At, main = p.Main;
                int pr = present(sc, 0, tearing ? 512u : 0u);
                if (pr < 0) { failed = new InvalidOperationException($"The graphics card stopped the test ({pr:X8})."); _stop = true; free.Release(); return; }
                long now = Stopwatch.GetTimestamp();
                if (at >= warmUp * 1000.0) { ft.Add((now - last) * ms); lat.Add(seen != 0 ? (now - seen) * ms : double.NaN); mainMs.Add(main); renderMs.Add((now - began) * ms); gpuMs.Add(double.NaN); }
                last = now;
            }
        }
        var render = new Thread(RenderLoop) { IsBackground = true };
        render.Start();

        // ---- main thread
        while (!_stop)
        {
            while (PeekMessageW(out var msg, 0, 0, 0, 1)) DispatchMessageW(ref msg);
            long t0 = Stopwatch.GetTimestamp();
            double at = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            if (at >= total) break;
            _time = at / 1000;
            double phase = Math.Max(0, _time - warmUp) % Cycle;
            _fight = phase >= 2; _tick = at >= nextTick;
            if (_tick) nextTick = Math.Max(nextTick + TickMs, at - TickMs);
            for (int i = 0; i < Players; i++) { float a = (float)_time * 0.4f + i * 0.77f, q = 8 + i; _players[i] = new Vector3(MathF.Cos(a) * q, 0.9f, MathF.Sin(a) * q); }
            foreach (var g in _go) g.Set();
            Simulate(0, Workers + 1, _tick, _fight);
            foreach (var g in _done) g.WaitOne();

            float t = (float)_time * 0.35f;
            var eye = Eye(t);
            var dir = new Vector3(-MathF.Sin(t + MathF.Sin(t * 3) * 0.6f), -0.05f, MathF.Cos(t + MathF.Sin(t * 3) * 0.6f));
            long t1 = Stopwatch.GetTimestamp();
            if (!free.WaitOne(3000)) { failed ??= new InvalidOperationException("The graphics card did not respond."); break; }
            if (_stop) break;
            long t2 = Stopwatch.GetTimestamp();
            var pk = packets[slot ^= 1];
            pk.Vp = Matrix4x4.CreateLookAt(eye, eye + dir, Vector3.UnitY) * Matrix4x4.CreatePerspectiveFieldOfView(1.2f, w / (float)h, 0.1f, 200);
            Array.Copy(_players, pk.Players, Players);
            pk.Fight = _fight && phase < 3; pk.Smoke = phase >= 3; pk.Time = (float)_time; pk.Eye = eye; pk.Look = dir; pk.At = at; pk.Seen = _seen;
            if (_seen != 0) { _seen = 0; Interlocked.Exchange(ref _sent, 0); }
            pk.Main = (t1 - t0 + Stopwatch.GetTimestamp() - t2) * ms;
            current = pk; ready.Release();
            if (!small && at > 1500 && GetForegroundWindow() != wnd && ++lost > 60) { _cancelled = true; break; }
        }
        _stop = true; foreach (var g in _go) g.Set();
        try { ready.Release(); } catch (SemaphoreFullException) { }
        render.Join(3000);
        if (failed != null) throw failed;
        DestroyWindow(wnd);
        GC.KeepAlive(proc);
        if (_cancelled) throw new OperationCanceledException();
        var run = Benchmark.FromScene(ft, lat, mainMs, renderMs, gpuMs);
        run.Game = "Automatic test"; run.Scene = Version; run.When = DateTime.Now;
        return run;
    }

    /// Entry point of the test process: writes the result, or a line starting with ERR, into the file.
    public static void Start(string file, bool small, int warmUp, int seconds)
    {
        string o;
        try { o = JsonSerializer.Serialize(Run(warmUp, seconds, small)); }
        catch (OperationCanceledException) { o = "CANCEL"; }
        catch (Exception ex) { o = "ERR " + ex.Message; }
        File.WriteAllText(file, o);
    }
}
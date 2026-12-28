using System; using System.Collections.Generic; using System.IO; using System.Linq; using P3 = WickedMap.PathGraph.P3;
namespace WickedMap;

/// <summary>开发时使用：读取游戏自带的碰撞模型，用来核对路线图的连接是不是真的能走。运行时不用。</summary>
public sealed class Collision
{
    public const byte Climb = 64; // 可以爬的墙面（藤蔓等）
    public float[] V = Array.Empty<float>(); /* 每个三角形 9 个数 */ public byte[] Layer = Array.Empty<byte>(), Flag = Array.Empty<byte>(); public List<(P3 A, P3 B)> Edges = new(); public string Info = "";
    bool[] _cond = Array.Empty<bool>(); readonly List<bool> _ec = new(); /* 随剧情或建设进度才出现的模型 */ [ThreadStatic] public static bool Skip; // 为真时当作它们不存在
    readonly Dictionary<long, List<int>> _tri = new(), _edge = new(); const double Cell = 2;
    static long Key(int x, int z) => ((long)x << 32) ^ (uint)z;
    static int I(byte[] b, int o) => BitConverter.ToInt32(b, o); static uint U16(byte[] b, int o) => BitConverter.ToUInt16(b, o);
    static float F(long v) => v / 65536f;

    /// <summary>会挡住玩家的碰撞层，来自游戏里玩家角色自己的碰撞掩码（--body 可读取，半径 0.4 米）。20 和 22 不挡玩家，圣城正门上就有一道 22。</summary>
    public static bool Solid(byte layer) => layer is 11 or 17 or 18 or 21 or 31;
    /// <summary>src 由 export_collision.py 生成：每个模型依次为 根范围、三角形树、棱边范围、棱边树。</summary>
    public static Collision Load(string src, Func<byte, bool> solid)
    {
        var c = new Collision(); var vs = new List<float>(1 << 26); var ls = new List<byte>(); var fs = new List<byte>(); var cs = new List<bool>(); var ms = new List<bool>(); var hist = new SortedDictionary<int, long>(); int bad = 0; long inst = 0;
        using var r = new BinaryReader(File.OpenRead(src)); long total = r.BaseStream.Length; var off = new Stack<int>(); var o = new long[9]; int model = -1;
        while (r.BaseStream.Position < total)
        {
            model++; bool cond = r.ReadByte() != 0; for (int i = 0; i < 6; i++) r.ReadInt32(); var d = r.ReadBytes(r.ReadInt32()); off.Clear(); off.Push(0); var top = new List<int>();
            while (off.TryPop(out int p)) { if (p < 0 || p + 32 > d.Length) { bad++; continue; } if (U16(d, p) == 0x8000) { top.Add(p); continue; } off.Push(p + I(d, p)); off.Push(p + I(d, p + 4) + 4); }
            foreach (int p in top)
            {
                byte fl = d[p + 0x3E], la = d[p + 0x3F]; hist[la * 1000 + fl] = hist.GetValueOrDefault(la * 1000 + fl) + 1; inst++; if (!solid(la) || (fl & 128) != 0) continue; /* 128 是门、机关等会动的东西，由 Gates 判断 */
                ulong q0 = BitConverter.ToUInt64(d, p + 2), q1 = BitConverter.ToUInt64(d, p + 10), q2 = BitConverter.ToUInt32(d, p + 18); long B(ulong v) => (int)((uint)(v & 0x3FFFF) << 14) >> 14;
                var m = new long[9]; m[0] = B(q0); m[3] = B(q0 >> 18); m[6] = B(q0 >> 36); m[1] = B(q0 >> 54 | q1 << 10); m[4] = B(q1 >> 8); m[7] = B(q1 >> 26); m[2] = B(q1 >> 44); m[5] = B(q1 >> 62 | q2 << 2); m[8] = B(q2 >> 16);
                long[] ce = { I(d, p + 0x18), I(d, p + 0x1C), I(d, p + 0x20) }, sc = { I(d, p + 0x24), I(d, p + 0x28), I(d, p + 0x2C) }, lb = { I(d, p + 0x30), I(d, p + 0x34), I(d, p + 0x38) };
                off.Push((int)U16(d, p + 0x3C) * 32); int root = off.Peek(), guard = 0;
                while (off.TryPop(out int n))
                {
                    if (n < 0 || n + 32 > d.Length || ++guard > 2000000) { bad++; continue; } if (U16(d, n) != 0x8000) { off.Push(n + I(d, n)); off.Push(n + I(d, n + 4) + 4); continue; }
                    int idx = I(d, n + 4);
                    for (int t = 0; t < d[n + 2]; t++)
                    {
                        for (int k = 0; k < 3; k++)
                        {
                            int e = (idx >> (t * 9 + k * 3) & 7) * 6 + n + 8; long x = (lb[0] + ((long)U16(d, e) << 10)) * sc[0] >> 16, y = (lb[1] + ((long)U16(d, e + 2) << 10)) * sc[1] >> 16, z = (lb[2] + ((long)U16(d, e + 4) << 10)) * sc[2] >> 16;
                            vs.Add(F((m[0] * x + m[1] * y + m[2] * z >> 16) + ce[0])); vs.Add(F((m[3] * x + m[4] * y + m[5] * z >> 16) + ce[1])); vs.Add(F((m[6] * x + m[7] * y + m[8] * z >> 16) + ce[2]));
                        }
                        ls.Add(la); fs.Add(fl); cs.Add(cond); ms.Add((sc[0] < 0) ^ (sc[1] < 0) ^ (sc[2] < 0)); c.Src.Add((model, p));
                    }
                }
            }
            // 能抓住爬上去的棱边
            var rb = new long[6]; for (int i = 0; i < 6; i++) rb[i] = r.ReadInt32(); d = r.ReadBytes(r.ReadInt32()); if (d.Length < 32) continue; var st = new Stack<(int, long[])>(); st.Push((0, rb));
            while (st.TryPop(out var f))
            {
                var (p, b) = f; if (p < 0 || p + 11 > d.Length) { bad++; continue; }
                if (U16(d, p) == 0x8000) { byte g = d[p + 2]; if ((g & 128) == 0) continue; P3 C(int k) => new(F(b[k is 1 or 2 or 4 or 5 ? 3 : 0]), F(b[k >= 4 ? 4 : 1]), F(b[k is 2 or 3 or 4 or 6 ? 5 : 2])); c.Edges.Add((C(g & 7), C(g >> 3 & 7))); c._ec.Add(cond); continue; }
                long[] N(int q) => new[] { b[0] + (U16(d, q) << 8), b[1] + (U16(d, q + 2) << 8), b[2] + (U16(d, q + 4) << 8), b[3] - (U16(d, q + 6) << 8), b[4] - (U16(d, q + 8) << 8), b[5] - (U16(d, q + 10) << 8) };
                st.Push((p + I(d, p), N(p + 8))); st.Push((p + I(d, p + 4) + 4, N(p + 20)));
            }
        }
        c.V = vs.ToArray(); c.Layer = ls.ToArray(); c.Flag = fs.ToArray(); c._cond = cs.ToArray(); c._mirror = ms.ToArray(); c.Info = $"模型实例 {inst}，三角形 {ls.Count}，可攀棱边 {c.Edges.Count}，读坏 {bad}\n层和标记：" + string.Join(" ", hist.Select(h => $"{h.Key / 1000}/{h.Key % 1000}×{h.Value}"));
        for (int i = 0; i < ls.Count; i++) { int j = i * 9; var v = c.V; Put(c._tri, i, Math.Min(v[j], Math.Min(v[j + 3], v[j + 6])), Math.Max(v[j], Math.Max(v[j + 3], v[j + 6])), Math.Min(v[j + 2], Math.Min(v[j + 5], v[j + 8])), Math.Max(v[j + 2], Math.Max(v[j + 5], v[j + 8]))); }
        for (int i = 0; i < c.Edges.Count; i++) { var (a, b) = c.Edges[i]; Put(c._edge, i, Math.Min(a.X, b.X), Math.Max(a.X, b.X), Math.Min(a.Z, b.Z), Math.Max(a.Z, b.Z)); }
        return c;
    }
    static void Put(Dictionary<long, List<int>> g, int i, float x0, float x1, float z0, float z1)
    {
        int a = (int)Math.Floor(x0 / Cell), b = (int)Math.Floor(x1 / Cell), c = (int)Math.Floor(z0 / Cell), d = (int)Math.Floor(z1 / Cell); if ((long)(b - a + 1) * (d - c + 1) > 40000) return;
        for (int x = a; x <= b; x++) for (int z = c; z <= d; z++) { if (!g.TryGetValue(Key(x, z), out var l)) g[Key(x, z)] = l = new(); l.Add(i); }
    }
    /// <summary>从 a 到 b 的线段第一次碰到模型的位置（0 到 1），没有碰到则为 2。</summary>
    public double Ray(P3 a, P3 b)
    {
        bool skip = Skip; double best = 2, dx = b.X - a.X, dy = b.Y - a.Y, dz = b.Z - a.Z; int x0 = (int)Math.Floor(Math.Min(a.X, b.X) / Cell), x1 = (int)Math.Floor(Math.Max(a.X, b.X) / Cell), z0 = (int)Math.Floor(Math.Min(a.Z, b.Z) / Cell), z1 = (int)Math.Floor(Math.Max(a.Z, b.Z) / Cell); float lo = Math.Min(a.Y, b.Y), hi = Math.Max(a.Y, b.Y); var v = V;
        for (int x = x0; x <= x1; x++) for (int z = z0; z <= z1; z++) if (_tri.TryGetValue(Key(x, z), out var l)) foreach (int i in l)
                    {
                        if (skip && _cond[i]) continue;
                        int j = i * 9; float y0 = v[j + 1], y1 = v[j + 4], y2 = v[j + 7]; if (y0 > hi && y1 > hi && y2 > hi || y0 < lo && y1 < lo && y2 < lo) continue;
                        double ax = v[j + 3] - v[j], ay = y1 - y0, az = v[j + 5] - v[j + 2], bx = v[j + 6] - v[j], by = y2 - y0, bz = v[j + 8] - v[j + 2], px = dy * bz - dz * by, py = dz * bx - dx * bz, pz = dx * by - dy * bx, det = ax * px + ay * py + az * pz; if (Math.Abs(det) < 1e-9) continue;
                        double tx = a.X - v[j], ty = a.Y - y0, tz = a.Z - v[j + 2], u = (tx * px + ty * py + tz * pz) / det; if (u < 0 || u > 1) continue; double qx = ty * az - tz * ay, qy = tz * ax - tx * az, qz = tx * ay - ty * ax, w = (dx * qx + dy * qy + dz * qz) / det; if (w < 0 || u + w > 1) continue;
                        double t = (bx * qx + by * qy + bz * qz) / det; if (t >= 0 && t <= 1 && t < best) { best = t; _hit = i; if (Trace) Last = i; }
                    }
        return best;
    }
    bool[] _mirror = Array.Empty<bool>(); [ThreadStatic] static int _hit;
    /// <summary>朝 8 个方向看，先看到的是模型的背面还是正面。大多是背面时，说明在岩石或墙体里面，人进不去。</summary>
    public (int Back, int Front) Faces(double x, double y, double z) => Look(x, y, z, false);
    public bool Buried(double x, double y, double z) { var (b, f) = Look(x, y, z, true); return b >= 5 && f * 3 <= b; }
    (int Back, int Front) Look(double x, double y, double z, bool quick)
    {
        int back = 0, front = 0; for (int k = 0; k < 8; k++)
        {
            if (quick && (front > 2 || back + 8 - k < 5)) break;
            double u = Math.Sin(k * Math.PI / 4 + .2), w = Math.Cos(k * Math.PI / 4 + .2); if (Ray(new((float)x, (float)y, (float)z), new((float)(x + u * 6), (float)y, (float)(z + w * 6))) > 1) continue; int j = _hit * 9; var v = V;
            double ax = v[j + 3] - v[j], ay = v[j + 4] - v[j + 1], az = v[j + 5] - v[j + 2], bx = v[j + 6] - v[j], by = v[j + 7] - v[j + 1], bz = v[j + 8] - v[j + 2], nx = ay * bz - az * by, nz = ax * by - ay * bx, d = nx * u + nz * w; if (_mirror[_hit]) d = -d; if (d > 0) back++; else front++;
        }
        return (back, front);
    }
    /// <summary>诊断用：最近一次碰到的三角形。</summary>
    public readonly List<(int Model, int Leaf)> Src = new(); public bool Trace; public int Last; public string What() => $"层 {Layer[Last]} 标记 {Flag[Last]} 模型 {Src[Last]} 三角形数 {Src.Count(s => s == Src[Last])} 随剧情 {_cond[Last]} " + string.Join(" ", Enumerable.Range(0, 3).Select(k => $"({V[Last * 9 + k * 3]:0.0},{V[Last * 9 + k * 3 + 1]:0.0},{V[Last * 9 + k * 3 + 2]:0.0})"));
    public bool Clear(P3 a, P3 b) => Ray(a, b) > 1;
    /// <summary>从 up 米高处往下 down 米内的地面高度，没有则为 NaN。</summary>
    public double Ground(double x, double y, double z, double up, double down) { double t = Ray(new((float)x, (float)(y + up), (float)z), new((float)x, (float)(y - down), (float)z)); return t > 1 ? double.NaN : y + up - t * (up + down); }
    /// <summary>a 到 b 之间是否有能抓住的棱边，高度在 y 附近。</summary>
    public bool Ledge(P3 a, P3 b, double y, double tol = .7)
    {
        double dx = b.X - a.X, dz = b.Z - a.Z, l = Math.Max(.01, Math.Sqrt(dx * dx + dz * dz)), ex = dx / l * .5, ez = dz / l * .5, ax = a.X - ex, az = a.Z - ez; dx += 2 * ex; dz += 2 * ez; int x0 = (int)Math.Floor((Math.Min(a.X, b.X) - .5) / Cell), x1 = (int)Math.Floor((Math.Max(a.X, b.X) + .5) / Cell), z0 = (int)Math.Floor((Math.Min(a.Z, b.Z) - .5) / Cell), z1 = (int)Math.Floor((Math.Max(a.Z, b.Z) + .5) / Cell);
        for (int x = x0; x <= x1; x++) for (int z = z0; z <= z1; z++) if (_edge.TryGetValue(Key(x, z), out var g)) foreach (int i in g)
                    {
                        if (Skip && _ec[i]) continue;
                        var (p, q) = Edges[i]; double ux = q.X - p.X, uz = q.Z - p.Z, det = dx * uz - dz * ux; if (Math.Abs(det) < 1e-9) continue; double t = ((p.X - ax) * uz - (p.Z - az) * ux) / det, s = ((p.X - ax) * dz - (p.Z - az) * dx) / det; if (t < 0 || t > 1 || s < -.05 || s > 1.05) continue; if (Math.Abs(p.Y + (q.Y - p.Y) * s - y) < tol) return true;
                    }
        return false;
    }
}

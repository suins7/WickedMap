using System; using System.Collections.Generic; using System.ComponentModel; using System.Diagnostics; using System.IO; using System.Linq; using System.Runtime.InteropServices; using System.Text; using System.Text.Json;
namespace WickedMap;

/// <summary>
/// 以只读方式读取游戏进程里的当前帧。只申请 VM_READ 与 QUERY 权限，代码里没有任何写入调用。
/// 只在离线单人时工作；游戏版本不符时停用。偏移量来自 BuildID 37081 的静态分析。
/// </summary>
public sealed unsafe class GameLink : IDisposable
{
    public const int SupportedBuild = 37081;
    const long RvaViewFrameType = 0x696A600, RvaComponentTypeIdType = 0x69495A0; // Il2CppClass* 所在位置
    [DllImport("kernel32", SetLastError = true)] static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
    [DllImport("kernel32")] static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32", SetLastError = true)] static extern bool ReadProcessMemory(IntPtr h, long addr, void* buf, nint size, out nint read);

    public readonly record struct Live(int Guid, bool Gone);
    /// <summary>刷新点编号对应的 NPC；Spawned 时坐标为其实时位置。</summary>
    public readonly record struct Npc(int Guid, bool Spawned, double X, double Y, double Z);
    public sealed class Snapshot { public double X, Y, Z, Yaw; public bool Full; public List<Live> Entities = new(); public List<Npc> Npcs = new();
        /// <summary>已刷出的随机战利品：刷新点编号 → 是否已被打开或拿走。</summary>
        public Dictionary<int, (bool Opened, string Kind)> Loot = new();
        /// <summary>当前任务目标；null 表示这次没有读到。</summary>
        public Gates.State Gate = new(); public List<QuestGuide.Raw>? Quest; public Dictionary<int, (double X, double Y, double Z)> QuestNpcs = new(); }
    public string Status { get; private set; } = "未连接游戏";

    IntPtr _h; long _base; Process? _p; readonly Dictionary<string, int> _ids = new(StringComparer.Ordinal); int[] _flags = Array.Empty<int>();

    sealed class ReadFail : Exception { }
    void Raw(long a, void* b, int n) { if (a < 0x10000 || !ReadProcessMemory(_h, a, b, n, out var r) || r != n) throw new ReadFail(); }
    T Rd<T>(long a) where T : unmanaged { T v; Raw(a, &v, sizeof(T)); return v; }
    long P(long a) { long v = Rd<long>(a); if (v < 0x10000) throw new ReadFail(); return v; }
    T[] Arr<T>(long a, int n) where T : unmanaged { if (n < 0 || n > 4_000_000) throw new ReadFail(); var r = new T[n]; if (n > 0) fixed (T* q = r) Raw(a, q, n * sizeof(T)); return r; }
    string Str(long s) { int n = Rd<int>(s + 0x10); if (n is < 0 or > 400) throw new ReadFail(); return new string(Arr<char>(s + 0x14, n)); }

    public bool Connect()
    {
        if (_h != IntPtr.Zero) { if (_p is { HasExited: false }) return true; Close(); }
        var ps = Process.GetProcessesByName("NoRestForTheWicked"); if (ps.Length == 0) { Status = "等待游戏启动"; return false; }
        try
        {
            _p = ps[0]; ProcessModule? ga = null; foreach (ProcessModule m in _p.Modules) if (m.ModuleName.Equals("GameAssembly.dll", StringComparison.OrdinalIgnoreCase)) ga = m;
            if (ga == null) { Status = "游戏正在启动"; return false; }
            var bj = Path.Combine(Path.GetDirectoryName(ga.FileName)!, "NoRestForTheWicked_Data", "StreamingAssets", "build_version.json");
            using (var d = JsonDocument.Parse(File.ReadAllText(bj))) if (d.RootElement.GetProperty("BuildID").GetInt32() is var b && b != SupportedBuild) { Status = $"游戏版本 {b} 尚未适配"; return false; }
            _base = ga.BaseAddress; _h = OpenProcess(0x0010 | 0x0400, false, _p.Id); if (_h == IntPtr.Zero) { Status = "无法读取游戏（权限不足）"; return false; }
            Status = "已找到游戏，等待进入存档"; return true;
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException or IOException or JsonException or KeyNotFoundException) { Status = "无法读取游戏：" + e.Message; return false; }
    }
    void Close() { if (_h != IntPtr.Zero) CloseHandle(_h); _h = IntPtr.Zero; _p = null; _ids.Clear(); }
    public void Dispose() => Close();

    void LoadTypes()
    {
        if (_ids.Count > 0) return;
        long st = P(P(_base + RvaComponentTypeIdType) + 0xB8), fl = P(st + 0x30); var flags = Arr<int>(fl + 0x20, Rd<int>(fl + 0x18));
        long dict = P(st + 8), ent = P(dict + 0x18); int n = Rd<int>(dict + 0x20); var raw = Arr<long>(ent + 0x20, n * 3); var tmp = new Dictionary<string, int>();
        for (int i = 0; i < n; i++) if ((int)(raw[i * 3] >> 32) >= -1 && raw[i * 3 + 1] > 0x10000) { var s = Str(raw[i * 3 + 1]); tmp[s[(s.LastIndexOf('.') + 1)..]] = (int)raw[i * 3 + 2]; }
        if (!tmp.ContainsKey("HeroComponent") || !tmp.ContainsKey("TransformComponent")) throw new ReadFail();
        _flags = flags; foreach (var k in tmp) _ids[k.Key] = k.Value;
    }
    /// <summary>战利品实体的外观编号（前 4 字节，小端）→ 实际种类；由只有一种可能的刷新点对照得出。</summary>
    static readonly Dictionary<uint, string> LootKinds = new() { [0x1AA603C9] = "大宝箱", [0x4D412B71] = "特殊宝箱", [0x61A9660F] = "中宝箱", [0xD7E1BFB6] = "小宝箱", [0xEF8D2F74] = "发光物品", [0xC9E8B08A] = "特殊发光物品" };
    long Game() { long vf = P(P(P(_base + RvaViewFrameType) + 0xB8) + 0x20); return P(P(P(vf + 0x1B0) + 0x28) + 0x448); }
    int Id(string n) => _ids.TryGetValue(n, out var v) ? v : -1;

    sealed class Frame { public long F, Store, Sparse, Tables; public int Cap, Words, PerPage; public int[] Info = Array.Empty<int>(); public ulong[] Mask = Array.Empty<ulong>(); public Dictionary<int, Tbl?> T = new(); }
    sealed class Tbl { public ulong[] Mask = Array.Empty<ulong>(); public ushort[] Pre = Array.Empty<ushort>(); public int Cols, BlockCap; public long BlockCols; }
    Frame Open(long f)
    {
        var r = new Frame { F = f, Cap = Rd<int>(f + 0x94), Words = 1 << Rd<int>(f + 0xBC), Store = P(f + 0xD8), Sparse = P(f + 0xC8) }; if (r.Cap is <= 0 or > 200000 || r.Words is < 1 or > 16) throw new ReadFail();
        r.Info = Arr<int>(P(f + 0xA0), r.Cap * 4); r.Mask = Arr<ulong>(P(f + 0xB0), r.Cap * r.Words); r.Tables = Rd<long>(r.Store); r.PerPage = Rd<int>(r.Store + 0xC); return r;
    }
    static bool Has(Frame f, int e, int c) => c >= 0 && c >> 6 < f.Words && (f.Info[e * 4 + 1] & int.MinValue) != 0 && (f.Mask[e * f.Words + (c >> 6)] >> (c & 63) & 1) != 0;
    long Comp(Frame f, int e, int c, int size)
    {
        if ((_flags[c] & 2) != 0)
        {
            int tid = f.Info[e * 4 + 3] & 0xFFFF, row = (int)((uint)f.Info[e * 4 + 3] >> 16);
            if (!f.T.TryGetValue(tid, out var t))
            {
                if (tid != 0 && f.Tables != 0 && f.PerPage > 0) { long a = P(f.Tables + tid / f.PerPage * 8) + tid % f.PerPage * 0xF8; t = new Tbl { Mask = Arr<ulong>(a + 8, 8), Pre = Arr<ushort>(a + 0x48, 8), Cols = Rd<int>(a + 0x70), BlockCols = Rd<long>(a + 0x80), BlockCap = Rd<int>(a + 0x9C) }; }
                f.T[tid] = t;
            }
            if (t != null && t.BlockCap > 0 && (t.Mask[c >> 6] >> (c & 63) & 1) != 0)
            { int col = t.Pre[c >> 6] + System.Numerics.BitOperations.PopCount(t.Mask[c >> 6] & ((1UL << (c & 63)) - 1)); return P(t.BlockCols + ((long)(row / t.BlockCap) * t.Cols + col) * 16) + (long)(row % t.BlockCap) * size; }
        }
        long s = f.Sparse + c * 0x60L; int stride = Rd<int>(s + 4), cap = Rd<int>(s + 0xC); if (stride != size || cap <= 0) throw new ReadFail();
        int d = Rd<ushort>(P(s + 0x18) + ((Rd<byte>(s + 8) & 1) != 0 ? 0 : e) * 2L); if (d == 0xFFFF) throw new ReadFail();
        return P(P(s + 0x38) + d / cap * 8L) + Rd<int>(s + 0x14) + (long)(d % cap) * stride;
    }

    /// <summary>读取一次；没有进入存档、不是离线单人或读取失败时返回 null，原因写在 Status。</summary>
    public Snapshot? Read(bool full = true)
    {
        if (!Connect()) return null;
        try
        {
            LoadTypes(); long g = Game(); if ((Rd<int>(g + 0x2C0) & 2) == 0) { Status = "当前不是离线单人，已停止读取"; return null; }
            var f = Open(P(P(P(g + 0x410) + 0x18) + 0x18)); int hero = Id("HeroComponent"), tr = Id("TransformComponent"), link = Id("LinkedEntityComponent"), box = Id("ContainerComponent"), farm = Id("FarmableResourceComponent"), pend = Id("PendingRespawnComponent"), hp = Id("SimpleHealthComponent"), spn = Id("NpcSpawnerComponent"), data = Id("EntityInstanceData128Component"), dyn = Id("DynamicallySpawnedObjectComponent"), dspn = Id("DynamicSpawnerComponent"); var spots = new Dictionary<long, int>(); var objs = new Dictionary<long, (bool, string)>();
            var s = new Snapshot { Full = full }; bool ok = false; if (full) { s.Quest = Quests(g); Saved(g); foreach (var (bk, bv) in _boxes) s.Gate.Boxes[bk] = bv; s.Gate.Saved = _saved; s.Gate.Quests = _prime; } var qn = s.Quest == null ? null : new HashSet<int>(QuestGuide.NpcIds(s.Quest));
            for (int e = 0; e < f.Cap; e++)
            {
                bool h = Has(f, e, hero), l = full && Has(f, e, link); bool d = full && Has(f, e, dyn) && Has(f, e, box); if (!h && !l && !d) continue;
                try
                {
                    if (d)
                    {
                        objs[Rd<long>(Comp(f, e, dyn, 16))] = (Has(f, e, pend) || Rd<byte>(Comp(f, e, box, 16) + 0xD) != 0, Has(f, e, data) && LootKinds.TryGetValue(Rd<uint>(Comp(f, e, data, 128)), out var lk) ? lk : "");
                    }
                    if (l && Has(f, e, dspn)) { long made = Rd<long>(Comp(f, e, dspn, 32) + 8); if (made != 0) spots[made] = (int)Rd<long>(Comp(f, e, link, 16)); }
                    if (l) { bool gone = Has(f, e, pend) || Has(f, e, box) && Rd<byte>(Comp(f, e, box, 16) + 0xD) != 0 || Has(f, e, farm) && Has(f, e, hp) && Rd<long>(Comp(f, e, hp, 16)) <= 0; int gu = (int)Rd<long>(Comp(f, e, link, 16)); if (MapData.DoorIds.Contains(gu) && Has(f, e, data)) gone = Rd<byte>(Comp(f, e, data, 128) + 0x28) != 0; if (Has(f, e, data) && (Gates.Doors.Contains(gu) || Gates.Ladders.Contains(gu))) s.Gate.Live[gu] = Rd<byte>(Comp(f, e, data, 128) + (Gates.Doors.Contains(gu) ? 0x28 : 0x29)) != 0; /* DoorInstanceData.IsOpen */ s.Entities.Add(new(gu, gone)); if (Gates.KeyBoxes.ContainsKey(gu)) s.Gate.Boxes[gu] = gone; }
                    if (l && qn is { Count: > 0 } && Has(f, e, spn) && qn.Contains((int)Rd<long>(Comp(f, e, link, 16))))
                    {
                        long a = Comp(f, e, spn, 96); int ni = Rd<int>(a + 8), nv = Rd<int>(a + 12); if (Rd<byte>(a + 0x5B) != 0 && ni > 0 && ni < f.Cap && f.Info[ni * 4 + 1] == nv && Has(f, ni, tr)) { var n = Arr<int>(Comp(f, ni, tr, 32), 3); s.QuestNpcs[(int)Rd<long>(Comp(f, e, link, 16))] = (n[0] / 65536.0, n[1] / 65536.0, n[2] / 65536.0); }
                    }
                    if (l && Has(f, e, spn) && MapData.MerchantIds.Contains((int)Rd<long>(Comp(f, e, link, 16))))
                    {
                        long a = Comp(f, e, spn, 96); int gid = (int)Rd<long>(a + 0x40), ni = Rd<int>(a + 8), nv = Rd<int>(a + 12); bool sp = Rd<byte>(a + 0x5B) != 0 && ni > 0 && ni < f.Cap && f.Info[ni * 4 + 1] == nv && Has(f, ni, tr);
                        if (sp) { var n = Arr<int>(Comp(f, ni, tr, 32), 3); s.Npcs.Add(new(gid, true, n[0] / 65536.0, n[1] / 65536.0, n[2] / 65536.0)); } else s.Npcs.Add(new(gid, false, 0, 0, 0));
                    }
                    if (!h || !Has(f, e, tr)) continue; var t = Arr<int>(Comp(f, e, tr, 32), 8); double x = t[0] / 65536.0, y = t[1] / 65536.0, z = t[2] / 65536.0;
                    if (!ok) { double w = t[3], qx = t[4], qy = t[5], qz = t[6]; s.X = x; s.Y = y; s.Z = z; /* 标志位 1 表示存的是四元数；平时 0x14 处直接是水平朝向（弧度，正北为 0，顺时针为正） */ s.Yaw = (t[7] & 1) != 0 ? Math.Atan2(2 * (w * qy + qx * qz), w * w + qz * qz - qx * qx - qy * qy) : qy / 65536.0; ok = true; if (full) s.Gate.Items = Items(f, e); }
                }
                catch (ReadFail) { }
            }
            foreach (var (made, spot) in spots) if (objs.TryGetValue(made, out var op)) s.Loot[spot] = op;
            if (!ok) { Status = "等待进入存档"; return null; }
            Status = "已连接"; return s;
        }
        catch (ReadFail) { Status = "等待进入存档"; return null; }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException) { Close(); Status = "与游戏的连接已断开"; return null; }
    }
    /// <summary>QtnVerifiedData：只有模拟用的帧（game+0x10）才带，画面用的副本（game+0x410）里是空的。帧上没有时和游戏一样，从 +0x1B8 指向的帧取。</summary>
    long Shared(long g)
    {
        long q = P(g + 0x10); foreach (int a in new[] { 0x10, 0x18, 0x20 }) try { long f = P(q + a); if (Rd<long>(f + 0x198) is > 0x10000 and var v || Rd<long>(P(f + 0x1B8) + 0x198) is > 0x10000 and var w && (v = w) != 0) return v; } catch (ReadFail) { } throw new ReadFail();
    }
    /// <summary>游戏自己维护的任务目标：NPC 种类、NPC 刷新点、带编号的物件三张表（QtnVerifiedData.PointsOfInterest）。</summary>
    List<QuestGuide.Raw>? Quests(long g)
    {
        for (int k0 = 0; k0 < 2; k0++) try // 游戏可能正在改写，失败时再读一次
            {
                long v = Shared(g); var r = new List<QuestGuide.Raw>();
                for (int i = 0; i < 3; i++) { long l = P(v + 0x208 + i * 8); int n = Rd<int>(l + 0x18), sz = i == 1 ? 0x18 : 0x20; if (n is < 0 or > 2000) throw new ReadFail(); if (n == 0) continue; var b = Arr<long>(P(l + 0x10) + 0x20, n * sz / 8); for (int k = 0; k < n; k++) r.Add(new(i, b[k * sz / 8 + 1], (int)b[k * sz / 8 + 2], b[k * sz / 8])); }
                return r;
            }
            catch (ReadFail) { }
        return null;
    }
    /// <summary>人物背包加上存档共用物品栏里每种物品的数量，和游戏检查钥匙时的算法一致（不含储物箱）。</summary>
    Dictionary<long, int>? Items(Frame f, int hero)
    {
        try
        {
            int inv = Id("InventoryComponent"), own = Id("InventoryOwnerComponent"), e = hero; if (!Has(f, e, inv)) { if (!Has(f, e, own)) return null; e = Rd<int>(Comp(f, e, own, 8)); if (e <= 0 || e >= f.Cap || !Has(f, e, inv)) return null; }
            long store = P(f.F + 0x1B0) + 0x18; var r = new Dictionary<long, int>(); Bag(store, Rd<long>(Comp(f, e, inv, 36) + 0x18), r);
            long realm = Rd<long>(P(f.F + 0x368) + 0xB68); int i = (int)realm; if (i > 0 && i < f.Cap && f.Info[i * 4 + 1] == (int)(realm >> 32) && Has(f, i, inv)) Bag(store, Rd<long>(Comp(f, i, inv, 36) + 0x18), r); return r;
        }
        catch (ReadFail) { return null; }
    }
    /// <summary>InventoryStorage 里的一个物品栏：编号和版本对得上才读。</summary>
    void Bag(long store, long iref, Dictionary<long, int> r)
    {
        long ents = P(P(store) + 0x10); int idx = (int)iref, ver = (int)(iref >> 32); if (idx < 0 || idx >= Rd<int>(ents + 0x18)) throw new ReadFail(); var h = Arr<long>(ents + 0x20 + idx * 0x20L, 4); if (ver == 0 || h[0] != ver * 2L) throw new ReadFail();
        int n = (int)h[3]; if (n is < 0 or > 5000) throw new ReadFail(); if (n == 0) return; const int W = 0x1F8 / 8; var a = Arr<long>(h[2], n * W); for (int i = 0; i < n; i++) if ((a[i * W] & 0xFF) == 0) { long id = a[i * W + 4]; r[id] = r.GetValueOrDefault(id) + (int)((ulong)a[i * W + 3] >> 32 & 0xFFFF); }
    }
    /// <summary>开发用：在自己的内存里摆出同样的结构，检查背包读取。</summary>
    public static string BagTest()
    {
        var g = new GameLink { _h = OpenProcess(0x0010 | 0x0400, false, Environment.ProcessId) }; byte* m = (byte*)NativeMemory.AllocZeroed(0x4000); long a = (long)m; long* store = (long*)m; store[0] = a + 0x100; *(long*)(m + 0x110) = a + 0x200; *(int*)(m + 0x218) = 4; byte* en = m + 0x220 + 2 * 0x20; *(long*)en = 7 * 2; *(long*)(en + 0x10) = a + 0x1000; *(int*)(en + 0x18) = 3;
        for (int i = 0; i < 3; i++) { byte* it = m + 0x1000 + i * 0x1F8; it[0] = (byte)(i == 2 ? 1 : 0); *(ushort*)(it + 0x1C) = (ushort)(i + 1); *(long*)(it + 0x20) = 4174370968087487041; }
        var r = new Dictionary<long, int>(); string s; try { g.Bag(a, 7L << 32 | 2, r); s = r.Count == 1 && r[4174370968087487041] == 3 ? "正常" : "数量不对"; try { g.Bag(a, 8L << 32 | 2, r); s += "，没拦住旧编号"; } catch (ReadFail) { } } catch (ReadFail) { s = "读取失败"; } NativeMemory.Free(m); g.Dispose(); return s;
    }
    readonly Dictionary<int, bool> _boxes = new(); Dictionary<int, bool> _saved = new(); Dictionary<long, long>? _prime; DateTime _savedAt, _savedOk; int _savedCount;
    /// <summary>存档内容（RealmContents）：任务状态表，以及没加载区域里门和梯子的开关记录。每 2 秒读一次。</summary>
    void Saved(long g)
    {
        if ((DateTime.UtcNow - _savedAt).TotalSeconds < 2) return; _savedAt = DateTime.UtcNow; for (int k0 = 0; k0 < 2; k0++) try
            {
                long c = P(Shared(g) + 0x1E8), l = P(P(c + 0x28) + 0x10); int n = Rd<int>(l + 0x18); if (n is < 0 or > 100000) throw new ReadFail(); var pr = new Dictionary<long, long>(); if (n > 0) { var a = Arr<long>(P(l + 0x10) + 0x20, n * 2); for (int i = 0; i < n; i++) pr[a[i * 2]] = a[i * 2 + 1]; }
                l = P(c + 0xF8); n = Rd<int>(l + 0x18); if (n is < 0 or > 200000) throw new ReadFail(); var sv = new Dictionary<int, bool>(); var bx = new Dictionary<int, bool>(); if (n > 0) { var a = Arr<long>(P(l + 0x10) + 0x20, n * 3); for (int i = 0; i < n; i++) { int id = (int)a[i * 3]; if (a[i * 3 + 1] > 0x10000 && (Gates.Doors.Contains(id) || Gates.Ladders.Contains(id))) sv[id] = Rd<byte>(a[i * 3 + 1] + 0x18) != 0; else if (a[i * 3 + 1] > 0x10000 && Gates.KeyBoxes.ContainsKey(id)) bx[id] = Rd<byte>(a[i * 3 + 1] + 0x18) != 0; } }
                _prime = pr; _saved = sv; _savedCount = n; _savedOk = DateTime.UtcNow; _boxes.Clear(); foreach (var (k, v) in bx) _boxes[k] = v; return;
            }
            catch (ReadFail) { }
        if ((DateTime.UtcNow - _savedOk).TotalSeconds > 10) { _prime = null; _saved = new(); _boxes.Clear(); } // 偶尔一次读不到时沿用；持续读不到就当不知道，避免换存档后沿用旧记录
    }
    /// <summary>诊断用：任务目标原始内容。</summary>
    public string QuestTest()
    {
        var sb = new StringBuilder(); var s = Read(); sb.AppendLine(Status); if (s == null) return sb.ToString(); sb.AppendLine($"玩家 {s.X:0.0} {s.Y:0.0} {s.Z:0.0}");
        long g = Game(); try { long v = Shared(g); sb.AppendLine($"共享数据 {TypeName(v)} 存档内容 {TypeName(P(v + 0x1E8))}，目标表 " + string.Join(" ", Enumerable.Range(0, 3).Select(i => Rd<long>(v + 0x208 + i * 8) is > 0x10000 and var l ? Rd<int>(l + 0x18).ToString() : "空"))); } catch (ReadFail) { sb.AppendLine("共享数据没读到"); }
        sb.AppendLine($"任务状态 {_prime?.Count.ToString() ?? "没读到"}，存档物件 {_savedCount}，存档里的门和梯子 {_saved.Count}，已加载的 {s.Gate.Live.Count}"); var rules = Gates.Rules(s.Gate); for (int i = 0; i < rules.Length; i++) { var a = Gates.All[i]; sb.AppendLine($"{a.Type} {a.X:0},{a.Y:0},{a.Z:0} " + string.Join(" ", a.Variants.Select(v => $"{(s.Gate.Live.TryGetValue(v.Guid, out bool o) ? "实时" : s.Gate.Saved.TryGetValue(v.Guid, out o) ? "存档" : "未知")}{(o ? "开" : "关")}")) + $" 条件 {Gates.Pass(a.Type == Gates.Type.Teleport ? a.Conds : a.Variants[0].Conds, s.Gate)} → [{rules[i].Fwd}|{rules[i].Back}]"); }
        sb.AppendLine($"背包物品 {s.Gate.Items?.Count.ToString() ?? "没读到"} 种"); foreach (var k in Gates.KeyBoxes.Values) sb.AppendLine($"钥匙 {k.Box}：{Gates.StateOf(k, s.Gate)}，背包 {s.Gate.Items?.GetValueOrDefault(k.Id)}，拾取点拿走 {(s.Gate.Boxes.TryGetValue(k.Box, out bool bt) ? bt : "未知")}，门 {string.Join(" ", k.Doors.Select(d => $"{d.X:0},{d.Y:0},{d.Z:0}={Gates.IsOpen(d, s.Gate)?.ToString() ?? "未知"}"))}");
        foreach (var m in s.Npcs.OrderByDescending(n => n.Spawned)) { var p = MapData.Points.Find(p => p.Npc && p.Guid == m.Guid); sb.AppendLine($"商人 {p?.Raw} {m.Guid} {(m.Spawned ? $"在场 {m.X:0},{m.Y:0},{m.Z:0}" : "不在")}"); }
        if (s.Quest == null) return sb.AppendLine("没有读到目标表").ToString(); foreach (var r in s.Quest) sb.AppendLine($"表{r.List} 类型{r.Type} 目标 {r.Target}");
        foreach (var k in s.QuestNpcs) sb.AppendLine($"实时NPC {k.Key} {k.Value}"); var guide = new QuestGuide(); guide.SetTargets(s.Quest, s.Gate, s.QuestNpcs, s.X, s.Z, true); foreach (var e in guide.Entries) sb.AppendLine($"任务 {e.Id} {e.Title} {(e.New ? "可接" : "进行中")} 目标 {e.Targets.Count}"); foreach (var t in guide.Targets) sb.AppendLine(t.ToString()); sb.AppendLine($"找不到坐标 {guide.Unknown}");
        guide.Update(s.X, s.Y, s.Z, "", s.Gate); for (int i = 0; i < 100 && guide.Runs == 0; i++) System.Threading.Thread.Sleep(50); guide.Update(s.X, s.Y, s.Z, "", s.Gate); if (guide.Route is { } rt) sb.AppendLine($"指向 {rt.Target.Title} {rt.Target.Key} {(rt.Legs == null ? "直线" : "路线")} {rt.Length:0} 米"); return sb.ToString();
    }
    /// <summary>游戏内时钟（秒）。</summary>
    double Clock(long frame) => Rd<long>(P(frame + 0x368) + 0xAE0) / 1e7;
    public string ClockTest() { if (!Connect()) return Status; long f() => P(P(P(Game() + 0x410) + 0x18) + 0x18); double a = Clock(f()); var w = Stopwatch.StartNew(); System.Threading.Thread.Sleep(8000); double b = Clock(f()); return $"game {TimeSpan.FromSeconds(b)} 每现实秒 {(b - a) / w.Elapsed.TotalSeconds:0.000}"; }
    /// <summary>诊断用：任务状态和目标表的原始内容。</summary>
    public string RawQuests() { if (Read() == null) return Status; var sb = new StringBuilder(); foreach (var (k, v) in _prime ?? new()) sb.AppendLine($"P {k} {v}"); long d = Shared(Game()); for (int i = 0; i < 3; i++) { long l = P(d + 0x208 + i * 8); int n = Rd<int>(l + 0x18), sz = (i == 1 ? 0x18 : 0x20) / 8; if (n == 0) continue; var b = Arr<long>(P(l + 0x10) + 0x20, n * sz); for (int k = 0; k < n; k++) sb.AppendLine($"T{i} " + string.Join(" ", b.Skip(k * sz).Take(sz))); } return sb.ToString(); }
    /// <summary>诊断用：连续读取 25 秒，统计失败次数和用时。</summary>
    public string Stable()
    {
        int n = 0, bad = 0, noq = 0, nos = 0, noi = 0; double full = 0, quick = 0, max = 0; var seen = new HashSet<string>(); var all = Stopwatch.StartNew(); while (all.Elapsed.TotalSeconds < 25)
        {
            var w = Stopwatch.StartNew(); var s = Read(); double ms = w.Elapsed.TotalMilliseconds; full += ms; max = Math.Max(max, ms); n++; if (s == null) bad++; else { if (s.Quest == null) noq++; else seen.Add(string.Join(",", s.Quest.Select(q => $"{q.List}:{q.Target}:{q.Type}").Distinct().OrderBy(q => q))); if (s.Gate.Quests == null) nos++; if (s.Gate.Items == null) noi++; }
            for (int i = 0; i < 5; i++) { w.Restart(); Read(false); quick += w.Elapsed.TotalMilliseconds; System.Threading.Thread.Sleep(33); }
        }
        return $"{Status} 完整读取 {n} 次，失败 {bad}，没有目标 {noq}，没有任务状态 {nos}，没有背包 {noi}；完整平均 {full / n:0.0} ms 最慢 {max:0.0}，快速平均 {quick / n / 5:0.0} ms，目标表出现过 {seen.Count} 种内容";
    }
    /// <summary>诊断用：对象的类型名。</summary>
    string TypeName(long o) { try { long k = P(o); return CStr(P(k + 0x10)); } catch (ReadFail) { return "?"; } }
    string CStr(long a) { var sb = new StringBuilder(); for (int i = 0; i < 80; i++) { byte c = Rd<byte>(a + i); if (c == 0) break; if (c is < 32 or > 126) return "?"; sb.Append((char)c); } return sb.ToString(); }
    /// <summary>诊断用：列出对象各字段指向的类型。</summary>
    /// <summary>开发用：玩家角色的碰撞半径和会挡住它的碰撞层。</summary>
    public string Body()
    {
        if (!Connect()) return Status; LoadTypes(); if ((Rd<int>(Game() + 0x2C0) & 2) == 0) return "不是离线单人"; var f = Open(P(P(P(Game() + 0x410) + 0x18) + 0x18)); int hero = Id("HeroComponent"), cc = Id("CharacterControllerComponent"); var sb = new StringBuilder();
        for (int e = 0; e < f.Cap; e++) if (Has(f, e, hero) && Has(f, e, cc)) { long a = Comp(f, e, cc, 296); int m = Rd<int>(a + 0x108); sb.AppendLine($"半径 {Rd<long>(a + 0xF0) / 65536.0:0.00} 重量 {Rd<long>(a + 0x100) / 65536.0:0.0} 掩码 {m} 不挡的层 {string.Join(",", Enumerable.Range(0, 32).Where(k => (m >> k & 1) == 0))}"); }
        return sb.ToString();
    }
    public string Dump(string path)
    {
        if (!Connect()) return Status; long g = Game(), q = P(g + 0x410), qq = P(q + 0x18); var sb = new StringBuilder(); void D(string n, long o, int from, int to) { sb.AppendLine($"== {n} {o:X} {TypeName(o)}"); for (int i = from; i < to; i += 8) try { long v = Rd<long>(o + i); sb.AppendLine($"  +{i:X} {v:X} {(v > 0x10000 ? TypeName(v) : "")}"); } catch (ReadFail) { } }
        D("game", g, 0x10, 0x480); D("q", q, 0x10, 0x80); D("qq", qq, 0x10, 0x80); D("sim", P(g + 0x10), 0x10, 0x30); foreach (int a in new[] { 0x10, 0x18, 0x20 }) try { D($"sim{a:X}", P(P(g + 0x10) + a), 0x190, 0x1C8); } catch (ReadFail) { } foreach (int a in new[] { 0x10, 0x18, 0x20, 0x28 }) try { long f = P(qq + a); D($"frame{a:X}", f, 0x180, 0x1D0); long y = P(f + 0x1B8); D("sync", y, 0x10, 0x40); if (TypeName(y).StartsWith("Frame")) D("syncframe", y, 0x190, 0x1C8); } catch (ReadFail) { } return sb.ToString();
    }
    /// <summary>诊断用：逐级走一遍指针，指出断在哪一步。</summary>
    public string Trace()
    {
        var sb = new StringBuilder(); if (!Connect()) return Status; long Step(string n, long a) { try { long v = Rd<long>(a); sb.AppendLine($"{n}: {v:X}"); return v; } catch (ReadFail) { sb.AppendLine($"{n}: 读不到 {a:X}"); return 0; } }
        sb.AppendLine($"base {_base:X}"); long c = Step("ComponentTypeId class", _base + RvaComponentTypeIdType), cs = Step("statics", c + 0xB8); Step("dict", cs + 8); Step("flags", cs + 0x30);
        long v = Step("ViewFrame class", _base + RvaViewFrameType), vs = Step("statics", v + 0xB8), i = Step("instance", vs + 0x20), a1 = Step("+1B0", i + 0x1B0), a2 = Step("+28", a1 + 0x28), g = Step("game +448", a2 + 0x448); Step("flags2C0", g + 0x2C0); long va = Step("+410", g + 0x410), fr = Step("+18", va + 0x18); Step("predicted +18", fr + 0x18);
        try { LoadTypes(); sb.AppendLine($"types {_ids.Count}: " + string.Join(' ', _ids)); } catch (ReadFail) { sb.AppendLine("LoadTypes 失败"); }
        try
        {
            long f0 = Rd<long>(fr + 0x18); sb.AppendLine($"used {Rd<int>(f0 + 0x88)} free {Rd<int>(f0 + 0x8C)} cap {Rd<int>(f0 + 0x94)} capA {Rd<int>(f0 + 0x98)} info {Rd<long>(f0 + 0xA0):X} mask {Rd<long>(f0 + 0xB0):X} msize {Rd<int>(f0 + 0xB8)} shift {Rd<int>(f0 + 0xBC)} blk {Rd<int>(f0 + 0xC0)} sparse {Rd<long>(f0 + 0xC8):X} n {Rd<int>(f0 + 0xD0)} store {Rd<long>(f0 + 0xD8):X}");
            long st = Rd<long>(f0 + 0xD8); void Dump(string n, long a, int c) { try { sb.AppendLine(n + ": " + string.Join(' ', Arr<long>(a, c).Select(q => q.ToString("X")))); } catch (ReadFail) { sb.AppendLine(n + " 失败"); } }
            Dump("store", st, 8); Dump("sparse", Rd<long>(f0 + 0xC8), 24); Dump("info", Rd<long>(f0 + 0xA0), 16); Dump("mask", Rd<long>(f0 + 0xB0), 16);
            var f = Open(f0); sb.AppendLine($"cap {f.Cap} words {f.Words} perPage {f.PerPage} info: " + string.Join(' ', f.Info[..32].Select(q => q.ToString("X"))) + " mask: " + string.Join(' ', f.Mask[..16].Select(q => q.ToString("X"))));
            foreach (var k in _ids) { int cnt = 0, first = -1; for (int e = 0; e < f.Cap; e++) if (Has(f, e, k.Value)) { cnt++; if (first < 0) first = e; } if (cnt > 0) { string r; try { r = $"{Comp(f, first, k.Value, (_flags[k.Value] & 2) != 0 ? 4 : Rd<int>(f.Sparse + k.Value * 0x60L + 4)):X}"; } catch (ReadFail) { r = "失败"; } sb.Append($"{k.Key}={cnt}(fl{_flags[k.Value]},{r}) "); } } sb.AppendLine();
        }
        catch (ReadFail) { sb.AppendLine("帧读取失败"); }
        return sb.ToString();
    }
    /// <summary>诊断用：列出玩家附近实体的编号、位置和组件。</summary>
    public string Probe(double radius)
    {
        var sb = new StringBuilder(); var s = Read(); sb.AppendLine(Status); if (s == null) return sb.ToString(); sb.AppendLine($"player {s.X:0.00} {s.Y:0.00} {s.Z:0.00} yaw {s.Yaw:0.00} linked {s.Entities.Count}");
        try
        {
            var f = Open(P(P(P(Game() + 0x410) + 0x18) + 0x18)); int tr = Id("TransformComponent"), link = Id("LinkedEntityComponent");
            for (int e = 0; e < f.Cap; e++) if (Has(f, e, tr)) try { var t = Arr<int>(Comp(f, e, tr, 32), 3); double x = t[0] / 65536.0, y = t[1] / 65536.0, z = t[2] / 65536.0; if (Math.Abs(x - s.X) > radius || Math.Abs(z - s.Z) > radius) continue; var n = new List<string>(); foreach (var k in _ids) if (Has(f, e, k.Value)) n.Add(k.Key.Replace("Component", "")); sb.AppendLine($"{e} id={(Has(f, e, link) ? Rd<long>(Comp(f, e, link, 16)) : 0)} {x:0.00} {y:0.00} {z:0.00} {string.Join(',', n)}"); } catch (ReadFail) { }
        }
        catch (ReadFail) { sb.AppendLine("读取失败"); }
        return sb.ToString();
    }
    /// <summary>诊断用：导出全部带编号的实体和几个状态组件的原始内容。</summary>
    public string DumpLinked()
    {
        var sb = new StringBuilder(); if (!Connect()) return Status; LoadTypes(); if ((Rd<int>(Game() + 0x2C0) & 2) == 0) return "不是离线单人";
        var f = Open(P(P(P(Game() + 0x410) + 0x18) + 0x18)); int link = Id("LinkedEntityComponent"); string[] raw = { "PendingRespawnComponent", "RespawnableEntityComponent", "SimpleHealthComponent", "ContainerComponent", "LootContainerComponent", "FarmableResourceComponent", "InteractableComponent", "NpcSpawnerComponent", "EntityInstanceData128Component", "DynamicSpawnerComponent", "DynamicallySpawnedObjectComponent", "SpawnerRefComponent" };
        for (int e = 0; e < f.Cap; e++) if (Has(f, e, link) || Has(f, e, Id("DynamicallySpawnedObjectComponent"))) try
            {
                sb.Append($"{(Has(f, e, link) ? Rd<long>(Comp(f, e, link, 16)) : 0)}\t#{e}/{f.Info[e * 4 + 1]},"); foreach (var k in _ids) if (Has(f, e, k.Value)) sb.Append(k.Key.Replace("Component", "")).Append(',');
                foreach (var r in raw) if (Has(f, e, Id(r))) { int size = Rd<int>(f.Sparse + Id(r) * 0x60L + 4); sb.Append($"\t{r}:{Convert.ToHexString(Arr<byte>(Comp(f, e, Id(r), size), size))}"); }
                sb.AppendLine();
            }
            catch (ReadFail) { sb.AppendLine("失败"); }
        return sb.ToString();
    }
}

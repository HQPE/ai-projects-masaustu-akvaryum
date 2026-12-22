using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace AkvaryumApp
{
    // ================================================================ Windows API
    static class Native
    {
        [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
        [StructLayout(LayoutKind.Sequential)] public struct PT { public int X, Y; public PT(int x, int y) { X = x; Y = y; } }
        [StructLayout(LayoutKind.Sequential, Pack = 1)] public struct BLEND { public byte Op, Flags, Alpha, Format; }
        [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder sb, int n);
        [DllImport("user32.dll")] public static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32.dll")] public static extern int ReleaseDC(IntPtr h, IntPtr dc);
        [DllImport("gdi32.dll")] public static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] public static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] public static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
        [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr o);
        [DllImport("user32.dll", SetLastError = true)] public static extern bool UpdateLayeredWindow(IntPtr h, IntPtr dst, ref PT pos, ref PT size, IntPtr src, ref PT srcPos, int key, ref BLEND b, int flags);
        [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll")] public static extern int SetWindowLong(IntPtr h, int i, int v);
        [DllImport("user32.dll")] public static extern bool DestroyIcon(IntPtr h);
        [DllImport("kernel32.dll")] public static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
        public static string ClassOf(IntPtr h) { StringBuilder sb = new StringBuilder(256); GetClassName(h, sb, 256); return sb.ToString(); }
    }

    // ================================================================ ölçümler
    static class Sensors
    {
        public static double Load, DiskUsed, GpuTemp = double.NaN, ZoneTemp = double.NaN;   // yük ve disk 0..1, sıcaklık °C
        static long idle0, total0; static bool first = true;

        static double Clamp(double v) { return Math.Max(0, Math.Min(1, v)); }
        // 60 °C altı temiz, 85 °C tam bulanık. Yük: sürekli %45 altı temiz, %95 tam bulanık.
        public static double MurkFrom(double temp, double load)
        {
            double t = double.IsNaN(temp) ? 0 : Clamp((temp - 60) / 25);
            return Math.Max(t, Clamp((load - 0.45) / 0.5));
        }
        // Yarısı boş disk yosunsuz, %97 dolu disk tam yosunlu.
        public static double AlgaeFrom(double used) { return Clamp((used - 0.5) / 0.47); }
        public static double Temp { get { return double.IsNaN(GpuTemp) ? ZoneTemp : double.IsNaN(ZoneTemp) ? GpuTemp : Math.Max(GpuTemp, ZoneTemp); } }

        public static void Start()
        {
            ReadDisk();
            Thread th = new Thread(Loop); th.IsBackground = true; th.Priority = ThreadPriority.BelowNormal; th.Start();
        }
        static void Loop()
        {
            for (int i = 0; ; i++)
            {
                try
                {
                    ReadLoad();
                    if (i % 10 == 0) { ReadGpu(); ReadZone(); }
                    if (i % 30 == 0) ReadDisk();
                }
                catch (Exception ex) { App.Log("Ölçüm: " + ex.Message); }
                Thread.Sleep(2000);
            }
        }
        static void ReadLoad()
        {
            long i, k, u; if (!Native.GetSystemTimes(out i, out k, out u)) return;
            long total = k + u;                      // kernel süresi boşta kalanı da içerir
            if (!first && total > total0)
            {
                double now = 1.0 - (i - idle0) / (double)(total - total0);
                Load += (Clamp(now) - Load) * 0.07;  // yaklaşık yarım dakikalık ortalama
            }
            first = false; idle0 = i; total0 = total;
        }
        static void ReadDisk()
        {
            DriveInfo d = new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory));
            DiskUsed = 1.0 - d.TotalFreeSpace / (double)d.TotalSize;
        }
        static void ReadGpu()
        {
            string exe = Path.Combine(Environment.SystemDirectory, "nvidia-smi.exe");
            // Pildeyken sorma: uyuyan ekran kartını uyandırıp pili yer.
            if (!File.Exists(exe) || SystemInformation.PowerStatus.PowerLineStatus == PowerLineStatus.Offline) { GpuTemp = double.NaN; return; }
            ProcessStartInfo si = new ProcessStartInfo(exe, "--query-gpu=temperature.gpu --format=csv,noheader,nounits");
            si.UseShellExecute = false; si.CreateNoWindow = true; si.RedirectStandardOutput = true;
            using (Process p = Process.Start(si))
            {
                if (!p.WaitForExit(5000)) { try { p.Kill(); } catch { } GpuTemp = double.NaN; return; }
                double best = double.NaN, v;
                foreach (string line in p.StandardOutput.ReadToEnd().Split('\n'))
                    if (double.TryParse(line.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out v) && (double.IsNaN(best) || v > best)) best = v;
                GpuTemp = best;
            }
        }
        static bool zoneBroken;
        static void ReadZone()
        {
            if (zoneBroken) return;
            try
            {
                double best = double.NaN;
                foreach (string n in new PerformanceCounterCategory("Thermal Zone Information").GetInstanceNames())
                    using (PerformanceCounter pc = new PerformanceCounter("Thermal Zone Information", "Temperature", n, true))
                    {
                        double c = pc.NextValue() - 273.15;
                        // Birçok anakart sabit, uydurma bir değer (17 °C, 28 °C) bildirir; onları sayma.
                        if (c > 30 && c < 115 && (double.IsNaN(best) || c > best)) best = c;
                    }
                ZoneTemp = best;
            }
            catch { zoneBroken = true; ZoneTemp = double.NaN; }
        }
    }

    // ================================================================ balıklar
    class Kind
    {
        public string Name; public string[] Art; public double Speed; public bool Bottom;
        public Kind(string n, double speed, bool bottom, params string[] art) { Name = n; Speed = speed; Bottom = bottom; Art = art; }
        public int W { get { return Art[0].Length; } }
        public int H { get { return Art.Length; } }
        // Hepsi sağa bakar; sola dönünce aynalanır.
        public static readonly Kind Goldfish = new Kind("Japon balığı", 7, false,
            "......oo....",
            "oo..ooooo...",
            "ohoooohhoko.",
            "Ooooooooooo.",
            "oO..oOOOo...",
            "O.....O.....");
        public static readonly Kind Neon = new Kind("Neon tetra", 12, false,
            "r..bbbb.",
            "rrbbbbkb",
            "r..rrrw.");
        public static readonly Kind Angel = new Kind("Melek balığı", 5, false,
            "...ee.....",
            "...eeK....",
            "e..eKee...",
            "eeeeKeKee.",
            "eeeeKeKeke",
            "eeeeKeKee.",
            "e..eKee...",
            "...eeK....",
            "...ee.....");
        public static readonly Kind Guppy = new Kind("Lepistes", 9, false,
            "vv.......",
            "vpv.ttt..",
            "Vvvttttkt",
            "vpv.ttt..",
            "VV.......");
        public static readonly Kind Cat = new Kind("Çöpçü balığı", 4, true,
            "...d.......",
            "d.ddddd....",
            "dddDddDkd..",
            "d.deeeeddd.",
            "........d.d");
        // Kalabalık arttıkça bu sırayla eklenir.
        public static readonly Kind[] Order = { Goldfish, Neon, Neon, Neon, Cat, Guppy, Angel, Neon, Guppy, Goldfish };
    }

    class Fish
    {
        public Kind K; public double X, Y, TX, TY, Face = 1, Wait, Fear, Phase;
    }
    class Food { public double X, Y, Life = 25; }
    class Bub { public double X, Y, Phase; }

    // ================================================================ akvaryumun kendisi (pencereden bağımsız)
    class Tank
    {
        public const int H = 54, Top = 13, Surf = 17, Sand = H - 5;
        public readonly int W; public readonly int[] Buf;   // ARGB, düz alfa
        public double Murk, Algae; public double Paw = -1;  // Paw: patinin kaç saniyedir göründüğü, -1 yok
        public const double PawTime = 5.5;
        public readonly List<Fish> Fishes = new List<Fish>();
        public readonly List<Food> Foods = new List<Food>();
        readonly List<Bub> bubs = new List<Bub>();
        readonly Random rnd; double time, pawX;

        public Tank(int w, int count, int seed)
        {
            W = w; Buf = new int[W * H]; rnd = new Random(seed);
            for (int i = 0; i < count; i++)
            {
                Fish f = new Fish(); f.K = Kind.Order[i % Kind.Order.Length];
                f.X = R(3, W - f.K.W - 3); f.Phase = R(0, 6); f.Y = f.K.Bottom ? Sand - f.K.H + 1 : R(Surf + 2, Sand - f.K.H - 1);
                f.Face = rnd.Next(2) == 0 ? 1 : -1; Pick(f); Fishes.Add(f);
            }
        }
        double R(double a, double b) { return b <= a ? a : a + rnd.NextDouble() * (b - a); }

        // ------------------------------------------------------------ hareket
        void Pick(Fish f)
        {
            f.TX = R(3, W - f.K.W - 3);
            double low = Sand - f.K.H - 1;
            if (Murk > 0.55) low = Surf + 1 + (low - Surf) * 0.35;  // bulanık suda yüzeye çıkarlar
            f.TY = f.K.Bottom ? Sand - f.K.H + 1 : R(Surf + 1, low);
        }
        public void Feed(double x)
        {
            if (Foods.Count > 24) return;
            for (int i = 0; i < 5; i++) { Food f = new Food(); f.X = Math.Max(3, Math.Min(W - 4, x + R(-5, 5))); f.Y = Surf + R(-1, 1); Foods.Add(f); }
        }
        public void CallPaw() { if (Paw < 0) { Paw = 0; pawX = R(12, W - 30); } }
        double PawDepth()
        {
            if (Paw < 0) return 0;
            double inn = Math.Min(1, Paw / 0.7), outt = Math.Min(1, (PawTime - Paw) / 0.7);
            return Math.Max(0, Math.Min(inn, outt)) * 31 + (Paw > 1 && Paw < PawTime - 1 ? Math.Sin(Paw * 7) * 3 : 0);
        }

        public void Step(double dt)
        {
            time += dt;
            if (Paw >= 0) { Paw += dt; if (Paw > PawTime) Paw = -1; }
            for (int i = Foods.Count - 1; i >= 0; i--)
            {
                Food f = Foods[i]; f.Life -= dt;
                if (f.Y < Sand - 1) { f.Y += dt * 2.6; f.X += Math.Sin(time * 2 + i) * dt; }
                if (f.Life <= 0) Foods.RemoveAt(i);
            }
            for (int i = bubs.Count - 1; i >= 0; i--) { bubs[i].Y -= dt * 9; if (bubs[i].Y <= Surf) bubs.RemoveAt(i); }
            if (rnd.NextDouble() < dt * 0.5 * W / 170.0) { Bub b = new Bub(); b.X = R(6, W - 6); b.Y = Sand - 1; b.Phase = R(0, 6); bubs.Add(b); }
            foreach (Fish f in Fishes) Swim(f, dt);
        }
        void Swim(Fish f, double dt)
        {
            double mw = f.K.W, mh = f.K.H, sp = f.K.Speed * (1 - 0.6 * Murk);
            if (Paw >= 0 && Paw < PawTime - 1 && Math.Abs(f.X + mw / 2 - pawX - 8) < 40)
            {
                f.Fear = 1.5; f.Wait = 0;
                bool right = f.X + mw / 2 > pawX + 8;
                if (right && pawX > W - 40) right = false; else if (!right && pawX < 32) right = true;
                f.TX = right ? Math.Min(W - mw - 3, pawX + 50) : Math.Max(3, pawX - 45 - mw);
                f.TY = Sand - mh - (f.K.Bottom ? -1 : 1);
            }
            if (f.Fear > 0) { f.Fear -= dt; sp = 45; }
            else if (Foods.Count > 0)
            {
                Food best = null; double bd = 1e9;
                foreach (Food o in Foods)
                {
                    if (f.K.Bottom && o.Y < Sand - 6) continue;
                    double d = Math.Abs(o.X - f.X - mw / 2) + Math.Abs(o.Y - f.Y - mh / 2); if (d < bd) { bd = d; best = o; }
                }
                if (best != null && bd < 90)
                {
                    f.Wait = 0; sp *= 2.4;
                    double mouth = f.Face > 0 ? mw - 1 : 0;
                    f.TX = Math.Max(2, Math.Min(W - mw - 2, best.X - (best.X > f.X + mw / 2 ? mw - 1 : 0)));
                    f.TY = f.K.Bottom ? Sand - mh + 1 : Math.Max(Surf + 1, Math.Min(Sand - mh, best.Y - mh / 2));
                    if (Math.Abs(f.X + mouth - best.X) < 3 && Math.Abs(f.Y + mh / 2 - best.Y) < mh / 2 + 2) { Foods.Remove(best); Pick(f); }
                }
            }
            if (f.Wait > 0) { f.Wait -= dt; return; }
            double dx = f.TX - f.X, dy = f.TY - f.Y, dist = Math.Sqrt(dx * dx + dy * dy);
            if (dist < 1) { Pick(f); if (f.Fear <= 0) f.Wait = R(0.3, f.K.Bottom ? 6 : 2.5); return; }
            double s = Math.Min(dist, sp * dt);
            if (Math.Abs(dx) > 1) f.Face = dx > 0 ? 1 : -1;
            f.X += dx / dist * s; f.Y += dy / dist * s;
        }

        // ------------------------------------------------------------ çizim
        static readonly Dictionary<char, int> Pal = new Dictionary<char, int> {
            {'k', 0x3a2a2b}, {'o', 0xf08a3c}, {'O', 0xc85f28}, {'h', 0xffc27a}, {'r', 0xe0504a}, {'b', 0x46b4f0}, {'w', 0xf6f1e7}, {'e', 0xefe3c0}, {'K', 0x54464a},
            {'v', 0xa566d0}, {'V', 0x7a45a4}, {'p', 0xf3a6d8}, {'t', 0xf2d15c}, {'d', 0xa08468}, {'D', 0x6e5744} };
        // Aynı noktaya hep aynı sayıyı verir; yosun her karede yer değiştirmesin.
        static double Hash(int x, int y) { unchecked { uint h = (uint)(x * 374761393 + y * 668265263); h = (h ^ (h >> 13)) * 1274126177; return ((h ^ (h >> 16)) & 0xffff) / 65535.0; } }
        static int Mix(int a, int b, double f)
        {
            int r = (int)(((a >> 16) & 255) * (1 - f) + ((b >> 16) & 255) * f), g = (int)(((a >> 8) & 255) * (1 - f) + ((b >> 8) & 255) * f), bl = (int)((a & 255) * (1 - f) + (b & 255) * f);
            return r << 16 | g << 8 | bl;
        }
        void Px(int x, int y, int rgb, double a)
        {
            if (x < 0 || y < 0 || x >= W || y >= H || a <= 0) return;
            int i = y * W + x; double ba = ((Buf[i] >> 24) & 255) / 255.0, oa = a + ba * (1 - a);
            Buf[i] = (int)Math.Round(oa * 255) << 24 | Mix(Buf[i] & 0xffffff, rgb, a / oa);
        }
        void Box(int x, int y, int w, int h, int rgb, double a) { for (int yy = y; yy < y + h; yy++) for (int xx = x; xx < x + w; xx++) Px(xx, yy, rgb, a); }

        int SandTop(int x) { return Sand + (int)Math.Round(Math.Sin(x * 0.09) * 0.8 + Math.Sin(x * 0.031 + 1) * 0.9); }

        public void Render()
        {
            Array.Clear(Buf, 0, Buf.Length);
            int murkCol = 0x6b6a34;
            for (int x = 1; x < W - 1; x++)
            {
                int wave = Surf + (Math.Sin(x * 0.22 + time * 1.6) + Math.Sin(x * 0.09 - time) > 1.1 ? -1 : 0);
                for (int y = wave; y < H - 1; y++)
                {
                    int c = Mix(0x7fd0e8, 0x2a6fa8, (y - Surf) / (double)(H - Surf));
                    Px(x, y, Mix(c, murkCol, Murk * 0.7), y == wave ? 0.85 : 0.62 + 0.23 * Murk);
                }
            }
            for (int px = 9; px < W - 6; px += 23) Plant(px + (int)(Hash(px, 1) * 9), 9 + (int)(Hash(px, 2) * 15), px);
            Amphora(W / 3 + 6);
            for (int x = 1; x < W - 1; x++)
                for (int y = SandTop(x); y < H - 1; y++) { double n = Hash(x, y); Px(x, y, n > 0.86 ? 0xb08a58 : n < 0.1 ? 0xf3dfae : 0xdcc08a, 1); }

            foreach (Bub b in bubs) Px((int)Math.Round(b.X + Math.Sin(time * 3 + b.Phase)), (int)b.Y, 0xe8fbff, 0.8);
            foreach (Food f in Foods) Px((int)f.X, (int)f.Y, 0xb5532f, 1);
            foreach (Fish f in Fishes) DrawFish(f);

            // bulanıklık: balıkların da önünden geçer
            if (Murk > 0.01)
            {
                for (int y = Surf; y < H - 1; y++) for (int x = 1; x < W - 1; x++) Px(x, y, murkCol, Murk * 0.55);
                int n = (int)(Murk * W * 0.5);
                for (int i = 0; i < n; i++)
                {
                    double sx = Hash(i, 71) * (W - 4) + Math.Sin(time * 0.4 + i) * 3, sy = Surf + 1 + (Hash(i, 72) * (H - Surf - 4) + time * (0.4 + Hash(i, 73))) % (H - Surf - 4);
                    Px(2 + (int)Math.Abs(sx) % (W - 4), (int)sy, 0xa89c5a, 0.7);
                }
            }
            DrawAlgae();
            // cam
            for (int y = Top; y < H; y++) { Px(0, y, 0xdff4fa, 0.75); Px(W - 1, y, 0xdff4fa, 0.75); }
            for (int x = 0; x < W; x++) { Px(x, H - 1, 0x4a5560, 0.9); Px(x, Top, 0xdff4fa, 0.35); }
            for (int i = 0; i < 9; i++) { Px(5 + i / 3, Top + 14 - i, 0xffffff, 0.35); Px(W - 8 + i / 3, Top + 22 - i, 0xffffff, 0.25); }
            if (Paw >= 0) DrawPaw((int)pawX, (int)PawDepth());
        }
        void Plant(int x, int h, int seed)
        {
            int baseY = SandTop(x);
            for (int i = 0; i < h; i++)
            {
                int sx = x + (int)Math.Round(Math.Sin(time * 0.9 + seed + i * 0.28) * i / 9.0);
                Px(sx, baseY - i, i % 3 == 0 ? 0x3f8f58 : 0x57b36a, 1);
                if (i % 4 == 2) Px(sx + (i % 8 == 2 ? 1 : -1), baseY - i, 0x7fd07f, 1);
            }
        }
        void Amphora(int x)
        {
            string[] a = { "..kkkk..", "...OO...", ".kOOOOk.", "k.ohOO.k", ".kohOOk.", ".oohOOO.", ".OwkwkO.", "..oOOO..", "...OO..." };
            int y0 = SandTop(x + 4) - a.Length + 1;
            for (int y = 0; y < a.Length; y++) for (int i = 0; i < 8; i++) if (a[y][i] != '.') Px(x + i, y0 + y, a[y][i] == 'k' ? 0x8a4a2c : Mix(Pal[a[y][i]], 0x9a6a4a, 0.45), 1);
        }
        void DrawFish(Fish f)
        {
            int x0 = (int)Math.Round(f.X), y0 = (int)Math.Round(f.Y + (f.K.Bottom ? 0 : Math.Sin(time * 1.4 + f.Phase) * 0.7)), w = f.K.W;
            bool flick = Math.Sin(time * (f.Fear > 0 ? 22 : 7) + f.Phase) > 0;
            for (int y = 0; y < f.K.H; y++) for (int x = 0; x < w; x++)
                {
                    char c = f.K.Art[y][x]; if (c == '.') continue;
                    if (x == 0 && flick) continue;      // kuyruk çırpması
                    Px(x0 + (f.Face > 0 ? x : w - 1 - x), y0 + y, Pal[c], 1);
                }
        }
        void DrawAlgae()
        {
            if (Algae <= 0.01) return;
            for (int x = 1; x < W - 1; x++)
            {
                int edge = Math.Min(x, W - 1 - x);
                double lump = 0.5 + 0.3 * Math.Sin(x * 0.17 + 2) + 0.2 * Math.Sin(x * 0.41);
                double floor = Algae * (1.5 + lump * 9), wall = Algae * (H - Surf) * Math.Max(0, 1 - edge / (2 + Algae * 9));
                int top = H - 1 - (int)Math.Max(floor, wall);
                for (int y = Surf + 1; y < H - 1; y++)
                {
                    double n = Hash(x, y);
                    if (y >= top && n < 0.88) Px(x, y, n < 0.3 ? 0x2f6b3a : n < 0.65 ? 0x468c46 : 0x6bab4e, 0.92);
                    else if (Hash(x / 3, y / 2 + 500) < Algae * Algae * 0.16 && n < 0.75) Px(x, y, 0x5a9a4a, 0.6);  // camdaki lekeler
                }
                // su yüzeyinden sarkan iplikler
                if (Hash(x, 900) < Algae * 0.35) { int len = 1 + (int)(Hash(x, 901) * Algae * 7); for (int i = 0; i < len; i++) Px(x + (int)Math.Round(Math.Sin(time + x + i * 0.5) * 0.6), Surf + i, 0x5f9e48, 0.85); }
            }
        }
        // Loki: gri British Shorthair patisi (k kontur, d gölge, m tüy, l açık tüy, p pembe yastık)
        static readonly string PawArm = "....kllmmmddk....";
        static readonly string[] PawFoot = {
            "...kllmmmmmddk...",
            "..kllmmmmmmmddk..",
            ".kllmmmpppmmmddk.",
            ".klmmmpppppmmmdk.",
            ".klmmpppppppmmdk.",
            ".klmmpppmpppmmdk.",
            "klppmmmmmmmmmppdk",
            "klppmmppmppmmppdk",
            "kllmmmppmppmmmddk",
            ".kkkllmmkllmmkkk.",
            "...kllmmkllmdk...",
            "....kkkk.kkkk...." };
        void DrawPaw(int x, int d)
        {
            for (int y = 0; y < d; y++)
            {
                int r = PawFoot.Length - (d - y); string row = r >= 0 ? PawFoot[r] : PawArm;
                double k = Math.Max(0, Math.Min(y, d - PawFoot.Length)) / 20.0; int sx = x + (int)Math.Round(Math.Sin(Paw * 4) * 4 * k * k);   // bilekten hafifçe sallanır
                for (int i = 0; i < row.Length; i++)
                {
                    char c = row[i]; if (c == '.') continue;
                    int col = c == 'k' ? 0x454b57 : c == 'd' ? 0x737b89 : c == 'l' ? 0xa3abb8 : c == 'p' ? 0xeb9aa9 : 0x8b93a1;
                    if (r < 0 && c == 'm' && Hash(i, y - d + 400) > 0.8) col = 0x7e8694;                 // tüy dokusu
                    if (y > Surf) col = Mix(col, 0x3f86b4, 0.14);                                      // suyun altı
                    Px(sx + i, y, col, y < 6 ? (y + 1) / 7.0 : 1);                                     // üstte yumuşakça kaybolur
                }
            }
            if (d <= Surf) return;
            for (int i = -2; i < 19; i++) if (Hash(i + 9, (int)(time * 6)) > 0.35) Px(x + i, Surf, 0xe8fbff, 0.85);   // köpük
            double t = Paw - 0.45;
            if (t > 0 && t < 0.9)
                for (int i = 0; i < 8; i++) { int side = i % 2 == 0 ? -1 : 1; Px((int)(x + 8 + side * (9 + t * (5 + i * 2))), (int)(Surf - (10 + i * 2) * t + 20 * t * t), 0xbfeaf8, 0.9); }
        }
        public Bitmap ToBitmap(int scale)
        {
            Bitmap b = new Bitmap(W * scale, H * scale, PixelFormat.Format32bppPArgb); Blit(b, scale); return b;
        }
        int[] line;
        public void Blit(Bitmap b, int s)
        {
            int bw = W * s; if (line == null || line.Length != bw) line = new int[bw];
            BitmapData d = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
            for (int y = 0; y < H; y++)
            {
                for (int x = 0; x < W; x++)
                {
                    int c = Buf[y * W + x], a = (c >> 24) & 255;
                    int p = a << 24 | ((c >> 16) & 255) * a / 255 << 16 | ((c >> 8) & 255) * a / 255 << 8 | (c & 255) * a / 255;
                    for (int k = 0; k < s; k++) line[x * s + k] = p;
                }
                for (int k = 0; k < s; k++) Marshal.Copy(line, 0, new IntPtr(d.Scan0.ToInt64() + (long)(y * s + k) * d.Stride), bw);
            }
            b.UnlockBits(d);
        }
    }

    // ================================================================ ayarlar
    class State
    {
        public int Scale = 3, Width = 170, Count = 7, X = int.MinValue, Y = int.MinValue;   // Width 0: bütün görev çubuğu
        public bool Top = true, Loki = true, Through = false, Welcomed = false;
        readonly string path;
        public State(string dir)
        {
            path = Path.Combine(dir, "ayarlar.txt");
            try
            {
                if (!File.Exists(path)) return;
                foreach (string l in File.ReadAllLines(path))
                {
                    int i = l.IndexOf('='), n; if (i < 0 || !int.TryParse(l.Substring(i + 1), out n)) continue;
                    switch (l.Substring(0, i))
                    {
                        case "boyut": Scale = Math.Max(2, Math.Min(5, n)); break;
                        case "genislik": Width = n == 0 ? 0 : Math.Max(100, Math.Min(400, n)); break;
                        case "balik": Count = Math.Max(1, Math.Min(30, n)); break;
                        case "x": X = n; break;
                        case "y": Y = n; break;
                        case "ustte": Top = n == 1; break;
                        case "loki": Loki = n == 1; break;
                        case "tiklama_gecsin": Through = n == 1; break;
                        case "karsilandi": Welcomed = n == 1; break;
                    }
                }
            }
            catch (Exception ex) { App.Log("Ayar okunamadı: " + ex.Message); }
        }
        public void Save()
        {
            try
            {
                File.WriteAllLines(path, new[] { "boyut=" + Scale, "genislik=" + Width, "balik=" + Count, "x=" + X, "y=" + Y, "ustte=" + (Top ? 1 : 0),
                    "loki=" + (Loki ? 1 : 0), "tiklama_gecsin=" + (Through ? 1 : 0), "karsilandi=" + (Welcomed ? 1 : 0) });
            }
            catch (Exception ex) { App.Log("Ayar yazılamadı: " + ex.Message); }
        }
    }

    // ================================================================ pencere
    class TankForm : Form
    {
        public Tank T; Bitmap bmp; readonly State st; readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
        readonly Stopwatch sw = Stopwatch.StartNew(); double last, nextPaw, fullCheck; bool hiddenByGame, errored;
        bool down, moved; Point downAt, formAt; public double TestUntil = -1;
        readonly Random rnd = new Random();

        public TankForm(State s)
        {
            st = s; FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; TopMost = st.Top; Text = "Akvaryum";
            Cursor = Cursors.Hand; nextPaw = 600 + rnd.NextDouble() * 1200;
            Rebuild();
            timer.Interval = 66; timer.Tick += delegate { Frame(); }; timer.Start();
        }
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams
        {
            get { CreateParams cp = base.CreateParams; cp.ExStyle |= 0x80000 | 0x80 | 0x08000000 | (st != null && st.Through ? 0x20 : 0); return cp; }
        }
        public void ApplyThrough()
        {
            int ex = Native.GetWindowLong(Handle, -20);
            Native.SetWindowLong(Handle, -20, st.Through ? ex | 0x20 : ex & ~0x20);
        }
        Screen HomeScreen() { return st.X == int.MinValue ? Screen.PrimaryScreen : Screen.FromPoint(new Point(st.X + 40, st.Y + 40)); }
        public void Rebuild()
        {
            Rectangle wa = HomeScreen().WorkingArea;
            int w = st.Width == 0 ? wa.Width / st.Scale : Math.Min(st.Width, wa.Width / st.Scale);
            double m = T == null ? Sensors.MurkFrom(Sensors.Temp, Sensors.Load) : T.Murk;
            T = new Tank(w, Math.Max(1, st.Width == 0 ? st.Count * w / 250 : st.Count), rnd.Next());
            T.Murk = m; T.Algae = Sensors.AlgaeFrom(Sensors.DiskUsed);
            if (bmp != null) bmp.Dispose();
            bmp = new Bitmap(w * st.Scale, Tank.H * st.Scale, PixelFormat.Format32bppPArgb);
            Size = bmp.Size; Place();
        }
        public void Place()
        {
            Rectangle wa = HomeScreen().WorkingArea;
            int x = st.X == int.MinValue ? wa.Right - Width - 24 : st.X, y = st.Y == int.MinValue ? wa.Bottom - Height : st.Y;
            if (st.Width == 0) { x = wa.Left; y = wa.Bottom - Height; }
            Location = new Point(Math.Max(wa.Left, Math.Min(wa.Right - Width, x)), Math.Max(wa.Top, Math.Min(wa.Bottom - Height, y)));
        }
        bool GameOnTop()
        {
            IntPtr h = Native.GetForegroundWindow(); if (h == IntPtr.Zero || h == Handle) return false;
            string c = Native.ClassOf(h); if (c == "Progman" || c == "WorkerW" || c == "XamlExplorerHostIslandWindow" || c == "MultitaskingViewFrame") return false;
            Native.RECT r; if (!Native.GetWindowRect(h, out r)) return false;
            Rectangle b = Screen.FromControl(this).Bounds;
            return r.L <= b.Left && r.T <= b.Top && r.R >= b.Right && r.B >= b.Bottom;
        }
        void Frame()
        {
            try
            {
                double now = sw.Elapsed.TotalSeconds, dt = Math.Min(0.2, now - last); last = now;
                if (now > fullCheck)
                {
                    fullCheck = now + 1; bool g = GameOnTop();
                    if (g != hiddenByGame) { hiddenByGame = g; Visible = !g; timer.Interval = g ? 1000 : 66; }
                    T.Algae = Sensors.AlgaeFrom(Sensors.DiskUsed);
                }
                if (hiddenByGame) return;
                bool test = now < TestUntil;
                double target = test ? 1 : Sensors.MurkFrom(Sensors.Temp, Sensors.Load);
                T.Murk += (target - T.Murk) * Math.Min(1, dt / (test ? 2 : 15));
                if (now > nextPaw) { nextPaw = now + 1200 + rnd.NextDouble() * 1800; if (st.Loki) T.CallPaw(); }
                T.Step(dt); T.Render(); T.Blit(bmp, st.Scale); Push();
            }
            catch (Exception ex) { if (!errored) { errored = true; App.Log(ex.ToString()); } }
        }
        public void Test() { TestUntil = sw.Elapsed.TotalSeconds + 15; }
        void Push()
        {
            IntPtr screen = Native.GetDC(IntPtr.Zero), mem = Native.CreateCompatibleDC(screen), hb = IntPtr.Zero, old = IntPtr.Zero;
            try
            {
                hb = bmp.GetHbitmap(Color.FromArgb(0)); old = Native.SelectObject(mem, hb);
                Native.PT pos = new Native.PT(Left, Top), size = new Native.PT(bmp.Width, bmp.Height), src = new Native.PT(0, 0);
                Native.BLEND b = new Native.BLEND(); b.Alpha = 255; b.Format = 1;
                if (!Native.UpdateLayeredWindow(Handle, screen, ref pos, ref size, mem, ref src, 0, ref b, 2) && !errored) { errored = true; App.Log("Pencere çizilemedi: " + Marshal.GetLastWin32Error()); }
            }
            finally
            {
                if (hb != IntPtr.Zero) { Native.SelectObject(mem, old); Native.DeleteObject(hb); }
                Native.DeleteDC(mem); Native.ReleaseDC(IntPtr.Zero, screen);
            }
        }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { down = true; moved = false; downAt = Cursor.Position; formAt = Location; } }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (!down) return; Point c = Cursor.Position; int dx = c.X - downAt.X, dy = c.Y - downAt.Y;
            if (!moved && Math.Abs(dx) + Math.Abs(dy) < 6) return;
            moved = true; if (st.Width != 0) Location = new Point(formAt.X + dx, formAt.Y + dy);
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Right) { App.ShowMenu(); return; }
            if (!down) return; down = false;
            if (!moved) { T.Feed(e.X / (double)st.Scale); return; }
            if (st.Width == 0) return;
            Rectangle wa = Screen.FromControl(this).WorkingArea;
            st.X = Left; st.Y = Math.Abs(Bottom - wa.Bottom) < 40 ? wa.Bottom - Height : Top;  // görev çubuğuna yapış
            Place(); st.X = Left; st.Y = Top; st.Save();
        }
    }

    // ================================================================ uygulama
    public static class App
    {
        static State st; static TankForm form; static NotifyIcon tray; static ContextMenuStrip menu; static string log, script;
        public static void Log(string s) { if (log == null) return; try { File.AppendAllText(log, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + s + Environment.NewLine); } catch { } }

        public static void Run(string scriptPath)
        {
            script = scriptPath; log = Path.Combine(Path.GetDirectoryName(script), "akvaryum-hata.log");
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AkvaryumMasaustu");
            Directory.CreateDirectory(dir);
            // Yeniden açılırsa eskisi kapanır, yenisi başlar.
            EventWaitHandle quit = new EventWaitHandle(false, EventResetMode.AutoReset, "AkvaryumMasaustuKapat");
            bool mine; Mutex mx = new Mutex(true, "AkvaryumMasaustu", out mine);
            if (!mine) { quit.Set(); try { mine = mx.WaitOne(4000); } catch (AbandonedMutexException) { mine = true; } if (!mine) return; }
            try
            {
                Native.SetProcessDPIAware(); Application.EnableVisualStyles();
                Application.ThreadException += delegate (object s, ThreadExceptionEventArgs e) { Log(e.Exception.ToString()); };
                st = new State(dir); Sensors.Start();
                form = new TankForm(st); BuildTray(); form.Show();
                Microsoft.Win32.SystemEvents.DisplaySettingsChanged += delegate { try { form.BeginInvoke((MethodInvoker)delegate { form.Rebuild(); }); } catch { } };
                System.Windows.Forms.Timer t = new System.Windows.Forms.Timer(); t.Interval = 500; int n = 0;
                t.Tick += delegate { if (quit.WaitOne(0)) { Application.Exit(); return; } if (n++ % 10 == 0) { string s = WaterText() + "\n" + AlgaeText(); tray.Text = s.Length > 63 ? s.Substring(0, 63) : s; } };   // Windows sınırı 63
                t.Start();
                if (!st.Welcomed) { st.Welcomed = true; st.Save(); tray.ShowBalloonTip(8000, "Akvaryum", "Balıkları beslemek için suya tıkla. Sağ tık menüyü açar.", ToolTipIcon.None); }
                Application.Run();
            }
            catch (Exception ex) { Log(ex.ToString()); }
            finally { if (tray != null) tray.Visible = false; try { mx.ReleaseMutex(); } catch { } GC.KeepAlive(mx); }
        }

        static string Pct(double v) { return "%" + (int)Math.Round(v * 100); }
        static string WaterText()
        {
            double m = form.T.Murk, t = Sensors.Temp;
            return "Su: " + (m < 0.1 ? "berrak" : m < 0.4 ? "hafif bulanık" : m < 0.75 ? "bulanık" : "çok bulanık") + " (" + (double.IsNaN(t) ? "" : (int)Math.Round(t) + " °C, ") + "yük " + Pct(Sensors.Load) + ")";
        }
        static string AlgaeText()
        {
            double a = Sensors.AlgaeFrom(Sensors.DiskUsed);
            return "Yosun: " + (a < 0.1 ? "yok" : a < 0.4 ? "az" : a < 0.75 ? "epey" : "her yerde") + " (disk " + Pct(Sensors.DiskUsed) + ")";
        }
        static ToolStripMenuItem Item(string text, Action a) { ToolStripMenuItem i = new ToolStripMenuItem(text); if (a != null) i.Click += delegate { a(); }; return i; }
        static ToolStripMenuItem Choice(string title, string[] names, int[] vals, Func<int> get, Action<int> set)
        {
            ToolStripMenuItem p = new ToolStripMenuItem(title);
            for (int i = 0; i < names.Length; i++) { int v = vals[i]; ToolStripMenuItem it = Item(names[i], delegate { set(v); st.Save(); form.Rebuild(); }); it.Tag = v; p.DropDownItems.Add(it); }
            p.DropDownOpening += delegate { foreach (ToolStripMenuItem it in p.DropDownItems) it.Checked = (int)it.Tag == get(); };
            return p;
        }
        static ToolStripMenuItem Toggle(string text, Func<bool> get, Action<bool> set)
        {
            ToolStripMenuItem i = null; i = Item(text, delegate { set(!get()); i.Checked = get(); st.Save(); }); i.Checked = get(); return i;
        }
        public static void ShowMenu() { typeof(NotifyIcon).GetMethod("ShowContextMenu", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(tray, null); }

        static void BuildTray()
        {
            menu = new ContextMenuStrip();
            ToolStripMenuItem water = Item("", null), algae = Item("", null); water.Enabled = algae.Enabled = false;
            menu.Items.Add(water); menu.Items.Add(algae);
            menu.Opening += delegate { water.Text = WaterText(); algae.Text = AlgaeText(); };
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(Item("Yem ver", delegate { form.T.Feed(form.T.W / 2); }));
            menu.Items.Add(Item("Loki'yi çağır", delegate { form.T.CallPaw(); }));
            menu.Items.Add(Item("Suyu bulandır (deneme, 15 sn)", delegate { form.Test(); }));
            menu.Items.Add(Item("Yosunu temizle: diskte yer aç...", delegate { try { Process.Start("ms-settings:storagesense"); } catch (Exception ex) { Log(ex.Message); } }));
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(Choice("Genişlik", new[] { "Dar", "Orta", "Geniş", "Bütün görev çubuğu" }, new[] { 110, 170, 280, 0 }, delegate { return st.Width; }, delegate (int v) { st.Width = v; }));
            menu.Items.Add(Choice("Boyut", new[] { "Küçük", "Orta", "Büyük" }, new[] { 2, 3, 4 }, delegate { return st.Scale; }, delegate (int v) { st.Scale = v; }));
            menu.Items.Add(Choice("Balıklar", new[] { "Az", "Orta", "Kalabalık" }, new[] { 4, 7, 12 }, delegate { return st.Count; }, delegate (int v) { st.Count = v; }));
            menu.Items.Add(Toggle("Her zaman üstte", delegate { return st.Top; }, delegate (bool v) { st.Top = v; form.TopMost = v; }));
            menu.Items.Add(Toggle("Tıklamalar içinden geçsin", delegate { return st.Through; }, delegate (bool v) { st.Through = v; form.ApplyThrough(); }));
            menu.Items.Add(Toggle("Loki ara sıra uğrasın", delegate { return st.Loki; }, delegate (bool v) { st.Loki = v; }));
            string lnk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), "Akvaryum.lnk");
            menu.Items.Add(Toggle("Windows açılınca başlat", delegate { return File.Exists(lnk); }, delegate (bool v) { try { if (v) MakeLink(lnk, script); else File.Delete(lnk); } catch (Exception ex) { Log("Başlangıç: " + ex.Message); } }));
            menu.Items.Add(Item("Konumu sıfırla", delegate { st.X = st.Y = int.MinValue; st.Save(); form.Place(); }));
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(Item("Çıkış", delegate { Application.Exit(); }));
            tray = new NotifyIcon(); tray.Icon = MakeIcon(); tray.Text = "Akvaryum"; tray.ContextMenuStrip = menu; tray.Visible = true;
            tray.MouseClick += delegate (object s, MouseEventArgs e) { if (e.Button == MouseButtons.Left) form.T.Feed(form.T.W / 2); };
        }
        public static void MakeLink(string lnk, string scriptPath)
        {
            object sh = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")); string d = Path.GetDirectoryName(scriptPath);
            object s = sh.GetType().InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, sh, new object[] { lnk }); Type t = s.GetType();
            t.InvokeMember("TargetPath", BindingFlags.SetProperty, null, s, new object[] { Path.Combine(Environment.SystemDirectory, "wscript.exe") });
            t.InvokeMember("Arguments", BindingFlags.SetProperty, null, s, new object[] { "\"" + Path.Combine(d, "Akvaryum.vbs") + "\"" });
            t.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, s, new object[] { d });
            t.InvokeMember("Save", BindingFlags.InvokeMethod, null, s, null);
        }
        static Icon MakeIcon()
        {
            using (Bitmap b = new Bitmap(16, 16))
            {
                string[] a = Kind.Goldfish.Art;
                for (int y = 0; y < a.Length; y++) for (int x = 0; x < a[0].Length; x++)
                    {
                        char c = a[y][x]; if (c == '.') continue;
                        Color col = c == 'k' ? Color.Black : c == 'O' ? Color.FromArgb(200, 95, 40) : c == 'h' ? Color.FromArgb(255, 194, 122) : Color.FromArgb(240, 138, 60);
                        b.SetPixel(2 + x, 3 + y + y / 2, col); if (y % 2 == 1 && 4 + y + y / 2 < 16) b.SetPixel(2 + x, 4 + y + y / 2, col);
                    }
                IntPtr h = b.GetHicon(); try { return (Icon)Icon.FromHandle(h).Clone(); } finally { Native.DestroyIcon(h); }
            }
        }

        // ------------------------------------------------------------ README görselleri ve denemeler için
        public static double Murk(double temp, double load) { return Sensors.MurkFrom(temp, load); }
        public static double Algae(double used) { return Sensors.AlgaeFrom(used); }
        public static Bitmap Picture(int width, int fish, double murk, double algae, double seconds, bool paw, bool feed, int scale)
        {
            Tank t = new Tank(width, fish, 5); t.Murk = murk; t.Algae = algae;
            for (double s = 0; s < seconds; s += 0.066) t.Step(0.066);
            if (feed) t.Feed(width / 2); if (paw) t.CallPaw();
            for (double s = 0; s < 1.4; s += 0.066) t.Step(0.066);
            t.Render(); return t.ToBitmap(scale);
        }
        // Uzun süre yüzdürür; kaç balığın camdan çıktığını ve kaç yemin yendiğini döndürür.
        public static string Soak(int width, int fish, double murk, double minutes)
        {
            Tank t = new Tank(width, fish, 11); t.Murk = murk; int bad = 0, given = 0, expired = 0; double next = 5;
            for (double s = 0; s < minutes * 60; s += 0.066)
            {
                if (s > next) { next += 40; expired += t.Foods.Count; t.Foods.Clear(); t.Feed(width / 2); given += 5; if ((int)(s / 40) % 3 == 0) t.CallPaw(); }
                t.Step(0.066);
                foreach (Fish f in t.Fishes) if (double.IsNaN(f.X) || f.X < 1 || f.X + f.K.W > width - 1 || f.Y < Tank.Surf || f.Y + f.K.H > Tank.H) bad++;
            }
            return "disari=" + bad + " verilen=" + given + " yenmeyen=" + (expired + t.Foods.Count);
        }
    }
}

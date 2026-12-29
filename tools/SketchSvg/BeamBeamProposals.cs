using System;
using System.Collections.Generic;
using System.Linq;
using Ook.Steel.Core.UI;

/// <summary>Proposed cards of the category beam to beam (2026-12-29, waiting for Pavel). Same viewpoint, colours and sizes of parts as IsoCards; the main
/// beam is pale like a column, the secondary beam dark. Main 500 × 200, secondary 360 × 170, x = 0 on the axis of the main beam, z = 0 at its mid-depth.</summary>
static class BeamBeamProposals
{
    const double Hm = 500, Bm = 200, Tfm = 16, W = 5, Zt = 250, In = Zt - Tfm, Edge = Bm / 2;      // main beam
    const double Hs = 360, Bs = 170, Tf = 13, Tw = 8, N = Tw / 2;                                   // secondary beam
    const double Clear = Edge + 10, Notch = 50, L = 430;

    /// <summary>The secondary beam as it is cut: x0 end of the web, xt and xb ends of the flanges, dt and db depths of the notches.</summary>
    class Cut
    {
        public double Top = Zt, H = Hs, X0 = W + 10, Xt = Clear, Xb = W + 10, Dt = Notch, Db, X1 = L; public bool U; public Ink3? C;
        public double Bot => Top - H; public double Mid => (Top - (Xt > X0 ? Dt : Tf) + Bot + (Xb > X0 ? Db : Tf)) / 2;
    }
    static double[] Clean(params double[] p)
    {
        var l = new List<double>();
        for (int i = 0; i < p.Length; i += 2) if (l.Count == 0 || Math.Abs(l[l.Count - 2] - p[i]) + Math.Abs(l[l.Count - 1] - p[i + 1]) > 0.01) { l.Add(p[i]); l.Add(p[i + 1]); }
        if (Math.Abs(l[0] - l[l.Count - 2]) + Math.Abs(l[1] - l[l.Count - 1]) < 0.01) l.RemoveRange(l.Count - 2, 2);
        return l.ToArray();
    }
    /// <summary>n: the side of the web that looks at the viewer (-1 for the beam to the right, +1 for the one to the left).</summary>
    static void Beam(Iso s, Cut b, int n = -1)
    {
        double zi = b.Top - Tf, zo = b.Bot + Tf, zn = b.Xt > b.X0 ? b.Top - b.Dt : zi, zb = b.Xb > b.X0 ? b.Bot + b.Db : zo; var c = b.C ?? Iso.Beam;
        double y0 = -N, y1 = N, f0 = -Bs / 2, f1 = Bs / 2; if (b.U) { f0 = n < 0 ? -N : N - 95; f1 = f0 + 95; }
        double m = Math.Max(b.Xt, b.Xb);
        if (m > b.X0) s.PlateXZ(y0, y1, c, new[] { Clean(b.X0, zb, m, zb, m, zn, b.X0, zn), Clean(m, zo, b.X1, zo, b.X1, zi, m, zi, m, zn, m, zb) });
        else s.PlateXZ(y0, y1, c, b.X0, zo, b.X1, zo, b.X1, zi, b.X0, zi);
        if (b.Xb < m) s.PlateXZ(y0, y1, c, b.Xb, zo, m, zo, m, zb, b.Xb, zb);
        s.Plate(b.Xt, b.X1, f0, f1, zi, b.Top, c).Plate(b.Xb, b.X1, f0, f1, b.Bot, zo, c);
    }
    static Iso Main(double y0 = -300, double y1 = 330) { var s = new Iso(); s.At(0, 0, 0, 90).BeamI(y0, y1, Zt, Hm, Bm, Tfm, 2 * W, Iso.Column); return s.At(); }
    static Iso Side(Iso s, int i, double yaw = 0, double slope = 0) => s.At(0, 0, 0, i * 180 + yaw, slope, true);
    static (double a, double b) Near(int n, double t) => n < 0 ? (-N - t, -N) : (N, N + t);
    static double[] Rows(double mid, int k, double p) => Enumerable.Range(0, k).Select(i => mid + p * ((k - 1) / 2.0 - i)).ToArray();

    // ---------------- pinned ----------------
    static void Fin(Iso s, int n, Cut b, double x1, double xb, double half, int rows = 3, double p = 70, double x0 = W)
    {
        var (a, c) = Near(n, 10); double z = b.Mid;
        s.Plate(x0, x1, a, c, z - half, z + half, Iso.Cover).WeldZ(x0, n * (N + 10), 9, n * 9, z - half, z + half);
        foreach (var q in Rows(z, rows, p)) s.Bolt('y', xb, 0, q, -n * N, n * (N + 10), 20);
    }
    static Sketch G1(Cut c = null, int sides = 1, double yaw = 0, double slope = 0, double y1 = 330, int rows = 3)
    {
        var s = Main(-300, y1);
        for (int i = sides - 1; i >= 0; i--) { int n = i == 0 ? -1 : 1; Side(s, i, yaw, slope); var b = c ?? new Cut(); if (yaw != 0) b = new Cut { X0 = 64, Xt = 172, Xb = 64, X1 = 500 }; Beam(s, b, n); Fin(s, n, b, b.X0 + 90, b.X0 + 45, 35 * rows, rows); }
        return s.ToSketch();
    }
    static Cut Long => new Cut { X0 = Clear, Xt = Clear, Xb = Clear, X1 = L + 60 };
    static Sketch G2(int sides = 1)
    {
        var s = Main();
        for (int i = sides - 1; i >= 0; i--) { Side(s, i); var b = Long; Beam(s, b, i == 0 ? -1 : 1); Fin(s, i == 0 ? -1 : 1, b, Clear + 105, Clear + 55, 115); }
        return s.ToSketch();
    }
    /// <summary>Plate over the full depth of the main beam, corners cut at its web.</summary>
    static void Rib(Iso s, int n, double mid, double half, double x1, double cut = 28)
    {
        var (a, c) = Near(n, 10); double e = Edge - 2;
        var body = Clean(W, -In + cut, W + cut, -In, e, -In, e, mid - half, e, mid + half, e, In, W + cut, In, W, In - cut);
        if (x1 > e) s.PlateXZ(a, c, Iso.Cover, new[] { body, new[] { e, mid - half, x1, mid - half, x1, mid + half, e, mid + half } }); else s.PlateXZ(a, c, Iso.Cover, body);
        s.WeldZ(W, n * (N + 10), 9, n * 9, -In + cut, In - cut);
    }
    static Sketch G3(int sides = 1)
    {
        var s = Main();
        for (int i = sides - 1; i >= 0; i--)
        {
            int n = i == 0 ? -1 : 1; Side(s, i); var b = new Cut { Xb = Clear, Db = 40 }; Beam(s, b, n); Rib(s, n, b.Mid, 110, 0);
            foreach (var q in Rows(b.Mid, 3, 70)) s.Bolt('y', 58, 0, q, -n * N, n * (N + 10), 20);
        }
        return s.ToSketch();
    }
    static Sketch G4(int sides = 1)
    {
        var s = Main();
        for (int i = sides - 1; i >= 0; i--)
        {
            int n = i == 0 ? -1 : 1; Side(s, i); var b = Long; Beam(s, b, n); Rib(s, n, b.Mid, 115, Clear + 105);
            foreach (var q in Rows(b.Mid, 3, 70)) s.Bolt('y', Clear + 55, 0, q, -n * N, n * (N + 10), 20);
        }
        return s.ToSketch();
    }
    static Sketch G5(int sides = 1)
    {
        var s = Main(); const double t = 10;
        for (int i = sides - 1; i >= 0; i--)
        {
            int n = i == 0 ? -1 : 1; Side(s, i); var b = new Cut { X0 = W + t, Xb = W + t }; double z = b.Mid + 10, h = 120; Beam(s, b, n);
            s.Plate(W, W + t, -80, 80, z - h, z + h, Iso.End).WeldZ(W + t, n * N, 8, n * 8, z - h, z + h);
        }
        s.At(); foreach (var z in Rows(new Cut().Mid + 10, 3, 75)) foreach (var y in new[] { -48.0, 48 }) s.Bolt('x', 0, y, z, W + t, sides > 1 ? -W - t : -W, 20);
        return s.ToSketch();
    }
    static Sketch G6(int sides = 1)
    {
        var s = Main(); const double t = 10, a = 90, h = 110;
        for (int i = sides - 1; i >= 0; i--)
        {
            Side(s, i); var b = new Cut(); double z = b.Mid; Beam(s, b, i == 0 ? -1 : 1);
            foreach (var q in new[] { 1, -1 })
                s.Plate(W, W + t, Math.Min(q * N, q * (N + a)), Math.Max(q * N, q * (N + a)), z - h, z + h, Iso.Cover)
                 .Plate(W + t, W + a, Math.Min(q * N, q * (N + t)), Math.Max(q * N, q * (N + t)), z - h, z + h, Iso.Cover);
            int n = i == 0 ? -1 : 1; foreach (var q in Rows(z, 3, 70)) s.Bolt('y', W + 55, 0, q, -n * (N + t), n * (N + t), 20);
        }
        s.At(); foreach (var z in Rows(new Cut().Mid, 3, 70)) foreach (var y in new[] { -58.0, 58 }) s.Bolt('x', 0, y, z, W + t, sides > 1 ? -W - t : -W, 20);
        return s.ToSketch();
    }
    static Sketch G7()
    {
        var s = Main(); Side(s, 0); var b = new Cut(); Beam(s, b); double z = b.Bot;
        s.Plate(W, 135, -95, 95, z - 16, z, Iso.Cover).PlateXZ(-6, 6, Iso.Rib, W, -In, 45, -In, 125, z - 60, 125, z - 16, W, z - 16)
         .WeldY(W, z - 16, 9, -9, -95, -6).WeldZ(W, -6, 9, -9, -In, z - 26);
        foreach (var y in new[] { -52.0, 52 }) s.Bolt('z', 80, y, 0, z - 16, z + Tf, 20);
        Fin(s, -1, new Cut { Top = b.Top + 45, H = b.H }, 105, 60, 60, 2, 65);
        return s.ToSketch();
    }
    static Sketch G8(int sides = 1)
    {
        var s = new Iso(); const double o = 125, t = 10, i0 = o - t, z0 = Zt - 400, z1 = Zt;
        s.At().PlateXZ(-300, 330, Iso.Column, new[] { new[] { -o, z0, o, z0, i0, z0 + t, -i0, z0 + t }, new[] { o, z0, o, z1, i0, z1 - t, i0, z0 + t }, new[] { o, z1, -o, z1, -i0, z1 - t, i0, z1 - t }, new[] { -o, z1, -o, z0, -i0, z0 + t, -i0, z1 - t } });
        for (int i = sides - 1; i >= 0; i--) { Side(s, i); var b = new Cut { X0 = o + 10, Xt = o + 10, Xb = o + 10, X1 = L + 60 }; Beam(s, b, i == 0 ? -1 : 1); Fin(s, i == 0 ? -1 : 1, b, o + 105, o + 58, 115, 3, 70, o); }
        return s.ToSketch();
    }

    // ---------------- rigid ----------------
    static Sketch M1()
    {
        var s = Main(); const double t = 20, top = 150, h = 300;
        for (int i = 1; i >= 0; i--)
        {
            int n = i == 0 ? -1 : 1; Side(s, i);
            s.Plate(W, W + t, -90, 90, -228, 228, Iso.End); var b = new Cut { Top = top, H = h, X0 = W + t, Xt = W + t, Xb = W + t }; Beam(s, b, n);
            s.WeldY(W + t, top, 11, 11, -Bs / 2, Bs / 2).WeldZ(W + t, n * N, 9, n * 9, b.Bot + Tf, top - Tf);
        }
        s.At(); foreach (var z in new[] { 192.0, 90, -90, -192 }) foreach (var y in new[] { -52.0, 52 }) s.Bolt('x', 0, y, z, W + t, -W - t, 22);
        return s.ToSketch();
    }
    static Sketch Fish(bool welded)
    {
        var s = Main(); double e = Clear + (welded ? 190 : 215), w = welded ? 62 : 85;
        for (int i = 1; i >= 0; i--)
        {
            int n = i == 0 ? -1 : 1; Side(s, i); var b = new Cut { X1 = L + 90 }; Beam(s, b, n); Fin(s, n, b, 105, 60, 80, 2, 80);
            double wb = welded ? 105 : 85, eb = W + 215; s.Plate(W, eb, -wb, wb, b.Bot - 12, b.Bot, Iso.Cover).WeldY(W, b.Bot - 12, 10, -10, -wb, wb);
            if (welded) s.WeldY(e, Zt, 11, 11, -w, w).Plate(Clear, e, n < 0 ? -w - 11 : w, n < 0 ? -w : w + 11, Zt, Zt + 10, Iso.WeldInk).Plate(W + 25, eb, n < 0 ? -Bs / 2 - 11 : Bs / 2, n < 0 ? -Bs / 2 : Bs / 2 + 11, b.Bot, b.Bot + 10, Iso.WeldInk);
            else foreach (var y in new[] { -50.0, 50 })
            {
                foreach (var x in new[] { e - 165, e - 100, e - 35 }) s.Bolt('z', x, y, 0, Zt - Tf, Zt + 12, 20);
                foreach (var x in new[] { 115.0, 180 }) s.Bolt('z', x, y, 0, b.Bot + Tf, b.Bot - 12, 20);
            }
        }
        s.At().Plate(-e, e, -w, w, Zt, Zt + 12, Iso.Cover);
        if (!welded) foreach (var x in new[] { -60.0, 60 }) foreach (var y in new[] { -50.0, 50 }) s.Bolt('z', x, y, 0, Zt - Tfm, Zt + 12, 20);
        return s.ToSketch();
    }
    static Sketch M4()
    {
        var s = Main(); const double xe = 240, t = 18;
        for (int i = 1; i >= 0; i--)
        {
            int n = i == 0 ? -1 : 1; Side(s, i); var b = new Cut { X0 = W, Xb = W, Xt = Edge + 14, Dt = 30, X1 = xe, C = Iso.Extension }; Beam(s, b, n);
            s.Butt(Edge, Edge + 14, -Bs / 2, Bs / 2, Zt - Tf - 2, Zt + 4).WeldZ(W, n * N, 9, n * 9, b.Bot + Tf, Zt - 50).WeldY(W, b.Bot, 10, -10, -Bs / 2, Bs / 2);
            double lo = b.Bot - 70; s.Plate(xe, xe + t, -95, 95, lo, Zt, Iso.End).Plate(xe + t, xe + 2 * t, -95, 95, lo, Zt, Iso.End);
            Beam(s, new Cut { X0 = xe + 2 * t, Xt = xe + 2 * t, Xb = xe + 2 * t, X1 = xe + 300 }, n);
            foreach (var z in new[] { Zt - 60, Zt - 140, b.Bot + 55, b.Bot - 35 }) foreach (var y in new[] { -52.0, 52 }) s.Bolt('x', 0, y, z, xe + 2 * t, xe, 20);
            s.WeldZ(xe + 2 * t, n * N, 9, n * 9, b.Bot + Tf, Zt - Tf);
        }
        return s.ToSketch();
    }

    // ---------------- over and under the main beam ----------------
    static void MainRibs(Iso s) { s.At(0, 0, 0, 90); foreach (var q in new[] { 1, -1 }) s.RibUp(-7, 7, q * W, q * (Edge - 3), -In, In); s.At(); }
    static Sketch L1(bool under)
    {
        var s = Main(); MainRibs(s); double zb = under ? -Zt - Hs : Zt; s.At().BeamI(-380, 420, zb + Hs, Hs, Bs, Tf, Tw).RibUp(-6, 6, -N, -Bs / 2 + 2, zb + Tf, zb + Hs - Tf).RibUp(-6, 6, N, Bs / 2 - 2, zb + Tf, zb + Hs - Tf);
        foreach (var x in new[] { -55.0, 55 }) foreach (var y in new[] { -50.0, 50 }) if (under) s.Bolt('z', x, y, 0, -Zt - Tf, -In, 20); else s.Bolt('z', x, y, 0, Zt + Tf, In, 20);
        return s.ToSketch();
    }
    static Sketch L2()
    {
        var s = Main(); MainRibs(s); double z = Zt + Hs / 2;
        for (int i = 1; i >= 0; i--)
        {
            Side(s, i); Beam(s, new Cut { Top = Zt + Hs, X0 = 5, Xt = 5, Xb = 5, X1 = 400 }, i == 0 ? -1 : 1);
            foreach (var y in new[] { -50.0, 50 }) s.Bolt('z', 55, y, 0, Zt + Tf, In, 20);
        }
        s.At().Plate(-125, 125, -N - 8, -N, z - 95, z + 95, Iso.Cover).Plate(-125, 125, N, N + 8, z - 95, z + 95, Iso.Cover);
        foreach (var x in new[] { -80.0, 80 }) foreach (var q in new[] { -50.0, 50 }) s.Bolt('y', x, 0, z + q, N + 8, -N - 8, 20);
        return s.ToSketch();
    }
    static Sketch Post()
    {
        var s = Main(-330, 360); s.At(0, 0, 0, 90); foreach (var x in new[] { -92.5, 92.5 }) foreach (var q in new[] { 1, -1 }) s.RibUp(x - 7, x + 7, q * W, q * (Edge - 3), -In, In);
        s.Plate(-190, 190, -100, 100, Zt, Zt + 20, Iso.End).ColumnI(200, 180, 15, 9, Zt + 20, Zt + 430);
        foreach (var x in new[] { -150.0, 150 }) foreach (var y in new[] { -55.0, 55 }) s.Bolt('z', x, y, 0, In, Zt + 20, 20);
        s.At(0, 0, 0, 90).WeldY(100, Zt + 20, 9, 9, -90, 90).WeldY(-100, Zt + 20, -9, 9, -90, 90);
        return s.ToSketch();
    }

    public static (string, string, Sketch)[] All => new[]
    {
        ("G", "G1", G1()), ("G", "G2", G2()), ("G", "G3", G3()), ("G", "G4", G4()), ("G", "G5", G5()), ("G", "G6", G6()), ("G", "G7", G7()), ("G", "G8", G8()),
        ("M", "M1", M1()), ("M", "M2", Fish(false)), ("M", "M3", Fish(true)), ("M", "M4", M4()), ("L", "L1", L1(false)), ("L", "L2", L2()), ("L", "L3", L1(true)), ("N", "N1", Post()),
    };
    static Cut Low => new Cut { Top = 170, H = 340, X0 = W + 10, Xt = W + 10 };
    public static (string, string, Sketch)[] Variants => new[]
    {
        ("v", "both", G1(null, 2)), ("v", "both5", G5(2)), ("v", "both4", G4(2)), ("v", "low", G1(Low)), ("v", "equal", G1(new Cut { H = Hm, Xb = Clear, Db = Notch }, 1, 0, 0, 330, 4)),
        ("v", "slope", G1(new Cut { X0 = W + 12, Xb = W + 12, Dt = 62 }, 1, 0, -10)), ("v", "skew", G1(null, 1, -28)), ("v", "channel", G1(new Cut { U = true })), ("v", "end", G1(null, 1, 0, 0, 95)),
    };
}

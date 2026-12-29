using System;
using System.Collections.Generic;
using System.Linq;
using Ook.Steel.BeamColumn;
using Ook.Steel.Core.UI;

/// <summary>Bases of posts V1–V6 and the anchor cage: cards for approval (Pavel 2026-12-29), no node code yet. Floor at z = 0, post axis at x = y = 0,
/// web along x; the facade is on the −x side.</summary>
static class PostProposals
{
    enum P { I, U, Q, O }
    static readonly Ink3 Concrete = Ink3.Hex(0xddd6c8), Panel = Ink3.Hex(0xe3ebf1), Steel = Iso.BoltInk;
    const double H = 120, R = 60;
    static Iso New() => new Iso(36, 24);
    static Iso Floor(this Iso s, double a = 190, double b = 150, double top = 0) => s.Plate(-a, a, -b, b, top - 60, top, Concrete);
    static Iso Post(this Iso s, P k, double z0, double z1)
    {
        if (k == P.I) return s.ColumnI(H, H, 11, 7, z0, z1);
        if (k == P.Q) return s.ColumnTube(H, 7, z0, z1);
        if (k == P.O) return s.ColumnRound(H, 7, z0, z1);
        // channel, open toward the viewer: web at the far side, flanges at ±x
        const double y0 = -35, y1 = 30, w = 23, f = 49;
        return s.PlateXY(z0, z1, Iso.Column, new[] { -R, y0, -f, y0, -f, w, -f, y1, -R, y1 }, new[] { -f, w, f, w, f, y1, -f, y1 }, new[] { f, y0, R, y0, R, y1, f, y1, f, w });
    }
    static Iso Anchor(this Iso s, double x, double y, double z, double d = 14)
    {
        double r = 1.15 * d;
        s.PlateXY(z, z + 3, Iso.Rib, Sketch.Ngon(x, y, r, 16, 0)).PlateXY(z + 3, z + 3 + 0.8 * d, Steel, Sketch.Ngon(x, y, d * 0.95, 6, Math.PI / 6));
        return s.PlateXY(z + 3 + 0.8 * d, z + 3 + 1.6 * d, Steel, Sketch.Ngon(x, y, d / 2, 12, 0));
    }
    static double Mid(P k) => k == P.U ? -2 : 0;
    static double Half(P k) => k == P.U ? 32 : 50;

    /// <summary>Welded to an embedded plate that is flush with the floor.</summary>
    static Sketch V1(P k)
    {
        var s = New().Floor().Plate(-105, 105, -95, 95, -12, 2, Iso.End).Post(k, 2, 300);
        if (k == P.O) return s.WeldRing(R, 2, 9, 9).ToSketch();
        if (k == P.Q) return s.WeldY(R, 2, 9, 9, -R, R).WeldX(-R, R, -R, 2, -9, 11).ToSketch();
        double a = k == P.I ? -R : -35, b = k == P.I ? R : 30;
        return s.WeldY(R, 2, 9, 9, a, b).WeldY(-R + 11, 2, 8, 8, a, k == P.I ? -4 : 23).WeldX(-R + 11, R - 11, k == P.I ? -3.5 : 23, 2, -8, 10).ToSketch();
    }
    /// <summary>Angle at the face x = side·R: welded or bolted to the post, one or two anchors.</summary>
    static void Cleat(Iso s, P k, int side, bool bolted, double h = 100, double leg = 95)
    {
        s.At(0, Mid(k), 0, side > 0 ? 0 : 180); double b = Half(k);
        s.Plate(R, R + 9, -b, b, 0, h, Iso.Cover).Plate(R + 9, R + leg, -b, b, 0, 9, Iso.Cover);
        foreach (var y in k == P.U ? new[] { 0.0 } : new[] { -27.0, 27 })
        {
            s.Anchor(R + 57, y, 9);
            if (bolted) s.Bolt('x', 0, y, 64, R + 9, k == P.Q ? R - 7 : R - 11, 13);
        }
        if (!bolted) { s.WeldZ(R, -b, 8, -8, 0, h); s.WeldZ(R, b, 8, 8, 0, h); s.WeldY(R, h, 8, 8, -b, b); }
        s.At();
    }
    static Sketch V2(P k) { var s = New().Floor().Post(k, 12, 300); Cleat(s, k, -1, false); Cleat(s, k, 1, false); return s.ToSketch(); }
    static Sketch V3(P k) { var s = New().Floor().Post(k, 12, 300); Cleat(s, k, -1, true); Cleat(s, k, 1, true); return s.ToSketch(); }
    /// <summary>One angle on the inner side, the outer face stays clear for the panels.</summary>
    static Sketch V4(P k)
    {
        var s = New().Plate(-R - 62, 190, -150, 150, -60, 0, Concrete).Plate(-R - 62, -R - 2, -150, 150, 0, 270, Panel).Post(k, 12, 300);
        Cleat(s, k, 1, false, 120, 110); return s.ToSketch();
    }
    /// <summary>Shoe: base plate with upright plates, the post is held by bolts through it.</summary>
    static Sketch V5(P k)
    {
        var s = New().Floor(200, 160).Plate(-135, 135, -100, 100, 0, 14, Iso.End).Post(k, 28, 320);
        if (k == P.Q)
        {
            foreach (var j in new[] { -1, 1 }) { double a = j < 0 ? -R - 9 : R; s.Plate(-50, 50, a, a + 9, 14, 150, Iso.Cover).WeldX(-50, 50, j < 0 ? a : a + 9, 14, j * 8, 8); }
            foreach (var x in new[] { -25.0, 25 }) s.Bolt('y', x, 0, 100, -R - 9, R + 9, 14);
        }
        else
        {
            double w = k == P.I ? -3.5 : 23;
            s.Plate(-42, 42, w - 9, w, 14, 160, Iso.Cover).WeldX(-42, 42, w - 9, 14, -8, 8);
            foreach (var x in new[] { -21.0, 21 }) foreach (var z in new[] { 80.0, 130 }) s.Bolt('y', x, 0, z, w - 9, w + 7, 12);
        }
        foreach (var x in new[] { -103.0, 103 }) foreach (var y in k == P.Q ? new[] { 0.0 } : new[] { -68.0, 68 }) s.Anchor(x, y, 14);
        return s.ToSketch();
    }
    /// <summary>Post in front of the slab edge. Open section: one angle on the slab, its upright leg bolted to the inner flange; tube: two angles, bolts through it.</summary>
    static Sketch V6(P k)
    {
        const double e = -R - 25; var s = New().Plate(-330, e, -190, 190, -110, 0, Concrete).Post(k, -190, 250);
        if (k != P.Q)
        {
            double m = Mid(k), b = 95;   // wider than the post: the anchors stand clear of it
            s.Plate(-R - 10, -R, m - b, m + b, 0, 130, Iso.Cover).Plate(-250, -R - 10, m - b, m + b, 0, 10, Iso.Cover);
            foreach (var y in new[] { -62.0, 62 }) s.Anchor(-175, m + y, 10);
            foreach (var y in k == P.U ? new[] { -8.0 } : new[] { -30.0, 30 }) foreach (var z in new[] { 50.0, 100 }) s.Bolt('x', 0, y, z, -R + 11, -R - 10, 13);
            return s.ToSketch();
        }
        foreach (var j in new[] { -1, 1 })
        {
            double y0 = j * R, a = Math.Min(y0, y0 + j * 9), c = Math.Min(y0 + j * 9, y0 + j * 85);
            s.Plate(-270, R - 5, a, a + 9, 0, 90, Iso.Cover).Plate(-270, e - 5, c, c + 76, 0, 9, Iso.Cover);
            foreach (var x in new[] { -230.0, -140 }) s.Anchor(x, y0 + j * 52, 9);
        }
        foreach (var x in new[] { -28.0, 28 }) s.Bolt('y', x, 0, 50, -R - 9, R + 9, 14);
        return s.ToSketch();
    }

    /// <summary>Anchors of a base joined by angles into a cage that is set before the concrete is poured. n: anchors along x and y.</summary>
    static Sketch Cage(double[] xs, double[] ys, bool inner)
    {
        var s = New(); const double L = -430, leg = 45, t = 6, d = 24;
        foreach (var x in xs) foreach (var y in ys)
        {
            if (!inner && x != xs.First() && x != xs.Last() && y != ys.First() && y != ys.Last()) continue;
            s.PlateXY(L, 95, Steel, Sketch.Ngon(x, y, d / 2, 12, 0)).Plate(x - 38, x + 38, y - 38, y + 38, L - 14, L, Iso.Rib);
            foreach (var z in new[] { 10.0, 58 }) s.Plate(x - 30, x + 30, y - 30, y + 30, z + (z > 50 ? 0 : 20), z + (z > 50 ? 6 : 26), Iso.Rib).PlateXY(z + (z > 50 ? 6 : 0), z + (z > 50 ? 26 : 20), Steel, Sketch.Ngon(x, y, 23, 6, Math.PI / 6));
        }
        double x0 = xs.First() - d / 2, x1 = xs.Last() + d / 2, y0 = ys.First() - d / 2, y1 = ys.Last() + d / 2;
        foreach (var z in new[] { -60.0, -300 })
        {
            s.Plate(x0 - 20, x1 + 20, y0 - t, y0, z - leg, z, Iso.Cover).Plate(x0 - 20, x1 + 20, y1, y1 + t, z - leg, z, Iso.Cover);
            s.Plate(x0 - 20, x1 + 20, y0 - leg, y0 - t, z - t, z, Iso.Cover).Plate(x0 - 20, x1 + 20, y1 + t, y1 + leg, z - t, z, Iso.Cover);
            s.Plate(x0 - leg, x0 - t, y0, y1, z - t - 48, z - 48, Iso.Cover).Plate(x1 + t, x1 + leg, y0, y1, z - t - 48, z - 48, Iso.Cover);
            s.Plate(x0 - t, x0, y0, y1, z - leg - 48, z - 48, Iso.Cover).Plate(x1, x1 + t, y0, y1, z - leg - 48, z - 48, Iso.Cover);
        }
        return s.ToSketch();
    }

    public static (string, string, Sketch)[] All
    {
        get
        {
            var l = new List<(string, string, Sketch)>(); string N(P k) => k == P.I ? "двутавр" : k == P.U ? "швеллер" : k == P.Q ? "квадратная или прямоугольная труба" : "круглая труба";
            foreach (var (c, f, ks) in new (string, Func<P, Sketch>, P[])[] { ("V1", V1, new[] { P.I, P.U, P.Q, P.O }), ("V2", V2, new[] { P.I, P.U, P.Q }), ("V3", V3, new[] { P.I, P.U, P.Q }), ("V4", V4, new[] { P.I, P.U, P.Q }), ("V5", V5, new[] { P.I, P.U, P.Q }), ("V6", V6, new[] { P.I, P.U, P.Q }) })
                foreach (var k in ks) l.Add((c, N(k), f(k)));
            l.Add(("A", "4 анкера, как в вашем семействе", Cage(new[] { -125.0, 125 }, new[] { -125.0, 125 }, true)));
            l.Add(("A", "6 анкеров базы B4 или B5", Cage(new[] { -210.0, 210 }, new[] { -135.0, 0, 135 }, true)));
            l.Add(("A", "8 анкеров под квадратную трубу", Cage(new[] { -210.0, 0, 210 }, new[] { -210.0, 0, 210 }, false)));
            return l.ToArray();
        }
    }
}

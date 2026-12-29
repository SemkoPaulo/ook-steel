using System;
using System.Collections.Generic;
using System.Linq;
using Ook.Steel.BeamColumn;
using Ook.Steel.Core.UI;

/// <summary>Column bases B1–B7: cards for approval, drawn with the engine of the plugin cards (no node code yet). Column axis at x = y = 0, web along x,
/// top of the base plate at z = 0.</summary>
static class BaseProposals
{
    const MemberKind I = MemberKind.ColumnI, Q = MemberKind.ColumnSquareTube, O = MemberKind.ColumnRoundTube;
    static readonly Ink3 Concrete = Ink3.Hex(0xddd6c8), Grout = Ink3.Hex(0xb9ae9a), Steel = Iso.BoltInk;
    const double Gr = 40;

    class Base
    {
        public Iso S; public MemberKind K; public double H, T, D = 24; public bool Bare;
        public double Half => H / 2;
        public Base Column(double top)
        {
            S.At();
            if (K == O) S.ColumnRound(H, 10, 0, top).WeldRing(Half, 0, 11, 11);
            else if (K == Q) { S.ColumnTube(H, 12, 0, top); Around(); }
            else
            {
                double tf = H > 250 ? 19 : 12, tw = H > 250 ? 11 : 8;
                S.ColumnI(H, H, tf, tw, 0, top);
                S.WeldY(Half, 0, 11, 11, -Half, Half).WeldY(-Half, 0, -11, 11, -Half, Half).WeldX(-Half + tf, Half - tf, -tw / 2, 0, -9, 9);
            }
            return this;
        }
        void Around() { S.WeldY(Half, 0, 11, 11, -Half, Half).WeldX(-Half, Half, -Half, 0, -11, 11); }
        /// <summary>Base plate, grout and the top of the foundation.</summary>
        public Base Plate(double a, double b, bool octagon = false)
        {
            S.At();
            double[] Oct(double r) { double w = r * Math.Tan(Math.PI / 8); return new[] { r, -w, r, w, w, r, -w, r, -r, w, -r, -w, -w, -r, w, -r }; }
            if (octagon) S.PlateXY(-T, 0, Iso.End, Oct(a)).PlateXY(-T - Gr, -T, Grout, Oct(a + 12));
            else S.Plate(-a, a, -b, b, -T, 0, Iso.End).Plate(-a - 12, a + 12, -b - 12, b + 12, -T - Gr, -T, Grout);
            if (!Bare) S.Plate(-a - 45, a + 45, -b - 45, b + 45, -T - Gr - 70, -T - Gr, Concrete);
            return this;
        }
        /// <summary>Anchor through the plate (or a chair whose top is at z): square washer, nut, thread end; the rod is seen between the chair and the plate.</summary>
        public Base Anchor(double x, double y, double z = 0, double under = 0)
        {
            double d = D, w = 1.35 * d;
            S.Plate(x - w, x + w, y - w, y + w, z, z + 9, Iso.Rib);
            S.PlateXY(z + 9, z + 9 + 0.85 * d, Steel, Sketch.Ngon(x, y, d * 0.95, 6, Math.PI / 6));
            S.PlateXY(z + 9 + 0.85 * d, z + 9 + 1.7 * d, Steel, Sketch.Ngon(x, y, d / 2, 12, 0));
            if (z > 0) S.PlateXY(0, under, Steel, Sketch.Ngon(x, y, d / 2, 12, 0));
            return this;
        }
        /// <summary>Upright rib on the face at distance r from the axis, in the direction of the current frame, at y; its outer upper corner is cut.</summary>
        public Base Rib(double r, double l, double h, double y, double t = 14)
        {
            S.PlateXZ(y - t / 2, y + t / 2, Iso.Rib, r, 0, r + l, 0, r + l, 35, r + 25, h, r, h);
            S.WeldX(r + 5, r + l, y - t / 2, 0, -8, 8); return this;
        }
        /// <summary>Anchor chair on a column face: two ribs and a thick plate on them.</summary>
        public Base Chair(double r, double l, double h, double half, double yaw, params double[] ys)
        {
            S.At(0, 0, 0, yaw);
            foreach (var y in new[] { -half, half }) { S.Plate(r, r + l, y - 8, y + 8, 0, h, Iso.Rib); S.WeldX(r, r + l, y - 8, 0, -8, 8); }
            S.Plate(r, r + l + 10, -half - 18, half + 18, h, h + 28, Iso.Cover);
            foreach (var y in ys) Anchor(r + l * 0.55, y, h + 28, h);
            S.At(); return this;
        }
    }
    static Base New(MemberKind k, double h, double t, double d = 24) => new Base { S = new Iso(36, Elev), K = k, H = h, T = t, D = d };
    public static double Elev = 24;
    static readonly double[] Sg = { -1, 1 };
    static Base Corners(this Base b, double x, double y) { foreach (var i in Sg) foreach (var j in Sg) b.Anchor(i * x, j * y); return b; }
    static Base Circle(this Base b, double r, int n, double from) { for (int i = 0; i < n; i++) { double a = (from + 360.0 * i / n) * Math.PI / 180; b.Anchor(r * Math.Cos(a), r * Math.Sin(a)); } return b; }

    static Sketch B1(MemberKind k)
    {
        var b = New(k, k == I ? 240 : 200, 20, 20);
        return k == I ? b.Column(270).Plate(150, 150).Anchor(0, -80).Anchor(0, 80).S.ToSketch()
                      : b.Column(270).Plate(190, 125).Anchor(-145, 0).Anchor(145, 0).S.ToSketch();
    }
    static Sketch B2() => New(I, 360, 25, 20).Column(320).Plate(205, 205).Corners(88, 105).S.ToSketch();
    static Sketch B3(MemberKind k) => k == I ? New(k, 200, 25).Column(290).Plate(200, 150).Corners(155, 95).S.ToSketch() : New(k, 220, 25).Column(290).Plate(205, 205).Corners(155, 155).S.ToSketch();
    static Sketch B4(MemberKind k)
    {
        var b = New(k, 300, 45, 30).Column(340);
        if (k == O) return b.Plate(265, 265, true).Circle(212, 8, 22.5).S.ToSketch();
        b.Plate(270, k == I ? 195 : 270);
        foreach (var i in Sg) foreach (var y in k == I ? new[] { -135.0, 0, 135 } : new[] { -210.0, 0, 210 }) b.Anchor(i * 212, y);
        if (k == Q) b.Anchor(0, -212).Anchor(0, 212);
        return b.S.ToSketch();
    }
    static Sketch B5(MemberKind k)
    {
        var b = New(k, 300, 30, 27).Column(370);
        if (k == O)
        {
            b.Plate(280, 280, true);
            for (int i = 0; i < 8; i++) { b.S.At(0, 0, 0, 45 * i); b.Rib(149, 115, 190, 0); }
            b.S.At(); return b.Circle(222, 8, 22.5).S.ToSketch();
        }
        b.Plate(285, k == I ? 200 : 285);
        if (k == I)
        {
            foreach (var a in new[] { 0.0, 180 }) { b.S.At(0, 0, 0, a); b.Rib(150, 125, 200, -70).Rib(150, 125, 200, 70); }
            b.S.At(); foreach (var i in Sg) foreach (var y in new[] { -145.0, 0, 145 }) b.Anchor(i * 225, y);
            return b.S.ToSketch();
        }
        foreach (var a in new[] { 0.0, 90, 180, 270 }) { b.S.At(0, 0, 0, a); b.Rib(150, 125, 200, 0); }
        b.S.At(); foreach (var i in Sg) foreach (var y in Sg) b.Anchor(i * 225, y * 75).Anchor(i * 75, y * 225);
        return b.S.ToSketch();
    }
    /// <summary>Two traverse plates along the web, on the flange edges (tube: on two walls), with cantilever ribs and anchors outside.</summary>
    static Sketch B6(MemberKind k)
    {
        var b = New(k, 300, 30, 30).Column(430).Plate(330, 275); const double h = 280, L = 320;
        foreach (var j in Sg)
        {
            double y0 = j < 0 ? -164 : 150, y1 = y0 + 14, yo = j * 164;
            b.S.PlateXZ(y0, y1, Iso.Cover, -L, 0, L, 0, L, 110, 175, h, -175, h, -L, 110).WeldX(-L, L, j < 0 ? y0 : y1, 0, j * 10, 10);
            foreach (var x in new[] { -140.0, 140 }) b.S.RibStand(x - 7, x + 7, yo, yo + j * 100, 170);
        }
        return b.Corners(235, 222).S.ToSketch();
    }
    static Sketch B7(MemberKind k)
    {
        var b = New(k, 300, 30, 30).Column(440);
        if (k == I) return b.Plate(320, 200).Chair(150, 140, 230, 105, 0, -48, 48).Chair(150, 140, 230, 105, 180, -48, 48).S.ToSketch();
        b.Plate(320, 320, k == O);
        foreach (var a in new[] { 0.0, 90, 180, 270 }) b.Chair(k == O ? 146 : 150, 140, 230, k == O ? 58 : 65, a, 0);
        return b.S.ToSketch();
    }

    public static (string, string, Sketch)[] All
    {
        get
        {
            var l = new List<(string, string, Sketch)>(); string N(MemberKind k) => k == I ? "двутавр" : k == Q ? "квадратная труба" : "круглая труба";
            foreach (var (c, f) in new (string, Func<MemberKind, Sketch>)[] { ("B1", B1), ("B2", k => k == I ? B2() : null), ("B3", B3), ("B4", B4), ("B5", B5), ("B6", k => k == O ? null : B6(k)), ("B7", B7) })
                foreach (var k in new[] { I, Q, O }) { var s = f(k); if (s != null) l.Add((c, N(k), s)); }
            return l.ToArray();
        }
    }

    /// <summary>What is under the plate: anchors of three kinds and the shear key, the concrete left out.</summary>
    public static (string, string, Sketch)[] Parts
    {
        get
        {
            Sketch One(int kind)
            {
                var b = New(I, 200, 25, 24); b.Bare = true; b.Column(200).Plate(200, 150).Corners(155, 95); const double z = -65, e = -400;
                foreach (var x in new[] { -155.0, 155 }) foreach (var y in new[] { -95.0, 95 })
                {
                    if (kind == 3) { b.S.PlateXY(-300, z, Steel, Sketch.Ngon(x, y, 12, 12, 0)); continue; }
                    b.S.PlateXY(e, z, Steel, Sketch.Ngon(x, y, 12, 12, 0));
                    if (kind == 0) b.S.Plate(x - 38, x + 38, y - 38, y + 38, e - 16, e, Iso.Rib);
                    if (kind == 1) b.S.Plate(x - 12, x + 85, y - 12, y + 12, e - 24, e, Steel);
                }
                if (kind == 3) b.S.BeamStub(-250, z + 40);
                return b.S.ToSketch();
            }
            return new[] { ("A", "Анкер с опорной пластиной (в бетоне до заливки)", One(0)), ("A", "Анкер с отгибом (в бетоне до заливки)", One(1)), ("A", "Шпилька на химии (в готовый бетон)", One(2)), ("A", "Упор под плитой: опция для любой базы", One(3)) };
        }
    }
}
/// <summary>Parts that the shared drawing engine does not have yet.</summary>
static class IsoBaseParts
{
    /// <summary>Fillet weld along x in the corner (y, z), legs dy and dz (signed).</summary>
    public static Iso WeldX(this Iso s, double x0, double x1, double y, double z, double dy, double dz) =>
        s.Plate(x0, x1, Math.Min(y, y + dy), Math.Max(y, y + dy), z, z + dz * 0.7, Iso.WeldInk);   // seen from afar a flat strip is enough
    public static Iso BeamStub(this Iso s, double z0, double z1) =>
        s.Plate(-60, -50, -50, 50, z0, z1, Iso.Cover).Plate(50, 60, -50, 50, z0, z1, Iso.Cover).Plate(-50, 50, -4, 4, z0, z1, Iso.Cover);
}

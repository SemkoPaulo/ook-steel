using System;
using System.Collections.Generic;
using System.Linq;
using Ook.Steel.Core.UI;

namespace Ook.Steel.ColumnBase
{
    public enum Shape { I, U, Q, O }

    /// <summary>Isometric cards of the bases (approved by Pavel 2026-12-29): one viewpoint, 24° above the floor, so that the plate and the anchors are seen. The picture
    /// follows the section of the column. No Revit types: tools/SketchSvg draws the same cards. Column axis at x = y = 0, web along x; columns: top of the base
    /// plate at z = 0, posts: the floor.</summary>
    static class BaseCards
    {
        static readonly Dictionary<string, Sketch> _made = new Dictionary<string, Sketch>();
        /// <summary>Card of a subtype for a section shape; the nearest one that this subtype has.</summary>
        public static Sketch Of(string code, Shape k)
        {
            lock (_made) { string key = code + k; if (!_made.TryGetValue(key, out var s)) _made[key] = s = Draw(code, k); return s; }
        }
        static Sketch Draw(string code, Shape k)
        {
            switch (code)
            {
                case "B1": return B1(k); case "B2": return B2(); case "B3": return B3(k); case "B4": return B4(k); case "B5": return B5(k);
                case "B6": return B6(k == Shape.Q ? k : Shape.I); case "B7": return B7(k == Shape.U ? Shape.I : k); case "V1": return V1(k);
            }
            if (k == Shape.O) k = Shape.Q;
            switch (code) { case "V2": return V2(k); case "V3": return V3(k); case "V4": return V4(k); case "V5": return V5(k); default: return V6(k); }
        }

        // ---------------- columns ----------------
        static readonly Ink3 Concrete = Ink3.Hex(0xddd6c8), Grout = Ink3.Hex(0xb9ae9a);
        const double Gr = 40;

        class Base
        {
            public Iso S; public Shape K; public double H, T, D = 24; public bool Bare;
            public double Half => H / 2;
            public Base Column(double top)
            {
                S.At();
                if (K == Shape.O) S.ColumnRound(H, 10, 0, top).WeldRing(Half, 0, 11, 11);
                else if (K == Shape.Q) { S.ColumnTube(H, 12, 0, top); Around(); }
                else if (K == Shape.U)
                {
                    // channel, open toward the viewer: web at the far side
                    double b = 0.29 * H, t = 0.09 * H, w = -b + 0.06 * H;
                    S.PlateXY(0, top, Iso.Column, new[] { -Half, -b, -Half + t, -b, -Half + t, w, -Half + t, b, -Half, b }, new[] { -Half + t, -b, Half - t, -b, Half - t, w, -Half + t, w }, new[] { Half - t, -b, Half, -b, Half, b, Half - t, b, Half - t, w });
                    S.WeldY(Half, 0, 9, 9, -b, b).WeldX(-Half + t, Half - t, w, 0, 8, 8);
                }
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
                S.PlateXY(z + 9, z + 9 + 0.85 * d, Iso.BoltInk, Sketch.Ngon(x, y, d * 0.95, 6, Math.PI / 6));
                S.PlateXY(z + 9 + 0.85 * d, z + 9 + 1.7 * d, Iso.BoltInk, Sketch.Ngon(x, y, d / 2, 12, 0));
                if (z > 0) S.PlateXY(0, under, Iso.BoltInk, Sketch.Ngon(x, y, d / 2, 12, 0));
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
        static Base New(Shape k, double h, double t, double d = 24) => new Base { S = new Iso(36, 24), K = k, H = h, T = t, D = d };
        static readonly double[] Sg = { -1, 1 };
        static Base Corners(this Base b, double x, double y) { foreach (var i in Sg) foreach (var j in Sg) b.Anchor(i * x, j * y); return b; }
        static Base Circle(this Base b, double r, int n, double from) { for (int i = 0; i < n; i++) { double a = (from + 360.0 * i / n) * Math.PI / 180; b.Anchor(r * Math.Cos(a), r * Math.Sin(a)); } return b; }

        static Sketch B1(Shape k)
        {
            var b = New(k, k == Shape.I ? 240 : 200, 20, 20);
            return k == Shape.I ? b.Column(270).Plate(150, 150).Anchor(0, -80).Anchor(0, 80).S.ToSketch()
                          : b.Column(270).Plate(190, 125).Anchor(-145, 0).Anchor(145, 0).S.ToSketch();
        }
        static Sketch B2() => New(Shape.I, 360, 25, 20).Column(320).Plate(205, 205).Corners(88, 105).S.ToSketch();
        static Sketch B3(Shape k) => k == Shape.U ? New(k, 200, 25).Column(290).Plate(200, 110).Corners(155, 60).S.ToSketch() : k == Shape.I ? New(k, 200, 25).Column(290).Plate(200, 150).Corners(155, 95).S.ToSketch() : New(k, 220, 25).Column(290).Plate(205, 205).Corners(155, 155).S.ToSketch();
        static Sketch B4(Shape k)
        {
            if (k == Shape.U) return New(k, 200, 45, 27).Column(290).Plate(205, 115).Corners(155, 62).S.ToSketch();
            var b = New(k, 300, 45, 30).Column(340);
            if (k == Shape.O) return b.Plate(265, 265, true).Circle(212, 8, 22.5).S.ToSketch();
            b.Plate(270, k == Shape.I ? 195 : 270);
            foreach (var i in Sg) foreach (var y in k == Shape.I ? new[] { -135.0, 0, 135 } : new[] { -210.0, 0, 210 }) b.Anchor(i * 212, y);
            if (k == Shape.Q) b.Anchor(0, -212).Anchor(0, 212);
            return b.S.ToSketch();
        }
        static Sketch B5(Shape k)
        {
            if (k == Shape.U) { var u = New(k, 200, 28, 27).Column(300).Plate(205, 125); foreach (var a in new[] { 0.0, 180 }) { u.S.At(0, 0, 0, a); u.Rib(100, 95, 160, 0); } return u.Corners(155, 75).S.ToSketch(); }
            var b = New(k, 300, 30, 27).Column(370);
            if (k == Shape.O)
            {
                b.Plate(280, 280, true);
                for (int i = 0; i < 8; i++) { b.S.At(0, 0, 0, 45 * i); b.Rib(149, 115, 190, 0); }
                b.S.At(); return b.Circle(222, 8, 22.5).S.ToSketch();
            }
            b.Plate(285, k == Shape.I ? 200 : 285);
            if (k == Shape.I)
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
        static Sketch B6(Shape k)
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
        static Sketch B7(Shape k)
        {
            var b = New(k, 300, 30, 30).Column(440);
            if (k == Shape.I) return b.Plate(320, 200).Chair(150, 140, 230, 105, 0, -48, 48).Chair(150, 140, 230, 105, 180, -48, 48).S.ToSketch();
            b.Plate(320, 320, k == Shape.O);
            foreach (var a in new[] { 0.0, 90, 180, 270 }) b.Chair(k == Shape.O ? 146 : 150, 140, 230, k == Shape.O ? 58 : 65, a, 0);
            return b.S.ToSketch();
        }

        // ---------------- posts ----------------
        static readonly Ink3 Panel = Ink3.Hex(0xe3ebf1);
        const double PH = 120, R = 60;
        static Iso Ground() => new Iso(36, 24);
        static Iso Floor(this Iso s, double a = 190, double b = 150, double top = 0) => s.Plate(-a, a, -b, b, top - 60, top, Concrete);
        static Iso Post(this Iso s, Shape k, double z0, double z1)
        {
            if (k == Shape.I) return s.ColumnI(PH, PH, 11, 7, z0, z1);
            if (k == Shape.Q) return s.ColumnTube(PH, 7, z0, z1);
            if (k == Shape.O) return s.ColumnRound(PH, 7, z0, z1);
            // channel, open toward the viewer: web at the far side, flanges at ±x
            const double y0 = -35, y1 = 30, w = 23, f = 49;
            return s.PlateXY(z0, z1, Iso.Column, new[] { -R, y0, -f, y0, -f, w, -f, y1, -R, y1 }, new[] { -f, w, f, w, f, y1, -f, y1 }, new[] { f, y0, R, y0, R, y1, f, y1, f, w });
        }
        static Iso Anchor(this Iso s, double x, double y, double z, double d = 14)
        {
            double r = 1.15 * d;
            s.PlateXY(z, z + 3, Iso.Rib, Sketch.Ngon(x, y, r, 16, 0)).PlateXY(z + 3, z + 3 + 0.8 * d, Iso.BoltInk, Sketch.Ngon(x, y, d * 0.95, 6, Math.PI / 6));
            return s.PlateXY(z + 3 + 0.8 * d, z + 3 + 1.6 * d, Iso.BoltInk, Sketch.Ngon(x, y, d / 2, 12, 0));
        }
        static double Mid(Shape k) => k == Shape.U ? -2 : 0;
        static double Half(Shape k) => k == Shape.U ? 32 : 50;

        /// <summary>Welded to an embedded plate that is flush with the floor.</summary>
        static Sketch V1(Shape k)
        {
            var s = Ground().Floor().Plate(-105, 105, -95, 95, -12, 2, Iso.End).Post(k, 2, 300);
            if (k == Shape.O) return s.WeldRing(R, 2, 9, 9).ToSketch();
            if (k == Shape.Q) return s.WeldY(R, 2, 9, 9, -R, R).WeldX(-R, R, -R, 2, -9, 11).ToSketch();
            double a = k == Shape.I ? -R : -35, b = k == Shape.I ? R : 30;
            return s.WeldY(R, 2, 9, 9, a, b).WeldY(-R + 11, 2, 8, 8, a, k == Shape.I ? -4 : 23).WeldX(-R + 11, R - 11, k == Shape.I ? -3.5 : 23, 2, -8, 10).ToSketch();
        }
        /// <summary>Angle at the face x = side·R: welded or bolted to the post, one or two anchors.</summary>
        static void Cleat(Iso s, Shape k, int side, bool bolted, double h = 100, double leg = 95)
        {
            s.At(0, Mid(k), 0, side > 0 ? 0 : 180); double b = Half(k);
            s.Plate(R, R + 9, -b, b, 0, h, Iso.Cover).Plate(R + 9, R + leg, -b, b, 0, 9, Iso.Cover);
            foreach (var y in k == Shape.U ? new[] { 0.0 } : new[] { -27.0, 27 })
            {
                s.Anchor(R + 57, y, 9);
                if (bolted) s.Bolt('x', 0, y, 64, R + 9, k == Shape.Q ? R - 7 : R - 11, 13);
            }
            if (!bolted) { s.WeldZ(R, -b, 8, -8, 0, h); s.WeldZ(R, b, 8, 8, 0, h); s.WeldY(R, h, 8, 8, -b, b); }
            s.At();
        }
        static Sketch V2(Shape k) { var s = Ground().Floor().Post(k, 12, 300); Cleat(s, k, -1, false); Cleat(s, k, 1, false); return s.ToSketch(); }
        static Sketch V3(Shape k) { var s = Ground().Floor().Post(k, 12, 300); Cleat(s, k, -1, true); Cleat(s, k, 1, true); return s.ToSketch(); }
        /// <summary>One angle on the inner side, the outer face stays clear for the panels.</summary>
        static Sketch V4(Shape k)
        {
            var s = Ground().Plate(-R - 62, 190, -150, 150, -60, 0, Concrete).Plate(-R - 62, -R - 2, -150, 150, 0, 270, Panel).Post(k, 12, 300);
            Cleat(s, k, 1, false, 120, 110); return s.ToSketch();
        }
        /// <summary>Shoe: base plate with upright plates, the post is held by bolts through it.</summary>
        static Sketch V5(Shape k)
        {
            var s = Ground().Floor(200, 160).Plate(-135, 135, -100, 100, 0, 14, Iso.End).Post(k, 28, 320);
            if (k == Shape.Q)
            {
                foreach (var j in new[] { -1, 1 }) { double a = j < 0 ? -R - 9 : R; s.Plate(-50, 50, a, a + 9, 14, 150, Iso.Cover).WeldX(-50, 50, j < 0 ? a : a + 9, 14, j * 8, 8); }
                foreach (var x in new[] { -25.0, 25 }) s.Bolt('y', x, 0, 100, -R - 9, R + 9, 14);
            }
            else
            {
                double w = k == Shape.I ? -3.5 : 23;
                s.Plate(-42, 42, w - 9, w, 14, 160, Iso.Cover).WeldX(-42, 42, w - 9, 14, -8, 8);
                foreach (var x in new[] { -21.0, 21 }) foreach (var z in new[] { 80.0, 130 }) s.Bolt('y', x, 0, z, w - 9, w + 7, 12);
            }
            foreach (var x in new[] { -103.0, 103 }) foreach (var y in k == Shape.Q ? new[] { 0.0 } : new[] { -68.0, 68 }) s.Anchor(x, y, 14);
            return s.ToSketch();
        }
        /// <summary>Post in front of the slab edge. Open section: one angle on the slab, its upright leg bolted to the inner flange; tube: two angles, bolts through it.</summary>
        static Sketch V6(Shape k)
        {
            const double e = -R - 25; var s = Ground().Plate(-330, e, -190, 190, -110, 0, Concrete).Post(k, -190, 250);
            if (k != Shape.Q)
            {
                double m = Mid(k), b = 95;   // wider than the post: the anchors stand clear of it
                s.Plate(-R - 10, -R, m - b, m + b, 0, 130, Iso.Cover).Plate(-250, -R - 10, m - b, m + b, 0, 10, Iso.Cover);
                foreach (var y in new[] { -62.0, 62 }) s.Anchor(-175, m + y, 10);
                foreach (var y in k == Shape.U ? new[] { -8.0 } : new[] { -30.0, 30 }) foreach (var z in new[] { 50.0, 100 }) s.Bolt('x', 0, y, z, -R + 11, -R - 10, 13);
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
            var s = Ground(); const double L = -430, leg = 45, t = 6, d = 24;
            foreach (var x in xs) foreach (var y in ys)
            {
                if (!inner && x != xs.First() && x != xs.Last() && y != ys.First() && y != ys.Last()) continue;
                s.PlateXY(L, 95, Iso.BoltInk, Sketch.Ngon(x, y, d / 2, 12, 0)).Plate(x - 38, x + 38, y - 38, y + 38, L - 14, L, Iso.Rib);
                foreach (var z in new[] { 10.0, 58 }) s.Plate(x - 30, x + 30, y - 30, y + 30, z + (z > 50 ? 0 : 20), z + (z > 50 ? 6 : 26), Iso.Rib).PlateXY(z + (z > 50 ? 6 : 0), z + (z > 50 ? 26 : 20), Iso.BoltInk, Sketch.Ngon(x, y, 23, 6, Math.PI / 6));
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

        /// <summary>Fillet weld along x in the corner (y, z), legs dy and dz (signed).</summary>
        public static Iso WeldX(this Iso s, double x0, double x1, double y, double z, double dy, double dz) =>
            s.Plate(x0, x1, Math.Min(y, y + dy), Math.Max(y, y + dy), z, z + dz * 0.7, Iso.WeldInk);   // seen from afar a flat strip is enough
    }
}

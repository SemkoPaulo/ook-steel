using System.Collections.Generic;
using System.Linq;
using Ook.Steel.Core;
using Ook.Steel.Core.UI;

namespace Ook.Steel.BeamBeam
{
    /// <summary>Cards of the purlins on a beam or rafter (proposal of 2026-12-31). Everything is drawn in the frame of the rafter: x along it (up the roof), y along the purlin, z = 0 at the top of the rafter;
    /// the viewer looks at the -x side of the purlin.</summary>
    public static class PurlinCards
    {
        static readonly string[] Level = { "L4", "L4.joint", "L4.q", "L5.joint", "L6", "L6.i", "L6.sides", "L6.joint", "L1.purlin", "L1.u", "L2.purlin", "Q4.i" };
        /// <summary>".slope": the same on a rafter. L5 is the one that is drawn on a rafter by itself.</summary>
        public static readonly string[] Names = Level.Concat(Level.Concat(new[] { "L3", "Q4" }).Select(n => n + ".slope")).Concat(new[] { "L5", "L5.level" }).ToArray();
        const double Hm = 330, Bm = 170, Tm = 13, Wm = 8, H = 200, T = 11, S = 7, U = 75, I = 100, Q = 60, Y0 = -400, Y1 = 330;

        /// <summary>On a slope the far end stays hidden behind the purlin.</summary>
        static Iso Rafter(double slope = 0) { var s = new Iso(); return s.At(0, 0, 0, 90, slope).BeamI(-300, slope > 0 ? 200 : 330, 0, Hm, Bm, Tm, Wm, Iso.Column); }
        /// <summary>Channel with its back at x = 0 to the viewer, toes up the roof.</summary>
        static void Ch(Iso s, double z, double y0 = Y0, double y1 = Y1) => s.PlateXZ(y0, y1, Iso.Beam, new[] {
            new[] { 0, z, U, z, U, z + T, S, z + T, 0, z + T }, new[] { 0, z + T, S, z + T, S, z + H - T, 0, z + H - T }, new[] { 0, z + H - T, S, z + H - T, U, z + H - T, U, z + H, 0, z + H } });
        static void Dbl(Iso s, double z, double y0 = Y0, double y1 = Y1)
        {
            double b = I / 2, w = 3; s.PlateXZ(y0, y1, Iso.Beam, new[] { new[] { -b, z, b, z, b, z + T, w, z + T, -w, z + T, -b, z + T }, new[] { -w, z + T, w, z + T, w, z + H - T, -w, z + H - T },
                new[] { -b, z + H - T, -w, z + H - T, w, z + H - T, b, z + H - T, b, z + H, -b, z + H } });
        }
        static void Tube(Iso s, double z, double y0 = Y0, double y1 = Y1, double x = 0)
        {
            double a = Q, i = Q - 5, c = z + a; double[] P(params double[] p) => p.Select((v, k) => v + (k % 2 == 0 ? x : c)).ToArray();
            s.PlateXZ(y0, y1, Iso.Beam, new[] { P(-a, -a, a, -a, i, -i, -i, -i), P(a, -a, a, a, i, i, i, -i), P(a, a, -a, a, -i, i, i, i), P(-a, a, -a, -a, -i, -i, -i, i) });
        }
        /// <summary>Angle on the rafter, its upright leg at the back of the purlin (x = 0).</summary>
        static void Angle(Iso s, double half, double up, double t = 10, double leg = 100)
        {
            s.Plate(-leg, 0, -half, half, 0, t, Iso.Cover).Plate(-t, 0, -half, half, t, up, Iso.Cover).WeldY(-leg, 0, -8, 8, -half, half);
        }
        static Sketch L4(double slope = 0, bool joint = false)
        {
            var s = Rafter(slope); if (joint) { Ch(s, 0, 8, Y1); Ch(s, 0, Y0, -8); } else Ch(s, 0); double h = joint ? 80 : 65; Angle(s, h, 120);
            foreach (var y in joint ? new[] { -50.0, 50 } : new[] { -35.0, 35 }) if (joint) foreach (var z in new[] { 45.0, 92 }) s.Bolt('x', 0, y, z, -10, S, 16); else s.Bolt('x', 0, y, 70, -10, S, 18); return s.ToSketch();
        }
        static Sketch L4Tube(double slope = 0)
        {
            var s = Rafter(slope); Tube(s, 0, Y0, Y1, Q); Angle(s, 60, 95, 8, 80); foreach (var y in new[] { -30.0, 30 }) s.Bolt('x', 0, y, 58, -8, 2 * Q, 14); return s.ToSketch();
        }
        /// <summary>Upright plate with a rib behind it, the purlin a little above the rafter.</summary>
        static Sketch L5(double slope, bool joint = false)
        {
            var s = Rafter(slope); if (joint) { Ch(s, 10, 8, Y1); Ch(s, 10, Y0, -8); } else Ch(s, 10); double h = joint ? 82 : 70;
            s.Plate(-10, 0, -h, h, 0, 185, Iso.Cover).PlateXZ(-5, 5, Iso.Rib, -100, 0, -10, 0, -10, 150, -28, 150, -100, 30).WeldY(-10, 0, -8, 8, -h, -5).WeldY(-10, 0, -8, 8, 5, h);
            foreach (var y in joint ? new[] { -52.0, 52 } : new[] { -40.0, 40 }) foreach (var z in new[] { 65.0, 145 }) s.Bolt('x', 0, y, z, -10, S, 18); return s.ToSketch();
        }
        /// <summary>Plate under the purlin, or two plates at its sides when it lies right on the rafter.</summary>
        static Sketch L6(char sec, bool sides, bool joint = false, double slope = 0)
        {
            var s = Rafter(slope); double t = sides ? 0 : 10, a = sec == 'I' ? I / 2 : Q, e = a + 62; var parts = joint ? new[] { (4.0, 80.0, 4.0, Y1), (-80.0, -4.0, Y0, -4.0) } : new[] { (-75.0, 75.0, Y0, Y1) };
            foreach (var (p0, p1, y0, y1) in parts)
            {
                if (sides) s.Plate(-e, -a, p0, p1, 0, 10, Iso.End).Plate(a, e, p0, p1, 0, 10, Iso.End); else s.Plate(-e, e, p0, p1, 0, 10, Iso.End);
                if (sec == 'I') Dbl(s, t, y0, y1); else Tube(s, t, y0, y1); s.WeldY(-a, 10, -7, 7, p0, p1);
                foreach (var x in new[] { -a - 34, a + 34 }) foreach (var y in joint ? new[] { (p0 + p1) / 2 + (p0 < 0 ? -4 : 4) } : new[] { -46.0, 46 }) s.Bolt('z', x, y, 0, 10, -Tm, 14);
            }
            return s.ToSketch();
        }
        // a channel shows its toes here: the bolts are between its flanges
        static Sketch Flanges(double slope, bool channel = false)
        {
            var s = Rafter(slope); if (channel) s.PlateXZ(Y0, Y1, Iso.Beam, new[] { new[] { -U, 0, 0, 0, 0, T, -S, T, -U, T }, new[] { -S, T, 0, T, 0, H - T, -S, H - T }, new[] { -U, H - T, -S, H - T, 0, H - T, 0, H, -U, H } }); else Dbl(s, 0); foreach (var x in channel ? new[] { -45.0 } : new[] { -30.0, 30 }) foreach (var y in new[] { -46.0, 46 }) s.Bolt('z', x, y, 0, T, -Tm, 14); return s.ToSketch();
        }
        static Sketch Over(double slope)
        {
            var s = Rafter(slope); Dbl(s, 0, 5, Y1); Dbl(s, 0, Y0, -5); foreach (var x in new[] { -30.0, 30 }) foreach (var y in new[] { -46.0, 46 }) s.Bolt('z', x, y, 0, T, -Tm, 14);
            s.Plate(-11, -3, -120, 120, 45, 155, Iso.Cover).Plate(3, 11, -120, 120, 45, 155, Iso.Cover); foreach (var y in new[] { -85.0, -40, 40, 85 }) foreach (var z in new[] { 75.0, 125 }) s.Bolt('x', 0, y, z, -11, 11, 14); return s.ToSketch();
        }
        /// <summary>The lower beam hangs under the sloped one.</summary>
        static Sketch Under(double slope)
        {
            var s = Rafter(slope); foreach (var q in new[] { 1, -1 }) s.RibUp(-6, 6, q * Wm / 2, q * (Bm / 2 - 3), -Hm + Tm, -Tm); Dbl(s, -Hm - H); foreach (var x in new[] { -30.0, 30 }) foreach (var y in new[] { -46.0, 46 }) s.Bolt('z', x, y, 0, -Hm - T, -Hm + Tm, 14); return s.ToSketch();
        }
        static Sketch OnTube(double slope) { var s = new Iso(); s.At(0, 0, 0, 90, slope).BeamBox(-230, 260, 0, 2 * Q, 2 * Q, 5, Iso.Column); Tube(s, 0, -260, 300); s.Plate(-Q - 9, -Q, -Q + 5, Q - 5, 0, 9, Iso.WeldInk); return s.ToSketch(); }
        static Sketch Welded(double slope) { var s = Rafter(slope); Tube(s, 0); s.WeldY(-Q, 0, -8, 8, -Bm / 2 + 5, Bm / 2 - 5); return s.ToSketch(); }

        public static Sketch Draw(string n)
        {
            double up = n.EndsWith(".slope") ? 10 : 0;
            switch (up > 0 ? n.Substring(0, n.Length - 6) : n)
            {
                case "L4": return L4(up); case "L4.joint": return L4(up, true); case "L4.q": return L4Tube(up); case "L5": return L5(14); case "L5.level": return L5(0); case "L5.joint": return L5(up, true);
                case "L6": return L6('Q', false, false, up); case "L6.i": return L6('I', false, false, up); case "L6.sides": return L6('Q', true, false, up); case "L6.joint": return L6('Q', false, true, up);
                case "L1.purlin": return Flanges(up); case "L1.u": return Flanges(up, true); case "L2.purlin": return Over(up); case "L3": return Under(up); case "Q4": return OnTube(up); case "Q4.i": return Welded(up); default: return null;
            }
        }
    }
}

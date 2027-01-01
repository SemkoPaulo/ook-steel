using System;
using System.Collections.Generic;
using System.Linq;
using Ook.Steel.Core;
using Ook.Steel.Core.UI;

namespace Ook.Steel.BeamBeam
{
    /// <summary>Isometric cards of the joints (approved by Pavel 2026-12-29). Same viewpoint, colours and sizes of parts as IsoCards; the main beam is pale like a column,
    /// the secondary beam dark. Main 500 × 200, secondary 360 × 170, x = 0 on the axis of the main beam, z = 0 at its mid-depth. No Revit types: tools/SketchSvg draws them too.</summary>
    public static class JointCards
    {
        static readonly Dictionary<string, Sketch> _made = new Dictionary<string, Sketch>();
        /// <summary>Card of a type; with the picked members the variant that is nearest to them.</summary>
        public static Sketch Of(string code, JointData d) => Named(Variant(code, d));
        public static Sketch Named(string name) { lock (_made) { if (!_made.TryGetValue(name, out var s)) _made[name] = s = Draw(name); return s; } }

        /// <summary>Ways a secondary beam can run: turned in plan to either side, rising or falling from the main beam, and both together.</summary>
        static readonly string[] Ways = { ".up", ".down", ".skew", ".turn", ".skew.up", ".skew.down", ".turn.up", ".turn.down" };
        /// <summary>Names of all pictures: the code of the type, a dot and what differs.</summary>
        public static readonly string[] Names = new[] { "G1", "G1.two", "G1.low", "G1.equal", "G1.u", "G1.end", "G3", "G3.two", "G4", "G4.two", "G5", "G5.two", "G6", "G6.two", "G7", "G8", "G8.two", "M2", "M4",
            "L1", "L2", "L3", "N1", "Q1", "Q1.less", "Q1.uu", "Q1.uq", "Q1.side", "Q1.under", "Q1.on", "Q2", "Q2.i", "Q3", "Q4", "Q4.angle", "Q5", "Q5.post", "Q6", "Q6.on", "Q7", "Q7.u" }
            .Concat(PurlinCards.Names).Concat(JointRules.Slanting.SelectMany(c => new[] { c, c + ".two" }).SelectMany(c => Ways.Select(w => c + w))).Concat(new[] { "G5.skew", "G5.turn", "G5.two.skew", "G5.two.turn" }).ToArray();
        static string Way(Joint j) => (j.Skew > 1 ? ".turn" : j.Skew < -1 ? ".skew" : "") + (j.Slope > 1 ? ".up" : j.Slope < -1 ? ".down" : "");
        /// <summary>The main member slopes and the other one lies level on it or hangs under it: the whole joint is turned.</summary>
        static string Roof(Joint j) => Math.Abs(j.Up.Y) > 0.017 ? ".slope" : "";
        /// <summary>Name of the picture for these members.</summary>
        public static string Variant(string code, JointData d)
        {
            if (d == null) return code; var j = d.J; Sec m = j.M.C, s = j.S.C;
            switch (code)
            {
                case "G1":
                    if (d.Two || Way(j) != "") return code + (d.Two ? ".two" : "") + Way(j); if (s.S == Shape.U) return "G1.u"; if (Math.Min(-j.M.T0, j.M.T1) < s.B + 60) return "G1.end";
                    double top = new Side(0, j.S).Top(0); return m.H / 2 - top > m.Tf + 20 ? "G1.low" : s.H > 0.9 * m.H ? "G1.equal" : code;
                case "G4": case "G5": case "G8": return code + (d.Two ? ".two" : "") + Way(j);
                case "G3": case "G6": return d.Two ? code + ".two" : code;
                case "Q1":
                    if (j.M.Post) return "Q1.side"; if (Math.Abs(j.Up.X) > 0.7) return j.Up.X > 0 ? "Q1.on" : "Q1.under"; if (m.S == Shape.U) return s.S == Shape.U ? "Q1.uu" : "Q1.uq"; return j.S.Half(new Iso.P3(0, 0, 1)) < 0.9 * j.Fy ? "Q1.less" : code;
                case "Q2": return m.S == Shape.Q ? code : "Q2.i";
                case "L1": return PurlinRules.Light(j) ? (s.S == Shape.U ? "L1.u" : "L1.purlin") + Roof(j) : code; case "L2": return PurlinRules.Light(j) && (s.S == Shape.I || Roof(j) != "") ? "L2.purlin" + Roof(j) : code;
                case "L3": return code + Roof(j); case "Q4": return (m.S == Shape.I ? "Q4.i" : code) + Roof(j);
                case "L4": return (d.Two ? "L4.joint" : s.S == Shape.Q ? "L4.q" : code) + Roof(j); case "L5": return d.Two ? "L5.joint" + Roof(j) : Roof(j) != "" ? code : "L5.level";
                case "L6": return (d.Two ? "L6.joint" : s.Open ? "L6.i" : new JBuilder(code, j, new Ook.Steel.Core.Storage.ParamSet()).OnLugs ? "L6.sides" : code) + Roof(j);
                case "Q5": return Math.Abs(j.Up.Z) > 0.7 ? code : "Q5.post";
                case "Q6": return j.Up.X > 0.7 ? "Q6.on" : code;
                case "Q7": return m.S == Shape.U ? "Q7.u" : code;
                default: return code;
            }
        }
        static Sketch Draw(string name)
        {
            // G1.two.skew.up: type, both sides, turned in plan, rising
            var w = name.Split('.'); string of = w[0]; double yaw = w.Contains("turn") ? 28 : w.Contains("skew") ? -28 : 0, slope = w.Contains("up") ? 10 : w.Contains("down") ? -10 : 0; int both = w.Contains("two") ? 2 : 1;
            if (of == "G1" && (w.Length == 1 || both > 1 || yaw != 0 || slope != 0)) return G1(null, both, yaw, slope); if (of == "G4") return G4(both, yaw, slope); if (of == "G8") return G8(both, yaw, slope); if (of == "G5" && yaw != 0) return G5Skew(both, yaw);
            switch (name)
            {
                case "G1.low": return G1(new Cut { Top = 170, H = 340, X0 = W + 10, Xt = W + 10 }); case "G1.equal": return G1(new Cut { H = Hm, Xb = Clear, Db = Notch }, 1, 0, 0, 330, 4);
                case "G1.u": return G1(new Cut { U = true }); case "G1.end": return G1(null, 1, 0, 0, 95);
                case "G3": return G3(); case "G3.two": return G3(2); case "G5": return G5(); case "G5.two": return G5(2); case "G6": return G6(); case "G6.two": return G6(2);
                case "G7": return G7(); case "M2": return Fish(true); case "M4": return M4(); case "L1": return L1(false); case "L3": return L1(true); case "L2": return L2(); case "N1": return Post();
                case "Q1": return Q1(); case "Q1.less": return Q1Less(); case "Q1.uu": return Q1Ch(); case "Q1.uq": return Q1Tc(); case "Q1.side": return SideOfPost(true); case "Q1.under": return BeamOnPost(); case "Q1.on": return PostOnBeam();
                case "Q2": return Q2(); case "Q2.i": return Q2(true); case "Q3": return Q3(); case "Q4": return Q4(); case "Q4.angle": return Q4Cleat(); case "Q5": return Q5(); case "Q5.post": return FrameCorner();
                case "Q6": return Plated(true); case "Q6.on": return Plated(false); case "Q7": return Lap(false); case "Q7.u": return Lap(true); default: return PurlinCards.Draw(name) ?? throw new OokException("No picture: " + name);
            }
        }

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
            for (int i = sides - 1; i >= 0; i--) { int n = i == 0 ? -1 : 1; Side(s, i, yaw, i == 0 ? slope : -slope); var b = c ?? new Cut(); if (slope != 0) b = new Cut { X0 = W + 12, Xb = W + 12, Dt = 62 }; if (yaw != 0) b = new Cut { X0 = 64, Xt = 172, Xb = 64, X1 = 500, Dt = slope == 0 ? Notch : 62 }; Beam(s, b, n); Fin(s, n, b, b.X0 + 90, b.X0 + 45, 35 * rows, rows); }
            return s.ToSketch();
        }
        static Cut Long => new Cut { X0 = Clear, Xt = Clear, Xb = Clear, X1 = L + 60 };
        /// <summary>Plate over the full depth of the main beam, corners cut at its web.</summary>
        /// <summary>k: rise of the beam per mm; the part in the main beam stays level, the part before its flange runs along the beam.</summary>
        static void Rib(Iso s, int n, double mid, double half, double x1, double cut = 28, double k = 0)
        {
            var (a, c) = Near(n, 10); double e = Edge - 2, lo = mid - half + k * e, hi = mid + half + k * e, far = k * (x1 - e);
            var body = Clean(W, -In + cut, W + cut, -In, e, -In, e, lo, e, hi, e, In, W + cut, In, W, In - cut);
            if (x1 > e) s.PlateXZ(a, c, Iso.Cover, new[] { body, new[] { e, lo, x1, lo + far, x1, hi + far, e, hi } }); else s.PlateXZ(a, c, Iso.Cover, body);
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
        /// <summary>Beam with a square end that is turned in plan: its flange corner stays clear of a main beam that is half wide.</summary>
        static Cut Turned(double half) { double x = (half + 10 + Bs / 2 * Math.Sin(28 * Math.PI / 180)) / Math.Cos(28 * Math.PI / 180); return new Cut { X0 = x, Xt = x, Xb = x, X1 = L + 130 }; }
        static Sketch G4(int sides = 1, double yaw = 0, double slope = 0)
        {
            var s = Main();
            for (int i = sides - 1; i >= 0; i--)
            {
                int n = i == 0 ? -1 : 1; double up = i == 0 ? slope : -slope; Side(s, i, yaw, up);
                // a beam at an angle in plan: a plate along its web instead of a stiffener between the flanges
                if (yaw != 0) { var t = Turned(Edge); Beam(s, t, n); Fin(s, n, t, t.X0 + 105, t.X0 + 55, 115); continue; }
                var b = Long; Beam(s, b, n); Side(s, i); Rib(s, n, b.Mid, 115, Clear + 105, 28, Math.Tan(up * Math.PI / 180)); Side(s, i, 0, up);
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
        /// <summary>G5 with the beam at an angle in plan: its end is cut along the main web and the plate lies flat on that web.</summary>
        static Sketch G5Skew(int sides, double yaw)
        {
            var s = Main(); const double t = 10; double a = yaw * Math.PI / 180, cos = Math.Cos(a), tan = Math.Tan(a); var c = Iso.Beam; var b = new Cut { X1 = L + 90 }; double z = b.Mid + 10, h = 120, mid = 0;
            // distance along the beam to the plane x = d of the main beam, on the line y beside its axis
            double At(double d, double y) => d / cos + y * tan;
            for (int i = sides - 1; i >= 0; i--)
            {
                int n = i == 0 ? -1 : 1; double zi = b.Top - Tf, zo = b.Bot + Tf, zn = b.Top - Notch, f = Bs / 2; Side(s, i, yaw);
                double[] Flange(double d) => new[] { At(d, -f), -f, b.X1, -f, b.X1, f, At(d, f), f };
                double xn = At(Clear, 0), x0 = At(W + t, 0); s.PlateXZ(-N, N, c, new[] { new[] { x0, zo, xn, zo, xn, zn, x0, zn }, new[] { xn, zo, b.X1, zo, b.X1, zi, xn, zi, xn, zn } });
                s.PlateXY(b.Bot, zo, c, Flange(W + t)).PlateXY(zi, b.Top, c, Flange(Clear));
                Side(s, i); mid = sides > 1 ? 0 : (W + t) * tan; s.Plate(W, W + t, mid - 85, mid + 85, z - h, z + h, Iso.End).WeldZ(W + t, (W + t) * tan + n * N / cos, 8, n * 8, z - h, z + h);
            }
            s.At(); foreach (var q in Rows(z, 3, 75)) foreach (var y in new[] { -52.0, 52 }) s.Bolt('x', 0, mid + y, q, W + t, sides > 1 ? -W - t : -W, 20);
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
        static Sketch G8(int sides = 1, double yaw = 0, double slope = 0)
        {
            var s = new Iso(); const double o = 125, t = 10, i0 = o - t, z0 = Zt - 400, z1 = Zt;
            s.At().PlateXZ(-300, 330, Iso.Column, new[] { new[] { -o, z0, o, z0, i0, z0 + t, -i0, z0 + t }, new[] { o, z0, o, z1, i0, z1 - t, i0, z0 + t }, new[] { o, z1, -o, z1, -i0, z1 - t, i0, z1 - t }, new[] { -o, z1, -o, z0, -i0, z0 + t, -i0, z1 - t } });
            for (int i = sides - 1; i >= 0; i--) 
            {
                int n = i == 0 ? -1 : 1; Side(s, i, yaw, i == 0 ? slope : -slope); var b = yaw != 0 ? Turned(o) : new Cut { X0 = o + 10, Xt = o + 10, Xb = o + 10, X1 = L + 60 }; Beam(s, b, n);
                // the plate starts at the face of the tube at its own web side
                double x0 = o / Math.Cos(yaw * Math.PI / 180) + Math.Tan(yaw * Math.PI / 180) * n * (N + 10); Fin(s, n, b, b.X0 + 95, b.X0 + 48, 115, 3, 70, x0);
            }
            return s.ToSketch();
        }

        // ---------------- rigid ----------------
        /// <summary>Rigid, as in the textbooks: a plate over the main beam takes the tension, a seat with a rib the compression and the shear; no plate at the web (Pavel 2026-12-29).</summary>
        static Sketch Fish(bool welded)
        {
            var s = Main(); double e = Clear + (welded ? 190 : 215);
            for (int i = 1; i >= 0; i--)
            {
                int n = i == 0 ? -1 : 1; Side(s, i); var b = new Cut { X1 = L + 90 }; Beam(s, b, n); double z = b.Bot, sx = W + (welded ? 150 : 200);
                s.Plate(W, sx, -100, 100, z - 16, z, Iso.Cover).PlateXZ(-6, 6, Iso.Rib, W, -In, 55, -In, sx - 25, z - 50, sx - 25, z - 16, W, z - 16)
                 .WeldY(W, z - 16, 9, -9, n < 0 ? -100 : 6, n < 0 ? -6 : 100).WeldZ(W, n * 6, 9, n * 9, -In, z - 26);
                foreach (var x in welded ? new[] { 110.0 } : new[] { 85.0, 160 }) foreach (var y in new[] { -52.0, 52 }) s.Bolt('z', x, y, 0, z - 16, z + Tf, 20);
                if (!welded) foreach (var y in new[] { -50.0, 50 }) foreach (var x in new[] { e - 165, e - 100, e - 35 }) s.Bolt('z', x, y, 0, Zt - Tf, Zt + 12, 20);
            }
            if (!welded) { s.At().Plate(-e, e, -85, 85, Zt, Zt + 12, Iso.Cover); return s.ToSketch(); }
            // wide at the main beam, narrower to its ends
            const double w0 = 74, w1 = 48; s.At().PlateXY(Zt, Zt + 14, Iso.Cover, new[] { -e, -w1, -Clear, -w0, Clear, -w0, e, -w1, e, w1, Clear, w0, -Clear, w0, -e, w1 });
            foreach (int q in new[] { -1, 1 })
            {
                s.WeldY(q * e, Zt, q * 11, 11, -w1, w1);
                s.PlateXY(Zt, Zt + 10, Iso.WeldInk, q > 0 ? new[] { Clear + 8, -w0 - 11, e, -w1 - 11, e, -w1, Clear + 8, -w0 + 1.1 } : new[] { -e, -w1 - 11, -Clear - 8, -w0 - 11, -Clear - 8, -w0 + 1.1, -e, -w1 });
            }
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

        // ---------------- small beams: square tubes and channels ----------------
        const double A = 50, Wt = 5;   // tube 100 × 5
        static double[][] Walls(double a, double t) { double i = a - t; return new[] { new[] { -a, -a, a, -a, i, -i, -i, -i }, new[] { a, -a, a, a, i, i, i, -i }, new[] { a, a, -a, a, -i, i, i, i }, new[] { -a, a, -a, -a, -i, -i, -i, i } }; }
        static Iso TubeMain() { var s = new Iso(); return s.At().PlateXZ(-190, 210, Iso.Column, Walls(A, Wt)); }
        /// <summary>Tube along x from x0 to x1, half size a, its axis at height z.</summary>
        static void TubeSec(Iso s, double x0, double x1, double a = A, double z = 0) { s.At(0, 0, z, 90).PlateXZ(-x1, -x0, Iso.Beam, Walls(a, Wt)); s.At(); }
        static void Round(Iso s, double x, double a, double z) => s.At().WeldY(x, z + a, 8, 8, -a, a).WeldZ(x, -a, 8, -8, z - a, z + a);
        static Sketch Q1() { var s = TubeMain(); TubeSec(s, A + 7, 340); s.Butt(A, A + 7, -A - 1, A + 1, -A - 1, A + 1); return s.ToSketch(); }
        static Sketch Q1Less() { var s = TubeMain(); TubeSec(s, A, 330, 35, 15); Round(s, A, 35, 15); return s.ToSketch(); }
        /// <summary>Main channel, its back to the secondary beam.</summary>
        static Iso ChMain(double h) { var s = new Iso(); s.At(A, 0, 0, 90).BeamU(-210, 230, h / 2, h, 65, 9, 6, Iso.Column); return s.At(); }
        static Sketch Q1Ch()
        {
            var s = ChMain(160); s.At(0, -32, 0).BeamU(A + 7, 360, 80, 160, 65, 9, 6).Butt(A, A + 7, -1, 66, 71, 81).Butt(A, A + 7, -1, 66, -81, -71).Butt(A, A + 7, -1, 7, -71, 71); return s.ToSketch();
        }
        static Sketch Q1Tc() { var s = ChMain(160); TubeSec(s, A, 350, 40, 30); Round(s, A, 40, 30); return s.ToSketch(); }
        static Sketch FinCh()
        {
            var s = ChMain(160); s.At(0, 0, 0).BeamU(A + 10, 370, 80, 160, 65, 9, 6).Plate(A, A + 90, -8, 0, -58, 58, Iso.Cover).WeldZ(A, -8, 7, -7, -58, 58);
            foreach (var z in new[] { -28.0, 28 }) s.Bolt('y', A + 55, 0, z, 6, -8, 14); return s.ToSketch();
        }
        static Sketch Q2(bool toI = false)
        {
            Iso s; double x = A, z = 0;
            if (toI) { s = new Iso(); s.At(0, 0, 0, 90).BeamI(-210, 230, 100, 200, 110, 9, 6, Iso.Column); x = 3; z = 30; } else s = TubeMain();
            double c = toI ? 118 : 160; TubeSec(s, c + 8, c + 200, A, z);
            s.Plate(x, c - 12, -8, 0, z - 45, z + 45, Iso.Cover).WeldZ(x, -8, 7, -7, z - 45, z + 45).Plate(c, c + 8, -A - 6, A + 6, z - A - 6, z + A + 6, Iso.End).Plate(x + 14, c, 0, 8, z - 42, z + 42, Iso.Cover);
            foreach (var q in new[] { -22.0, 22 }) s.Bolt('y', (x + c) / 2 + 2, 0, z + q, 8, -8, 14);
            s.WeldY(c + 8, z + A, 5, 5, -A, A).WeldZ(c + 8, -A, 5, -5, z - A, z + A); return s.ToSketch();
        }
        static Sketch Q3()
        {
            var s = TubeMain(); TubeSec(s, A + 5, 330); double y = -A;
            s.Plate(A, A + 6, y - 60, y, -40, 40, Iso.Cover).Plate(A + 6, A + 75, y - 6, y, -40, 40, Iso.Cover).WeldZ(A, y - 60, 7, -7, -40, 40);
            foreach (var z in new[] { -18.0, 18 }) s.Bolt('y', A + 45, 0, z, y - 6, A, 12); return s.ToSketch();
        }
        static Sketch Q4() { var s = TubeMain(); TubeSec(s, -190, 260, A, 2 * A); s.Plate(-A + 4, A - 4, -A - 9, -A, A, A + 9, Iso.WeldInk); return s.ToSketch(); }
        static Sketch Q4Cleat()
        {
            var s = TubeMain(); TubeSec(s, -190, 260, A, 2 * A); s.Plate(-35, 35, -A - 50, -A, A, A + 6, Iso.Cover).Plate(-35, 35, -A - 6, -A, A + 6, A + 75, Iso.Cover)
                .WeldY(35, A, 7, 7, -A - 50, -A - 6); foreach (var x in new[] { -18.0, 18 }) s.Bolt('y', x, 0, 2 * A - 2, -A - 6, A, 12); return s.ToSketch();
        }
        static Sketch Q5()
        {
            var s = new Iso(); var dark = Ink3.Hex(0x3c3c3c);
            s.At().PlateXY(-A, A, Iso.Column, new[] { -A, -A, A, A, A, 330, -A, 330 }).PlateXY(-A, A, Iso.Beam, new[] { -A, -A, 330, -A, 330, A, A, A }).Plate(330, 330.5, -A + Wt, A - Wt, -A + Wt, A - Wt, dark);
            s.PlateXY(A, A + 2, Iso.WeldInk, new[] { -A, -A - 0.1, -A + 7, -A, A, A - 7, A, A + 0.1, A - 7, A, -A, -A + 7 }).Plate(-A - 3, -A + 4, -A - 3, -A + 4, -A, A, Iso.WeldInk); return s.ToSketch();
        }

        // ---------------- small posts ----------------
        static Iso PostTube(double z0, double z1, double a = A) { var s = new Iso(); return s.At().ColumnTube(2 * a, Wt, z0, z1); }
        /// <summary>Channel post, 160 × 65, its back at y = y1 looking away from the viewer (n = 1) or at y = y1 to the viewer (n = -1).</summary>
        static void PostU(Iso s, double x0, double y1, int n, double z0, double z1)
        {
            double b = 65, t = 6, f = 9, x = x0 + 160, ya = n > 0 ? y1 - b : y1, yb = ya + b, w0 = n > 0 ? y1 - t : y1, w1 = w0 + t;
            s.At().PlateXY(z0, z1, Iso.Column, n > 0
                ? new[] { new[] { x0, ya, x0 + f, ya, x0 + f, w0, x0 + f, w1, x0, w1 }, new[] { x0 + f, w0, x - f, w0, x - f, w1, x0 + f, w1 }, new[] { x - f, ya, x, ya, x, w1, x - f, w1, x - f, w0 } }
                : new[] { new[] { x0, w0, x0 + f, w0, x0 + f, w1, x0 + f, yb, x0, yb }, new[] { x0 + f, w0, x - f, w0, x - f, w1, x0 + f, w1 }, new[] { x - f, w0, x, w0, x, yb, x - f, yb, x - f, w1 } });
        }
        static Sketch SideOfPost(bool gusset)
        {
            var s = PostTube(-230, 170); TubeSec(s, A + 7, 340); s.Butt(A, A + 7, -A - 1, A + 1, -A - 1, A + 1);
            if (gusset) s.PlateXZ(-4, 4, Iso.Rib, A, -A - 110, A + 18, -A - 110, A + 110, -A - 18, A + 110, -A, A, -A).WeldZ(A, -4, 7, -7, -A - 110, -A - 8);
            return s.ToSketch();
        }
        static Sketch BeamOnPost() { var s = PostTube(-300, -A - 6); TubeSec(s, -200, 250); s.Butt(-A - 1, A + 1, -A - 1, A + 1, -A - 6, -A); return s.ToSketch(); }
        static Sketch PostOnBeam() { var s = PostTube(A + 6, 290); TubeSec(s, -200, 250); s.Butt(-A - 1, A + 1, -A - 1, A + 1, A, A + 6); return s.ToSketch(); }
        static Sketch FrameCorner()
        {
            var s = new Iso(); var dark = Ink3.Hex(0x3c3c3c);
            s.At().PlateXZ(-A, A, Iso.Column, -A, -300, A, -300, A, -A, -A, A).PlateXZ(-A, A, Iso.Beam, A, -A, 330, -A, 330, A, -A, A).Plate(330, 330.5, -A + Wt, A - Wt, -A + Wt, A - Wt, dark);
            s.PlateXZ(-A - 2, -A, Iso.WeldInk, A - 5, -A, A, -A, A, -A + 5, -A + 5, A, -A, A, -A, A - 5).Plate(-A - 3, -A + 4, -A, A, A - 4, A + 3, Iso.WeldInk); return s.ToSketch();
        }
        static Sketch Plated(bool under)
        {
            var s = under ? PostTube(-300, -A - 10) : PostTube(A + 10, 290); TubeSec(s, -210, 260); double z0 = under ? -A - 10 : A;
            s.Plate(-120, 120, -A, A, z0, z0 + 10, Iso.End); foreach (var x in new[] { -88.0, 88 }) s.Bolt('z', x, 0, 0, under ? -A - 10 : A + 10, under ? A : -A, 13);
            double zw = under ? z0 : z0 + 10; s.WeldY(A, zw, 7, under ? -7 : 7, -A, A).WeldZ(-A, -A, 0.5, -0.5, zw - 1, zw + 1); return s.ToSketch();
        }
        /// <summary>Channel beam lapped on the side of a post: the backs touch.</summary>
        static Sketch Lap(bool channel)
        {
            var s = new Iso(); s.At();
            if (channel) PostU(s, -80, 0, -1, -260, 200); else s.At(0, A, 0).ColumnTube(2 * A, Wt, -260, 200);
            // the beam in front of the post, its flanges to the viewer
            s.At(0, 0, 0, 180).BeamU(-300, 170, 70, 140, 58, 9, 6).At(); double b = channel ? 6 : 2 * A;
            foreach (var x in channel ? new[] { -40.0, 40 } : new[] { -24.0, 24 }) foreach (var z in new[] { -32.0, 32 }) s.Bolt('y', x, 0, z, -6, b, 14); return s.ToSketch();
        }
    }
}

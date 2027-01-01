using System;
using System.Collections.Generic;
using System.Linq;
using Ook.Steel.Core;
using Ook.Steel.Core.Families;
using Ook.Steel.Core.Storage;
using P3 = Ook.Steel.Core.UI.Iso.P3;

namespace Ook.Steel.ColumnBase
{
    /// <summary>Section of the column in the frame of the base, mm: x along its depth, y across, the middle of its outline at 0. A channel opens toward +y.</summary>
    public class Sec
    {
        public Shape S; public double H, B, Tf, TfTip, Tw, R, Wall, Cr;
        /// <summary>Faces of the web along y (I and channel).</summary>
        public double Web0, Web1;
        /// <summary>Two channels, or a cold-formed profile with lips.</summary>
        public bool Pair;
        public bool Open => S == Shape.I || S == Shape.U;
        public double D => Math.Max(H, B);
        /// <summary>Thinnest wall that is welded.</summary>
        public double Thin => S == Shape.I || S == Shape.U ? Math.Min(TfTip, Tw) : Wall;
        /// <summary>Flange thickness at the distance s from the web face (tapered flanges).</summary>
        public double TfAt(double s) { double all = S == Shape.U ? B - Tw : (B - Tw) / 2; return all <= 0 ? Tf : Tf + (TfTip - Tf) * Math.Max(0, Math.Min(1, s / all)); }
        /// <summary>The steel of the section as rectangles x0, x1, y0, y1; a round tube gives none.</summary>
        public List<double[]> Rects()
        {
            double h = H / 2, b = B / 2; var l = new List<double[]>();
            if (S == Shape.Q) l.Add(new[] { -h, h, -b, b });
            if (Open) { l.Add(new[] { -h, -h + Tf, -b, b }); l.Add(new[] { h - Tf, h, -b, b }); l.Add(new[] { -h, h, Web0, Web1 }); }
            return l;
        }
        /// <summary>Distance of a point from the steel of the section; negative inside a tube.</summary>
        public double Clear(double x, double y) => S == Shape.O ? Math.Sqrt(x * x + y * y) - H / 2 : Rects().Min(r => Dist(r, x, y));
        public static double Dist(double[] r, double x, double y)
        {
            double dx = Math.Max(Math.Max(r[0] - x, x - r[1]), 0), dy = Math.Max(Math.Max(r[2] - y, y - r[3]), 0); return dx + dy > 0 ? Math.Sqrt(dx * dx + dy * dy) : -1;
        }
        public double Perimeter => S == Shape.O ? Math.PI * H : 2 * (H + B);
    }

    /// <summary>Rectangular plate: corner O, L along U, W along V, T along N = U × V. Cuts: corner (at the end of U, of V) with its legs along U and V.</summary>
    public class PPlate
    {
        public string Id, Role, Host; public P3 O, U, V; public double L, W, T; public List<(bool u, bool v, double cu, double cv)> Cuts = new List<(bool, bool, double, double)>();
        public P3 N => U.Cross(V);
        public P3 P(double u, double v, double n) => O + U * u + V * v + N * n;
        public bool Upright => Math.Abs(N.Z) < 0.01;
        public double Z0 => new[] { O.Z, P(L, W, T).Z, P(L, 0, 0).Z, P(0, W, 0).Z }.Min();
        public double Z1 => new[] { O.Z, P(L, W, T).Z, P(L, 0, 0).Z, P(0, W, 0).Z }.Max();
        public PPlate Cut(bool u, bool v, double cu, double cv) { if (cu > 0.5 && cv > 0.5) Cuts.Add((u, v, cu, cv)); return this; }
        /// <summary>Distance in plan from the plate to a point.</summary>
        public double Plan(double x, double y)
        {
            var d = new P3(x, y, 0) - new P3(O.X, O.Y, 0); double res = 0;
            foreach (var (a, l) in new[] { (U, L), (V, W), (N, T) }) if (Math.Abs(a.Z) < 0.5) { double s = d.Dot(a), o = Math.Max(Math.Max(-s, s - l), 0); res += o * o; }
            return Math.Sqrt(res);
        }
    }
    public class PAngle { public string Id, Size; public double A, B, T; public P3 Heel, Axis, DirA, DirB; public double Len; public bool Cage; }
    /// <summary>Host: a plate or an angle. P on its upper face.</summary>
    public class PAnchor { public string Host; public P3 P; public int D; public double Grip, Above, Below; public P3 Hook; }
    public class PBolt { public string Host; public P3 P, N, Ref; public int D; public double Grip; }
    /// <summary>Host: a plate, an angle or "col". The triangle lies on the face with normal N, on the side Side of the line.</summary>
    public class PWeld { public string Host, What; public P3 Start, Dir, N, Side; public double Len; public int Leg; public bool Site; }
    public class PRing { public string Host; public P3 C; public double R; public int Leg; public bool Site; }

    /// <summary>All parts of a base in mm: x, y as in Sec, z = 0 at the top of the concrete. No Revit types: the model, the checks, the sketches and the tests are all
    /// made from this list, so they cannot differ.</summary>
    public class Layout
    {
        public readonly List<PPlate> Plates = new List<PPlate>(); public readonly List<PAngle> Angles = new List<PAngle>(); public readonly List<PAnchor> Anchors = new List<PAnchor>();
        public readonly List<PBolt> Bolts = new List<PBolt>(); public readonly List<PWeld> Welds = new List<PWeld>(); public readonly List<PRing> Rings = new List<PRing>();
        /// <summary>Outline of the grout (x, y, x, y…) and its thickness; null: none.</summary>
        public double[] Grout; public double GroutT;
        /// <summary>Lower end of the column; null: it stays as it is.</summary>
        public double? Bottom;
        public PPlate Base => Plates.FirstOrDefault(p => p.Id == "base");
        public PPlate Plate(string id) => Plates.First(p => p.Id == id);
        /// <summary>Anchor positions.</summary>
        public List<(double x, double y)> At = new List<(double, double)>();
        /// <summary>Base plate with cut corners: eight sides.</summary>
        public bool Octagon;
        public readonly List<string> Notes = new List<string>();
    }

    /// <summary>Builds the parts list of every subtype from its sizes.</summary>
    public class Builder
    {
        public readonly Sec C; public readonly ParamSet P; public readonly string Code; public readonly Layout L = new Layout();
        static readonly P3 X = new P3(1, 0, 0), Y = new P3(0, 1, 0), Z = new P3(0, 0, 1);
        static readonly double[] Sg = { -1, 1 };
        public Builder(string code, Sec c, ParamSet p, double yaw = 0) { Code = code; C = c; P = p; Yaw = yaw; }

        // ---------------- sizes ----------------
        double D(string k) => P.D(k);
        public int Dia => int.TryParse(P.S("anc", "M24").TrimStart('M'), out var d) && AnchorSizes.All.ContainsKey(d) ? d : 24;
        public AnchorSizes.Set An => AnchorSizes.All[Dia];
        public static readonly string[] Kinds = { "With plate", "Hooked", "Bonded", "Wedge" };
        public AnchorKind Kind => (AnchorKind)Math.Max(0, Array.IndexOf(Kinds, P.S("akind")));
        public bool Drilled => AnchorFamily.Drilled(Kind);
        public double Hole => AnchorSizes.Hole(Dia, Drilled);
        /// <summary>Half of the washer over the plate.</summary>
        public double Washer => Drilled ? An.D2 / 2 : An.Plate / 2;
        public double WasherT => Drilled ? An.H : An.PlateT;
        public bool LevelNut => P.B("lev") && !Drilled && P.B("grout");
        public double Above => Math.Ceiling(WasherT + An.M * (P.B("lock") ? 2 : 1) + (P.B("lock") ? 0.5 : 0) + Math.Max(4, 1.5 * AnchorSizes.Pitch(Dia)));
        public double Grout => P.B("grout") ? D("gth") : 0;
        public int Kf => P.I("kf"); public int Kr => P.I("kfr", P.I("kf"));
        bool Site => P.S("weldAt") == "Site";
        /// <summary>Number of anchors of B4 and B5: rows on both sides of an I, four or eight at a tube.</summary>
        public int Count => C.Open ? 2 * Math.Max(2, P.I("nr", 2)) : P.B("n8") ? 8 : 4;
        double Sx => D("shx"); double Sy => D("shy");
        double Hx => C.H / 2; double Hy => C.S == Shape.O ? C.H / 2 : C.B / 2;

        public static (char x, char y) Modes(string code, Shape s)
        {
            switch (code)
            {
                case "B1": return s == Shape.I ? ('C', 'C') : ('A', 'C');
                case "B2": case "V1": return ('C', 'C');
                case "V5": return s == Shape.Q ? ('A', 'C') : ('A', 'A');
                default: return ('A', 'A');
            }
        }
        /// <summary>Round tube with anchors on a circle: ax is the diameter of the circle.</summary>
        public bool Circle => C.S == Shape.O && (Code == "B4" || Code == "B5" || Code == "B7");
        double CircleK => Math.Cos(Math.PI / Count);
        /// <summary>Anchors on a circle: in steps of 0.05 mm, so that the length does not change when its parts are read from the window with two decimals.</summary>
        public double PlateL => Circle ? Math.Round(((Code == "B7" ? D("ax") : D("ax") * CircleK) + 2 * D("ex")) * 20) / 20 : Modes(Code, C.S).x == 'A' ? D("ax") + 2 * D("ex") : C.H + 2 * D("ox");
        public double PlateW => Circle ? PlateL : Modes(Code, C.S).y == 'A' ? (Code == "B5" && C.S == Shape.Q && P.B("n8") || Code == "B7" && C.S == Shape.Q ? D("ax") - C.H + C.B : Code == "B7" && P.I("nc") < 2 ? 0 : D("ay")) + 2 * D("ey") : (C.S == Shape.O ? C.H : C.B) + 2 * D("oy");

        // ---------------- building blocks ----------------
        PPlate Add(string id, P3 o, P3 u, P3 v, double l, double w, double t, string role, string host = "base") { var p = new PPlate { Id = id, O = o, U = u, V = v, L = l, W = w, T = t, Role = role, Host = host }; L.Plates.Add(p); return p; }
        void Weld(string what, string host, P3 start, P3 dir, P3 n, P3 side, double len, int leg, bool site = false)
        {
            if (!P.B("welds") || len < Math.Max(8, leg)) return;
            L.Welds.Add(new PWeld { What = what, Host = host, Start = start, Dir = dir, N = n, Side = side, Len = len, Leg = leg, Site = site });
        }

        /// <summary>Base plate with its grout; returns the level of its upper side.</summary>
        double Foot(bool octagon)
        {
            double g = Grout, t = D("tp"), l = PlateL, w = PlateW, x = Sx - l / 2, y = Sy - w / 2; L.Octagon = octagon;
            var pl = Add("base", new P3(x, y, g), X, Y, l, w, t, PartRole.End, null);
            double cut = octagon ? l * (1 - Math.Sqrt(0.5)) : 0;
            if (octagon) foreach (var a in new[] { false, true }) foreach (var b in new[] { false, true }) pl.Cut(a, b, cut, cut);
            if (g > 0)
            {
                L.GroutT = g; const double o = 10; double x0 = x - o, x1 = x + l + o, y0 = y - o, y1 = y + w + o; double c = cut + o * (2 - Math.Sqrt(2));
                L.Grout = octagon ? new[] { x0 + c, y0, x1 - c, y0, x1, y0 + c, x1, y1 - c, x1 - c, y1, x0 + c, y1, x0, y1 - c, x0, y0 + c } : new[] { x0, y0, x1, y0, x1, y1, x0, y1 };
            }
            return g + t;
        }

        /// <summary>Fillet welds round the end of the column on a plate whose upper side is at z.</summary>
        void ColumnWelds(double z, string host, bool site, int leg)
        {
            double h = C.H / 2, b = C.B / 2; var n = Z;
            if (C.S == Shape.O) { if (P.B("welds")) L.Rings.Add(new PRing { Host = host, C = new P3(0, 0, z), R = h, Leg = leg, Site = site }); return; }
            if (C.S == Shape.Q)
            {
                foreach (var s in Sg)
                {
                    Weld("column", host, new P3(s * h, -b + C.Cr, z), Y, n, X * s, 2 * (b - C.Cr), leg, site); if (Code != "B6") Weld("column", host, new P3(-h + C.Cr, s * b, z), X, n, Y * s, 2 * (h - C.Cr), leg, site);
                }
                return;
            }
            double q = Math.Max(C.R, leg + 1) + 0.5;
            foreach (var s in Sg)
            {
                Weld("column", host, new P3(s * h, -b, z), Y, n, X * s, 2 * b, leg, site);
                foreach (var (web, sy) in C.S == Shape.I ? new[] { (C.Web0, -1.0), (C.Web1, 1.0) } : new[] { (C.Web1, 1.0) })
                {
                    double y0 = web + sy * q, y1 = sy * b; if (Math.Abs(y1 - y0) < leg + 1) continue;
                    var a = new P3(s * (h - C.TfAt(q)), y0, z); var e = new P3(s * (h - C.TfAt(Math.Abs(y1 - web))), y1, z); var dir = (e - a).Unit(); var side = n.Cross(dir); if (side.X * s > 0) side = side * -1;
                    Weld("column", host, a, dir, n, side, Math.Sqrt((e - a).Dot(e - a)), leg, site);
                }
            }
            double xw = h - Math.Max(C.Tf, C.TfAt(0)) - q;
            foreach (var (web, sy) in new[] { (C.S == Shape.U ? -b : C.Web0, -1.0), (C.Web1, 1.0) })
            {
                double x = C.S == Shape.U && sy < 0 ? h : xw; Weld("column", host, new P3(-x, web, z), X, n, Y * sy, 2 * x, leg, site);
            }
        }

        PAnchor Anchor(double x, double y, double z, double grip, string host, P3? hook = null)
        {
            var a = new PAnchor { D = Dia, Host = host, P = new P3(x, y, z), Grip = grip, Above = Above, Below = z + D("hef"), Hook = hook ?? (Math.Abs(x) >= Math.Abs(y) ? X * (x > 0 ? -1 : 1) : Y * (y > 0 ? -1 : 1)) };
            L.Anchors.Add(a); L.At.Add((x, y)); return a;
        }

        /// <summary>Upright rib on a face of the column: r = distance of the face from the axis, l long, h high, its middle at the offset y in a frame turned by yaw (degrees).</summary>
        void Rib(string id, double yaw, double r, double l, double h, double y, double t, double z, bool cut = true)
        {
            double a = yaw * Math.PI / 180; P3 u = new P3(Math.Cos(a), Math.Sin(a), 0), v = new P3(-Math.Sin(a), Math.Cos(a), 0); double c = Math.Max(Kf, Kr) + 6;
            P3 Q(double x, double w, double up) => u * x + v * w + Z * (z + up);
            // N = U × Z = −v: the plate starts at its +v side
            var p = Add(id, Q(r, y + t / 2, 0), u, Z, l, h, t, PartRole.Rib); p.Cut(false, false, c, c);
            double low = Math.Max(20, Math.Min(40, h / 4)), flat = Math.Min(25, l / 3); if (cut) p.Cut(true, true, l - flat, h - low);
            foreach (var s in Sg)
            {
                Weld("rib", "base", Q(r + c, y + s * t / 2, 0), u, Z, v * s, l - c - 2, Kr);
                Weld("rib", id, Q(r, y + s * t / 2, c), Z, v * s, u, h - c - 2, Kr);
            }
        }

        // ---------------- the subtypes ----------------
        public Layout Make()
        {
            switch (Code)
            {
                case "B1": B1(); break; case "B2": B2(); break; case "B3": Corners(); break; case "B4": B4(); break; case "B5": B5(); break; case "B6": B6(); break; case "B7": B7(); break;
                case "V1": V1(); break; case "V2": Cleats(false); break; case "V3": Cleats(true); break; case "V4": V4(); break; case "V5": V5(); break; case "V6": V6(); break;
                default: throw new OokException("Unknown base type " + Code);
            }
            if (P.B("key") && L.Base != null) Key();
            if (P.B("cage")) Cage();
            return L;
        }

        double Start(bool octagon = false) { double z = Foot(octagon); L.Bottom = z; ColumnWelds(z, "base", false, Kf); return z; }
        void OnBase(double z, params (double x, double y)[] at) { foreach (var (x, y) in at) Anchor(x + Sx, y + Sy, z, D("tp"), "base"); }

        void B1()
        {
            double z = Start();
            if (C.S == Shape.I) foreach (var s in Sg) Anchor(0, (C.Web0 + C.Web1) / 2 + s * D("ay") / 2, z, D("tp"), "base");
            else OnBase(z, (-D("ax") / 2, 0), (D("ax") / 2, 0));
        }
        void B2() { double z = Start(); foreach (var i in Sg) foreach (var j in Sg) Anchor(i * D("ax") / 2, (C.Web0 + C.Web1) / 2 + j * D("ay") / 2, z, D("tp"), "base"); }
        void Corner4(double z) { foreach (var i in Sg) foreach (var j in Sg) OnBase(z, (i * D("ax") / 2, j * D("ay") / 2)); }
        void Corners() => Corner4(Start());
        void OnCircle(double z, double from) { for (int i = 0; i < Count; i++) { double a = from + 2 * Math.PI * i / Count; OnBase(z, (D("ax") / 2 * Math.Cos(a), D("ax") / 2 * Math.Sin(a))); if (Count == 8) L.Anchors[L.Anchors.Count - 1].Hook = new P3(-Math.Cos(a), -Math.Sin(a), 0); } }
        double[] RowsY() { int m = Math.Max(2, Count / 2); return Enumerable.Range(0, m).Select(i => D("ay") * (i / (m - 1.0) - 0.5)).ToArray(); }
        void B4()
        {
            double z = Start(Circle && Count == 8);
            if (Circle) { OnCircle(z, Math.PI / Count); return; }
            if (C.S == Shape.Q)
            {
                foreach (var i in Sg) foreach (var j in Sg) OnBase(z, (i * D("ax") / 2, j * D("ay") / 2));
                if (Count == 8) foreach (var i in Sg) OnBase(z, (i * D("ax") / 2, 0), (0, i * D("ay") / 2));
                return;
            }
            foreach (var i in Sg) foreach (var y in RowsY()) OnBase(z, (i * D("ax") / 2, y));
        }
        void B5()
        {
            double z = Start(Circle && Count == 8), h = D("hr"), t = D("tr"); int k = 0;
            if (Circle)
            {
                OnCircle(z, Math.PI / Count); double r0 = Hx;   // the rib touches the tube at its middle, its welds fill the wedges
                for (int i = 0; i < Count; i++) Rib("rib" + k++, 360.0 * i / Count, r0, PlateL / 2 - r0 - 10, h, 0, t, z);
                return;
            }
            double lx = PlateL / 2 - Hx - 10;
            if (C.S == Shape.Q && !P.B("n8"))
            {
                Corner4(z); double ly = PlateW / 2 - Hy - 10; Rib("rib0", 0, Hx, lx, h, 0, t, z); Rib("rib1", 180, Hx, lx, h, 0, t, z); Rib("rib2", 90, Hy, ly, h, 0, t, z); Rib("rib3", 270, Hy, ly, h, 0, t, z); return;
            }
            if (C.S == Shape.Q)
            {
                double s = D("ap") / 2, dy = (D("ax") - C.H + C.B) / 2, ly = PlateW / 2 - Hy - 10;
                foreach (var i in Sg) foreach (var j in Sg) OnBase(z, (i * D("ax") / 2, j * s), (j * s, i * dy));
                Rib("rib0", 0, Hx, lx, h, 0, t, z); Rib("rib1", 180, Hx, lx, h, 0, t, z); Rib("rib2", 90, Hy, ly, h, 0, t, z); Rib("rib3", 270, Hy, ly, h, 0, t, z);
                return;
            }
            var ys = RowsY(); foreach (var i in Sg) foreach (var y in ys) OnBase(z, (i * D("ax") / 2, y));
            // one rib between each two rows
            for (int i = 0; i + 1 < ys.Length; i++) { double m = (ys[i] + ys[i + 1]) / 2; Rib("rib" + k++, 0, Hx, lx, h, m, t, z); Rib("rib" + k++, 180, Hx, lx, h, -m, t, z); }
        }
        void B6()
        {
            double z = Start(), t = D("tv"), h = D("hv"), half = PlateL / 2 - 10, tr = D("tr"), rx = D("ax") / 2 - D("rx"), end = PlateW / 2 - 10, lr = end - Hy - t; int k = 0; double c = Kf + 6;
            foreach (var j in Sg)
            {
                string id = "trav" + k; var o = Y * j;
                var p = Add(id, new P3(j * half, j * Hy, z), X * -j, Z, 2 * half, h, t, PartRole.Cover); double low = Math.Max(40, h * 0.4), slope = Math.Max(0, half - Hx - 25);
                p.Cut(false, true, slope, h - low); p.Cut(true, true, slope, h - low);
                Weld("traverse", "base", new P3(-half + 2, j * (Hy + t), z), X, Z, o, 2 * half - 4, Kr);
                foreach (var i in Sg)
                {
                    double from = Hx + c;   // inside, beside the column
                    Weld("traverse", "base", new P3(i * from, j * Hy, z), X * i, Z, o * -1, half - 2 - from, Kr);
                    if (C.S == Shape.Q && C.Cr > 0.5) continue;
                    Weld("traverse", id, new P3(i * Hx, j * Hy, z + c), Z, o * -1, X * i, h - c - 2, Kr);
                    if (C.Open) Weld("traverse", id, new P3(i * (Hx - C.TfAt(1e9)), j * Hy, z + c), Z, o * -1, X * -i, h - c - 2, Kr);
                    }
                if (C.S == Shape.Q && C.Cr > 0.5)
                {
                    double a = Math.Min(Hx - C.Cr, half - slope); Weld("traverse", id, new P3(-a, j * Hy, z + h), X, Z, o, 2 * a, Math.Min(Kr, (int)t));
                }
                foreach (var i in Sg)
                {
                    Rib("out" + k + (i < 0 ? "a" : "b"), j > 0 ? 90 : 270, Hy + t, lr, D("hr"), -j * i * rx, tr, z);
                    OnBase(z, (i * D("ax") / 2, j * D("ay") / 2));
                }
                k++;
            }
        }
        /// <summary>Half the width of the widest chair plate.</summary>
        public double ChairHalf;
        void B7()
        {
            double z = Start(), h = D("hr"), t = D("tr"), tc = D("tch"), rx = D("rx"); int k = 0; double grip = h + tc + D("tp");
            void Chair(double yaw, double r, double axis, double end, double[] ys)
            {
                double a = yaw * Math.PI / 180; P3 u = new P3(Math.Cos(a), Math.Sin(a), 0), v = new P3(-Math.Sin(a), Math.Cos(a), 0); P3 Q(double x, double w, double up) => u * x + v * w + Z * up;
                double m = ys.Max() + rx + t / 2, w2 = m + t / 2 + 15; string id = "chair" + k; int n = 0;
                foreach (var g in Sg)
                    if (C.S == Shape.O)
                    {
                        // radial ribs: they meet the tube square to its wall and leave the same room beside the anchor
                        double f = Math.Asin(Math.Min(0.8, m / axis)), len = (end - 10 - t / 2 * Math.Sin(f)) / Math.Cos(f), f2 = yaw * Math.PI / 180 + g * f; P3 u2 = new P3(Math.Cos(f2), Math.Sin(f2), 0), v2 = new P3(-Math.Sin(f2), Math.Cos(f2), 0);
                        Rib(id + "r" + n++, yaw + g * f * 180 / Math.PI, r, len - r, h, 0, t, z, false); w2 = Math.Max(w2, len * Math.Sin(f) + t / 2 + 10); double from = (r + t / 2 * Math.Sin(f)) / Math.Cos(f) + Kr + 1;
                        foreach (var s in Sg) Weld("chair", id, u2 * from + v2 * (s * t / 2) + Z * (z + h), u2, Z * -1, v2 * s, len - 4 - from, Kr);
                    }
                    else
                    {
                        Rib(id + "r" + n++, yaw, r, end - r - 10, h, g * m, t, z, false);
                        foreach (var s in Sg) Weld("chair", id, Q(r + Kr + 1, g * m + s * t / 2, z + h), u, Z * -1, v * s, end - r - 14 - Kr, Kr);
                    }
                ChairHalf = Math.Max(ChairHalf, w2); Add(id, Q(r, -w2, z + h), u, v, end - r - 8, 2 * w2, tc, PartRole.Cover);
                if (C.S != Shape.O)
                {
                    double most = Math.Min(w2, (Math.Abs(yaw % 180) < 1 ? Hy : Hx) - C.Cr); Weld("chair", id, Q(r, -most, z + h + tc), v, Z, u, 2 * most, Kr);
                }
                foreach (var y in ys) { var q = Q(axis, y, z + h + tc); Anchor(q.X, q.Y, q.Z, grip, id, u * -1); }
                k++;
            }
            double ax = D("ax") / 2, ay = C.S == Shape.I && P.I("nc") > 1 ? D("ay") / 2 : 0;
            foreach (var yaw in new[] { 0.0, 180 }) Chair(yaw, Hx, ax, PlateL / 2, ay > 0 ? new[] { -ay, ay } : new[] { 0.0 });
            if (!C.Open) foreach (var yaw in new[] { 90.0, 270 }) Chair(yaw, Hy, ax - Hx + Hy, PlateW / 2, new[] { 0.0 });
        }

        // ---- posts ----
        void V1()
        {
            double z = 0;
            if (P.S("on") != "Steel below")
            {
                double l = PlateL, w = PlateW, t = D("tp"); Add("base", new P3(-l / 2, -w / 2, -t), X, Y, l, w, t, PartRole.End, null); ColumnWelds(0, "base", Site, Kf);
            }
            L.Bottom = z;
        }
        /// <summary>Face of the post on the side s of the x axis (yaw 0 and 180) or of the y axis (90 and 270): its distance from the axis and half width.</summary>
        (double r, double half) Face(double yaw) => Math.Abs(yaw % 180) < 1 ? (Hx, Hy) : (Hy, Hx);
        static AngleDims Size(string s) => AngleDims.Parse(s);

        /// <summary>Angle at a face of the post: one leg up, one on the floor.</summary>
        void Cleat(string id, double yaw, bool weld)
        {
            var s = Size(P.S("angle")); double a = yaw * Math.PI / 180, la = D("la"); var (r, half) = Face(yaw); P3 u = new P3(Math.Cos(a), Math.Sin(a), 0), v = new P3(-Math.Sin(a), Math.Cos(a), 0);
            P3 Q(double x, double w, double up) => u * x + v * w + Z * up;
            L.Angles.Add(new PAngle { Id = id, Size = s.Name, A = s.A, B = s.B, T = s.T, Heel = Q(r, -la / 2, 0), Axis = v, DirA = Z, DirB = u, Len = la });
            foreach (var y in P.I("na") > 1 ? new[] { -D("ay") / 2, D("ay") / 2 } : new[] { 0.0 }) { var q = Q(r + D("ga"), y, s.T); Anchor(q.X, q.Y, s.T, s.T, id, u * -1); }
            if (!weld) return;
            double wide = Math.Min(half - C.Cr, la / 2); if (C.S == Shape.U && Math.Abs(yaw % 180) > 1) wide = half;
            Weld("angle", "col", Q(r, -wide, s.A), v, u, Z, 2 * wide, Kf, Site);
            // the ends of the angle on the face of the post, where the face is wider
            if (half - C.Cr >= la / 2 + Kf + 1) foreach (var e in Sg) Weld("angle", "col", Q(r, e * la / 2, D("gap") + 2), Z, u, v * e, s.A - D("gap") - 4, Kf, Site);
        }
        void Cleats(bool bolted)
        {
            bool one = bolted && P.B("one"); L.Bottom = D("gap"); foreach (var (id, yaw) in one ? new[] { ("A1", Yaw) } : new[] { ("A1", 0.0), ("A2", 180.0) }) Cleat(id, yaw, !bolted);
            if (!bolted) return;
            var s = Size(P.S("angle")); int d = BoltDia; double z = D("zb");
            var ys = P.I("nb") > 1 ? new[] { -D("pb") / 2, D("pb") / 2 } : new[] { 0.0 };
            if (C.S == Shape.Q && one)
            {
                double a = Yaw * Math.PI / 180, r = Face(Yaw).r; P3 u = new P3(Math.Cos(a), Math.Sin(a), 0), v = new P3(-Math.Sin(a), Math.Cos(a), 0);
                foreach (var y in ys) L.Bolts.Add(new PBolt { Host = "A1", P = u * (r + s.T) + v * y + Z * z, N = u, Ref = Z, D = d, Grip = 2 * r + s.T }); return;
            }
            if (C.S == Shape.Q) { foreach (var y in ys) L.Bolts.Add(new PBolt { Host = "A1", P = new P3(Hx + s.T, y, z), N = X, Ref = Z, D = d, Grip = C.H + 2 * s.T }); return; }
            foreach (var (id, i) in one ? new[] { ("A1", Math.Abs(Yaw) < 1 ? 1.0 : -1.0) } : new[] { ("A1", 1.0), ("A2", -1.0) })
                foreach (var y in C.S == Shape.U ? new[] { C.Web1 + D("gb") } : ys.Length > 1 ? ys : new[] { C.Web1 + D("gb") })
                    L.Bolts.Add(new PBolt { Host = id, P = new P3(i * (Hx + s.T), y, z), N = X * i, Ref = Z, D = d, Grip = s.T + FlangeT() });
        }
        public int BoltDia => int.TryParse(P.S("bolt", "M12").TrimStart('M'), out var d) ? d : 12;
        /// <summary>V4, V6, V3 with one angle: the side of the post with the angle, or the slab: 0 = +x, 90 = +y… (degrees).</summary>
        public readonly double Yaw;
        /// <summary>Flange under a bolt; tapered: at the thickest point of the nut, where it bears.</summary>
        double FlangeT() => C.TfAt(Math.Max(0, (C.S == Shape.U ? D("gb") : D("pb") / 2 - C.Web1) - (C.Tf - C.TfTip > 0.05 ? AnchorSizes.All[BoltDia].D2 / 2 : 0)));
        void V4() { L.Bottom = D("gap"); Cleat("A1", Yaw, true); }
        void V5()
        {
            double z = Foot(false), t = D("tu"), w = D("wu"), h = D("hu"); L.Bottom = z + D("gap"); int d = BoltDia;
            void Up(string id, double y, double s)
            {
                // s: the side away from the post
                Add(id, new P3(s * w / 2, y, z), X * -s, Z, w, h, t, PartRole.Cover);
                Weld("upright", "base", new P3(-w / 2 + 2, y + s * t, z), X, Z, Y * s, w - 4, Kr); if (D("gap") > Kr + 1) Weld("upright", "base", new P3(-w / 2 + 2, y, z), X, Z, Y * -s, w - 4, Kr);
            }
            var zs = Enumerable.Range(0, Math.Max(1, P.I("rows"))).Select(i => z + D("zb") + i * D("pz")).ToArray(); var xs = P.I("nb") > 1 ? new[] { -D("pb") / 2, D("pb") / 2 } : new[] { 0.0 };
            if (C.S == Shape.Q)
            {
                Up("up0", -Hy, -1); Up("up1", Hy, 1);
                foreach (var x in xs) foreach (var q in zs) L.Bolts.Add(new PBolt { Host = "up1", P = new P3(x, Hy + t, q), N = Y, Ref = Z, D = d, Grip = C.B + 2 * t });
            }
            else
            {
                Up("up0", C.Web1, 1); foreach (var x in xs) foreach (var q in zs) L.Bolts.Add(new PBolt { Host = "up0", P = new P3(x, C.Web1 + t, q), N = Y, Ref = Z, D = d, Grip = t + C.Tw });
            }
            foreach (var i in Sg) foreach (var j in C.S == Shape.Q ? new[] { 0.0 } : Sg) Anchor(i * D("ax") / 2 + Sx, j * D("ay") / 2 + Sy, z, D("tp"), "base");
        }
        /// <summary>Post before the edge of a slab whose top is at z = 0; the slab lies on the side Yaw.</summary>
        void V6()
        {
            var s = Size(P.S("angle")); double a = Yaw * Math.PI / 180, la = D("la"); var (r, half) = Face(Yaw); P3 u = new P3(Math.Cos(a), Math.Sin(a), 0), v = new P3(-Math.Sin(a), Math.Cos(a), 0); int d = BoltDia;
            P3 Q(double x, double w, double up) => u * x + v * w + Z * up;
            if (C.S != Shape.Q)
            {
                L.Angles.Add(new PAngle { Id = "A1", Size = s.Name, A = s.A, B = s.B, T = s.T, Heel = Q(r, -la / 2, 0), Axis = v, DirA = Z, DirB = u, Len = la });
                foreach (var y in P.I("na") > 1 ? Sg.Select(e => e * D("ay") / 2).ToArray() : new[] { 0.0 }) { var q = Q(r + D("ga"), y, s.T); Anchor(q.X, q.Y, s.T, s.T, "A1", u); }
                // along v: the flanges are the same on both sides of an I; a channel opens toward +y
                double sy = Math.Abs(Yaw) < 1 ? 1 : -1; var ys = C.S == Shape.U ? new[] { sy * (C.Web1 + D("gb")) } : new[] { -D("pb") / 2, D("pb") / 2 };
                foreach (var y in ys) for (int i = 0; i < Math.Max(1, P.I("rows")); i++)
                    { var q = Q(r + s.T, y, D("zb") + i * D("pz")); L.Bolts.Add(new PBolt { Host = "A1", P = q, N = u, Ref = Z, D = d, Grip = s.T + FlangeT() }); }
                return;
            }
            // tube: an angle on each side wall runs back over the slab
            double from = -r + 5; foreach (var j in Sg)
            {
                L.Angles.Add(new PAngle { Id = j < 0 ? "A1" : "A2", Size = s.Name, A = s.A, B = s.B, T = s.T, Heel = Q(from, j * half, 0), Axis = u, DirA = Z, DirB = v * j, Len = la });
                for (int i = 0; i < Math.Max(1, P.I("na")); i++) { var q = Q(from + la - D("ea") - i * D("ay"), j * (half + D("gt")), s.T); Anchor(q.X, q.Y, s.T, s.T, j < 0 ? "A1" : "A2", v * -j); }
            }
            foreach (var x in P.I("nb") > 1 ? new[] { -D("pb") / 2, D("pb") / 2 } : new[] { 0.0 }) L.Bolts.Add(new PBolt { Host = "A2", P = Q(x, half + s.T, D("zb")), N = v, Ref = Z, D = d, Grip = 2 * half + 2 * s.T });
        }

        // ---------------- options ----------------
        /// <summary>Shear key: a short H of three plates under the base plate.</summary>
        void Key()
        {
            double g = Grout, s = D("keyw"), h = D("keyh"), t = D("keyt"), lo = g - h; var dn = Z * -1;
            Add("key0", new P3(-s / 2 + t, t / 2, lo), X, Z, s - 2 * t, h, t, PartRole.Cover);
            foreach (var i in Sg) Add(i < 0 ? "key1" : "key2", new P3(i < 0 ? -s / 2 : s / 2 - t, -s / 2, lo), Y, Z, s, h, t, PartRole.Cover);
            foreach (var i in Sg) { Weld("key", "base", new P3(i * s / 2, -s / 2, g), Y, dn, X * i, s, Kr); Weld("key", "base", new P3(-s / 2 + t + Kr + 1, i * t / 2, g), X, dn, Y * i, s - 2 * (t + Kr + 1), Kr); }
        }
        public bool CageFits => L.At.Select(p => Math.Round(p.x)).Distinct().Count() > 1 && L.At.Select(p => Math.Round(p.y)).Distinct().Count() > 1 && !Drilled && !(Circle && Count == 8);
        /// <summary>Angles that join the anchors into one block, set before the concrete is poured: one or two tiers.</summary>
        void Cage()
        {
            if (!CageFits) return;
            var s = Size(P.S("cgl")); double d = Dia, x0 = L.At.Min(p => p.x) - d / 2, x1 = L.At.Max(p => p.x) + d / 2, y0 = L.At.Min(p => p.y) - d / 2, y1 = L.At.Max(p => p.y) + d / 2, hef = D("hef"); int k = 0;
            double low = -Math.Max(30, hef - An.M - 20 - 2 * s.A);   // clear of the plates and nuts at the lower ends
            foreach (var z in P.B("cg2") && low < -60 - 2 * s.A - 50 ? new[] { -60.0, low } : new[] { low })
            {
                // along x outside the rows, along y below them
                void Bar(P3 heel, P3 axis, P3 outw, double len) => L.Angles.Add(new PAngle { Id = "cage" + k++, Size = s.Name, A = s.A, B = s.B, T = s.T, Heel = heel, Axis = axis, DirA = Z * -1, DirB = outw, Len = len, Cage = true });
                foreach (var (y, i) in new[] { (y0, -1.0), (y1, 1.0) }) Bar(new P3(x0 - s.A, y, z), X, Y * i, x1 - x0 + 2 * s.A);
                foreach (var (x, i) in new[] { (x0, -1.0), (x1, 1.0) }) Bar(new P3(x, y0 - s.A, z - s.A - 0.5), Y, X * i, y1 - y0 + 2 * s.A);
            }
        }
    }

    /// <summary>Sizes of an angle by its name, without the family.</summary>
    public class AngleDims
    {
        public double A, B, T, R; public string Name;
        public static AngleDims Parse(string s) { var a = AngleFamily.Parse(s) ?? AngleFamily.Parse("L100x10"); return new AngleDims { A = a.Equal ? a.A : Math.Min(a.A, a.B), B = Math.Max(a.A, a.B), T = a.T, R = a.R, Name = a.Name }; }
    }
}

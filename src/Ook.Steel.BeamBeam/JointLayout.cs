using System;
using System.Collections.Generic;
using System.Linq;
using Ook.Steel.Core;
using Ook.Steel.Core.Families;
using Ook.Steel.Core.Storage;
using P3 = Ook.Steel.Core.UI.Iso.P3;

namespace Ook.Steel.BeamBeam
{
    /// <summary>All parts of a joint in mm in its frame (see Joint). Hosts of bolts and welds: "m" the main member, "s0" and "s1" the others, or the id of a plate or angle.
    /// No Revit types: the model, the checks, the sketches and the tests are all made from this list.</summary>
    public class JLayout
    {
        public readonly List<PPlate> Plates = new List<PPlate>(); public readonly List<PAngle> Angles = new List<PAngle>(); public readonly List<PBolt> Bolts = new List<PBolt>();
        public readonly List<PWeld> Welds = new List<PWeld>(); public readonly List<PButt> Butts = new List<PButt>();
        /// <summary>New ends of members (bar: 0 the main one, 1 and 2 the others): a point of the end plane and the normal of the side that goes.</summary>
        public readonly List<(int bar, P3 p, P3 n)> Trims = new List<(int, P3, P3)>();
        /// <summary>Boxes cut from members: from p along dir (len) and along n (h), through the whole width.</summary>
        public readonly List<(int bar, P3 p, P3 n, P3 dir, double len, double h)> Notches = new List<(int, P3, P3, P3, double, double)>();
        /// <summary>Dimensions of the sketches: view 0 front (x, z), 1 top (x, y), 2 side (y, z).</summary>
        public readonly List<(int view, string key, P3 a, P3 b)> Dims = new List<(int, string, P3, P3)>();
        public readonly List<(int view, string key, P3 at)> Tags = new List<(int, string, P3)>();
        public readonly List<Check> Checks = new List<Check>();
        /// <summary>Room for the plate or the bolts of the first beam, upper and lower end.</summary>
        public double Hi = 1e9, Lo = -1e9;
        public void Room(double hi, double lo) { Hi = Math.Min(Hi, hi); Lo = Math.Max(Lo, lo); }
        public PPlate Plate(string id) => Plates.First(p => p.Id == id);
    }

    /// <summary>A secondary beam at its side of the main one, in a frame of its own: x away from the main member. The opposite beam sees everything turned by 180° about z.</summary>
    public class Side
    {
        public readonly int K; public readonly double I; public readonly Bar B; public readonly P3 A; public readonly double Ts, Cos; public string Id => "s" + K;
        public Sec C => B.C;
        public Side(int k, Bar b) { K = k; I = k == 0 ? 1 : -1; B = b.Copy(); B.P = To(b.P); B.A = To(b.A); B.D = To(b.D); B.W = To(b.W); var h = new P3(B.A.X, B.A.Y, 0); Cos = Math.Sqrt(h.Dot(h)); A = h * (1 / Cos); Ts = B.A.Z / Cos; }
        /// <summary>Frame of the side to the frame of the joint, and back.</summary>
        public P3 To(P3 p) => new P3(I * p.X, I * p.Y, p.Z);
        /// <summary>Horizontal distance along the beam at which the line w across the section reaches x.</summary>
        public double S(double x, double w = 0) => (x - B.P.X - w * B.W.X) / A.X;
        public P3 Pt(double s, double w, double z) => new P3(B.P.X + s * A.X + w * B.W.X, B.P.Y + s * A.Y + w * B.W.Y, z);
        public double Mid(double s) => B.P.Z + s * Ts;
        public double Top(double s) => Mid(s) + C.H / 2 / Cos; public double Bot(double s) => Mid(s) - C.H / 2 / Cos;
        public double Tf => C.Tf / Cos;
        public double WebMid => (C.Web0 + C.Web1) / 2;
        /// <summary>Half of the section along a direction of the frame.</summary>
        public double Half(P3 d) => B.Half(d);
        public double CrFlat(P3 d) => Half(d) - (C.S == Shape.Q ? C.Cr : 0);
    }

    /// <summary>Builds the parts list of every subtype from its sizes, with the checks that belong to its shape.</summary>
    public partial class JBuilder
    {
        public readonly Joint J; public readonly ParamSet P; public readonly string Code; public readonly JLayout L = new JLayout(); public readonly List<Side> Sides = new List<Side>();
        static readonly P3 X = new P3(1, 0, 0), Y = new P3(0, 1, 0), Z = new P3(0, 0, 1); static readonly double[] Sg = { -1, 1 };
        public JBuilder(string code, Joint j, ParamSet p) { Code = code; J = j; P = p; Sides.Add(new Side(0, j.S)); if (j.S2 != null) Sides.Add(new Side(1, j.S2)); }

        // ---------------- sizes ----------------
        double D(string k) => P.D(k); public Sec M => J.M.C;
        public int Dia => DiaOf(P.S("bolt", "M16")); public static int DiaOf(string s) => int.TryParse(s.TrimStart('M'), out var d) && AnchorSizes.All.ContainsKey(d) ? d : 16;
        public static double Nut(int d) => AnchorSizes.All[d].E / 2;
        int Rows => Math.Max(1, P.I("rows", 1)); int Kf => P.I("kf"); int Kr => P.I("kfr", P.I("kf")); bool Welds => P.B("welds"); bool Site => P.S("weldAt") == "Site";
        /// <summary>Leg of a weld that is really built.</summary>
        double Leg(int k) => Welds ? k : 0;

        // the main member as a side sees it
        /// <summary>The side looks at the flat back of a channel, a tube or a flange: nothing stands out before that face.</summary>
        public bool Flat(Side s) => M.S == Shape.Q || !J.MWeb || M.S == Shape.U && WSign(s) < 0;
        double WSign(Side s) => J.M.W.X * s.I > 0 ? 1 : -1;
        /// <summary>The face the parts are fixed to, and the tips of the flanges.</summary>
        public double Xw(Side s) => M.S == Shape.Q || !J.MWeb ? J.Fx : WSign(s) > 0 ? M.Web1 : -M.Web0;
        public double Xf(Side s) => J.Fx;
        /// <summary>Lower side of the upper flange at the web, and the flat height of the face to each side of the middle.</summary>
        public double Zin => M.H / 2 - M.TfAt(0);
        public double FlatHi(Side s) => !Flat(s) ? Zin - M.R : M.S == Shape.Q ? J.Fy - M.Cr : J.Fy - 2;
        /// <summary>Thickness of the wall behind that face.</summary>
        public double Wall => M.S == Shape.Q ? M.Wall : J.MWeb ? M.Tw : M.TfTip;

        // ---------------- checks ----------------
        void Rule(bool ok, Severity s, string t) => L.Checks.Add(Check.Rule(ok, s, t));
        void Note(string t) { if (L.Checks.All(c => c.Text != t)) L.Checks.Add(new Check(Severity.Info, t)); }
        static string F(double v) => U.F(Math.Round(v, 1));
        void Least(string what, double v, double min, Severity s = Severity.Error) => Rule(v >= min - 0.05, s, $"{what} {F(v)} ≥ {F(min)}");
        void Most(string what, double v, double max, Severity s = Severity.Error) => Rule(v <= max + 0.05, s, $"{what} {F(v)} ≤ {F(max)}");
        void WeldRule(string what, int leg, double t1, double t2, double len) { if (Welds) Detailing.FilletWeld(L.Checks, what, leg, t1, t2, Math.Round(len, 1)); }

        // ---------------- building blocks (points in the frame of the side) ----------------
        /// <summary>Plate from the plane through o with its thickness toward n.</summary>
        PPlate Slab(Side s, string id, P3 o, P3 u, P3 v, double l, double w, P3 n, double t, string role)
        {
            var p = new PPlate { Id = id, U = s.To(u), V = s.To(v), L = l, W = w, T = t, Role = role }; p.O = s.To(p.N.Dot(s.To(n)) > 0 ? o : o + n * t); L.Plates.Add(p); return p;
        }
        void Weld(Side s, string what, string host, P3 start, P3 dir, P3 n, P3 side, double len, int leg)
        {
            if (!Welds || len < Math.Max(8, leg)) return;
            L.Welds.Add(new PWeld { What = what, Host = host == "s" ? s.Id : host, Start = s.To(start), Dir = s.To(dir), N = s.To(n), Side = s.To(side), Len = len, Leg = leg, Site = Site });
        }
        void Butt(Side s, string what, string host, P3 start, P3 dir, P3 n, P3 side, double len, double g, double t)
        {
            if (Welds && len >= 8) L.Butts.Add(new PButt { What = what, Host = host == "s" ? s.Id : host, Start = s.To(start), Dir = s.To(dir), N = s.To(n), Side = s.To(side), Len = len, G = g, T = Math.Max(1, t), Site = Site });
        }
        void Bolt(Side s, string host, P3 p, P3 n, P3 r, double grip, int d = 0) => L.Bolts.Add(new PBolt { Host = host == "s" ? s.Id : host, P = s.To(p), N = s.To(n), Ref = s.To(r), D = d > 0 ? d : Dia, Grip = grip });
        void Angle(Side s, string id, string size, P3 heel, P3 axis, P3 dirA, P3 dirB, double len)
        {
            var a = AngleDims.Parse(size); L.Angles.Add(new PAngle { Id = id, Size = a.Name, A = a.A, B = a.B, T = a.T, Heel = s.To(heel), Axis = s.To(axis), DirA = s.To(dirA), DirB = s.To(dirB), Len = len });
        }
        void End(Side s, double x, P3? n = null) { L.Trims.Add((s.K + 1, s.To(new P3(x, 0, s.B.P.Z)), s.To(n ?? X * -1))); }
        void Dim(int view, string key, P3 a, P3 b, Side s = null) { L.Dims.Add((view, key, s?.To(a) ?? a, s?.To(b) ?? b)); }
        void Tag(int view, string key, P3 at, Side s = null) => L.Tags.Add((view, key, s?.To(at) ?? at));
        static double[] Spread(int n, double p) => Enumerable.Range(0, Math.Max(1, n)).Select(i => (i - (n - 1) / 2.0) * p).ToArray();

        /// <summary>Fillet welds round the end of a member on a flat face through c with normal n (toward the member); e: the point c is the middle of the section.</summary>
        void EndWelds(Side s, string what, Bar b, P3 c, P3 n, string host, int leg, Func<P3, bool> skip = null)
        {
            var sec = b.C; P3 d = b.D, w = b.W; double h = sec.H / 2, e = sec.B / 2;
            void W(P3 a, P3 z, P3 side) { var v = z - a; double l = Math.Sqrt(v.Dot(v)); if (l < leg + 1 || skip != null && skip(side)) return; Weld(s, what, host, c + a, v * (1 / l), n, side, l, leg); }
            if (sec.S == Shape.Q) { foreach (var i in Sg) { W(d * (i * h) - w * (e - sec.Cr), d * (i * h) + w * (e - sec.Cr), d * i); W(w * (i * e) - d * (h - sec.Cr), w * (i * e) + d * (h - sec.Cr), w * i); } return; }
            double q = Math.Max(sec.R, leg + 1) + 0.5;
            foreach (var i in Sg)
            {
                W(d * (i * h) - w * e, d * (i * h) + w * e, d * i);
                foreach (var (web, y) in sec.S == Shape.I ? new[] { (sec.Web0, -1.0), (sec.Web1, 1.0) } : new[] { (sec.Web1, 1.0) })
                {
                    double y0 = web + y * q, y1 = y * e; if (Math.Abs(y1 - y0) < leg + 1) continue; var a = d * (i * (h - sec.TfAt(q))) + w * y0; var z = d * (i * (h - sec.TfAt(Math.Abs(y1 - web)))) + w * y1;
                    var side = (z - a).Cross(n).Unit(); if (side.Dot(d) * i > 0) side = side * -1; W(a, z, side);
                }
            }
            double xw = h - sec.TfAt(0) - q;
            foreach (var (web, y) in new[] { (sec.S == Shape.U ? -e : sec.Web0, -1.0), (sec.Web1, 1.0) }) { double x = sec.S == Shape.U && y < 0 ? h : xw; W(w * web - d * x, w * web + d * x, w * y); }
        }

        /// <summary>Stiffener between the flanges of an open section on one side of its web: o the middle of the section, d its depth, w away from the web, a the thickness.</summary>
        void Stiffener(string id, P3 o, P3 d, P3 w, Sec c, double web, double t, int leg, string what = "rib")
        {
            var s = _plain; const double inset = 3; double len = c.B / 2 - inset - web, z0 = c.H / 2 - c.TfAt(0), z1 = c.H / 2 - c.TfAt(len), zt = Math.Max(z0, z1), q = Math.Ceiling(Math.Max(c.R, 8) + 4); var a = w.Cross(d);
            if (len < 15) return; if (c.S == Shape.U) { len = c.B - c.Tw - inset; z1 = c.H / 2 - c.TfAt(len); zt = Math.Max(z0, z1); }
            var p = Slab(s, id, o + w * web - d * zt - a * (t / 2), w, d, len, 2 * zt, a, t, PartRole.Rib); double cq = Math.Min(q, len / 2); p.Cut(false, false, cq, cq + zt - z0); p.Cut(false, true, cq, cq + zt - z0);
            foreach (var i in Sg)
            {
                var from = o + w * web + d * (i * z0); var to = o + w * (web + len) + d * (i * z1); var dir = (to - from).Unit(); if (Math.Abs(z1 - z0) > 0.2) p.Planes.Add((from, dir.Cross(a).Unit().Dot(d) * i > 0 ? dir.Cross(a).Unit() : dir.Cross(a).Unit() * -1));
                var inw = dir.Cross(a).Unit(); if (inw.Dot(d) * i > 0) inw = inw * -1; double run = Math.Sqrt((to - from).Dot(to - from));
                foreach (var f in Sg)
                {
                    Weld(s, what, id, from + dir * (cq + 1) + a * (f * t / 2), dir, a * f, inw, run - cq - 1, leg);
                    if (i > 0) Weld(s, what, id, o + w * web - d * (z0 - cq - 1) + a * (f * t / 2), d, a * f, w, 2 * (z0 - cq - 1), leg);
                }
            }
        }
        Side _plain => _p ?? (_p = new Side(0, J.S)); Side _p;
        /// <summary>Stiffeners on every side of the web that has flanges.</summary>
        void BothRibs(string id, P3 o, P3 d, P3 w, Sec c, double t, int leg) { if (c.S == Shape.I) Stiffener(id + "a", o, d, w * -1, c, -c.Web0, t, leg); Stiffener(id + "b", o, d, w, c, c.Web1, t, leg); }

        // ---------------- notches ----------------
        double Clear => P.ContainsKey("nl") ? D("nl") : 10;
        /// <summary>Which flanges of the beam that ends at xEnd run into the flanges of the main member.</summary>
        public (bool top, bool bottom) Runs(Side s, double xEnd)
        {
            if (Code == "G3") return (true, true); if (Flat(s)) return (false, false); double x1 = Xf(s) + Clear; if (xEnd >= x1 - 0.1) return (false, false); double a = s.S(xEnd), b = s.S(x1), lim = Zin - Math.Max(3, M.R);
            return (Math.Max(s.Top(a), s.Top(b)) > lim, Math.Min(s.Bot(a), s.Bot(b)) < -lim);
        }
        /// <summary>Least depth of a notch, measured at its inner end.</summary>
        public double NotchNeed(Side s, double xEnd, bool top)
        {
            double a = s.S(xEnd), b = s.S(Xf(s) + Clear); double Edge(double q) => top ? s.Top(q) : -s.Bot(q); double e = Edge(b);
            return Math.Max(e - (Zin - M.R), e - Math.Min(Edge(a), e) + s.Tf + s.C.R);
        }
        sealed class Zone { public double Hi, Lo; public bool Top, Bottom; }
        /// <summary>Cuts the notches and gives the height of the web that is free between s0 and s1.</summary>
        Zone Web(Side s, double xEnd, double s1)
        {
            var (t, b) = Runs(s, xEnd); double xc = Xf(s) + Clear, sc = s.S(xc), s0 = s.S(xEnd), from = Xw(s) - 1; var z = new Zone { Top = t, Bottom = b }; bool past = s1 > sc + 0.5 || !t; double all = 2 * s.C.H / s.Cos + 100;
            z.Hi = Math.Min(t ? 1e9 : s.Top(s0), Math.Min(s.Top(s1), s.Top(Math.Max(s0, sc)))) - s.Tf - s.C.R; past = s1 > sc + 0.5 || !b; z.Lo = Math.Max(b ? -1e9 : s.Bot(s0), Math.Max(s.Bot(s1), s.Bot(Math.Max(s0, sc)))) + s.Tf + s.C.R;
            int both = t && b ? 1 : 0; double most = both > 0 ? s.C.H / 5 : s.C.H / 2;
            foreach (var up in new[] { true, false })
            {
                if (up ? !t : !b) continue; double d = D(up ? "dnt" : "dnb"), e = up ? s.Top(sc) - d : s.Bot(sc) + d, len = xc - xEnd; string name = up ? "Top notch" : "Bottom notch";
                L.Notches.Add((s.K + 1, s.To(new P3(from, 0, e)), up ? Z : Z * -1, s.To(X), xc - from, all)); if (up) z.Hi = s1 <= sc + 0.5 ? e : Math.Min(e, z.Hi); else z.Lo = s1 <= sc + 0.5 ? e : Math.Max(e, z.Lo);
                Least($"{name}: depth", d, NotchNeed(s, xEnd, up)); Rule(d <= most + 0.05, Severity.Warning, $"{name}: depth {F(d)} ≤ {(both > 0 ? "h/5" : "h/2")} = {F(most)} (SCI P358)"); Rule(len / s.Cos <= s.C.H + 0.05, Severity.Warning, $"{name}: length {F(len / s.Cos)} ≤ h = {F(s.C.H)} (SCI P358)");
                if (s.K == 0) Dim(0, up ? "dnt" : "dnb", new P3(xc, 0, e), new P3(xc, 0, up ? s.Top(sc) : s.Bot(sc)), s);
            }
            if (t || b) { Rule(Clear >= 10 - 0.05, Severity.Warning, $"Beam clear of the main flange {F(Clear)} ≥ 10 (SCI P358)"); if (s.K == 0) Dim(0, "nl", new P3(Xf(s), 0, Zin), new P3(xc, 0, Zin), s); }
            return z;
        }

        // ---------------- the subtypes ----------------
        public JLayout Make()
        {
            switch (Code)
            {
                case "G1": case "G8": foreach (var s in Sides) Fin(s, Xw(s) + D("gap"), false); break;
                case "G3": foreach (var s in Sides) OnRib(s); break;
                case "G4": foreach (var s in Sides) Fin(s, Xf(s) + D("gap"), P.B("full") && Math.Abs(J.Skew) < 0.5); break;
                case "G5": EndPlates(); break; case "G6": Cleats(); break;
                case "G7": foreach (var s in Sides) { Fin(s, Xw(s) + D("gap"), false, true); Seat(s, Xw(s) + D("gap"), 1); } break;
                case "M2": TopPlate(); break; case "M4": Stubs(); break;
                case "L1": case "L3": Lying(); break; case "L2": Meeting(); break; case "L4": OnAngle(); break; case "L5": OnPlate(); break; case "L6": BelowPlate(); break; case "N1": Standing(); break;
                case "Q1": Welded(); break; case "Q2": Tongue(); break; case "Q3": SideAngle(); break; case "Q4": Crossing(); break; case "Q5": Mitre(); break; case "Q6": EndPlate(); break; case "Q7": Lapped(); break;
                default: throw new OokException("Unknown joint type " + Code);
            }
            if (J.Kind == Meet.End) Cover();
            return L;
        }
        /// <summary>A main member that ends here too is lengthened as far as the parts on it reach.</summary>
        void Cover()
        {
            double lo = 0, hi = 0; void To(double y, double r) { lo = Math.Min(lo, y - r); hi = Math.Max(hi, y + r); }
            foreach (var s in Sides) { double half = Code == "Q1" ? s.Half(Y) + Over : s.C.B / 2 / Math.Max(0.5, s.A.X); To(s.I * s.B.P.Y, Code == "N1" || Code == "Q6" ? 0 : half); }
            foreach (var w in L.Welds.Where(w => w.Host == "m")) { To(w.Start.Y, 0); To((w.Start + w.Dir * w.Len + w.Side * w.Leg).Y, 0); To((w.Start + w.Side * w.Leg).Y, 0); }
            foreach (var b in L.Bolts) if (Code == "N1" || Code == "Q6" || (Code == "G5" || Code == "G6") && Math.Abs(b.N.X) > 0.5) To(b.P.Y, 1.5 * Detailing.D0(b.D)); foreach (var p in L.Plates.Where(p => p.Id == "base" || p.Id.StartsWith("rib") || p.Id.StartsWith("seat"))) { To(p.O.Y, 0); To(p.P(p.L, p.W, p.T).Y, 0); }
            foreach (var (short_, y, n) in new[] { (J.M.T1 < hi - 0.5, hi, Y), (J.M.T0 > lo + 0.5, lo, Y * -1) }) if (short_) { L.Trims.Add((0, new P3(0, y, 0), n)); double add = n.Y > 0 ? hi - J.M.T1 : J.M.T0 - lo; if (add > 5) Rule(add <= Pairs.ReachMm, Severity.Error, $"Main member lengthened by {F(add)} ≤ {U.F(Pairs.ReachMm)}"); }
        }
        /// <summary>Q1: how far a main member that ends here runs past the other one: room for the weld, or flush with a groove weld.</summary>
        public double Over => P.ContainsKey("ovm") ? D("ovm") : 0;

        /// <summary>Side of the web with the plate: +1 toward W. A channel takes it on its flat back.</summary>
        double PlateSide(Side s) { if (s.C.S == Shape.U) return -1; var right = Z.Cross(s.A); return (s.B.W.Dot(right) > 0) == (P.S("side", "Right") == "Right") ? 1 : -1; }
        public double PlateH(int rows) => (rows - 1) * D("p1") + 2 * D("e1");

        /// <summary>Plate on the main member beside the web of the beam, which ends at x = xEnd.</summary>
        void Fin(Side s, double xEnd, bool full, bool small = false)
        {
            var c = s.C; double tp = D(small ? "tf2" : "tp"), xw = Xw(s), i = PlateSide(s), wf = i > 0 ? c.Web1 : c.Web0, w2 = wf + i * tp; int rows = small ? 2 : Rows; double hp = PlateH(rows), e1 = D("e1"), e2 = D("e2"), p1 = D("p1");
            double sEnd = Math.Max(s.S(xEnd, c.Web0), s.S(xEnd, c.Web1)), sb = sEnd + D("eb"), s2 = sb + (!small && P.B("bl2") ? D("p2") : 0), s1 = s2 + e2, s0 = Math.Min(s.S(xw, wf), s.S(xw, w2)); End(s, xEnd); var z = Web(s, xEnd, s1);
            double zt = s.Top(sb) - D("top"), zb = zt - hp, flat = FlatHi(s); bool skew = Math.Abs(s.A.Y) > 0.002; var W = s.B.W * i; string id = "fin" + s.K, what = "plate"; double foot = Math.Max(s.S(xw, wf), s.S(xw, w2));
            // full depth between the flanges of the main beam, only the part before them is lower
            double lo = full ? -Zin : zb, hi = full ? Zin : zt; var o = s.Pt(s0, wf, lo); var pl = Slab(s, id, o, s.A, Z, s1 - s0, hi - lo, W, tp, PartRole.Cover);
            if (skew) pl.Planes.Add((s.To(new P3(xw, 0, 0)), s.To(X * -1)));
            if (full)
            {
                double xo = Xf(s) - 3, cut = Math.Ceiling(Math.Max(M.R, 8) + 4), z1 = M.H / 2 - M.TfAt(xo - xw), rest = s1 - s.S(xo) + 1; pl.Cut(false, false, cut, cut); pl.Cut(false, true, cut, cut);
                if (hi - zt > 1) pl.Slots.Add((s.To(s.Pt(s.S(xo), 0, zt)), Z, s.To(s.A), rest, hi - zt + 20)); if (zb - lo > 1) pl.Slots.Add((s.To(s.Pt(s.S(xo), 0, zb)), Z * -1, s.To(s.A), rest, zb - lo + 20));
                foreach (var f in new[] { (wf, W * -1), (w2, W) })
                {
                    Weld(s, what, id, s.Pt(foot, f.Item1, -Zin + cut + 1), Z, f.Item2, s.A, 2 * (Zin - cut - 1), Kf);
                    foreach (var q in Sg) if (z1 - Zin < 1) Weld(s, what, id, s.Pt(foot + cut + 1, f.Item1, q * Zin), s.A, f.Item2, Z * -q, xo - xw - cut - 3, Kf);
                }
                L.Room(Zin, -Zin); Least("Plate between the main flanges, room above", Zin - zt, 0); Least("Plate between the main flanges, room below", zb + Zin, 0);
            }
            else
            {
                foreach (var (w, q) in new[] { (wf, W * -1), (w2, W) })
                {
                    var a = s.Pt(s.S(xw, w), w, zb);
                    if (!skew) Weld(s, what, "m", a, Z, X, q, hp, Kf);
                    else if (q.X < 0) Weld(s, what, id, a + s.A * (Kf * -q.X / s.A.X), Z, q, s.A, hp, Kf);   // acute: the weld lies on the plate, its toe at the main member
                    else Weld(s, what, "m", a, Z, X, new P3(0, q.Y, 0).Unit(), hp, Kf);
                }
                if (xEnd < Xf(s) || Flat(s)) { double qx = skew ? Math.Max(0, W.X) : 0, need = !Welds ? 2 : qx > 0 ? Kf * (qx / s.A.X + 1) * s.A.X : Kf; Least("Beam end clear of the plate weld", xEnd - xw, need + 0.5); }
                L.Room(flat, -flat); Least("Plate on the flat part of the main web, room", Math.Min(flat - zt, zb + flat), 0);
            }
            foreach (var at in s2 > sb ? new[] { sb, s2 } : new[] { sb }) foreach (var k in Enumerable.Range(0, rows)) Bolt(s, id, s.Pt(at, w2, zt - e1 - k * p1), W, Z, tp + c.Tw);
            L.Room(z.Hi, z.Lo); Least("Plate clear of the flanges and notches of the beam, room above", z.Hi - zt, 0); Least("Plate clear of the flanges and notches of the beam, room below", zb - z.Lo, 0);
            WeldRule("Plate weld", Kf, tp, Wall, hp); if (hp < 0.6 * c.H && !small) Note($"Plate length {F(hp)} is below 0.6·h = {F(0.6 * c.H)}: hold the beam against twisting (SCI P358)");
            if (s.K > 0) return;
            Tag(1, small ? "tf2" : "tp", s.Pt(s1, (wf + w2) / 2, 0), s); Dim(0, "gap", s.Pt(s.S(full || Code == "G4" ? Xf(s) : xw), 0, z.Lo), s.Pt(s.S(xEnd), 0, z.Lo), s); double low = zt - e1 - (rows - 1) * p1; Dim(0, "eb", s.Pt(sEnd, 0, low), s.Pt(sb, 0, low), s); Dim(0, "e2", s.Pt(s2, 0, low), s.Pt(s1, 0, low), s); if (s2 > sb) Dim(0, "p2", s.Pt(sb, 0, low), s.Pt(s2, 0, low), s);
            Dim(0, "e1", s.Pt(s1, 0, low), s.Pt(s1, 0, zb), s); if (rows > 1) Dim(0, "p1", s.Pt(s1, 0, low), s.Pt(s1, 0, low + p1), s); Dim(0, "info_H", s.Pt(s1, 0, zb), s.Pt(s1, 0, zt), s); Dim(0, "top", s.Pt(sb, 0, zt), s.Pt(sb, 0, s.Top(sb)), s); Tag(1, "kf", new P3(xw, s.B.P.Y + w2 * s.B.W.Y, 0), s);
        }

        /// <summary>G3: the beam bolted to a stiffener of the main beam.</summary>
        void OnRib(Side s)
        {
            var c = s.C; double tp = D("tp"), xw = Xw(s), xEnd = xw + D("gap"), i = PlateSide(s), wf = i > 0 ? c.Web1 : c.Web0, xb = xEnd + D("eb"), len = Xf(s) - 3 - xw, e1 = D("e1"), p1 = D("p1"), hp = PlateH(Rows); var W = s.B.W * i; End(s, xEnd); var z = Web(s, xEnd, s.S(xw + len));
            double y = s.B.P.Y + (wf + i * tp / 2) * s.B.W.Y, zt = s.Top(0) - D("top") - e1; string id = "fin" + s.K; Stiffener(id, s.To(new P3(0, y, 0)), Z, s.To(X), M, xw, tp, Kf, "plate"); if (L.Plates.All(q => q.Id != id)) throw new OokException("The flanges of the main beam are too narrow for a stiffener.");
            for (int k = 0; k < Rows; k++) Bolt(s, id, s.Pt(s.S(xb), wf + i * tp, zt - k * p1), W, Z, tp + c.Tw);
            if (Welds) Least("Beam end clear of the stiffener weld", D("gap"), Leg(Kf) + 0.5); L.Room(z.Hi, z.Lo); Least("Bolt to the edge of the stiffener", xw + len - xb, 1.2 * Detailing.D0(Dia)); Least("Bolts clear of the notches of the beam, room above", z.Hi - zt, e1); Least("Bolts clear of the notches of the beam, room below", zt - (Rows - 1) * p1 - z.Lo, e1);
            WeldRule("Stiffener weld", Kf, tp, Math.Min(Wall, M.TfTip), len - 25); if (s.K > 0) return; double low = zt - (Rows - 1) * p1;
            Tag(1, "tp", new P3(xw + len, y, 0), s); Tag(1, "kf", new P3(xw, y, 0), s); Dim(0, "gap", new P3(xw, 0, z.Lo), new P3(xEnd, 0, z.Lo), s); Dim(0, "eb", new P3(xEnd, 0, low), new P3(xb, 0, low), s); Dim(0, "e2", new P3(xb, 0, low), new P3(xw + len, 0, low), s); Dim(0, "e1", new P3(xb, 0, zt), new P3(xb, 0, zt + e1), s); if (Rows > 1) Dim(0, "p1", new P3(xb, 0, low), new P3(xb, 0, low + p1), s);
            Dim(0, "top", new P3(xb, 0, zt + e1), new P3(xb, 0, s.Top(0)), s);
        }

        /// <summary>Level of the upper bolt row and the zone both beams leave free (G5, G6).</summary>
        (double top, List<Zone> z) Common(double part, double s1)
        {
            var l = Sides.Select(s => { double x = Xw(s) + part; End(s, x); return Web(s, x, s.S(Xw(s) + s1)); }).ToList(); return (Sides[0].Top(0) - D("top"), l);
        }
        void Together(double zt, double h, List<Zone> z, string what)
        {
            foreach (var s in Sides) { double f = FlatHi(s); L.Room(f, -f); Least($"{what} on the flat part of the main web, room", Math.Min(f - zt, zt - h + f), 0); }
            L.Room(z.Min(q => q.Hi), z.Max(q => q.Lo)); Least($"{what} clear of the flanges and notches of the beam, room above", z.Min(q => q.Hi) - zt, 0); Least($"{what} clear of the flanges and notches of the beam, room below", zt - h - z.Max(q => q.Lo), 0);
            if (Sides.Count > 1) { double off = Math.Abs(YAt(Sides[0], 0) * Sides[0].I - YAt(Sides[1], 0) * Sides[1].I); Rule(off <= 2, Severity.Error, $"Webs of the two beams in one line: {F(off)} ≤ 2"); }
        }
        static double Yc(Side s) => s.B.P.Y + s.WebMid * s.B.W.Y;
        /// <summary>Where the web of a beam (its middle, or the line w across it) crosses the plane x; a beam at an angle in plan is there beside its axis.</summary>
        static double YAt(Side s, double x, double? w = null) { double q = w ?? s.WebMid; return s.Pt(s.S(x, q), q, 0).Y; }
        static bool Turned(Side s) => Math.Abs(s.A.Y) > 0.002;
        /// <summary>G5: middle of the bolts and plates, in the frame of a side. Beams in one line that cross the main beam at an angle meet its web beside each other: the bolts they share stand in the middle.</summary>
        double MidOf(Side s, double t) => s.I * (!Sides.Any(Turned) ? Yc(Sides[0]) * Sides[0].I : Sides.Average(q => q.I * YAt(q, Xw(q) + t)));
        /// <summary>G5: free distance from the bolts of a plate to the web of its beam and the weld there; a beam at an angle leans over the nuts on its acute side.</summary>
        double BesideWeb(Side s, double t, double g, double leg, int d)
        {
            double x0 = Xw(s) + t, y0 = MidOf(s, t), least = 1e9; var set = AnchorSizes.All[d]; double reach = Turned(s) ? set.H + set.M + 0.5 * d : 0;
            foreach (var i in Sg) foreach (var (r, k) in new[] { (0.0, leg / s.A.X), (reach, 0.0) })
                foreach (var w in new[] { s.C.Web0, s.C.Web1 }) least = Math.Min(least, i * (y0 + i * g / 2 - YAt(s, x0 + r, w)) - k - Nut(d));
            return least;
        }
        /// <summary>G5: least gauge that leaves 1 mm there.</summary>
        public double GaugeLeast(double t, int leg, int d) => Sides.Max(s => 2 * (1 - BesideWeb(s, t, 0, leg, d)));

        void EndPlates()
        {
            double t = D("tp"), g = D("g"), h = PlateH(Rows), b = g + 2 * D("e2"), e1 = D("e1"), p1 = D("p1"); var (zt, z) = Common(t, t + 1); Together(zt, h, z, "End plate"); double grip = Wall + t * Sides.Count;
            foreach (var s in Sides)
            {
                double xw = Xw(s), tw = s.C.Tw, y = Turned(s) ? MidOf(s, t) : Yc(s); string id = "ep" + s.K; Slab(s, id, new P3(xw, y - b / 2, zt - h), Y, Z, b, h, X, t, PartRole.End);
                foreach (var i in Sg)
                {
                    double w = i * s.B.W.Y > 0 ? s.C.Web1 : s.C.Web0; var q = s.B.W * (i * s.B.W.Y > 0 ? 1 : -1); var at = new P3(xw + t, YAt(s, xw + t, w), zt - h + 1);
                    if (q.X > -0.002) Weld(s, "end", id, at, Z, X, Y * i, h - 2, Kf);
                    else Weld(s, "end", "s", at + s.A * (Kf * -q.X / s.A.X), Z, q, s.A, h - 2, Kf);   // acute: the weld lies on the web, its toe at the plate (as at a skew fin plate)
                }
                if (s.K == 0) for (int k = 0; k < Rows; k++) foreach (var i in Sg) Bolt(s, id, new P3(xw + t, y + i * g / 2, zt - e1 - k * p1), X, Z, grip);
                Least(Turned(s) ? "Bolts beside the beam web, which leans over them, and its weld" : "Beam web on the end plate: bolt beside the weld", BesideWeb(s, t, g, Leg(Kf), Dia), 1); Rule(h >= 0.6 * s.C.H - 0.05, Severity.Warning, $"End plate length {F(h)} ≥ 0.6·h = {F(0.6 * s.C.H)} (SCI P358)"); WeldRule("End plate weld", Kf, t, tw, h - 2);
            }
            var f = Sides[0]; double x = Xw(f), yc = MidOf(f, t), low = zt - h; Tag(0, "tp", new P3(x + t / 2, 0, zt), f); Tag(1, "kf", new P3(x + t, YAt(f, x + t) + f.C.Tw / 2, 0), f); Dim(2, "g", new P3(x, yc - g / 2, low + e1), new P3(x, yc + g / 2, low + e1)); Dim(2, "e2", new P3(x, yc + g / 2, low + e1), new P3(x, yc + b / 2, low + e1)); Dim(2, "e1", new P3(x, yc + b / 2, low), new P3(x, yc + b / 2, low + e1));
            if (Rows > 1) Dim(2, "p1", new P3(x, yc + b / 2, low + e1), new P3(x, yc + b / 2, low + e1 + p1)); Dim(2, "info_H", new P3(x, yc + b / 2, low), new P3(x, yc + b / 2, zt)); Dim(2, "info_W", new P3(x, yc - b / 2, low), new P3(x, yc + b / 2, low)); Dim(0, "top", new P3(x + t, 0, zt), new P3(x + t, 0, f.Top(0)), f);
            Note("Full-height contact is not needed: a thin end plate lets the beam end turn (SCI P358)");
        }

        void Cleats()
        {
            var a = AngleDims.Parse(P.S("angle")); double t = a.T, wb = D("wb"), wc = D("wc"), h = PlateH(Rows), e1 = D("e1"), p1 = D("p1"), gap = D("gap"); var (zt, z) = Common(gap, a.A); Together(zt, h, z, "Angle"); double grip = Wall + t * Sides.Count; int d = Dia; double nut = Nut(d);
            foreach (var s in Sides)
            {
                double xw = Xw(s), y = Yc(s), tw = s.C.Tw; foreach (var i in Sg) Angle(s, "ang" + s.K + (i > 0 ? "a" : "b"), a.Name, new P3(xw, y + i * tw / 2, zt - h), Z, X, Y * i, h);
                for (int k = 0; k < Rows; k++)
                {
                    double q = zt - e1 - k * p1; Bolt(s, "ang" + s.K + "a", new P3(xw + wb, y + tw / 2 + t, q), Y, Z, tw + 2 * t);
                    if (s.K == 0) foreach (var i in Sg) Bolt(s, "ang0" + (i > 0 ? "a" : "b"), new P3(xw + t, y + i * (tw / 2 + wc), q), X, Z, grip);
                }
                Rule(h >= 0.6 * s.C.H - 0.05, Severity.Warning, $"Angle length {F(h)} ≥ 0.6·h = {F(0.6 * s.C.H)} (SCI P358)");
            }
            Detailing.ClearOfRoot(L.Checks, "Beam bolts in the angle", wb - t - a.R, d, nut); Detailing.ClearOfRoot(L.Checks, "Main beam bolts in the angle", wc - t - a.R, d, nut);
            var f = Sides[0]; double x = Xw(f), yc = Yc(f), low = zt - h, yo = yc + f.C.Tw / 2 + wc; Dim(0, "wb", new P3(x, 0, low + e1), new P3(x + wb, 0, low + e1), f); Dim(0, "gap", new P3(x, 0, low), new P3(x + gap, 0, low), f); Dim(2, "wc", new P3(x, yc + f.C.Tw / 2, low + e1), new P3(x, yo, low + e1)); Dim(2, "e1", new P3(x, yo, low), new P3(x, yo, low + e1)); if (Rows > 1) Dim(2, "p1", new P3(x, yo, low + e1), new P3(x, yo, low + e1 + p1));
            Dim(2, "info_H", new P3(x, yo, low), new P3(x, yo, zt)); Dim(0, "top", new P3(x + a.A, 0, zt), new P3(x + a.A, 0, f.Top(0)), f); Tag(1, "angle", new P3(x + a.A, yc + f.C.Tw / 2 + t / 2, 0), f);
        }

        /// <summary>Places of the bolts across a flange of the beam.</summary>
        double[] FlangeRows(Sec c, double g) => c.S == Shape.U ? new[] { c.Web1 + g } : new[] { (c.Web0 + c.Web1) / 2 - g / 2, (c.Web0 + c.Web1) / 2 + g / 2 };
        /// <summary>Flange at a bolt; tapered: at its thickest point under the washer.</summary>
        static double FlangeAt(Sec c, double w, int d) { double s = Math.Max(w - c.Web1, c.Web0 - w); return c.TfAt(Math.Max(0, s - (c.Tf - c.TfTip > 0.05 ? AnchorSizes.All[d].D2 / 2 : 0))); }
        void FlangeRule(string what, Sec c, double g, int d)
        {
            double free = c.S == Shape.U ? g - c.R : g / 2 - c.Tw / 2 - c.R, edge = c.S == Shape.U ? c.B - c.Tw - g : (c.B - g) / 2; Detailing.ClearOfRoot(L.Checks, what, Math.Round(free, 2), d, Nut(d)); Detailing.EdgeMin(L.Checks, what + " to the flange edge", Math.Round(edge, 2), d, Detailing.Rolled);
            if (c.Tf - c.TfTip > 0.05) Note(c.S == Shape.U ? "Tapered channel flange: put square taper washers (DIN 434) under the nuts inside the channel; they are not modelled" : "Tapered beam flanges: put square taper washers (DIN 435) under the bolt heads inside the beam; they are not modelled");
        }

        /// <summary>Seat under the beam: a plate and a rib on the main web, the beam flange bolted to it with n bolts in a line along the beam on each side.</summary>
        void Seat(Side s, double xEnd, int n)
        {
            var c = s.C; double xw = Xw(s), ts = D("ts"), a = D("a"), bs = D("bs"), tst = D("tst"), hs = D("hs"), z = s.Bot(0), y = Yc(s), yo = s.B.P.Y, g = D("gb"); string id = "seat" + s.K; int leg = Kr, d = Dia;
            Slab(s, id, new P3(xw, yo - bs / 2, z - ts), X, Y, a, bs, Z, ts, PartRole.Cover); var rib = Slab(s, "srib" + s.K, new P3(xw, y - tst / 2, z - ts - hs), X, Z, a - 10, hs, Y, tst, PartRole.Rib); double q = leg + 6, low = Math.Min(40, hs / 2); rib.Cut(false, true, q, q); rib.Cut(true, false, Math.Max(0, a - 10 - 40), hs - low);
            foreach (var i in Sg)
            {
                Weld(s, "seat", "m", new P3(xw, i > 0 ? y + tst / 2 + leg + 1 : yo - bs / 2, z - ts), Y, X, Z * -1, (i > 0 ? yo + bs / 2 : y - tst / 2 - leg - 1) - (i > 0 ? y + tst / 2 + leg + 1 : yo - bs / 2), leg);
                Weld(s, "seat", "m", new P3(xw, y + i * tst / 2, z - ts - hs), Z, X, Y * i, hs - q - 1, leg); Weld(s, "seat", id, new P3(xw + q + 1, y + i * tst / 2, z - ts), X, Z * -1, Y * i, a - 10 - q - 2, leg);
            }
            double x0 = xEnd + D("es"); foreach (var w in FlangeRows(c, g)) for (int k = 0; k < n; k++) Bolt(s, id, new P3(x0 + k * D("ps"), yo + w * s.B.W.Y, z - ts), Z * -1, X, ts + FlangeAt(c, w, d));
            Least("Seat beyond its rib and weld", bs / 2 - Math.Abs(y - yo) - tst / 2, leg + 1); Least("Seat between the main flanges, room below", z - ts + FlatHi(s) - hs, 0); Least("Bolt to the edge of the seat", a - (x0 - xw) - (n - 1) * D("ps"), 1.2 * Detailing.D0(d)); FlangeRule("Seat bolts", c, g, d); Detailing.EdgeMin(L.Checks, "Seat bolt to the beam end", D("es"), d); if (n > 1) Detailing.Pitch(L.Checks, "Pitch of the seat bolts", D("ps"), d, false, Math.Min(ts, c.TfTip));
            Most("Seat length: rib width", a - 10, 14 * tst, Severity.Warning); WeldRule("Seat weld", leg, Math.Min(ts, tst), Wall, Math.Min(hs - q - 1, (bs - tst) / 2 - leg - 1)); if (s.K > 0) return;
            Dim(0, "a", new P3(xw, 0, z - ts), new P3(xw + a, 0, z - ts), s); Tag(0, "ts", new P3(xw + a, 0, z - ts / 2), s); Dim(0, "hs", new P3(xw, 0, z - ts - hs), new P3(xw, 0, z - ts), s); Dim(0, "es", new P3(xEnd, 0, z), new P3(x0, 0, z), s); if (n > 1) Dim(0, "ps", new P3(x0, 0, z), new P3(x0 + D("ps"), 0, z), s); Dim(2, "bs", new P3(xw, yo - bs / 2, z - ts), new P3(xw, yo + bs / 2, z - ts)); Tag(2, "tst", new P3(xw, y, z - ts - hs / 2)); Tag(0, "kfr", new P3(xw, 0, z - ts - hs), s);
            var fr = FlangeRows(c, g); Dim(1, "gb", new P3(x0, yo + (fr.Length > 1 ? fr[0] : c.Web1) * s.B.W.Y, z), new P3(x0, yo + fr[fr.Length - 1] * s.B.W.Y, z), s);
        }

        /// <summary>M2: a plate over the main beam takes the tension, a seat with a rib the compression and the shear.</summary>
        void TopPlate()
        {
            bool bolted = P.B("blt"); double tt = D("tt"), h = M.H / 2, le = 0; int d = Dia, rows = Math.Max(1, P.I("frows", 3)); var x1 = new double[2];
            foreach (var s in Sides)
            {
                double xEnd = Xw(s) + D("gap"); End(s, xEnd); Web(s, xEnd, s.S(Xf(s) + Clear + 1)); Seat(s, xEnd, bolted ? 2 : 1); double off = s.Top(0) - h; Rule(Math.Abs(off) <= 1, Severity.Error, $"Tops of the beams level: {F(Math.Abs(off))} ≤ 1");
                x1[s.K] = Xf(s) + (Runs(s, xEnd).top ? Clear : 0) + (bolted ? D("fe") + (rows - 1) * D("fp") + D("fe1") : D("fL"));
            }
            var a = Sides[0]; bool two = Sides.Count > 1; double b0 = D("fB"), b1 = bolted ? b0 : Math.Min(b0, D("fw")), over = Math.Max(8, Leg(Kf) + 2), x0 = two ? -x1[1] : -(Xf(a) - over), l = x1[0] - x0, y = a.B.P.Y, xc = Xf(a) + Clear; if (!two && M.S == Shape.U && WSign(a) < 0) x0 = -Xf(a) + over;
            l = x1[0] - x0; var pl = Slab(a, "top", new P3(x0, y - b0 / 2, h), X, Y, l, b0, Z, tt, PartRole.Cover); double cv = (b0 - b1) / 2, tan = 0;
            if (!bolted && cv > 0.5) { double cu = x1[0] - xc; tan = cv / cu; foreach (var i in new[] { false, true }) { pl.Cut(true, i, cu, cv); if (two) pl.Cut(false, i, cu, cv); } }
            foreach (var s in Sides)
            {
                var c = s.C; double e = x1[s.K];
                if (bolted) { foreach (var w in FlangeRows(c, D("fg"))) for (int k = 0; k < rows; k++) Bolt(s, "top", new P3(e - D("fe1") - k * D("fp"), s.B.P.Y + w * s.B.W.Y, h + tt), Z, X, tt + FlangeAt(c, w, d)); continue; }
                Weld(s, "top", "s", new P3(e, s.B.P.Y - b1 / 2 + 1, h), Y, Z, X, b1 - 2, Kf); var dir = new P3(1, -tan, 0).Unit(); double from = xc + 6, run = (e - 4 - from) / dir.X;
                foreach (var i in Sg) Weld(s, "top", "s", new P3(from, s.B.P.Y + i * (b0 / 2 - tan * (from - xc)), h), new P3(dir.X, i * dir.Y, 0), Z, new P3(-dir.Y, i * dir.X, 0), run, Kf);
            }
            if (!two) { Weld(a, "top", "m", new P3(x0, y - b0 / 2 + 1, h), Y, Z, X * -1, b0 - 2, Kf); foreach (var i in Sg) Weld(a, "top", "m", new P3(x0 + 2, y + i * b0 / 2, h), X, Z, Y * i, Xf(a) - 4 - x0, Kf); Note("Rigid joint with a beam on one side only: it twists the main beam. Check that something holds the main beam, or use a pinned type"); }
            foreach (var s in Sides)
            {
                double edge = s.C.B / 2 - b0 / 2 - Leg(Kf); if (!bolted) Least("Top plate inside the beam flange: room for the weld", edge, 2);
                if (bolted) { FlangeRule("Top plate bolts", s.C, D("fg"), d); Detailing.EdgeMin(L.Checks, "Top plate bolt to the beam end", D("fe"), d); Most("Top plate width", b0, Math.Max(s.C.B, D("fg") + 2 * D("fe1")) + 60, Severity.Warning); }
            }
            double xe = x1[0]; if (bolted) { if (rows > 1) Detailing.Pitch(L.Checks, "Pitch of the top plate bolts", D("fp"), d, false, Math.Min(tt, a.C.TfTip)); Detailing.EdgeMin(L.Checks, "Top plate bolt to the plate end", D("fe1"), d); } else { WeldRule("Top plate weld", Kf, tt, a.C.TfTip, xe - xc - 10); Least("Top plate end width", b1, 40); }
            Rule(tt * b0 >= 0.95 * a.C.TfTip * a.C.B, Severity.Warning, $"Top plate thickness {F(tt)} ≥ {F(Math.Round(0.95 * a.C.TfTip * a.C.B / b0, 1))} (section of the beam flange; else check it by calculation)"); le = xe;
            Tag(0, "tt", new P3(xe, 0, h + tt / 2), a); Dim(1, "fB", new P3(0, y - b0 / 2, h), new P3(0, y + b0 / 2, h)); Tag(1, "kf", new P3(xe, y, h), a); Dim(0, "gap", new P3(Xw(a), 0, 0), new P3(Xw(a) + D("gap"), 0, 0), a);
            if (bolted) { double xb = xe - D("fe1"); Dim(1, "fe1", new P3(xb, y, h), new P3(xe, y, h), a); if (rows > 1) Dim(1, "fp", new P3(xb - D("fp"), y, h), new P3(xb, y, h), a); Dim(1, "fe", new P3(xc, y, h), new P3(xb - (rows - 1) * D("fp"), y, h), a); var fr = FlangeRows(a.C, D("fg")); Dim(1, "fg", new P3(xb, y + (fr.Length > 1 ? fr[0] : a.C.Web1) * a.B.W.Y, h), new P3(xb, y + fr[fr.Length - 1] * a.B.W.Y, h), a); }
            else { Dim(1, "fw", new P3(xe, y - b1 / 2, h), new P3(xe, y + b1 / 2, h), a); Dim(1, "fL", new P3(xc, y, h), new P3(xe, y, h), a); }
        }

        /// <summary>M4: short pieces of the beam welded to the main beam in the shop, the rest bolted to them with end plates.</summary>
        void Stubs()
        {
            double t = D("tp"), root = 3, h = M.H / 2; int d = Dia, nt = Math.Max(1, P.I("nt", 2)); double g = D("g"), bw = D("bj"), ov = D("ov"), ovb = P.B("below") ? D("ovb") : ov;
            foreach (var s in Sides)
            {
                var c = s.C; double xw = Xw(s), xf = Xf(s), xe = xf + D("Ls"), zt = s.Top(0), zb = s.Bot(0), y0 = s.B.P.Y, tf = Math.Ceiling(c.TfTip > 0 ? (c.Tf + c.TfTip) / 2 : c.Tf), tw = Math.Ceiling(c.Tw), yc = c.S == Shape.U ? y0 + s.B.W.Y * (tw - c.B) / 2 : Yc(s); bool flat = Flat(s), deep = !flat && zb < -Zin + 30; string k = s.K.ToString(), web = "sw" + k;
                double off = zt - h; Rule(Math.Abs(off) <= 1, Severity.Error, $"Tops of the beams level: {F(Math.Abs(off))} ≤ 1"); if (deep) Rule(Math.Abs(zb + h) <= 1, Severity.Error, $"Lower flanges level or apart by 30: {F(Math.Abs(zb + h))} ≤ 1");
                double hole = Math.Max(M.R, 20), xs = flat ? xw : xf; void Flange(string id, double z0, bool butt, bool up)
                {
                    double from = butt ? xf + root : xw; Slab(s, id, new P3(from, y0 - c.B / 2, z0), X, Y, xe - from, c.B, Z, tf, PartRole.Cover);
                    if (butt) Butt(s, "stub", id, new P3(from, y0 - c.B / 2 + 1, up ? z0 + tf : z0), Y, X * -1, Z * (up ? -1 : 1), c.B - 2, root, tf); else { Weld(s, "stub", "m", new P3(xw, y0 - c.B / 2 + 1, z0 + tf), Y, X, Z, yc - tw / 2 - Kf - (y0 - c.B / 2 + 1), Kf); Weld(s, "stub", "m", new P3(xw, yc + tw / 2 + Kf, z0 + tf), Y, X, Z, Math.Max(0, y0 + c.B / 2 - yc - tw / 2 - Kf - 1), Kf); Weld(s, "stub", "m", new P3(xw, y0 - c.B / 2 + 1, z0), Y, X, Z * -1, c.B - 2, Kf); }
                }
                Flange("st" + k, zt - tf, true, true); Flange("sb" + k, zb, deep, false); double w0 = zb + tf, w1 = zt - tf; var pw = Slab(s, web, new P3(xw, yc - tw / 2, w0), X, Z, xe - xw, w1 - w0, Y, tw, PartRole.Cover);
                double top = flat ? w1 - 15 : Zin - hole, low = deep ? -Zin + hole : w0 + Kf + 1; double xs1 = xf + root + 20; if (flat) pw.Cut(false, true, 15, 15); else pw.Slots.Add((s.To(new P3(xw - 1, 0, top)), Z, s.To(X), xs1 - xw + 1, w1 - top + 10)); if (deep) pw.Slots.Add((s.To(new P3(xw - 1, 0, low)), Z * -1, s.To(X), xs1 - xw + 1, low - w0 + 10));
                foreach (var i in Sg)
                {
                    Weld(s, "stub", "m", new P3(xw, yc + i * tw / 2, low), Z, X, Y * i, top - low, Kf); if (c.S == Shape.U && i * s.B.W.Y < 0) continue; double a = (flat ? xw + 16 : xs1 + 1), b = deep ? xs1 + 1 : xw + Kf + 1;
                    Weld(s, "stub", web, new P3(a, yc + i * tw / 2, w1), X, Y * i, Z * -1, xe - Kf - 1 - a, Kf); Weld(s, "stub", web, new P3(b, yc + i * tw / 2, w0), X, Y * i, Z, xe - Kf - 1 - b, Kf);
                }
                // the two end plates
                double p0 = zb - ovb, p1 = zt + ov; Slab(s, "e0" + k, new P3(xe, yc - bw / 2, p0), Y, Z, bw, p1 - p0, X, t, PartRole.End); Slab(s, "e1" + k, new P3(xe + t, yc - bw / 2, p0), Y, Z, bw, p1 - p0, X, t, PartRole.End);
                var piece = s.B.Copy(); piece.C = new Sec { S = c.S, H = c.H, B = c.B, Tf = tf, TfTip = tf, Tw = tw, R = Kf, Web0 = (c.Web0 + c.Web1 - tw) / 2, Web1 = (c.Web0 + c.Web1 + tw) / 2 }; if (c.S == Shape.U) { piece.C.Web0 = -c.B / 2; piece.C.Web1 = -c.B / 2 + tw; }
                EndWelds(s, "ends", piece, new P3(xe, y0, s.B.P.Z), X * -1, "e0" + k, Kf); End(s, xe + 2 * t); EndWelds(s, "ends", s.B, new P3(xe + 2 * t, y0, s.B.P.Z), X, "e1" + k, Kf);
                var zs = Enumerable.Range(0, nt).Select(q => zt - D("bt") - q * D("bp")).Concat(new[] { zb + D("bb") }).ToList(); if (P.B("below")) zs.Add(zb - D("mx")); foreach (var z in zs) foreach (var i in Sg) Bolt(s, "e1" + k, new P3(xe + 2 * t, yc + i * g / 2, z), X, Z, 2 * t);
                Least("Upper bolt rows above the lowest row by", zt - D("bt") - (nt - 1) * D("bp") - zb - D("bb"), 2.4 * Detailing.D0(d)); if (nt > 1) Detailing.Pitch(L.Checks, "Pitch of the bolt rows", D("bp"), d, false, t, false); Least("Stub length", xe - xf, 100, Severity.Warning); Least("Web of the stub on the main web", top - low, 60);
                Least("End plate beside the beam flange, room", bw / 2 - Math.Abs(y0 - yc) - c.B / 2, 0); Least("End plate beyond the flange with its weld", Math.Min(ov, ovb), Leg(Kf) + 3); WeldRule("Stub weld", Kf, Math.Max(tf, t), Math.Min(tw, Wall), top - low); if (s.K > 0) continue;
                Dim(0, "Ls", new P3(xf, 0, zt), new P3(xe, 0, zt), s); Tag(0, "tp", new P3(xe + t, 0, p1), s); double x = xe + 2 * t; Dim(2, "g", new P3(x, yc - g / 2, zt - D("bt")), new P3(x, yc + g / 2, zt - D("bt"))); Dim(2, "bj", new P3(x, yc - bw / 2, p0), new P3(x, yc + bw / 2, p0)); Dim(0, "bt", new P3(x, 0, zt), new P3(x, 0, zt - D("bt")), s); if (nt > 1) Dim(0, "bp", new P3(x, 0, zt - D("bt")), new P3(x, 0, zt - D("bt") - D("bp")), s); Dim(0, "bb", new P3(x, 0, zb), new P3(x, 0, zb + D("bb")), s);
                if (P.B("below")) { Dim(2, "mx", new P3(x, yc + bw / 2, zb), new P3(x, yc + bw / 2, zb - D("mx"))); Dim(0, "ovb", new P3(xe, 0, zb), new P3(xe, 0, p0), s); } Dim(2, "ov", new P3(x, yc + bw / 2, zt), new P3(x, yc + bw / 2, p1)); Tag(0, "kf", new P3(xw, 0, zb), s);
            }
            if (Sides.Count < 2) Note("Rigid joint with a beam on one side only: it twists the main beam. Check that something holds the main beam, or use a pinned type");
        }

        // ---------------- over, under, on ----------------
        /// <summary>Gap between two members that lie on each other, filled with a plate from 3 mm.</summary>
        double Packer(double at, double gap, double lx, double ly, P3 mid)
        {
            Rule(gap > -1.5, Severity.Error, $"The members overlap by {F(-gap)} ≤ 1.5"); Rule(gap <= 40, Severity.Error, $"Gap between the members {F(gap)} ≤ 40"); if (gap < 2.95) return 0;
            Slab(_plain, "pack", new P3(mid.X - lx / 2, mid.Y - ly / 2, at), X, Y, lx, ly, Z, gap, PartRole.Cover); Note($"A packing plate t = {F(gap)} fills the gap between the members"); return gap;
        }
        void Lying()
        {
            Sec m = M, c = J.S.C; double zm = m.H / 2, zs = J.S.P.Z - c.H / 2, gap = zs - zm, gm = D("gm"), gs = D("gb"); int d = Dia; P3 om = J.M.P, os = J.S.At(J.S.Reach(0), 0, 0); double px = 0, py = os.Y;
            var xs = FlangeRows(m, gm).Select(w => w * J.M.W.X).ToArray(); var ys = FlangeRows(c, gs).Select(w => py + w * J.S.W.Y).ToArray(); double pack = Packer(zm, gap, Math.Max(m.B, 2 * D("ep")), c.B, new P3(px, py, 0)); RunOut(xs, xs.Max(Math.Abs) + 1.5 * Detailing.D0(d));
            foreach (var x in xs) foreach (var y in ys) { double fm = FlangeAt(m, x * Math.Sign(J.M.W.X), d), fs = FlangeAt(c, (y - py) * Math.Sign(J.S.W.Y), d); Bolt(_plain, "s0", new P3(x, y, zs + fs), Z, X, fs + fm + Math.Max(0, gap)); }
            FlangeRule("Bolts in the main flange", m, gm, d); FlangeRule("Bolts in the flange of the upper beam", c, gs, d); if (pack > 0) Detailing.EdgeMin(L.Checks, "Bolt to the edge of the packing plate", Math.Round(Math.Max(m.B, 2 * D("ep")) / 2 - xs.Max(Math.Abs), 2), d);
            RibsHere(om, os); 
            if (J.M.T0 > -c.B / 2 || J.M.T1 < c.B / 2) { double e = Math.Min(-J.M.T0, J.M.T1) - ys.Max(Math.Abs); Detailing.EdgeMin(L.Checks, "Bolt to the end of the main beam", Math.Round(e, 2), d); }
            Dim(1, "gm", new P3(xs.Length > 1 ? xs[0] : J.M.W.X * m.Web1, ys[0], 0), new P3(xs[xs.Length - 1], ys[0], 0)); Dim(2, "gb", new P3(0, ys.Length > 1 ? ys[0] : py + J.S.W.Y * c.Web1, zm), new P3(0, ys[ys.Length - 1], zm));
        }
        /// <summary>Ribs in line with the web of the other member (L1 to L3).</summary>
        void RibsHere(P3 om, P3 os)
        {
            double t = D("tr"); if (P.B("ribM")) BothRibs("rm", new P3(0, os.Y + (J.S.C.Web0 + J.S.C.Web1) / 2 * J.S.W.Y, 0), Z, J.M.W, M, t, Kf); if (P.B("ribS") && Code != "L2") BothRibs("rs", new P3((M.Web0 + M.Web1) / 2 * J.M.W.X, os.Y, os.Z), Z, J.S.W, J.S.C, t, Kf);
            if (P.B("ribM") || P.B("ribS")) { WeldRule("Rib weld", Kf, t, Math.Min(M.Tw, J.S.C.Tw), Math.Min(M.H, J.S.C.H) / 2); Tag(P.B("ribM") ? 2 : 0, "tr", P.B("ribM") ? new P3(0, os.Y, -M.H / 4) : new P3(0, 0, os.Z)); Tag(P.B("ribM") ? 2 : 0, "kf", P.B("ribM") ? new P3(0, os.Y, 0) : new P3(0, 0, os.Z + J.S.C.H / 4)); }
            else Note("Without ribs the web over the support has to be checked for crushing and buckling (EN 1993-1-5 section 6)");
        }
        void Meeting()
        {
            Sec m = M; double zm = m.H / 2, gm = D("gm"), gs = D("gb"), gap = D("gap"), tc = D("tp"), e2 = D("e2"), eb = D("eb"), p2 = D("p2"), e1 = D("e1"), p1 = D("p1"), lc = 2 * (gap / 2 + eb + (P.I("cols", 2) - 1) * p2 + e2), hc = PlateH(Rows); int d = Dia, cols = Math.Max(1, P.I("cols", 2)); double y0 = J.S.At(J.S.Reach(0), 0, 0).Y; var a = Sides[0]; double zs = a.Bot(0), g0 = zs - zm, zc = a.B.P.Z;
            Packer(zm, g0, m.B, a.C.B, new P3(0, y0, 0)); foreach (var s in Sides)
            {
                var c = s.C; End(s, gap / 2); double off = Math.Abs(s.Bot(0) - zs) + Math.Abs(s.C.H - a.C.H); Rule(off <= 1 && c.S == a.C.S, Severity.Error, $"Both beams of one depth and level: difference {F(off)} ≤ 1");
                double x = m.S == Shape.U ? WSign(s) > 0 ? m.Web1 + gm : 0 : WSign(s) * (m.Web0 + m.Web1) / 2 + gm / 2; if (x > 0) foreach (var w in FlangeRows(c, gs)) { double fm = FlangeAt(m, x * WSign(s), d), fs = FlangeAt(c, w, d); Bolt(s, "s", new P3(x, s.B.P.Y + w * s.B.W.Y, zs + fs), Z, X, fs + fm + Math.Max(0, g0)); }
                if (x > 0) Detailing.EdgeMin(L.Checks, "Flange bolt to the beam end", Math.Round(x - gap / 2, 2), d); FlangeRule("Bolts in the flange of the upper beam", c, gs, d);
            }
            FlangeRule("Bolts in the main flange", m, gm, d); double yw = Yc(a), tw = a.C.Tw; bool u = a.C.S == Shape.U; foreach (var i in Sg) { Slab(a, i > 0 ? "covA" : "covB", new P3(-lc / 2, yw + i * tw / 2, zc - hc / 2), X, Z, lc, hc, Y * i, tc, PartRole.Cover); }
            foreach (var i in Sg) for (int k = 0; k < cols; k++) foreach (var z in Spread(Rows, p1)) Bolt(a, "covA", new P3(i * (gap / 2 + eb + k * p2), yw + tw / 2 + tc, zc + z), Y, Z, tw + 2 * tc);
            if (Sides.Count > 1) { double off = Math.Abs(Yc(Sides[0]) * Sides[0].I - Yc(Sides[1]) * Sides[1].I); Rule(off <= 2 && Math.Abs(Sides[0].C.Tw - Sides[1].C.Tw) <= 1, Severity.Error, $"Webs of the two beams in one line: {F(off)} ≤ 2"); }
            Most("Cover plate between the flanges", hc, a.C.H - 2 * (a.C.Tf + a.C.R)); if (cols > 1) Detailing.Pitch(L.Checks, "Bolt pitch p2", p2, d, true, Math.Min(tc, tw)); RibsHere(new P3(0, 0, 0), new P3(0, y0, zc));
            var fr = FlangeRows(a.C, gs); double r = lc / 2, zl = zc - hc / 2, xb = gap / 2 + eb; Dim(1, "gm", new P3(m.S == Shape.U ? WSign(a) * m.Web1 : -gm / 2, y0, 0), new P3(m.S == Shape.U ? WSign(a) * (m.Web1 + gm) : gm / 2, y0, 0)); Dim(2, "gb", new P3(0, y0 + (fr.Length > 1 ? fr[0] : a.C.Web1) * a.B.W.Y, zs), new P3(0, y0 + fr[fr.Length - 1] * a.B.W.Y, zs)); Dim(0, "gap", new P3(-gap / 2, 0, zc), new P3(gap / 2, 0, zc)); Dim(0, "eb", new P3(gap / 2, 0, zl + e1), new P3(xb, 0, zl + e1));
            if (cols > 1) Dim(0, "p2", new P3(xb, 0, zl + e1), new P3(xb + p2, 0, zl + e1)); Dim(0, "e2", new P3(r - e2, 0, zl + e1), new P3(r, 0, zl + e1)); Dim(0, "e1", new P3(r, 0, zl), new P3(r, 0, zl + e1)); if (Rows > 1) Dim(0, "p1", new P3(r, 0, zl + e1), new P3(r, 0, zl + e1 + p1)); Dim(0, "info_H", new P3(r, 0, zl), new P3(r, 0, zl + hc)); Dim(0, "info_W", new P3(-r, 0, zl), new P3(r, 0, zl)); Tag(1, "tp", new P3(r, yw + tw / 2 + tc / 2, zc));
        }

        /// <summary>N1: a post on the flange of the main beam; its base plate lies along the beam.</summary>
        void Standing()
        {
            var s = Sides[0]; var c = s.C; double xf = J.Fx, t = D("tp"), gz = D("g"), ay = D("ay"), ey = D("e1"), l = ay + 2 * ey, b = D("bw2"), yc = s.B.P.Y, zc = s.B.P.Z, hy = s.Half(Y), hz = s.Half(Z); int d = Dia; bool dy = Math.Abs(s.B.D.Y) > 0.7;
            End(s, xf + t); Slab(s, "base", new P3(xf, yc - l / 2, -b / 2), Y, Z, l, b, X, t, PartRole.End); EndWelds(s, "post", s.B, new P3(xf + t, yc, zc), X, "base", Kf);
            var zs = M.S == Shape.U ? new[] { J.M.W.Z * (M.Web1 + gz) } : Sg.Select(i => J.M.W.Z * (M.Web0 + M.Web1) / 2 + i * gz / 2).ToArray(); foreach (var i in Sg) foreach (var z in zs) Bolt(s, "base", new P3(xf + t, yc + i * ay / 2, z), X, Y, t + FlangeAt(M, z * J.M.W.Z, d));
            FlangeRule("Bolts in the main flange", M, gz, d); Detailing.EdgeMin(L.Checks, "Bolt to the plate edge (horizontal)", ey, d); Detailing.EdgeMin(L.Checks, "Bolt to the plate side", Math.Round(b / 2 - zs.Max(Math.Abs), 2), d);
            double near = ay / 2 - hy - Leg(Kf); Least("Washer clear of the post and its weld", near, AnchorSizes.All[d].D2 / 2 + 2); Least("Plate beyond the post, across", b / 2 - hz - Math.Abs(zc), Leg(Kf) + 3); Most("Plate inside the main flange", b, M.B + 40, Severity.Warning); WeldRule("Post weld", Kf, Math.Min(c.Open ? c.Tw : c.Wall, 99), t, Math.Min(c.H, c.B) - 2 * c.Cr);
            if (P.B("ribM"))
            {
                double tr = D("tr"), at = c.S == Shape.Q ? hy - c.Wall / 2 : dy ? hy - c.Tf / 2 : 0; if (2 * at < 2 * Kr + tr + 30) at = 0; var o = new P3(0, yc, 0); foreach (var i in at > 0 ? Sg : new[] { 0.0 }) BothRibs("rib" + (i > 0 ? "R" : "L"), o + Y * (i * at), X, J.M.W, M, tr, Kr);
                WeldRule("Rib weld", Kr, tr, M.Tw, M.H / 2); Tag(0, "tr", new P3(0, yc + at, 0)); Tag(0, "kfr", new P3(M.H / 4, yc + at, 0));
            }
            else Note("Without ribs the web under the post has to be checked for crushing and buckling (EN 1993-1-5 section 6)");
            Dim(1, "ay", new P3(xf + t, yc - ay / 2, 0), new P3(xf + t, yc + ay / 2, 0)); Dim(1, "e1", new P3(xf + t, yc + ay / 2, 0), new P3(xf + t, yc + l / 2, 0)); Dim(1, "info_L", new P3(xf, yc - l / 2, 0), new P3(xf, yc + l / 2, 0)); Dim(0, "bw2", new P3(xf, 0, -b / 2), new P3(xf, 0, b / 2)); Dim(0, "g", new P3(xf + t, 0, zs.Length > 1 ? zs[0] : J.M.W.Z * M.Web1), new P3(xf + t, 0, zs[zs.Length - 1])); Tag(1, "tp", new P3(xf + t / 2, yc + l / 2, 0)); Tag(1, "kf", new P3(xf + t, yc + hy, 0));
        }

        // ---------------- small beams and posts ----------------
        /// <summary>Widths equal: no room for a fillet beside the wall, a groove weld instead.</summary>
        public bool Groove { get { var s = Sides[0]; return Flat(s) && s.Half(Z) + Math.Abs(s.B.P.Z) + Kf > FlatHi(s) + 0.5; } }
        const double Root = 3;
        void Welded()
        {
            var s = Sides[0]; var c = s.C; double xw = Xw(s), hy = s.Half(Y), hz = s.Half(Z), y = s.B.P.Y, z = s.B.P.Z; bool groove = Groove; double x = xw + (groove ? Root : 0); End(s, x); var o = new P3(x, y, z); var face = new P3(xw, y, z); /* groove welds sit on the main member: on the end of a beam that was lengthened they slide */ P3 d = s.B.D, w = s.B.W;
            if (!Flat(s)) Least("Beam between the main flanges, room for the weld", FlatHi(s) - hz - Math.Abs(z), Kf); else Most("Beam end on the face of the main member", hz + Math.Abs(z), J.Fy + 1);
            bool Bare(P3 side) => Math.Abs(side.Y) > 0.5 && Over < Leg(Kf) && (side.Y * s.I > 0 ? J.M.T1 < hy + y + Leg(Kf) : -J.M.T0 < hy - y + Leg(Kf));
            if (!groove) { EndWelds(s, "beam", s.B, o, X, "m", Kf, Bare); if (Bare(Y) || Bare(Y * -1)) Note("Main member flush with the other one: a groove weld at that edge, not modelled"); }
            else if (c.S == Shape.Q) foreach (var (e, he, f, hf) in new[] { (d, c.H / 2, w, c.B / 2), (w, c.B / 2, d, c.H / 2) }) foreach (var i in Sg) Butt(s, "beam", "m", face + e * (i * he) - f * (hf - c.Cr), f, X, e * -i, 2 * (hf - c.Cr), Root, c.Wall);
            else { foreach (var i in Sg) Butt(s, "beam", "m", face + d * (i * c.H / 2) - w * (c.B / 2), w, X, d * -i, c.B, Root, c.TfTip); double q = c.H / 2 - c.Tf - 1; Butt(s, "beam", "m", face - w * (c.B / 2) - d * q, d, X, w, 2 * q, Root, c.Tw); }
            if (!groove) WeldRule("Beam weld", Kf, c.Thin, Wall, Math.Min(c.H, c.B) - 2 * c.Cr); else Note(M.S == Shape.Q ? "Both members of one width: groove weld. At the rounded corners of the main tube the gap is larger: grind the end to fit or add a backing strip" : "Both members of one width: groove weld along the edges");
            if (M.S == Shape.Q) { double beta = 2 * hz / (2 * J.Fy); if (beta < 0.6) Note($"Narrow member on the wall of a tube (width ratio {U.F(Math.Round(beta, 2))}): the wall may bend, check it (EN 1993-1-8 section 7)"); }
            if (P.B("gus"))
            {
                bool vert = Math.Abs(J.Up.Y) > Math.Abs(J.Up.Z); var up = vert ? Y * Math.Sign(J.Up.Y) : Z * (J.Up.Z < 0 ? -1 : 1); double tg = D("tg"), hg = D("hg"), half = s.Half(up), q = Kr + 6; var n = X.Cross(up); double off = c.S == Shape.U && Math.Abs(s.B.W.Dot(n)) > 0.7 ? s.WebMid : 0; if (off != 0) off = Math.Sign(off) * Math.Max(0, Math.Min(Math.Abs(off), c.B / 2 - tg / 2 - Kr)); var shift = s.B.W * off; if (Math.Abs(n.Z) > 0.5) { double most = Math.Max(0, FlatHi(s) - tg / 2 - Kr - Math.Abs(z)), w1 = shift.Dot(n); shift = n * Math.Max(-most, Math.Min(most, w1)); off = Math.Abs(shift.Dot(n)); } else off = Math.Abs(off); var mid = o + shift; mid.X = xw; var top = mid - up * half;
                var pl = Slab(s, "gus", top - n * (tg / 2), X, up * -1, hg, hg, n, tg, PartRole.Rib); pl.Cut(false, false, q, q); pl.Cut(true, true, hg - 20, hg - 20);
                foreach (var i in Sg) { Weld(s, "gusset", "m", top - up * (q + 1) + n * (i * tg / 2), up * -1, X, n * i, hg - q - 3, Kr); Weld(s, "gusset", "s", top + X * (q + 1) + n * (i * tg / 2), X, up * -1, n * i, hg - q - 3, Kr); }
                WeldRule("Gusset weld", Kr, tg, Math.Min(Wall, c.Thin), hg - q - 3); if (!vert) Least("Gusset on the flat part of the main member, room", FlatHi(s) - half - Math.Abs(z) - hg, 0); double flat = c.S == Shape.Q ? s.Half(n) - c.Cr : 1e9; Least("Gusset on the flat side of the beam, room for the weld", flat - off - tg / 2 - Leg(Kr), 0); if (J.M.T0 > -1e4 && vert) { double end = up.Y > 0 ? -J.M.T0 : J.M.T1; Least("Gusset on the main member, room below", end - half - hg, 0); }
                int v = vert ? 1 : 0; Dim(v, "hg", top + X * hg, top, s); Tag(vert ? 0 : 1, "tg", top + X * hg, s); Tag(v, "kfr", top - up * hg, s);
            }
            Tag(0, "kf", new P3(xw, 0, z + hz), s);
        }

        /// <summary>Axis of the face of the main member that is nearer to the plumb line (plates stand upright), and the one across.</summary>
        (P3 v, P3 n) Upright() => Math.Abs(J.Up.Y) > Math.Abs(J.Up.Z) ? (Y, Z) : (Z, Y);
        double FaceRoom(Side s, P3 v) => Math.Abs(v.Z) > 0.5 ? FlatHi(s) : 1e9;
        void Tongue()
        {
            var s = Sides[0]; var c = s.C; var (v, n) = Upright(); double xw = Xw(s), tp = D("tp"), tt = D("tt2"), tc = D("tc2"), gap = D("gap"), e1 = D("e1"), e2 = D("e2"), p1 = D("p1"), hp = PlateH(Rows), ov = D("ov"), xc = xw + D("lc"), xb = xc - gap - e2; var o = new P3(0, s.B.P.Y, s.B.P.Z); double hv = s.Half(v), hn = s.Half(n);
            Slab(s, "fin0", o + X * xw - v * (hp / 2), X, v, xc - gap - xw, hp, n * -1, tp, PartRole.Cover); Slab(s, "tongue", o + X * (xb - e2) - v * (hp / 2), X, v, xc - xb + e2, hp, n, tt, PartRole.Cover);
            Slab(s, "cap", o + X * xc - v * (hv + ov) - n * (hn + ov), v, n, 2 * (hv + ov), 2 * (hn + ov), X, tc, PartRole.End); End(s, xc + tc); EndWelds(s, "cap", s.B, o + X * (xc + tc), X, "cap", Kf);
            foreach (var (q, m) in new[] { (0.0, n), (-tp, n * -1) }) Weld(s, "plate", "m", o + X * xw + n * q - v * (hp / 2), v, X, m, hp, Kr); foreach (var (q, m) in new[] { (0.0, n * -1), (tt, n) }) Weld(s, "tongue", "cap", o + X * xc + n * q - v * (hp / 2), v, X * -1, m, hp, Kr);
            foreach (var z in Spread(Rows, p1)) Bolt(s, "tongue", o + X * xb + n * tt + v * z, n, v, tp + tt);
            double room = FaceRoom(s, v) - Math.Abs(o.Dot(v)); Least("Plate on the flat part of the main member, room", room - hp / 2, 0); if (Math.Abs(n.Z) > 0.5) Least("Plate on the flat part of the main member, room", FlatHi(s) - Math.Abs(o.Z) - Math.Max(tp, 0) - Leg(Kr), 0); Least("Plates apart from the main member and the cap", xb - e2 - xw, Math.Max(8, Leg(Kr) + 3)); Most("Tongue plate inside the end cap", hp, 2 * (hv + ov)); Least("End cap beyond the tongue plate and its weld, room", hn + ov - tt - Leg(Kr), 0);
            Least("End cap beyond the tube", ov, Leg(Kf) + 2); if (!Flat(s)) Least("End cap clear of the main flange", xc - Xf(s), hv + ov + Math.Abs(o.Z) < Zin ? -1e3 : 5); Least("Gap between the plates and the parts opposite", gap, Leg(Kr) + 2); WeldRule("End cap weld", Kf, c.Thin, tc, Math.Min(c.H, c.B) - 2 * c.Cr); WeldRule("Plate weld", Kr, tp, Math.Min(Wall, 99), hp);
            Note("The tube is closed by the end cap: drill a vent hole before galvanizing"); int f = Math.Abs(v.Z) > 0.5 ? 0 : 1, t2 = 1 - f; var low = o - v * (hp / 2); Dim(f, "lc", low + X * xw, low + X * xc, s); Dim(f, "e2", low + v * e1 + X * (xb - e2), low + v * e1 + X * xb, s); Dim(f, "gap", low + v * hp + X * (xc - gap), low + v * hp + X * xc, s); Dim(f, "e1", low + X * xb, low + v * e1 + X * xb, s); if (Rows > 1) Dim(f, "p1", low + v * e1 + X * xb, low + v * (e1 + p1) + X * xb, s); Dim(f, "info_H", low + X * xb, low + v * hp + X * xb, s);
            Tag(t2, "tp", o + X * (xw + 5) - n * (tp / 2), s); Tag(t2, "tt2", o + X * (xc - 6) + n * (tt / 2), s); Tag(f, "tc2", o + X * (xc + tc / 2) + v * (hv + ov), s); Dim(f, "ov", o + X * xc + v * hv, o + X * xc + v * (hv + ov), s); Tag(t2, "kfr", o + X * xw, s); Tag(f, "kf", o + X * (xc + tc) - v * hv, s);
        }

        /// <summary>Q3: which side of the member gets the angle; below it when the main member is a post.</summary>
        double AngleSide(Side s) { if (Math.Abs(J.Up.Y) > 0.5) return -Math.Sign(J.Up.Y); if (s.C.S == Shape.U && Math.Abs(s.B.W.Y) > 0.5) return -Math.Sign(s.B.W.Y); return P.S("side", "Right") == "Right" ? 1 : -1; }
        void SideAngle()
        {
            var s = Sides[0]; var c = s.C; var a = AngleDims.Parse(P.S("angle")); double xw = Xw(s), i = AngleSide(s), hy = s.Half(Y), y = s.B.P.Y + i * hy, zc = s.B.P.Z, la = PlateH(P.I("nb", 1)), wb = D("wb"), gap = D("gap"), e1 = D("e1"); int d = Dia; End(s, xw + gap); double through = c.S == Shape.Q ? 2 * hy : c.Tw;
            Angle(s, "ang", a.Name, new P3(xw, y, zc - la / 2), Z, X, Y * i, la); Weld(s, "angle", "m", new P3(xw, y + i * a.B, zc - la / 2), Z, X, Y * i, la, Kf); foreach (var q in Sg) Weld(s, "angle", "m", new P3(xw, y + i * (a.T + 2), zc + q * la / 2), Y * i, X, Z * q, FlatHi(s) - Math.Abs(zc) - la / 2 >= Leg(Kf) ? a.B - a.T - 2 : 0, Kf);
            foreach (var z in Spread(P.I("nb", 1), D("p1"))) Bolt(s, "ang", new P3(xw + wb, y + i * a.T, zc + z), Y * i, X, a.T + through);
            Least("Angle on the flat part of the main member, room", FlatHi(s) - Math.Abs(zc) - la / 2, 0); Detailing.ClearOfRoot(L.Checks, "Bolts in the angle", wb - a.T - a.R, d, Nut(d)); Most("Bolts on the flat side of the beam", (P.I("nb", 1) - 1) * D("p1") / 2 + Nut(d), s.Half(Z) - (c.S == Shape.Q ? c.Cr : c.Tf + c.R)); WeldRule("Angle weld", Kf, a.T, Wall, la); Detailing.EdgeMin(L.Checks, "Bolt to the beam end", Math.Round(wb - gap, 2), d);
            Tight(c); Dim(1, "wb", new P3(xw, y, 0), new P3(xw + wb, y, 0), s); Dim(1, "gap", new P3(xw, y - i * hy, 0), new P3(xw + gap, y - i * hy, 0), s); Dim(0, "info_H", new P3(xw + a.A, 0, zc - la / 2), new P3(xw + a.A, 0, zc + la / 2), s); Dim(0, "e1", new P3(xw + wb, 0, zc + la / 2 - e1), new P3(xw + wb, 0, zc + la / 2), s); if (P.I("nb", 1) > 1) Dim(0, "p1", new P3(xw + wb, 0, zc - D("p1") / 2), new P3(xw + wb, 0, zc + D("p1") / 2), s); Tag(1, "angle", new P3(xw + a.A, y + i * a.T / 2, 0), s); Tag(1, "kf", new P3(xw, y + i * a.B, 0), s);
        }
        void Tight(Sec c) { if (c.S == Shape.Q) Note("Bolts through a tube: tighten them by hand only, a thin wall is crushed; or put a sleeve inside"); }

        void Crossing()
        {
            var s = _plain; Sec c = s.C; double zm = J.Fy, hs = s.Half(Z), hy = s.Half(Y), mx = J.Fx, zs = J.S.P.Z - hs, y0 = J.S.At(J.S.Reach(0), 0, 0).Y, gap = zs - zm, flat = mx - (M.S == Shape.Q ? M.Cr : 1); int d = Dia; RunOut(null, flat); Rule(Math.Abs(gap) <= 1.5, Severity.Error, $"The members touch: gap {F(gap)} ≤ 1.5"); zs = zm;
            if (!P.B("blt"))
            {
                double r = c.S == Shape.Q ? c.Cr : 0, sh = r <= Kf ? 0 : r - Math.Sqrt(r * r - (r - Kf) * (r - Kf));   /* the toe touches the rounded corner */ foreach (var i in Sg) Weld(s, "cross", "m", new P3(-flat, y0 + i * (hy - sh), zm), X, Z, Y * i, 2 * flat, Kf);
                WeldRule("Beam weld", Kf, c.Thin, M.S == Shape.Q ? M.Wall : M.TfTip, 2 * flat); if (r > 3) Note("The weld lies beside the rounded corner of the tube (flare weld): its throat is smaller than that of a fillet weld"); Tag(2, "kf", new P3(0, y0 + hy, zm)); return;
            }
            var a = AngleDims.Parse(P.S("angle")); double e = c.S == Shape.U && Math.Abs(J.S.W.Y) > 0.5 ? -Math.Sign(J.S.W.Y) : P.S("side", "Right") == "Right" ? 1 : -1, la = PlateH(P.I("nb", 1)), wb = D("wb"), y = y0 + e * hy; Angle(s, "ang", a.Name, new P3(-la / 2, y, zm), X, Z, Y * e, la); double through = c.S == Shape.Q ? 2 * hy : c.Tw;
            foreach (var x in Spread(P.I("nb", 1), D("p1"))) Bolt(s, "ang", new P3(x, y + e * a.T, zm + wb), Y * e, Z, a.T + through); foreach (var i in Sg) Weld(s, "angle", "m", new P3(i * la / 2, y + e * (a.T + 2), zm), Y * e, Z, X * i, flat - la / 2 >= Leg(Kf) ? a.B - a.T - 2 : 0, Kf); Weld(s, "angle", "m", new P3(-la / 2 + 1, y + e * a.B, zm), X, Z, Y * e, la - 2, Kf);
            Least("Angle on the flat part of the main member, room", flat - la / 2, 0); Detailing.ClearOfRoot(L.Checks, "Bolts in the angle", wb - a.T - a.R, d, Nut(d)); double fl = c.S == Shape.Q ? c.Cr : c.Tf + c.R; Least("Bolts on the flat side of the beam", Math.Min(wb, 2 * hs - wb) - fl, Nut(d)); WeldRule("Angle weld", Kf, a.T, M.S == Shape.Q ? M.Wall : M.TfTip, a.B - a.T - 2); Tight(c);
            Dim(2, "wb", new P3(0, y, zm), new P3(0, y, zm + wb)); Dim(0, "info_H", new P3(-la / 2, 0, zm + a.A), new P3(la / 2, 0, zm + a.A)); Dim(0, "e1", new P3(la / 2 - D("e1"), 0, zm + wb), new P3(la / 2, 0, zm + wb)); if (P.I("nb", 1) > 1) Dim(0, "p1", new P3(-D("p1") / 2, 0, zm + wb), new P3(D("p1") / 2, 0, zm + wb)); Tag(2, "angle", new P3(0, y + e * a.T / 2, zm + a.A)); Tag(2, "kf", new P3(0, y + e * a.B, zm));
        }

        void Mitre()
        {
            var s = _plain; var c = s.C; var a = J.M.A; double h = J.S.Half(Y), hz = J.S.Half(Z), z0 = J.S.P.Z; var n = (a - X).Unit(); L.Trims.Add((1, new P3(0, 0, 0), n)); L.Trims.Add((0, new P3(0, 0, 0), n * -1)); double q = c.Cr; var m = Y * Math.Sign(a.Y); var diag = (X + m).Unit();
            // the inner corner gets a fillet, the other seams a flat bead
            Weld(s, "corner", "m", new P3(h, m.Y * h, z0 - hz + q), Z, X, m, 2 * (hz - q), Kf); double run = Math.Sqrt(2) * (h - q); const double g = 2; double t = Math.Max(4, Math.Min(8, c.Wall)); var across = new P3(-diag.Y, diag.X, 0);
            foreach (var i in Sg) Butt(s, "corner", "m", new P3(0, 0, z0 + i * hz) - diag * run - across * (t / 2), diag, Z * i, across, 2 * run - (i > 0 ? 0 : 0) - 2, g, t); Butt(s, "corner", "m", new P3(-h, -m.Y * h, z0 - hz + q), Z, X * -1, m, 2 * (hz - q), g, t);
            WeldRule("Corner weld", Kf, c.Wall, c.Wall, 2 * (hz - q)); Note("Corner cut at 45°: groove weld round the seam. A rigid corner needs a check of the tube walls (EN 1993-1-8 7.5.3)"); Tag(1, "kf", new P3(h, m.Y * h, 0));
        }

        void EndPlate()
        {
            var s = Sides[0]; var c = s.C; double xw = Xw(s), t = D("tp"), ay = D("ay"), ey = D("e1"), l = ay + 2 * ey, b = D("bw2"), y = s.B.P.Y, z = s.B.P.Z, hy = s.Half(Y), hz = s.Half(Z), through = M.S == Shape.Q ? 2 * J.Fx : J.MWeb ? M.Tw : 0; int d = Dia; End(s, xw + t);
            Slab(s, "base", new P3(xw, y - l / 2, z - b / 2), Y, Z, l, b, X, t, PartRole.End); EndWelds(s, "post", s.B, new P3(xw + t, y, z), X, "base", Kf); bool fl = M.S != Shape.Q && !J.MWeb; double g = fl ? D("g") : 0;
            var zs = !fl ? P.I("nb", 1) > 1 ? Sg.Select(i => i * D("g") / 2).ToArray() : new[] { 0.0 } : M.S == Shape.U ? new[] { J.M.W.Z * (M.Web1 + g) } : Sg.Select(i => J.M.W.Z * (M.Web0 + M.Web1) / 2 + i * g / 2).ToArray();
            foreach (var i in Sg) foreach (var q in zs) Bolt(s, "base", new P3(xw + t, y + i * ay / 2, q), X, Y, t + (fl ? FlangeAt(M, q * J.M.W.Z, d) : through)); if (fl) FlangeRule("Bolts in the main flange", M, g, d); else Least("Bolts on the flat part of the main member, room", FlatHi(s) - zs.Max(), Nut(d));
            Detailing.EdgeMin(L.Checks, "Bolt to the plate edge (horizontal)", ey, d); Detailing.EdgeMin(L.Checks, "Bolt to the plate side", Math.Round(b / 2 - zs.Max(q => Math.Abs(q - z)), 2), d); Least("Washer clear of the post and its weld", ay / 2 - hy - Leg(Kf), AnchorSizes.All[d].D2 / 2 + 2); if (b / 2 - hz < Leg(Kf) + 3) Least("Plate beyond the member, across", b / 2 - hz, Leg(Kf));
            WeldRule("Beam weld", Kf, c.Thin, t, 2 * hz - 2 * c.Cr); if (M.S == Shape.Q) Tight(M); Note(c.S == Shape.Q ? "The tube is closed by the plate: drill a vent hole before galvanizing" : "Plate at the end of the member: welded in the shop, bolted on site");
            Dim(1, "ay", new P3(xw + t, y - ay / 2, 0), new P3(xw + t, y + ay / 2, 0)); Dim(1, "e1", new P3(xw + t, y + ay / 2, 0), new P3(xw + t, y + l / 2, 0)); Dim(1, "info_L", new P3(xw, y - l / 2, 0), new P3(xw, y + l / 2, 0)); Dim(0, "bw2", new P3(xw, 0, z - b / 2), new P3(xw, 0, z + b / 2)); if (zs.Length > 1 || fl) Dim(0, "g", new P3(xw + t, 0, zs.Length > 1 ? zs[0] : J.M.W.Z * M.Web1), new P3(xw + t, 0, zs[zs.Length - 1])); Tag(1, "tp", new P3(xw + t / 2, y + l / 2, 0)); Tag(1, "kf", new P3(xw + t, y + hy, 0));
        }

        void Lapped()
        {
            var s = _plain; Sec c = s.C; double zm = J.Fy, zs = J.S.P.Z - s.Half(Z), y0 = J.S.At(J.S.Reach(0), 0, 0).Y, gap = zs - zm, hm = J.Fx - (M.S == Shape.Q ? M.Cr : 1); int d = Dia; Rule(Math.Abs(gap) <= 1.5, Severity.Error, $"The members touch: gap {F(gap)} ≤ 1.5"); zs = zm; double hy = s.Half(Y);
            if (!P.B("blt")) { foreach (var i in Sg) Weld(s, "cross", "m", new P3(-hm, y0 + i * hy, zm), X, Z, Y * i, 2 * hm, Kf); WeldRule("Beam weld", Kf, c.Thin, Wall2, 2 * hm); Tag(2, "kf", new P3(0, y0 + hy, zm)); }
            else
            {
                double px = D("p2"), py = D("p1"), through = M.S == Shape.Q ? 2 * J.Fy : M.Tw; foreach (var x in Spread(P.I("cols", 2), px)) foreach (var y in Spread(Rows, py)) Bolt(s, "s0", new P3(x, y0 + y, zm + c.Tw), Z, X, c.Tw + through);
                double tmin = Math.Min(c.Tw, Wall2); if (P.I("cols", 2) > 1) Detailing.Pitch(L.Checks, "Bolt pitch p2", px, d, true, tmin, false); if (Rows > 1) Detailing.Pitch(L.Checks, "Bolt pitch p1", py, d, false, tmin, false); double ex = (P.I("cols", 2) - 1) * px / 2, ey = (Rows - 1) * py / 2; Least("Bolts on the web of the beam, room to its flange", hy - c.Tf - c.R - ey, Nut(d));
                if (M.S == Shape.Q) Least("Bolts on the flat side of the post, room", hm - ex, Nut(d)); else Least("Bolts on the web of the post, room to its flange", J.Fx - M.Tf - M.R - ex, Nut(d)); if (M.S == Shape.Q) Tight(M);
                if (ex > 0) Dim(0, "p2", new P3(-px / 2, 0, zm), new P3(px / 2, 0, zm)); if (ey > 0) Dim(2, "p1", new P3(0, y0 - py / 2, zm), new P3(0, y0 + py / 2, zm)); double eb = Math.Min(-J.S.T0, J.S.T1) - ex; if (eb < 200) Detailing.EdgeMin(L.Checks, "Bolt to the beam end", Math.Round(eb, 2), d);
            }
            Note("The beam is beside the axis of the post: its load bends the post");
        }
        double Wall2 => M.S == Shape.Q ? M.Wall : M.Tw;
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using Ook.Steel.Core;
using Ook.Steel.Core.Families;
using Ook.Steel.Core.Storage;
using Ook.Steel.Core.UI;

namespace Ook.Steel.ColumnBase
{
    /// <summary>What a base needs to know about its place, without Revit types.</summary>
    public class BaseData
    {
        public Sec C; public string Name = "";
        /// <summary>Lower end of the column now, mm above the top of the concrete.</summary>
        public double Now;
        /// <summary>Lean of the column, degrees from the plumb line. Up to LeanMax a base is made: the plate stays level, the anchors plumb, the column end is cut level.</summary>
        public double Lean; public const double LeanMax = 3;
        /// <summary>Below this a column counts as upright for every type (0.5°, as for vertical beams).</summary>
        public bool Leans => Lean > 0.51;
        /// <summary>Foundation or floor found under the column: x0, x1, y0, y1 of its top in the frame of the base and its depth; null: none found.</summary>
        public double[] Slab; public double SlabT;
        /// <summary>V6: distance from the axis to the edge of the slab, per side; NaN: not found.</summary>
        public double SlabEdge = double.NaN;
        /// <summary>Direction of +x in the model (degrees), and the names of the sides +x, +y, −x, −y for the user: the nearest sides of the ViewCube.</summary>
        public double Turn; public string[] Sides = { "Right", "Back", "Left", "Front" };
        /// <summary>V6: the side where a slab was found; else the first one.</summary>
        public string Side0;
        public bool Post => IsPost(C);
        /// <summary>Post: the larger side of the section up to 150 mm (Pavel 2026-12-29); only the first choice in the window.</summary>
        public static bool IsPost(Sec c) => c.D <= 150.5;
        /// <summary>Faces that can carry an angle, for the window: all four of a square tube, the flanges of an open section.</summary>
        public SidePlan Plan(bool keep = false)
        {
            double h = C.H / 2, w = C.B / 2, t = Math.Max(C.Tf, C.H / 20), a = C.Web0, b = Math.Max(C.Web1, C.Web0 + C.H / 25), k = C.Wall > 0 ? Math.Max(C.Wall, C.H / 20) : 0; bool q = C.S == Shape.Q;
            double[] Box(double x, double y) => new[] { -x, -y, x, -y, x, y, -x, y };
            return new SidePlan { Turn = Turn, HalfX = h, HalfY = w, Keep = keep, On = new[] { true, q, true, q }, Why = q ? "" : "An angle needs a flange: an open section offers two sides.",
                Outline = q ? new[] { Box(h, w), Box(h - k, w - k) } : new[] { C.S == Shape.U ? new[] { -h, a, h, a, h, w, h - t, w, h - t, b, -h + t, b, -h + t, w, -h, w }
                    : new[] { -h, -w, -h + t, -w, -h + t, a, h - t, a, h - t, -w, h, -w, h, w, h - t, w, h - t, b, -h + t, b, -h + t, w, -h, w } } };
        }
        public double YawOf(string side) => 90 * Plan().Face(side, out _);
        /// <summary>The four sides towards which the edge of a foundation can lie.</summary>
        public SidePlan EdgePlan()
        {
            var s = Plan(); s.On = new[] { true, true, true, true }; s.Why = ""; if (C.S != Shape.O) return s; double r = C.H / 2, n = Math.Max(0, r - Math.Max(C.Wall, C.H / 20)); s.HalfX = s.HalfY = r;
            double[] Ring(double q) => Enumerable.Range(0, 48).SelectMany(i => new[] { q * Math.Cos(i * Math.PI / 24), q * Math.Sin(i * Math.PI / 24) }).ToArray(); s.Outline = new[] { Ring(r), Ring(n) }; return s;
        }
        /// <summary>The side where the found foundation ends nearest to the column.</summary>
        public string EdgeSide() { if (Slab == null) return Sides[0]; var far = new[] { Slab[1] - C.H / 2, Slab[3] - (C.S == Shape.O ? C.H : C.B) / 2, -Slab[0] - C.H / 2, -Slab[2] - (C.S == Shape.O ? C.H : C.B) / 2 }; int k = 0; for (int i = 1; i < 4; i++) if (far[i] < far[k] - 1) k = i; return Sides[k]; }
        /// <summary>The same post seen so that the chosen side of a tube lies to the right: the dimension sketches show every size on that side.</summary>
        public BaseData Facing(string side)
        {
            int i = C.S == Shape.Q ? (int)Math.Round(YawOf(side) / 90) : 0; if (i == 0) return this;
            var c = new Sec { S = C.S, H = i % 2 == 1 ? C.B : C.H, B = i % 2 == 1 ? C.H : C.B, Wall = C.Wall, Cr = C.Cr, Pair = C.Pair }; var s = Enumerable.Range(0, 4).Select(k => Sides[(i + k) % 4]).ToArray();
            return new BaseData { C = c, Name = Name, Now = Now, Lean = Lean, SlabT = SlabT, SlabEdge = SlabEdge, Side0 = Side0, Turn = Turn + 90 * i, Sides = s };
        }
    }

    /// <summary>Rules for anchors in concrete. Depth, spacing and edge distance: SNiP 2.09.03-85 (table 4 of its manual on anchor bolts), to which DBN V.2.6-198
    /// 16.2.15 refers; EN 1992-4 leaves them to the product and the calculation, so they are warnings.</summary>
    public static class AnchorRules
    {
        public const string Src = " (SNiP 2.09.03)";
        public static double Depth(AnchorKind k, int d) => d * (k == AnchorKind.Hook ? 25 : k == AnchorKind.Plate ? 15 : k == AnchorKind.Wedge && d < 16 ? 8 : 10);
        static double SpacingD(AnchorKind k) => k == AnchorKind.Hook ? 6 : k == AnchorKind.Bonded ? 5 : 8;
        static double EdgeD(AnchorKind k) => k == AnchorKind.Hook ? 4 : k == AnchorKind.Plate ? 6 : k == AnchorKind.Bonded ? 5 : 8;
        /// <summary>Both may be 2d less where the anchor is 5d deeper.</summary>
        static double Less(AnchorKind k, int d, double hef) => hef >= Depth(k, d) + 5 * d - 1e-6 ? 2 : 0;
        public static double Spacing(AnchorKind k, int d, double hef) => d * (SpacingD(k) - Less(k, d, hef));
        public static double Edge(AnchorKind k, int d, double hef) => Math.Max(d <= 30 ? 100 : d <= 48 ? 150 : 200, d * (EdgeD(k) - Less(k, d, hef)));
    }

    /// <summary>Default sizes, fields and checks of all bases. No Revit types here.</summary>
    public static class BaseRules
    {
        public static readonly string[] Codes = { "B1", "B2", "B3", "B4", "B5", "B6", "B7", "V1", "V2", "V3", "V4", "V5", "V6" };
        public static bool Rigid(string code) => code == "B4" || code == "B5" || code == "B6" || code == "B7";
        public static bool PostOnly(string code) => code[0] == 'V';
        /// <summary>Bases for posts besides V1–V6.</summary>
        public static bool ForPost(string code) => PostOnly(code) || code == "B1" || code == "B3" || code == "B4" || code == "B5";
        static bool HasBase(string code) => code[0] == 'B' || code == "V5";
        static bool Angled(string code) => code == "V2" || code == "V3" || code == "V4" || code == "V6";
        /// <summary>One angle on a side that the user chooses: always V4 and V6, V3 with its tick.</summary>
        static bool OneSided(string code, ParamSet p) => code == "V4" || code == "V6" || code == "V3" && p.B("one");
        static bool Bolted(string code) => code == "V3" || code == "V5" || code == "V6";
        static readonly List<string> Thick = new[] { 6, 8, 10, 12, 15, 20, 25, 30, 35, 40, 45, 50, 60, 70, 80 }.Select(x => x.ToString()).ToList();

        /// <summary>Why a subtype does not suit this section; null: it does.</summary>
        public static string Refuse(string code, BaseData b)
        {
            // ribs, traverses and angles lie on the side of the column: at 3° a gap of 10 mm opens over 200 mm
            if (b.Leans && code != "V1" && !(code[0] == 'B' && code[1] <= '4')) return $"Inclined column ({U.F(Math.Round(b.Lean, 1))}°): ribs, traverses and angles would not lie flat on it. Use V1 or B1 to B4.";
            var c = b.C; bool i = c.S == Shape.I, u = c.S == Shape.U, q = c.S == Shape.Q, o = c.S == Shape.O;
            if (code == "B2" && !i) return "The anchors stand between the flanges: I and H sections only.";
            if (code == "B6" && !(i || q)) return "Traverses need two flat sides: I section or square tube.";
            if (code == "B7" && u) return "Anchor chairs suit I sections and tubes, not channels.";
            if (code == "B7" && (o ? c.H < 110 : (q ? Math.Min(c.H, c.B) - 2 * c.Cr : c.B) < 78)) return "The column is too narrow for anchor chairs: use B4 or B5.";
            if (code[0] == 'V' && code != "V1" && o) return "Round tube: use V1, B1 or B3.";
            if (c.Pair && Bolted(code) && code != "V3") return "Two channels or a lipped section: use V1 to V4 or B3.";
            if (code != "V3" && c.Thin < 3.95) return $"Wall {U.F(c.Thin)} mm is too thin to weld here (≥ 4 mm): use the bolted base V3.";
            if ((code == "V3" || code == "V6") && c.Open)
            {
                double d0 = Detailing.D0(12), nut = 10.6, free = i ? (c.B - c.Tw) / 2 : c.B - c.Tw;
                if (free < c.R + nut + 1.2 * d0) return $"The flange is too narrow for bolts M12 ({U.F(free)} < {U.F(Math.Round(c.R + nut + 1.2 * d0, 1))}): use a welded base.";
            }
            if (code == "B2")
            {
                double need = 2 * c.Tf + 2 * (30 + 6 + 3) + 120; if (c.H < need) return $"No room for four anchors M20 between the flanges: depth {U.F(c.H)} < {U.F(need)}. Use B1 or B3.";
            }
            if (code == "V5" && c.S == Shape.I && c.B / 2 - c.Tw / 2 < 40) return "No room for a plate and bolts beside the web: use V1 or V2.";
            if (code == "V5" && c.Open && c.H - 2 * (c.Tf + c.R) < 55) return "No room for a plate and bolts beside the web: use V1 or V2.";
            return null;
        }

        static double C5(double v) => U.Ceil5(v);
        static int Next(double d) => new[] { 12, 16, 20, 24, 27, 30, 36, 42, 48, 56, 64 }.First(x => x >= d || x == 64);
        static string Plate(double t) => Thick.First(x => int.Parse(x) >= t - 1e-6 || x == "80");

        /// <summary>Choices that other usual sizes depend on. Typed by hand, they give the sizes that belong to them (Usual), not only the least ones that pass the checks.</summary>
        static readonly string[] Drivers = { "anc", "akind", "nr", "nc", "n8", "bolt", "angle", "tp", "tr", "tv", "edge", "face" };
        /// <summary>Usual values of all fields for the choices in p (null: nothing was chosen differently).</summary>
        static Func<ParamSet, ParamSet> Usual(string code, BaseData b)
        {
            ParamSet plain = null, last = null; string key = null;
            return p =>
            {
                plain = plain ?? Defaults(code, b); var given = new ParamSet(); foreach (var k in Drivers) if (plain.ContainsKey(k) && p.ContainsKey(k) && p.S(k) != plain.S(k) && (k != "edge" && k != "face" || Builder.CanEdge(code, b.C.S)) && !(k == "face" && !p.B("edge")) && !(k == "n8" && code != "B4" && code != "B5")) given[k] = p.S(k);
                bool one = code == "V3" && p.B("one"); if (given.Count == 0 && !one) return null; string now = one + string.Join(";", given.Select(k => k.Key + "=" + k.Value)); if (now != key) { last = Defaults(code, b, one, given); key = now; } return last;
            };
        }

        /// <summary>Posts are fixed to concrete that is there already (Pavel 2027-01-01): bonded anchors under a base plate, expansion anchors in V1–V6; the other kinds stay a choice. Columns: cast in.</summary>
        static string UsualKind(string code, BaseData b) => Builder.Kinds[PostOnly(code) ? 3 : b.Post && ForPost(code) ? 2 : 0];
        public static ParamSet Defaults(string code, BaseData b, bool one = false, ParamSet given = null)
        {
            string Given(string k, string usual) => given != null && given.ContainsKey(k) ? given.S(k) : usual; bool Is(string k) => given != null && given.ContainsKey(k);
            one &= code == "V3"; var c = b.C; var p = new ParamSet(); bool rigid = Rigid(code), post = b.Post || PostOnly(code), welded = code != "V3" && code != "V6"; double h = c.D;
            int d = PostOnly(code) ? h <= 100 ? 12 : 16 : post ? (h <= 100 ? 16 : 20) : rigid ? h <= 200 ? 24 : h <= 300 ? 30 : h <= 400 ? 36 : 42 : h < 200 ? 20 : h < 400 ? 24 : 30;
            if (rigid && post) d = 20;
            if (code == "B2") while (d > 20 && c.H / 2 - c.Tf - 8 - AnchorSizes.All[d].Plate / 2 < 3 * d) d = Next(d - 5) < d ? Next(d - 5) : 20;
            p["anc"] = Given("anc", "M" + d); p["akind"] = Given("akind", UsualKind(code, b)); var first = new Builder(code, c, p); d = first.Dia; var kind = first.Kind;
            var a = AnchorSizes.All[d]; bool cast = !first.Drilled; double w = cast ? a.Plate / 2 : a.D2 / 2;
            double hole = AnchorSizes.Hole(d, !cast), edge = Math.Max(C5(1.5 * hole), C5(w + 3)), hef = Math.Max(cast ? 300 : 0, AnchorRules.Depth(kind, d)); p.Set("lock", rigid);
            if (HasBase(code) && code != "B7") edge = C5(1.5 * edge);   // Pavel 2027-01-01: the washers stood almost at the edge of the plate; B7 has them on its chairs
            double tp = code == "V1" || code == "V5" ? h <= 100 ? 12 : 15 : post ? (rigid ? 25 : 15) : code == "B4" ? h <= 200 ? 40 : h <= 300 ? 50 : 60 : rigid ? h <= 300 ? 25 : 30 : h < 300 ? 20 : 25;
            p["tp"] = Given("tp", U.F(tp)); tp = p.D("tp"); double tr = Math.Max(c.Tw, h <= 150 ? 10 : h <= 300 ? 12 : 15); p["tr"] = Given("tr", Plate(tr)); tr = p.D("tr");
            int kf = (int)Detailing.DefaultLeg(HasBase(code) || code == "V1" ? tp : 10, c.Thin), kr = (int)Detailing.DefaultLeg(tr, tp);
            p.Set("welds", welded); p.Set("kf", kf); p.Set("kfr", kr); p["weldAt"] = PostOnly(code) && code != "V5" ? "Site" : "Shop";
            double near = C5(w + kf + 5), six = C5((kind == AnchorKind.Wedge && !PostOnly(code) ? 8 : 6) * d) /* expansion anchors: 8d, else they would have to go 5d deeper */, apart = post ? six : Math.Max(six, 175) /* SCI P460: at least 175 along the sides */, H = c.H, B = c.S == Shape.O ? c.H : c.B, lap = Math.Max(20, C5(kf + 10));
            double nearRib = C5(tr / 2 + kr + w + 3);
            p.Set("ex", edge); p.Set("ey", edge); p.Set("ox", lap); p.Set("oy", lap); p.Set("shx", 0); p.Set("shy", 0);
            if (Builder.CanEdge(code, c.S)) { p["edge"] = Given("edge", "0"); p["face"] = Given("face", b.EdgeSide()); p.Set("ee", 0); p.Set("ce", lap); }
            void Cover() { double bl = Size(code, b, p, true), bw = Size(code, b, p, false); p.Set("ex", Math.Max(edge, edge + C5((H + 2 * lap - bl) / 2))); p.Set("ey", Math.Max(edge, edge + C5((B + 2 * lap - bw) / 2))); }
            switch (code)
            {
                case "B1":
                    if (c.S == Shape.I) { p.Set("ay", Math.Max(apart, C5(c.Tw + 2 * (kf + w + 3)))); p.Set("oy", Math.Max(lap, C5(p.D("ay") / 2 + edge - B / 2))); }
                    else { p.Set("ax", C5(H + 2 * near)); p.Set("oy", Math.Max(lap, C5(Math.Max(c.S == Shape.O ? 0 : edge, 62.5 /* 25 mm of grout are at most 0.2 of the plate */) - B / 2))); }
                    break;
                case "B2":
                    p.Set("ax", Math.Max(80, Math.Floor((H - 2 * c.Tf - 2 * (kf + w + 3)) / 10) * 10)); p.Set("ay", Math.Max(apart, C5(c.Tw + 2 * (kf + w + 3)))); p.Set("oy", Math.Max(lap, C5(p.D("ay") / 2 + edge - B / 2)));
                    break;
                case "B3":
                    if (c.S == Shape.O) { double s = Math.Max(apart, C5((H + 2 * near) / Math.Sqrt(2))); while (cast && Gap(c, s / 2, s / 2, w) < kf + 3) s += 5; p.Set("ax", s); p.Set("ay", s); }
                    else { p.Set("ax", Math.Max(six, C5(H + 2 * near))); p.Set("ay", Math.Max(apart, U.Ceil5(0.6 * B))); }
                    Cover(); break;
                case "B4": case "B5":
                    p["nr"] = Given("nr", H > 500 && B >= 280 ? "3" : "2"); if (p.I("nr") < 2 || p.I("nr") > 6) p.Set("nr", 2); if (c.S == Shape.O) p["nk"] = Builder.Numbers[H > 250 ? 1 : 0]; else p["n8"] = Given("n8", c.S == Shape.Q && H > 250 ? "1" : "0");
                    if (c.S == Shape.O)
                    {
                        p["psh"] = Builder.UsualShape(p); p.Set("ax", Ring(code, c, p));
                    }
                    else
                    {
                        p.Set("ax", C5(H + 2 * near)); double row = Math.Max(six, code == "B5" ? 2 * nearRib : 0);
                        if (c.S == Shape.Q) { p.Set("ay", C5(B + 2 * near)); p.Set("ap", row); if (code == "B5" && p.B("n8")) p.Set("ax", Math.Max(H + 2 * near, C5(row + 2 * a.End + 10))); if (code == "B4" && p.B("n8") && !Is("n8") && p.D("ax") / 2 < six) p.Set("n8", false); }
                        else p.Set("ay", Math.Max((p.I("nr") - 1) * Math.Max(row, p.I("nr") == 2 ? apart : 0), C5(0.6 * B)));
                    }
                    // the ribs reach to the plate edge: thick enough for their width (14·t)
                    if (code == "B5") { double wide = (c.S == Shape.O ? Size(code, b, p, true) : Math.Max(Size(code, b, p, true), H + 2 * (near + edge))) / 2 - H / 2 - 10; if (wide > 14 * tr && !Is("tr")) { p["tr"] = Plate(wide / 14); if (c.S == Shape.O) p.Set("ax", Ring(code, c, p)); } }
                    p.Set("hr", Math.Max(120, U.Ceil5(h * 0.6) > 300 ? 300 : Math.Ceiling(h * 0.6 / 10) * 10)); Cover(); break;
                case "B6":
                    p["tv"] = Given("tv", Plate(Math.Max(10, h <= 300 ? 12 : 16))); p.Set("hv", Math.Max(200, Math.Min(400, Math.Ceiling(h * 0.8 / 10) * 10))); p.Set("hr", Math.Max(120, Math.Round(p.D("hv") * 0.6 / 10) * 10));
                    kr = (int)Math.Min(Detailing.DefaultLeg(p.D("tv"), tp), Math.Max(5, Math.Floor(1.2 * (c.Open ? c.TfTip : c.Wall)))); p.Set("kfr", kr); p.Set("rx", C5(tr / 2 + kr + w + 3)); p.Set("ax", C5(H + 2 * near)); p.Set("ay", Math.Ceiling(B + 2 * p.D("tv") + 2 * C5(kr + w + 5))); Cover(); break;
                case "B7":
                    p["tch"] = Plate(Math.Max(20, 0.8 * d)); p.Set("hr", Math.Max(150, Math.Min(300, 8 * d))); p.Set("rx", C5(Math.Max(w - 5, d / 2.0 + 15))); p.Set("ax", H + 2 * C5(w + Math.Max(kf, kr) + 8));
                    bool two = c.S == Shape.I && (Is("nc") ? given.I("nc") > 1 : six / 2 + p.D("rx") + tr + kr <= B / 2); p.Set("nc", two ? 2 : 1); p.Set("ay", six); p.Set("ey", 0);
                    double chair = (two ? six : 0) + 2 * (p.D("rx") + tr + 15), need = Math.Max(chair + 2 * (kr + 5), B + 2 * lap);
                    p.Set("ey", c.S == Shape.I ? C5((need - (two ? six : 0)) / 2) : edge); p.Set("ex", Math.Max(edge, C5(w + 15))); break;
                case "V1": p["on"] = "Embedded plate"; p.Set("ox", 30); p.Set("oy", 30); break;
                case "V5":
                    p["tu"] = Plate(Math.Max(8, Math.Min(12, c.S == Shape.Q ? 8 : 10)));
                    break;
            }
            if (Bolted(code)) p["bolt"] = Given("bolt", h <= 120 || c.Open && c.B < 90 ? "M12" : "M16");
            if (Angled(code) || code == "V5")
            {
                int bd = new Builder(code, c, p).BoltDia; double d0 = Detailing.D0(bd), e1 = C5(1.5 * d0), nut = Nut(bd), gap = code == "V5" ? 0 : 10; p.Set("gap", gap); p.Set("nb", c.S == Shape.Q && Wide(code, c) >= 160 ? 2 : c.S == Shape.I ? 2 : 1); p.Set("rows", 1); p.Set("pz", C5(3 * d0));
                if (c.S == Shape.I) p.Set("pb", c.Tw + 2 * (c.R + nut + 1) > 1.0 * Math.Min(c.B, 60) ? C5(c.Tw + 2 * (c.R + nut + 1)) : Math.Min(C5(0.55 * c.B), C5(c.B - 3 * d0))); else p.Set("pb", C5(3 * d0));
                if (c.S == Shape.I) p.Set("pb", Math.Max(p.D("pb"), C5(c.Tw + 2 * (c.R + nut + 1))));
                p.Set("gb", c.S == Shape.U ? Math.Max(Math.Ceiling(c.R + nut + 1), Math.Min(C5((c.B - c.Tw) * 0.5), Math.Floor(c.B - c.Tw - 1.5 * d0))) : 0);
                if (Angled(code))
                {
                    string ang = code == "V6" ? c.S == Shape.U ? "L200x150x12" : "L200x100x10" : d <= 12 ? "L80x8" : "L100x10"; ang = Given("angle", ang); var s = AngleDims.Parse(ang); p["angle"] = s.Name;
                    p.Set("la", Math.Max(c.Open && code == "V3" || code == "V6" ? Math.Max(80, B) : 60, Math.Ceiling(B / 10) * 10)); p.Set("na", 1); p.Set("ay", 8 * d);
                    p.Set("ga", C5(Math.Max(s.T + s.R + w + 1, 0.55 * s.B))); p.Set("zb", Math.Max(C5(gap + 1.5 * d0), Math.Ceiling(s.T + s.R + nut + 1)));
                    if (code == "V6")
                    {
                        double ge = GapNow(b, b.Side0) ?? 25, conc = AnchorRules.Edge(kind, d, hef); p.Set("ge", ge); p.Set("ga", C5(ge + conc)); p.Set("rows", c.S == Shape.U ? 2 : 1); p.Set("zb", C5(Math.Max(s.T + s.R + nut + 1, 45)));
                        if (c.S == Shape.Q) { s = AngleDims.Parse(Given("angle", "L100x10")); p["angle"] = s.Name; p.Set("ea", Math.Max(40, edge)); p.Set("gt", 55); p.Set("la", C5(c.D - 5 + ge + conc + p.D("ea"))); p.Set("zb", 50); p.Set("pb", C5(3 * d0)); p.Set("nb", 1); }
                    }
                    // one angle alone: two anchors, so that the post cannot turn about a single one
                    if (code == "V3") p.Set("one", one);
                    if (code == "V4" || one || code == "V6" && c.S != Shape.Q) { p.Set("na", 2); p.Set("la", Math.Max(p.D("la"), C5(p.D("ay") + 2 * edge))); }
                }
                else
                {
                    bool q = c.S == Shape.Q; p.Set("rows", 2); p.Set("nb", !q ? 1 : c.H >= 160 ? 2 : 1); kr = (int)Detailing.DefaultLeg(p.D("tu"), tp); double zb = Math.Max(gap + e1, C5(kr + nut + 1)); p.Set("zb", zb); p.Set("hu", zb + e1 + p.D("pz"));
                    p.Set("wu", q ? c.H - 2 * Math.Ceiling(c.Cr) : Math.Floor((c.H - 2 * (c.Tf + c.R) - 6) / 5) * 5); p.Set("wu", Math.Max(p.D("wu"), Math.Min(2 * e1, c.H)));
                    double tu = p.D("tu"); kr = (int)Detailing.DefaultLeg(tu, tp); p.Set("kfr", kr); p.Set("ax", Math.Max(8 * d, H + 2 * C5(w + 8))); p.Set("ay", Math.Max(8 * d, C5(0.6 * B))); p.Set("oy", C5(tu + kr + 10)); if (!q) Cover();
                    if (q && B / 2 + p.D("oy") < edge) p.Set("oy", C5(edge - B / 2));
                    p.Set("kf", kr);
                }
            }
            bool atEdge = Builder.CanEdge(code, c.S) && p.B("edge"); if (atEdge) EdgeSizes(code, b, p, near, edge, lap, C5(Math.Max(apart, AnchorRules.Spacing(kind, d, hef))), AnchorRules.Edge(kind, d, hef));
            // plates in whole 5 mm
            if (HasBase(code) || code == "V1")
            {
                var (mx, my) = Builder.Modes(code, c.S); bool circle = new Builder(code, c, p).Circle; double pl = Size(code, b, p, true), pw = Size(code, b, p, false);
                string kl = mx == 'A' ? "ex" : "ox", kw5 = my == 'A' ? "ey" : "oy"; bool ex1 = atEdge && Of(code, b, p).EdgeX, ey1 = atEdge && !ex1; p.Set(kl, Math.Round(p.D(kl) + (C5(pl - 0.01) - pl) / (ex1 ? 1 : 2), circle ? 2 : 3));   // a circle: as the window shows it, the length is rounded after it
                if (!circle) p.Set(kw5, Math.Round(p.D(kw5) + (C5(pw - 0.01) - pw) / (ey1 ? 1 : 2), 3));
            }
            var ly = Of(code, b, With(p, "hef", hef)).Make(); double near2 = Spacing(ly); if (near2 < AnchorRules.Spacing(kind, d, hef) - 1e-6) hef = Math.Max(hef, AnchorRules.Depth(kind, d) + 5 * d);
            p.Set("hef", hef);
            // grout and options
            bool g = HasBase(code); p.Set("grout", g); p.Set("lev", g && cast); p.Set("gth", GroutFor(d, g && cast)); if (g && !cast) p.Set("gth", Math.Max(25, Math.Min(40, Math.Floor(0.04 * Math.Min(Size(code, b, p, true), Size(code, b, p, false))) * 5))); p.Set("key", false); p.Set("cage", false); p["cgl"] = d <= 24 ? "L50x5" : d <= 36 ? "L70x7" : "L100x10"; p.Set("cg2", false);
            p.Set("keyh", p.D("gth") + 100); p["keyt"] = "12"; if (g) { double kw = KeyWidth(code, c, p); p.Set("keyw", kw); if (kw < 48) p["keyt"] = "10"; } if (Angled(code)) p["face"] = b.Side0 ?? b.Sides[0];
            Evaluate(code, b, p); return p;
        }
        /// <summary>Base at the edge of a foundation: two anchors level with the column and two behind it. They stand between the flanges of an open section whose flange looks at the edge, where they fit there, else beside the column.
        /// A rigid base takes them as far apart as the column and the plate allow.</summary>
        static void EdgeSizes(string code, BaseData b, ParamSet p, double near, double edge, double lap, double apart, double conc)
        {
            var c = b.C; var x = Of(code, b, p); double w = x.Washer, kf = x.Kf, H = c.H, B = c.S == Shape.O ? c.H : c.B, along = (x.EdgeX ? H : B) / 2, side = (x.EdgeX ? B : H) / 2, ee = 0, a, l; bool rigid = code == "B4";
            // not nearer to the edge of the concrete than the anchor needs: that edge as found, else taken at the end of the plate
            double end = along + lap; if (b.Slab != null) { double s = x.EdgeX ? x.EdgeS > 0 ? b.Slab[1] : -b.Slab[0] : x.EdgeS > 0 ? b.Slab[3] : -b.Slab[2]; if (s > end) end = s; } double reach = Math.Max(0, Math.Floor((end - conc) / 5) * 5); if (reach < 20) reach = 0;
            bool Free(double e, double lat) => Sides2.All(i => (x.Drilled ? c.Clear(e, i * lat / 2) - w : Gap(c, e, i * lat / 2, w)) >= kf + 3);
            l = Math.Max(apart, C5(c.Tw + 2 * (kf + w + 3)));
            if (c.Open && x.EdgeX && l / 2 + w <= side + 40 && Free(0, l))   // between the flanges, clear of the web
            {
                double most = 0; while (most + 5 <= Math.Min(along, reach) && Free(most + 5, l)) most += 5; ee = rigid ? most : Math.Min(most, Math.Max(0, C5(apart - along - near))); a = ee + C5(along + near);
            }
            else
            {
                l = C5(2 * (side + near)); if (rigid) { ee = Math.Min(reach, Math.Max(0, Math.Floor((along + lap - edge) / 5) * 5)); a = Math.Max(apart, C5(ee + along)); } else a = Math.Max(apart, C5(1.2 * along));
            }
            p.Set("ee", ee); p.Set("ce", lap); p.Set(x.EdgeX ? "ax" : "ay", a); p.Set(x.EdgeX ? "ay" : "ax", l); p.Set(x.EdgeX ? "ex" : "ey", Math.Max(edge, C5(along + lap - a + ee))); p.Set(x.EdgeX ? "ey" : "ex", Math.Max(edge, C5(side + lap - l / 2)));
        }
        static readonly double[] Sides2 = { -1, 1 };
        /// <summary>Usual distance from an anchor to the plate edge.</summary>
        static double UsualEdge(Builder x) => C5(1.5 * Math.Max(C5(1.5 * x.Hole), C5(x.Washer + 3)));
        /// <summary>Usual circle of the anchors round a tube (B4, B5) for the anchors and ribs that are chosen: clear of the column and the ribs, anchors 6d apart (six: the full distance for the usual depth, 8d), their lower plates
        /// clear of each other. Six and eight need a larger circle than four.</summary>
        static double Ring(string code, Sec c, ParamSet p)
        {
            var x = new Builder(code, c, p); double w = x.Washer, step = Math.PI / x.Count, res = Math.Max(c.H + 2 * C5(w + x.Kf + 5), C5(x.Count == 6 ? Math.Max(6.0 * x.Dia, AnchorRules.Spacing(x.Kind, x.Dia, AnchorRules.Depth(x.Kind, x.Dia))) : 6 * x.Dia) / Math.Sin(step)), end = x.An.End;
            if (code == "B5") res = Math.Max(res, 2 * (p.D("tr") / 2 + x.Kr + w + 3) / Math.Sin(step));
            if (x.Kind == AnchorKind.Plate) res = Math.Max(res, x.Count > 4 ? 2 * ((end / 2 + 2.6 / Math.Cos(step)) / Math.Tan(step) + end / 2) : (end + 5) * Math.Sqrt(2));
            res = C5(res); if (!x.Drilled) while (Gap(c, res / 2 * Math.Cos(step), res / 2 * Math.Sin(step), w) < x.Kf + 3) res += 5;
            return res;
        }
        /// <summary>From a round tube to a square washer (half side w) beside it: with the anchor on a diagonal its corner comes closest.</summary>
        static double Gap(Sec c, double x, double y, double w) => c.S != Shape.O ? c.Rects().Min(r => Sec.Dist(new[] { r[0] - w, r[1] + w, r[2] - w, r[3] + w }, x, y)) : Math.Sqrt(Math.Pow(Math.Max(Math.Abs(x) - w, 0), 2) + Math.Pow(Math.Max(Math.Abs(y) - w, 0), 2)) - c.H / 2;
        /// <summary>Usual rib of B5 at a tube: by the wall, and thick enough for its width up to the plate edge (14·t).</summary>
        static string RingRib(Builder x, Sec c, ParamSet p) => Plate(Math.Max(Math.Max(c.Tw, c.D <= 150 ? 10 : c.D <= 300 ? 12 : 15), ((p.D("ax") * x.CircleK + 2 * p.D("ex")) / 2 - c.H / 2 - 10) / 14));
        /// <summary>Usual depth of the anchors on a circle: as elsewhere, more where they stand closer than 8d.</summary>
        static double RingDepth(string code, Sec c, ParamSet p)
        {
            var x = new Builder(code, c, p); double res = AnchorRules.Depth(x.Kind, x.Dia); if (x.Drilled) return res;
            return Math.Max(Math.Max(300, res), p.D("ax") * Math.Sin(Math.PI / x.Count) < 8 * x.Dia - 1e-6 ? 20 * x.Dia : 0);
        }
        /// <summary>Usual e1 on a circle: the plate covers the column and its diameter is a whole 5 mm.</summary>
        static double RingEdge(string code, Sec c, ParamSet p)
        {
            var x = new Builder(code, c, p); double ring = p.D("ax") * x.CircleK, lap = Math.Max(20, C5(x.Kf + 10)), size = Math.Max(ring + 2 * UsualEdge(x), c.H + 2 * lap); return Math.Round((C5(size - 0.01) - ring) / 2, 2);
        }
        /// <summary>V6: gap between the face of the post and the edge of the slab in the model; null: no slab found.</summary>
        static double? GapNow(BaseData b, string side) => double.IsNaN(b.SlabEdge) || side == null ? (double?)null : Math.Round(b.SlabEdge - (Math.Abs(b.YawOf(side) % 180) < 1 ? b.C.H : b.C.B) / 2, 1);
        /// <summary>Width of the shear key: 0.4 of the column depth, 80 to 160, less where the anchors stand close (B2, H sections in B1).</summary>
        static double KeyWidth(string code, Sec c, ParamSet p)
        {
            double w = Math.Max(80, Math.Min(160, Math.Round(c.D * 0.4 / 10) * 10)); var x = new Builder(code, c, p); var at = x.Make().At; if (at.Count == 0) return w;
            double room = 2 * (at.Min(k => Math.Max(Math.Abs(k.x), Math.Abs(k.y))) - KeyClear(x)); return Math.Max(40, Math.Min(w, Math.Floor(room) < 50 ? Math.Floor(room) : Math.Floor(room / 5) * 5));
        }
        /// <summary>Least distance from the axis of an anchor to the shear key: its nut or hole, the weld of the key and 5 mm.</summary>
        static double KeyClear(Builder x) => (x.LevelNut ? x.An.D2 / 2 : x.Hole / 2) + 5 + x.Kr;
        static double Wide(string code, Sec c) => code == "V3" ? c.B : c.H;
        static ParamSet With(ParamSet p, string k, double v) { var q = new ParamSet(p); q.Set(k, v); return q; }
        static double Size(string code, BaseData b, ParamSet p, bool length) { var x = Of(code, b, p); return length ? x.PlateL : x.PlateW; }
        static double Nut(int d) => AnchorSizes.All[d].E / 2;
        /// <summary>40 mm, more where a levelling nut and its washer stand under the plate (20 mm below them).</summary>
        public static double GroutFor(int d, bool level) { var a = AnchorSizes.All[d]; return level ? Math.Max(40, C5(a.M + a.H + 20)) : 40; }
        static double Spacing(Layout l) { double m = 1e9; for (int i = 0; i < l.At.Count; i++) for (int j = 0; j < i; j++) m = Math.Min(m, Math.Sqrt(Math.Pow(l.At[i].x - l.At[j].x, 2) + Math.Pow(l.At[i].y - l.At[j].y, 2))); return m; }

        // ---------------- fields ----------------
        public static List<FieldDef> Fields(string code, BaseData b)
        {
            var c = b.C; var L = new List<FieldDef>(); var (mx, my) = Builder.Modes(code, c.S); bool plate = HasBase(code), circle = c.S == Shape.O && (code == "B4" || code == "B5" || code == "B7"), i = c.S == Shape.I, q = c.S == Shape.Q;
            FieldDef F(string g, string k, string label, string sym = "", params string[] needs) { var f = new FieldDef(g, k, label) { Sym = sym, Needs = needs.Length > 0 ? needs : null }; L.Add(f); return f; }
            FieldDef Pick(string g, string k, string label, List<string> o, string sym = "", params string[] needs) { var f = new FieldDef(g, k, label, FieldKind.Choice) { Options = o, Sym = sym, Needs = needs.Length > 0 ? needs : null }; L.Add(f); return f; }
            void Tick(string g, string k, string label, params string[] needs) => L.Add(new FieldDef(g, k, label, FieldKind.Bool) { Needs = needs.Length > 0 ? needs : null });
            void Info(string g, string k, string label, params string[] needs) => L.Add(new FieldDef(g, k, label, FieldKind.Info) { Needs = needs.Length > 0 ? needs : null });
            void Count(string g, string k, string label) => L.Add(new FieldDef(g, k, label, FieldKind.Number, ""));
            Info("Members", "info_members", "Column");
            if (code == "V1") Pick("Base plate", "on", "Post stands on", new List<string> { "Embedded plate", "Steel below" });
            if (plate || code == "V1")
            {
                bool any = code != "V1"; Pick("Base plate", "tp", "Plate thickness", Thick, "tp");
                L.Add(FieldDef.Size("Base plate", "bl", "Plate length", "L", null, mx == 'A' ? new[] { "ex", "ax" } : new[] { "ox" }));
                if (c.S == Shape.O && (code == "B4" || code == "B5")) { var sh = Pick("Base plate", "psh", "Plate shape", Builder.Shapes.ToList()); sh.Follow = Builder.UsualShape; sh.Redraw = true; }
                if (!circle) L.Add(FieldDef.Size("Base plate", "bw", "Plate width", "W", null, my == 'C' ? new[] { "oy" } : code == "B7" ? new[] { "ey" } : new[] { "ey", "ay" }));
                if (mx == 'A') { F("Base plate", "ex", "Anchor to the plate end", "e1"); if (circle && code != "B7") L[L.Count - 1].Follow = p => U.F(RingEdge(code, c, p)); } else F("Base plate", "ox", "Plate beyond the column, along", "c1");
                if (!circle) { if (my == 'A') F("Base plate", "ey", "Anchor to the plate side", "e2"); else F("Base plate", "oy", "Plate beyond the column, across", "c2"); }
                if (any) { F("Base plate", "shx", "Plate shifted along the column depth"); F("Base plate", "shy", "Plate shifted across"); }
                if (Builder.CanEdge(code, c.S))
                {
                    foreach (var f in L.Where(f => f.Key == "shx" || f.Key == "shy")) f.Needs = new[] { "!edge" };
                    Tick("Base plate", "edge", "At the edge of the foundation"); L[L.Count - 1].Redraw = true; var side = Pick("Base plate", "face", "Side with the edge", b.EdgePlan().Names, "", "edge"); side.Side = b.EdgePlan(); side.Redraw = true;
                    F("Base plate", "ce", "Plate beyond the column at the edge", "c", "edge"); F("Base plate", "ee", "First anchors from the column axis towards the edge", "a", "edge");
                }
            }
            if (code != "V1")
            {
                var sizes = (PostOnly(code) ? new[] { 10, 12, 16, 20 } : b.Post ? new[] { 12, 16, 20, 24, 27, 30 } : new[] { 16, 20, 24, 27, 30, 36, 42, 48, 56, 64 }).Select(x => "M" + x).ToList();
                Pick("Anchors", "anc", "Anchor size", sizes, "d"); Pick("Anchors", "akind", "Anchor type", (PostOnly(code) ? new[] { 3, 2, 0, 1 } : !b.Post ? new[] { 0, 1, 2 } : ForPost(code) ? new[] { 2, 3, 0, 1 } : new[] { 0, 1, 2, 3 }).Select(i => Builder.Kinds[i]).ToList());
                if (code == "B4" || code == "B5") { if (c.Open) { Count("Anchors", "nr", "Anchor rows across"); if (code == "B4") L[L.Count - 1].Needs = new[] { "!edge" }; } else if (c.S == Shape.O) Pick("Anchors", "nk", "Number of anchors", Builder.Numbers.ToList()).Redraw = true; else { Tick("Anchors", "n8", "8 anchors instead of 4"); L[L.Count - 1].Redraw = true; if (code == "B4") L[L.Count - 1].Needs = new[] { "!edge" }; } }
                if (code == "B7" && i) Count("Anchors", "nc", "Anchors in one chair");
                if (Angled(code)) { Count("Anchors", "na", "Anchors in one angle"); F("Anchors", "ay", "Anchor spacing", "s2"); if (code != "V6" || !q) F("Anchors", "ga", "Anchor to the post", "a1"); else F("Anchors", "gt", "Anchor line from the post side", "a1"); if (code == "V6" && q) F("Anchors", "ea", "Anchor to the end of the angle", "e1"); }
                else
                {
                    if (mx == 'A') { F("Anchors", "ax", circle ? code == "B7" ? "Anchor spacing along" : "Circle of the anchors" : "Anchor spacing along", "s1"); if (circle && code != "B7") L[L.Count - 1].Follow = p => U.F(Ring(code, c, p)); } else if (code == "B2") F("Anchors", "ax", "Anchor spacing along", "s1");
                    if (!circle && (my == 'A' && !(q && code == "B7") || i && (code == "B1" || code == "B2"))) F("Anchors", "ay", code == "B7" ? "Anchor spacing in a chair" : "Anchor spacing across", "s2").Needs = code == "B5" && q ? new[] { "!n8" } : null;
                    if (code == "B5" && q) F("Anchors", "ap", "Spacing of a pair of anchors", "s3", "n8");
                }
                F("Anchors", "hef", "Anchor depth in concrete", "h"); if (circle && code != "B7") L[L.Count - 1].Follow = p => U.F(RingDepth(code, c, p)); Tick("Anchors", "lock", "Second nut (lock nut)"); if (plate) Tick("Anchors", "lev", "Levelling nut under the plate", "grout"); Info("Anchors", "info_anc", "Anchor length");
            }
            if (Angled(code))
            {
                var o = (code == "V6" && !q ? AngleFamily.Unequal.Where(x => x.A >= 135) : AngleFamily.Equal.Where(x => x.A >= 60 && x.A <= 150)).Select(x => x.Name).ToList();
                if (code == "V3") { Tick("Angles", "one", "Angle on one side only"); L[L.Count - 1].Redraw = true; }
                if (code != "V2") { var side = Pick("Angles", "face", code == "V6" ? "Side with the slab" : "Side with the angle", b.Plan().Names); side.Side = b.Plan(code != "V6"); side.Redraw = true; if (code == "V3") side.Needs = new[] { "one" }; }
                Pick("Angles", "angle", "Angle size", o, "L"); F("Angles", "la", "Angle length", "l"); if (code != "V6") F("Angles", "gap", "Gap under the post", "g"); else F("Angles", "ge", "Gap between post and slab", "g");
            }
            if (code == "V5") { Pick("Upright plates", "tu", "Upright plate thickness", Thick, "tu"); F("Upright plates", "wu", "Upright plate width", "b"); F("Upright plates", "hu", "Upright plate length", "hu"); F("Upright plates", "gap", "Gap under the post", "g"); }
            if (Bolted(code))
            {
                Pick("Bolts", "bolt", "Bolt size", new List<string> { "M10", "M12", "M16", "M20" }, "d1"); F("Bolts", "zb", code == "V5" ? "First bolt above the plate" : "First bolt above the floor", "z1");
                if (code == "V5" || code == "V6" && c.Open) { Count("Bolts", "rows", "Bolt rows"); F("Bolts", "pz", "Bolt pitch, upright", "p1"); }
                if (q && code != "V6" || code == "V5" || q) Count("Bolts", "nb", "Bolts in a row"); if (i || q || code == "V5") F("Bolts", "pb", "Bolt pitch, across", "p2"); if (c.S == Shape.U && code != "V5") F("Bolts", "gb", "Bolts to the web", "e3"); Info("Bolts", "info_boltL", "Bolt length");
            }
            if (code == "B5") { Pick("Ribs", "tr", "Rib thickness", Thick, "tr"); if (circle) L[L.Count - 1].Follow = p => RingRib(new Builder(code, c, p), c, p); F("Ribs", "hr", "Rib length (upright)", "hr"); }
            if (code == "B6") { Pick("Traverses", "tv", "Traverse thickness", Thick, "tv"); F("Traverses", "hv", "Traverse width (upright)", "hv"); Pick("Traverses", "tr", "Rib thickness", Thick, "tr"); F("Traverses", "hr", "Rib length (upright)", "hr"); F("Traverses", "rx", "Anchor to the rib", "r"); }
            if (code == "B7") { Pick("Chairs", "tch", "Chair plate thickness", Thick, "tch"); Pick("Chairs", "tr", "Rib thickness", Thick, "tr"); F("Chairs", "hr", "Rib length (upright)", "hr"); F("Chairs", "rx", "Anchor to the rib", "r"); }
            if (plate) { Tick("Grout", "grout", "Grout under the plate"); F("Grout", "gth", "Grout thickness", "g1", "grout"); }
            Info("Concrete", "info_conc", "Foundation"); if (code != "V6") Info("Concrete", "info_col", "Column length");
            if (code != "V3" && code != "V6" && code != "V5")
            {
                Tick("Welds", "welds", "Build welds"); F("Welds", "kf", "Weld leg, column", "kf1"); if (code == "B5" || code == "B6" || code == "B7") L.Add(new FieldDef("Welds", "kfr", code == "B6" ? "Weld leg, traverses and ribs" : "Weld leg, ribs") { Sym = "kf2" });
                if (PostOnly(code)) Pick("Welds", "weldAt", "Weld type", new List<string> { "Shop", "Site" }, "", "welds");
            }
            else { Tick("Welds", "welds", "Build welds"); if (code == "V5") F("Welds", "kfr", "Weld leg, upright plates", "kf2"); else L.RemoveAll(f => f.Key == "welds"); }
            if (code[0] == 'B') { Tick("Shear key", "key", "Shear key under the plate"); F("Shear key", "keyw", "Shear key width", "", "key"); L[L.Count - 1].Follow = p => p.B("key") ? U.F(KeyWidth(code, b.C, p)) : null; if (Builder.CanEdge(code, c.S)) L.First(f => f.Key == "key").Needs = new[] { "!edge" }; foreach (var f in L.Where(f => f.Group == "Shear key" && f.Key != "key")) f.Needs = new[] { "key", "!edge" }; F("Shear key", "keyh", "Shear key length below the plate", "", "key"); Pick("Shear key", "keyt", "Shear key thickness", Thick, "", "key"); }
            if (code != "V1" && plate && code != "V5") { Tick("Anchor cage", "cage", "Anchor cage of angles"); Tick("Anchor cage", "cg2", "Two tiers", "cage"); Pick("Anchor cage", "cgl", "Cage angle", AngleFamily.Equal.Where(x => x.A >= 40 && x.A <= 120).Select(x => x.Name).ToList(), "", "cage"); }
            // what is not typed keeps to what was chosen: a larger anchor gets its own spacing, edges, depth and grout (Pavel 2027-01-01)
            var usual = Usual(code, b); foreach (var f in L.Where(f => (f.Kind == FieldKind.Number || f.Kind == FieldKind.Choice) && f.Inner == null && f.Follow == null && f.Key != "anc" && f.Key != "akind" && f.Key != "face")) { string k = f.Key; f.Follow = p => usual(p) is ParamSet u && u.ContainsKey(k) ? u.S(k) : null; }
            return L;
        }

        // ---------------- checks ----------------
        public static Builder Of(string code, BaseData b, ParamSet p) => new Builder(code, b.C, p, OneSided(code, p) ? b.YawOf(p.S("face")) : Builder.CanEdge(code, b.C.S) && p.B("edge") ? 90 * b.EdgePlan().Face(p.S("face"), out _) : 0);

        public static List<Check> Evaluate(string code, BaseData b, ParamSet p)
        {
            if (b.C.S == Shape.O && (code == "B4" || code == "B5") && p.S("nk") == "") p["nk"] = Builder.Numbers[p.B("n8") ? 2 : 0];   // a base from before the choice of 4, 6 or 8
            var L = new List<Check>(); var c = b.C; var x = Of(code, b, p); var l = x.Make(); bool welds = p.B("welds"), plate = HasBase(code), q = c.S == Shape.Q; int d = x.Dia; var a = x.An; double tp = p.D("tp"), hole = x.Hole, w = x.Washer, hef = p.D("hef"), kf = welds ? x.Kf : 0, kr = welds ? x.Kr : 0;
            Check Rule(bool ok, Severity s, string t) { var k = Check.Rule(ok, s, t); L.Add(k); return k; }
            p["info_members"] = b.Name; if (plate || code == "V1") { p.Set("bl", Math.Round(x.PlateL, 2)); p.Set("bw", Math.Round(x.PlateW, 2)); }
            if (l.Anchors.Count > 0) { var k = l.Anchors[0]; p["info_anc"] = $"{l.Anchors.Count} × M{d}, L = {U.F(Math.Round(k.Above + k.Below))}"; }
            p["info_conc"] = code == "V6" && b.SlabT > 0 ? "t = " + U.F(Math.Round(b.SlabT)) : b.Slab == null ? "Not found in the model" : $"{U.F(Math.Round(b.Slab[1] - b.Slab[0]))} × {U.F(Math.Round(b.Slab[3] - b.Slab[2]))} × {U.F(Math.Round(b.SlabT))}";
            double cut = l.Bottom.HasValue ? l.Bottom.Value - b.Now : 0; p["info_col"] = (cut < 0 ? "+" : cut > 0.05 ? "-" : "") + U.F(Math.Round(Math.Abs(cut), 1)) + " mm";
            if (cut < -5) Rule(-cut <= Pairs.ReachMm, Severity.Error, $"Column lengthened by {U.F(Math.Round(-cut))} ≤ {U.F(Pairs.ReachMm)}");
            if (cut > 1000) Rule(false, Severity.Error, $"Column shortened by {U.F(Math.Round(cut))} ≤ 1000");
            var bp = l.Base;
            if (b.Leans) L.Add(new Check(Severity.Info, $"Inclined column ({U.F(Math.Round(b.Lean, 1))}°): it presses sideways on the base with {U.F(Math.Round(Math.Tan(b.Lean * Math.PI / 180) * 100, 1))} % of its load. Check friction under the plate, or use the shear key"));
            // ---- the plate and the column ----
            if (bp != null && (code[0] == 'B' || code == "V1"))
            {
                double over = l.Round ? x.PlateL / 2 - Math.Sqrt(Math.Pow(p.D("shx"), 2) + Math.Pow(p.D("shy"), 2)) - c.H / 2
                    : c.S == Shape.O && l.Octagon ? Math.Min(x.PlateL / 2 - Math.Max(Math.Abs(p.D("shx")), Math.Abs(p.D("shy"))), 1e9) - c.H / 2
                    : new[] { bp.O.X + bp.L - c.H / 2, -c.H / 2 - bp.O.X, bp.O.Y + bp.W - (c.S == Shape.O ? c.H : c.B) / 2, -(c.S == Shape.O ? c.H : c.B) / 2 - bp.O.Y }.Min();
                Rule(over >= kf + 3 - 1e-6, Severity.Error, $"Plate beyond the column {U.F(over)} ≥ weld leg + 3 = {U.F(kf + 3)}");
                if (welds) Detailing.FilletWeld(L, "Column weld", x.Kf, Math.Min(c.Thin, tp), WeldLength(l, "column", c));
            }
            if (code[0] == 'B')
            {
                double least = Rigid(code) ? b.Post ? 20 : 25 : b.Post ? 10 : 15; Rule(tp >= least - 1e-6, Severity.Warning, $"Base plate t = {U.F(tp)} ≥ {U.F(least)} (SCI P460)");
                if (code == "B4") { double arm = l.At.Select(k => c.Clear(k.x, k.y)).Where(v => v > 0).DefaultIfEmpty(0).Min(); Rule(tp >= d - 1e-6, Severity.Warning, $"Base plate without ribs t = {U.F(tp)} ≥ d = {U.F(d)} (it bends over {U.F(Math.Round(arm))} mm: check it by calculation)"); }
                if (x.PlateL * x.PlateW > 490000 + 1 && p.B("grout")) L.Add(new Check(Severity.Info, "Plate larger than 700 × 700: grout holes of 50 mm, one for each 0.5 m² (SCI P460), are not modelled"));
                if (code[0] == 'B' && l.At.Count == 2) L.Add(new Check(Severity.Info, "Two anchors: the column has to be held until the grout sets; SCI P460 recommends four"));
                if (code == "B3" && c.S == Shape.I && c.H > 400) L.Add(new Check(Severity.Info, "Deep column: anchors outside the profile hold the column end partly rigid; with B2 the base is closer to a hinge (SCI P460)"));
                if (!x.Drilled && !x.HasKey) L.Add(new Check(Severity.Info, "Horizontal force: the holes are larger than the anchors, so friction under the plate or a shear key takes it, or the washers are welded to the plate on site (SCI P460)"));
            }
            if (code == "V1" && bp == null) L.Add(new Check(Severity.Info, "The post is welded to the steel below: its top has to be at the lower end of the post"));
            if (OneSided(code, p))
            {
                b.Plan().Face(p.S("face"), out double off); if (off > 50) L.Add(new Check(Severity.Warning, "The post has no flange on the chosen side: the angle stands on the nearest one"));
                if (l.Anchors.Count == 1) L.Add(new Check(Severity.Warning, "One angle with one anchor: the post can turn about it, two anchors are needed"));
                if (code == "V3" && q) { var bs = AnchorSizes.All[x.BoltDia]; L.Add(new Check(Severity.Info, $"The bolts pass through the tube and stand out by about {U.F(Math.Ceiling(bs.H + bs.M + 5))} mm on the opposite side: where panels lie against it, use V4")); }
            }
            // ---- anchors ----
            if (l.Anchors.Count > 0)
            {
                if (x.Drilled && d > 24 && x.Kind == AnchorKind.Wedge) Rule(false, Severity.Error, $"Wedge anchor d = {d} ≤ 24");
                if (code[0] == 'B' && !b.Post) Rule(d >= 20, Severity.Warning, $"Anchor d = {d} ≥ 20 (SCI P460)");
                foreach (var g in l.Anchors.GroupBy(k => k.Host))
                {
                    double e = double.MaxValue, e2 = double.MaxValue; var pl = l.Plates.FirstOrDefault(k => k.Id == g.Key); var an = l.Angles.FirstOrDefault(k => k.Id == g.Key);
                    foreach (var k in g)
                        if (an != null) { var v = k.P - an.Heel; double s = v.Dot(an.Axis); e = Math.Min(e, Math.Min(s, an.Len - s)); e2 = Math.Min(e2, an.B - v.Dot(an.DirB)); }
                        else e = Math.Min(e, EdgeOf(bp, k.P.X, k.P.Y, l.Octagon));
                    if (an != null) { Detailing.EdgeMin(L, "Anchor to the end of the angle", Math.Round(e, 2), d, Detailing.Cut, hole); Detailing.EdgeMin(L, "Anchor to the edge of the angle", Math.Round(e2, 2), d, Detailing.Rolled, hole); }
                    else { Detailing.EdgeMin(L, "Anchor to the plate edge", Math.Round(e, 2), d, Detailing.Cut, hole); if (code != "B7") Rule(e >= w - 1e-6, Severity.Warning, $"Washer inside the plate edge {U.F(Math.Round(e, 2))} ≥ {U.F(w)}"); }
                    if (an != null) { var s = AngleDims.Parse(an.Size); double free = g.Min(k => (k.P - an.Heel).Dot(an.DirB)) - s.T - s.R; Rule(free >= w - 1e-6, Severity.Error, $"Washer clear of the root of the angle {U.F(Math.Round(free, 2))} ≥ {U.F(w)}"); }
                    if (an != null) break;   // the others are alike
                }
                if (bp != null)
                {
                    double most = code == "B7" ? 1e9 : l.Anchors.Min(k => c.S == Shape.O && !x.Drilled && code != "V5" ? Gap(c, k.P.X, k.P.Y, w) + w - kf : code == "V5" ? c.Clear(k.P.X, k.P.Y) : (x.Drilled ? c.Clear(k.P.X, k.P.Y) : Gap(c, k.P.X, k.P.Y, w) + w) - kf); string what = code == "V5" ? "the post" : welds ? "the column and its weld" : "the column";
                    if (code != "B7") Rule(most >= w + 2 - 1e-6, Severity.Error, $"Washer clear of {what}: {U.F(Math.Round(most, 2))} ≥ {U.F(w + 2)}");
                    var up = l.Plates.Where(k => k.Upright && k.Host == "base" && !k.Id.StartsWith("key", StringComparison.Ordinal)).ToList();
                    if (up.Count > 0)
                    {
                        double near = l.Anchors.Min(k => up.Min(r => r.Plan(k.P.X, k.P.Y)));
                        if (code == "B7") Rule(near >= d / 2.0 + 10 - 1e-6, Severity.Error, $"Anchor clear of the ribs of the chair: {U.F(Math.Round(near, 2))} ≥ {U.F(d / 2.0 + 10)}");
                        else Rule(near - kr >= w + 1 - 1e-6, Severity.Error, $"Washer clear of the {(code == "V5" ? "upright plates" : "ribs")}{(welds ? " and their welds" : "")}: {U.F(Math.Round(near - kr, 2))} ≥ {U.F(w + 1)}");
                    }
                    if (code == "B7") { double r = l.Anchors.Min(k => c.Clear(k.P.X, k.P.Y)) - kr; Rule(r >= w + 2 - 1e-6, Severity.Error, $"Washer on the chair clear of the column: {U.F(Math.Round(r, 2))} ≥ {U.F(w + 2)}"); }
                }
                double s0 = Math.Round(Spacing(l), 2);
                if (l.Anchors.Count > 1) { Rule(s0 >= 2 * w + 2, Severity.Error, $"Washers of neighbouring anchors apart: spacing {U.F(s0)} ≥ {U.F(2 * w + 2)}"); double need = AnchorRules.Spacing(x.Kind, d, hef); Rule(s0 >= need - 1e-6, Severity.Warning, $"Anchor spacing {U.F(s0)} ≥ {U.F(need / d)}d = {U.F(need)}{AnchorRules.Src}"); }
                if (x.Kind == AnchorKind.Plate && l.Anchors.Count > 1)
                {
                    double ends = l.Anchors.SelectMany((k, i) => l.Anchors.Take(i).Select(m => Apart(k, m))).Min(); Rule(ends >= a.End + 5 - 1e-6, Severity.Error, $"Plates at the lower ends of the anchors apart: {U.F(Math.Round(ends, 1))} ≥ {U.F(a.End + 5)}");
                }
                double dep = AnchorRules.Depth(x.Kind, d); if (!x.Drilled) dep = x.Kind == AnchorKind.Plate ? Math.Max(dep, 0) : dep;
                Rule(hef >= dep - 1e-6, Severity.Warning, $"Anchor depth {U.F(hef)} ≥ {U.F(dep / d)}d = {U.F(dep)}{AnchorRules.Src}");
                if (!x.Drilled && code[0] == 'B') Rule(hef >= 300 - 1e-6, Severity.Warning, $"Anchor depth {U.F(hef)} ≥ 300 (SCI P460)");
                if (x.Kind == AnchorKind.Bonded || x.Kind == AnchorKind.Wedge) L.Add(new Check(Severity.Info, "Drilled anchors: depth, spacing and edge distance also follow the approval (ETA) of the chosen product"));
                if (b.Slab != null)
                {
                    double end = hef + (x.Kind == AnchorKind.Plate ? a.EndT + a.M : 0), cover = b.SlabT - end; Rule(cover >= (x.Drilled ? Math.Max(30, d) : 50) - 1e-6, Severity.Warning, $"Concrete under the anchors {U.F(Math.Round(cover))} ≥ {U.F(x.Drilled ? Math.Max(30, d) : 50)}");
                    if (code != "V6") { double ed = l.At.Min(k => new[] { k.x - b.Slab[0], b.Slab[1] - k.x, k.y - b.Slab[2], b.Slab[3] - k.y }.Min()), need = AnchorRules.Edge(x.Kind, d, hef); Rule(ed >= need - 1e-6, Severity.Warning, $"Anchor to the edge of the concrete {U.F(Math.Round(ed))} ≥ {U.F(need)}{AnchorRules.Src}"); }
                }
                if (code == "V6") { double ed = (q ? p.D("la") - p.D("ea") - c.D / 2 * 2 + 5 : p.D("ga")) - p.D("ge"), need = AnchorRules.Edge(x.Kind, d, hef); if (q) ed = p.D("la") - p.D("ea") - (Math.Abs(x.Yaw % 180) < 1 ? c.H : c.B) + 5 - p.D("ge") - (p.I("na") - 1) * p.D("ay"); Rule(ed >= need - 1e-6, Severity.Warning, $"Anchor to the edge of the concrete {U.F(ed)} ≥ {U.F(need)}{AnchorRules.Src}"); Rule(p.D("ge") >= 10, Severity.Warning, $"Gap between post and slab {U.F(p.D("ge"))} ≥ 10");
                    if (p.S("face") == b.Side0 && GapNow(b, b.Side0) is double real) Rule(Math.Abs(real - p.D("ge")) <= 1, Severity.Warning, $"Gap between post and slab as in the model: {U.F(Math.Abs(real - p.D("ge")))} ≤ 1 (there it is {U.F(real)})");
                    if (b.SlabT > 0) { double left = b.SlabT - hef - (x.Kind == AnchorKind.Plate ? a.EndT + a.M : 0), least = x.Drilled ? Math.Max(30, d) : 50; Rule(left >= least - 1e-6, Severity.Warning, $"Concrete under the anchors {U.F(Math.Round(left))} ≥ {U.F(least)}"); }
                    if (!double.IsNaN(b.SlabEdge) && b.Now > -20) L.Add(new Check(Severity.Info, "The post ends at the floor: this type is for posts that run down past the edge of the slab"));
                }
            }
            if (b.Slab != null && plate) { double o = new[] { bp.O.X - b.Slab[0], b.Slab[1] - bp.O.X - bp.L, bp.O.Y - b.Slab[2], b.Slab[3] - bp.O.Y - bp.W }.Min(); Rule(o >= (p.B("grout") ? 10 : 0) - 1e-6, Severity.Warning, $"Base plate inside the edge of the concrete by {U.F(Math.Round(o))} ≥ {(p.B("grout") ? 10 : 0)}"); if (o < 0 && Builder.CanEdge(code, c.S) && !p.B("edge")) L.Add(new Check(Severity.Info, "The plate passes the edge of the concrete: tick \"At the edge of the foundation\"")); }
            // ---- grout ----
            if (plate && p.B("grout"))
            {
                double g = p.D("gth"); if (x.LevelNut) Rule(g >= a.M + a.H + 15 - 1e-6, Severity.Error, $"Grout {U.F(g)} ≥ levelling nut, washer and 15 = {U.F(a.M + a.H + 15)}");
                double least = x.PlateL * x.PlateW > 490000 + 1 ? 40 : 25; Rule(g >= least, Severity.Warning, $"Grout thickness {U.F(g)} ≥ {U.F(least)} (SCI P460)"); if (!x.LevelNut) Rule(g <= 0.2 * Math.Min(x.PlateL, x.PlateW) + 1e-6, Severity.Warning, $"Grout thickness {U.F(g)} ≤ 0.2 of the plate = {U.F(0.2 * Math.Min(x.PlateL, x.PlateW))} (EN 1993-1-8 6.2.5)");
                Rule(g <= 150, Severity.Warning, $"Grout thickness {U.F(g)} ≤ 150");
            }
            // ---- ribs, traverses, chairs, uprights ----
            var ribs = l.Plates.Where(k => k.Role == PartRole.Rib).ToList();
            if (ribs.Count > 0)
            {
                double tr = p.D("tr"), least = ribs.Min(r => r.L), wide = ribs.Max(r => r.L); Rule(least >= 40, Severity.Error, $"Ribs {U.F(Math.Round(least, 1))} ≥ 40 wide"); if (code != "B7") Rule(wide <= 14 * tr + 1e-6, Severity.Warning, $"Rib width {U.F(Math.Round(wide, 1))} ≤ 14·t = {U.F(14 * tr)} (local buckling)");
                Rule(p.D("hr") >= least - 1e-6, Severity.Warning, $"Rib length {U.F(p.D("hr"))} ≥ rib width {U.F(Math.Round(least, 1))}");
                if (welds) Detailing.FilletWeld(L, "Rib weld", x.Kr, Math.Min(tr, code == "B6" ? p.D("tv") : tp), WeldLength(l, "rib", c));
                if (c.S == Shape.I && code != "B6" || c.S == Shape.U)
                {
                    double most = ribs.Max(r => Math.Max(Math.Abs(r.O.Y), Math.Abs(r.O.Y + r.T * r.N.Y))) + kr; Rule(most <= c.B / 2 + 1e-6, Severity.Error, $"Ribs on the flange with their welds: {U.F(Math.Round(most, 1))} ≤ b/2 = {U.F(c.B / 2)}");
                }
                if (q && code != "B6") { double m = code == "B7" ? p.D("rx") + tr + kr : tr / 2 + kr, flat = Math.Min(c.H, c.B) / 2 - c.Cr; Rule(m <= flat + 1e-6, Severity.Error, $"Ribs on the flat side of the tube: {U.F(m)} ≤ {U.F(Math.Round(flat, 1))}"); }
                if (c.S == Shape.O && code == "B7") { double m = (p.D("rx") + tr / 2) * c.H / Math.Max(1, p.D("ax")) + tr / 2 + kr; Rule(m <= 0.32 * c.H, Severity.Error, $"Ribs of neighbouring chairs apart on the tube: {U.F(Math.Round(m, 1))} ≤ 0.32·D = {U.F(0.32 * c.H)}"); }
                if (c.S == Shape.O && code == "B5") Rule(Math.PI * c.H / x.Count - tr - 2 * kr >= 25, Severity.Error, $"Room between the ribs on the tube {U.F(Math.Round(Math.PI * c.H / x.Count - tr - 2 * kr))} ≥ 25");
            }
            // ribs, traverses and uprights stand on the plate, also when it was moved off the column or made smaller
            if (bp != null && code != "B7" && code[0] != 'V' || code == "V5")
            {
                var up = l.Plates.Where(k => k.Upright && k.Host == "base" && !k.Id.StartsWith("key", StringComparison.Ordinal)).ToList();
                if (up.Count > 0) { double o = Math.Round(up.Min(k => new[] { k.P(0, 0, 0), k.P(k.L, 0, 0), k.P(0, 0, k.T), k.P(k.L, 0, k.T) }.Min(v => EdgeOf(bp, v.X, v.Y, l.Octagon))), 1); Rule(o >= 0, Severity.Error, $"Ribs and upright plates inside the base plate by {U.F(o)} ≥ 0"); }
            }
            if (c.S == Shape.O && (code == "B5" || code == "B7")) Rule(p.D("tr") <= c.H / 6 + 1e-6, Severity.Error, $"Rib thickness {U.F(p.D("tr"))} ≤ D/6 = {U.F(Math.Floor(c.H / 6))}");
            if (code == "B5" && c.Open && p.I("nr") > 4) Rule(false, Severity.Error, $"Anchor rows {p.I("nr")} ≤ 4");
            if (c.Open && (code == "B4" || code == "B5") && p.I("nr") < 2) Rule(false, Severity.Error, $"Anchor rows {p.I("nr")} ≥ 2");
            if (code == "B6")
            {
                var tv = p.D("tv"); double hv = p.D("hv"); Rule(p.D("hr") <= hv + 1e-6, Severity.Error, $"Rib length {U.F(p.D("hr"))} ≤ traverse width {U.F(hv)}"); Rule(hv <= 60 * tv, Severity.Warning, $"Traverse width {U.F(hv)} ≤ 60·t = {U.F(60 * tv)} (local buckling)");
                double rx = p.D("ax") / 2 - p.D("rx") - p.D("tr") / 2 - kr; Rule(rx >= 0, Severity.Error, $"Rib beside the anchor, distance to the axis {U.F(rx)} ≥ 0"); if (welds) Detailing.FilletWeld(L, "Traverse weld", x.Kr, Math.Min(tv, c.Open ? c.TfTip : c.Wall), hv);
                if (q && c.Cr > 0.5) L.Add(new Check(Severity.Info, "Tube with rounded corners: the traverse is welded along its upper edge; the joint at the corners is a flare weld, not modelled"));
            }
            if (code == "B7")
            {
                if (!c.Open) Rule(x.ChairHalf <= Math.Min(c.H, c.S == Shape.O ? c.H : c.B) / 2 + 1e-6, Severity.Error, $"Chair plates of neighbouring sides apart: half width {U.F(Math.Round(x.ChairHalf, 1))} ≤ {U.F(Math.Round(Math.Min(c.H, c.S == Shape.O ? c.H : c.B) / 2, 1))}");
                double tc = p.D("tch"); Rule(tc >= 0.6 * d - 1e-6, Severity.Warning, $"Chair plate t = {U.F(tc)} ≥ 0.6·d = {U.F(0.6 * d)}"); if (c.S == Shape.I && p.I("nc") > 2) Rule(false, Severity.Error, $"Anchors in one chair {p.I("nc")} ≤ 2");
                double outer = l.Plates.Where(k => k.Id.StartsWith("chair", StringComparison.Ordinal)).Min(k => Math.Min(Math.Min(bp.O.X + bp.L - Hi(k).x, Lo(k).x - bp.O.X), Math.Min(bp.O.Y + bp.W - Hi(k).y, Lo(k).y - bp.O.Y))); Rule(outer >= 0, Severity.Error, $"Chairs inside the base plate by {U.F(Math.Round(outer, 1))} ≥ 0");
                double e = p.D("ex") - 8; Rule(e >= 1.2 * hole - 1e-6, Severity.Error, $"Anchor to the edge of the chair plate {U.F(e)} ≥ 1.2·d0 = {U.F(1.2 * hole)}");
            }
            if (Bolted(code)) Bolts(code, b, p, x, l, L);
            if (Angled(code))
            {
                var s = AngleDims.Parse(p.S("angle")); double la = p.D("la"); if (code != "V6") Rule(p.D("gap") <= s.A / 3, Severity.Warning, $"Gap under the post {U.F(p.D("gap"))} ≤ {U.F(Math.Round(s.A / 3))}");
                if (welds) { Rule(s.A - s.T >= p.D("gap") + 30, Severity.Error, $"Post on the angle {U.F(s.A - p.D("gap"))} ≥ {U.F(30 + s.T)}"); Detailing.FilletWeld(L, "Angle weld", x.Kf, Math.Min(c.Open ? c.TfTip : c.Wall, s.T), WeldLength(l, "angle", c)); }
                if (code == "V4") L.Add(new Check(Severity.Info, "One angle on one side: for light posts of a facade; the load is eccentric to the anchor"));
            }
            if (code == "V5")
            {
                double most = c.S == Shape.Q ? c.H : c.H - 2 * (c.Tf + c.R); Rule(p.D("wu") <= most + 1e-6, Severity.Error, $"Upright plate width {U.F(p.D("wu"))} ≤ {U.F(Math.Round(most, 1))}"); if (welds) Detailing.FilletWeld(L, "Upright plate weld", x.Kr, Math.Min(tp, p.D("tu")), p.D("wu") - 4);
                if (q) { double o = p.D("oy") - Math.Abs(p.D("shy")) - p.D("tu") - kr; Rule(o >= 3, Severity.Error, $"Base plate beyond the upright plates and their welds {U.F(o)} ≥ 3"); }
            }
            // ---- options ----
            if (x.HasKey)
            {
                double g = x.Grout, kh = p.D("keyh"), kw = p.D("keyw"), kt = p.D("keyt"); Rule(kh - g >= 50, Severity.Warning, $"Shear key in the concrete {U.F(kh - g)} ≥ 50"); Rule(kw >= 4 * kt, Severity.Error, $"Shear key width {U.F(kw)} ≥ 4·t = {U.F(4 * kt)}");
                double near = l.At.Min(k => Math.Max(Math.Abs(k.x), Math.Abs(k.y))) - kw / 2; Rule(near >= (x.LevelNut ? a.D2 / 2 : hole / 2) + 5 + kr, Severity.Error, $"Shear key clear of the anchors {U.F(Math.Round(near))} ≥ {U.F((x.LevelNut ? a.D2 / 2 : hole / 2) + 5 + kr)}");
                L.Add(new Check(Severity.Info, $"Leave a pocket in the concrete, {U.F(kw + 100)} × {U.F(kw + 100)} × {U.F(Math.Max(0, kh - g) + 50)}, for the shear key"));
            }
            if (p.B("cage") && plate && !x.CageFits) L.Add(new Check(Severity.Warning, x.Drilled ? "Drilled anchors need no cage: it is not built" : "The cage needs four anchors in a rectangle: it is not built"));
            return L;
        }
        static (double x, double y) Hi(PPlate k) { var a = k.O; var z = k.P(k.L, k.W, k.T); return (Math.Max(a.X, z.X), Math.Max(a.Y, z.Y)); }
        static (double x, double y) Lo(PPlate k) { var a = k.O; var z = k.P(k.L, k.W, k.T); return (Math.Min(a.X, z.X), Math.Min(a.Y, z.Y)); }
        /// <summary>Distance of two anchors as their square end plates see it: turned toward the axis on a circle, else square to the plate.</summary>
        static double Apart(PAnchor a, PAnchor b)
        {
            double dx = Math.Abs(a.P.X - b.P.X), dy = Math.Abs(a.P.Y - b.P.Y); if (Math.Min(Math.Abs(a.Hook.X), Math.Abs(a.Hook.Y)) < 0.01) return Math.Max(dx, dy);
            // turned toward the axis, the squares come closest at their inner corners
            double end = AnchorSizes.All[b.D].End, s = Math.Sqrt(dx * dx + dy * dy), turn = Math.Acos(Math.Max(-1, Math.Min(1, a.Hook.Unit().Dot(b.Hook.Unit())))) / 2; if (turn < 0.01) return s;
            return end + 2 * ((s / 2 / Math.Sin(turn) - end / 2) * Math.Tan(turn) - end / 2) * Math.Cos(turn);
        }
        static double WeldLength(Layout l, string what, Sec c) { var w = l.Welds.Where(k => k.What == what).Select(k => k.Len).ToList(); return w.Count == 0 ? l.Rings.Count > 0 ? Math.PI * c.H : 100 : what == "column" ? w.Max() : w.Min(); }
        /// <summary>Distance of a point from the nearest edge of the base plate.</summary>
        static double EdgeOf(PPlate b, double x, double y, bool octagon)
        {
            double u = x - b.O.X, v = y - b.O.Y; if (b.Round) return b.L / 2 - Math.Sqrt(Math.Pow(u - b.L / 2, 2) + Math.Pow(v - b.L / 2, 2)); double e = Math.Min(Math.Min(u, b.L - u), Math.Min(v, b.W - v)); if (!octagon) return e;
            double r = b.L / 2, cu = Math.Abs(u - r), cv = Math.Abs(v - r); return Math.Min(e, r - (cu + cv) / Math.Sqrt(2));
        }

        static void Bolts(string code, BaseData b, ParamSet p, Builder x, Layout l, List<Check> L)
        {
            var c = b.C; int d = x.BoltDia; double d0 = Detailing.D0(d), nut = Nut(d), zb = p.D("zb"); bool q = c.S == Shape.Q; var set = AnchorSizes.All[d]; var bolt = l.Bolts[0]; double len = Detailing.BoltLength(bolt.Grip, set.H, set.M, d);
            p["info_boltL"] = $"{l.Bolts.Count} × M{d}, L = {U.F(len)}"; int rows = code == "V3" || code == "V6" && q ? 1 : Math.Max(1, p.I("rows"));
            double bottom = l.Bottom ?? double.NegativeInfinity, first = l.Bolts.Min(k => k.P.Z), last = l.Bolts.Max(k => k.P.Z), t = code == "V5" ? p.D("tu") : AngleDims.Parse(p.S("angle")).T, tmin = Math.Min(t, c.Open ? code == "V5" ? c.Tw : c.TfTip : c.Wall);
            if (!double.IsInfinity(bottom)) Detailing.EdgeMin(L, "Bolt to the end of the post", first - bottom, d);
            double pitch = code == "V6" && !q ? p.D("pb") : p.D("pb"); int nb = c.S == Shape.I && code != "V5" ? 2 : c.S == Shape.U && code != "V5" ? 1 : Math.Max(1, p.I("nb"));
            if (nb > 2) L.Add(Check.Rule(false, Severity.Error, $"Bolts in a row {nb} ≤ 2")); if (nb > 1) Detailing.Pitch(L, "Bolt pitch p2", pitch, d, true, tmin, dbnMax: false); if (rows > 1) Detailing.Pitch(L, "Bolt pitch p1", p.D("pz"), d, false, tmin);
            if (code == "V5")
            {
                double hu = p.D("hu"), wu = p.D("wu"), top = x.Grout + p.D("tp") + hu; Detailing.EdgeMin(L, "Bolt to the top of the upright plate", top - last, d); Detailing.EdgeMin(L, "Bolt to the side of the upright plate", (wu - (nb > 1 ? pitch : 0)) / 2, d);
                double low = zb - (p.B("welds") ? x.Kr : 0); L.Add(Check.Rule(low >= nut, Severity.Error, $"Bolt head clear of the weld below: {U.F(low)} ≥ {U.F(Math.Round(nut, 1))}"));
                if (q) L.Add(Check.Rule((nb > 1 ? pitch : 0) / 2 + 1.2 * d0 <= c.H / 2 - c.Wall, Severity.Error, $"Bolts inside the tube wall: {U.F((nb > 1 ? pitch : 0) / 2 + 1.2 * d0)} ≤ {U.F(c.H / 2 - c.Wall)}")); 
            }
            else
            {
                var s = AngleDims.Parse(p.S("angle")); Detailing.EdgeMin(L, "Bolt to the top of the angle", s.A - last, d, Detailing.Rolled); double root = first - s.T - s.R; Detailing.ClearOfRoot(L, "Angle", root, d, nut);
                var an = l.Angles[0]; double e = l.Bolts.Where(k => k.Host == an.Id || q).Min(k => { double v = (k.P - an.Heel).Dot(an.Axis); return Math.Min(v, an.Len - v); }); Detailing.EdgeMin(L, "Bolt to the end of the angle", Math.Round(e, 2), d);
                if (c.S == Shape.I) { Detailing.EdgeMin(L, "Bolt to the edge of the flange", (c.B - pitch) / 2, d, Detailing.Rolled); Detailing.ClearOfRoot(L, "Post web", (pitch - c.Tw) / 2 - c.R, d, nut); }
                if (c.S == Shape.U) { Detailing.EdgeMin(L, "Bolt to the edge of the flange", c.B - c.Tw - p.D("gb"), d, Detailing.Rolled); Detailing.ClearOfRoot(L, "Post web", p.D("gb") - c.R, d, nut); if (c.Tf - c.TfTip > 1) L.Add(new Check(Severity.Warning, "Tapered channel flange: put square taper washers (DIN 434) under the nuts inside the channel; they are not modelled")); }
                if (q) L.Add(Check.Rule((nb > 1 ? pitch : 0) / 2 + 1.2 * d0 <= (code == "V3" == Math.Abs(x.Yaw % 180) < 1 ? c.B : c.H) / 2 - c.Wall, Severity.Error, $"Bolts inside the tube wall: {U.F((nb > 1 ? pitch : 0) / 2 + 1.2 * d0)} ≤ {U.F((code == "V3" == Math.Abs(x.Yaw % 180) < 1 ? c.B : c.H) / 2 - c.Wall)}"));
                // anchor nut and bolt nut in one angle: the spanner
                double anchorFree = code == "V6" && q ? p.D("gt") - s.T - set.K() : p.D("ga") - s.T - set.K(); L.Add(Check.Rule(anchorFree >= 0, Severity.Warning, $"Bolt nut and anchor nut clear of each other {U.F(Math.Round(anchorFree, 1))} ≥ 0"));
            }
            if (q) L.Add(new Check(Severity.Info, "Bolts through the whole tube: tighten them only snug, the walls must not be pressed in"));
        }
        static double K(this AnchorSizes.Set s) => 1.9 * s.D;   // nut, washer and the end of the thread
    }
}

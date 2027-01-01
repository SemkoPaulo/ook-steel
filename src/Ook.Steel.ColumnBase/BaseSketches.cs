using System;
using System.Collections.Generic;
using System.Linq;
using Ook.Steel.Core;
using Ook.Steel.Core.Storage;
using Ook.Steel.Core.UI;
using P3 = Ook.Steel.Core.UI.Iso.P3;

namespace Ook.Steel.ColumnBase
{
    /// <summary>Dimension sketches of the bases (plan and side), drawn from the same parts list as the model with the automatic sizes of this column.</summary>
    public static class BaseSketches
    {
        /// <summary>A usual section for a type without picked members.</summary>
        public static BaseData Typical(string code, Shape? shape = null)
        {
            var s = shape ?? Shape.I; bool post = code[0] == 'V'; double h = post ? 120 : code == "B2" ? 360 : 240; if (s == Shape.O && !BaseRules.ForPost(code)) s = Shape.I;
            var c = new Sec { S = s, H = h, B = s == Shape.U ? 60 : h, Tf = 12, TfTip = 12, Tw = 8, R = 12, Wall = 8, Cr = s == Shape.Q ? 12 : 0 }; double b = c.B / 2;
            if (s == Shape.U) { c.H = post ? 140 : 200; c.R = 10; c.Web0 = -b; c.Web1 = -b + 7; c.Tw = 7; c.Tf = c.TfTip = 10; } else { c.Web0 = -4; c.Web1 = 4; }
            return new BaseData { C = c };
        }

        public static IList<(string name, Sketch sketch)> Of(string code, BaseData b, ParamSet now = null)
        {
            // now: the choices in the window (one angle or two, its side, the number of anchors, the shape of the plate); the sizes stay the usual ones
            b = b ?? Typical(code); bool one = code == "V3" && now?.B("one") == true; string face = now?.S("face"); if (code == "V4" || code == "V6" || one) { if (string.IsNullOrEmpty(face)) face = b.Side0 ?? b.Sides[0]; face = b.Plan().Nearest(face); b = b.Facing(face); } else face = null;
            bool atEdge = Builder.CanEdge(code, b.C.S) && now?.B("edge") == true; if (atEdge) face = b.EdgePlan().Nearest(now.S("face"));
            var p = BaseRules.Defaults(code, b, one, atEdge ? new ParamSet { ["edge"] = "1", ["face"] = face } : null); if (face != null) p["face"] = face; if (now != null) foreach (var k in new[] { "n8", "nk", "psh" }) if (p.ContainsKey(k) && now.ContainsKey(k)) p[k] = now[k];
            if (now != null) for (int i = 0; i < 3; i++) foreach (var f in BaseRules.Fields(code, b).Where(f => f.Follow != null)) if (f.Follow(p) is string v) p[f.Key] = v;
            var x = BaseRules.Of(code, b, p); var l = x.Make(); var fields = BaseRules.Fields(code, b);
            var syms = fields.Where(f => f.Sym != "" && f.Applies(fields, p)).GroupBy(f => f.Key).ToDictionary(g => g.Key, g => g.First().Sym);
            return new List<(string, Sketch)> { ("Top", new Draw { Code = code, B = b, P = p, X = x, L = l, Syms = syms }.Plan()), ("Side", new Draw { Code = code, B = b, P = p, X = x, L = l, Syms = syms }.Side()) };
        }

        sealed class Draw
        {
            public string Code; public BaseData B; public ParamSet P; public Builder X; public Layout L; public Dictionary<string, string> Syms;
            readonly Sketch S = Sketch.Plain(); double k, cx, cy;
            static readonly Ink3 Concrete = Ink3.Hex(0x9a8f7a), Grey = Ink3.Hex(0xddd6c8);
            Sec C => B.C;
            MemberKind Kind => C.S == Shape.O ? MemberKind.ColumnRoundTube : C.S == Shape.Q ? MemberKind.ColumnSquareTube : MemberKind.ColumnI;
            double Hx => C.H / 2; double Hy => C.S == Shape.O ? C.H / 2 : C.B / 2;
            double Px(double x) => cx + k * x; double Py(double y) => cy - k * y;
            bool Has(string key) => Syms.ContainsKey(key);
            readonly HashSet<string> _done = new HashSet<string>();
            void H(double x0, double x1, double y, string key, double from) { if (Has(key) && _done.Add(key) && Math.Abs(x1 - x0) > 1) S.DimH(Math.Min(x0, x1), Math.Max(x0, x1), y, key, Syms[key], from); }
            void V(double x, double y0, double y1, string key, double from) { if (Has(key) && _done.Add(key) && Math.Abs(y1 - y0) > 1) S.DimV(Math.Max(8, Math.Min(300, x)), Math.Min(y0, y1), Math.Max(y0, y1), key, Syms[key], from); }
            void T(double x, double y, double lx, double ly, string key) { if (Has(key) && _done.Add(key)) S.Tag(x, y, lx, ly, key, Syms[key]); }

            IEnumerable<PAngle> Cleats => L.Angles.Where(a => !a.Cage);
            static P3 End(PAngle a, double s, double u, double v) => a.Heel + a.Axis * s + a.DirA * u + a.DirB * v;

            // ---------------- from above ----------------
            public Sketch Plan()
            {
                double x0 = -Hx, x1 = Hx, y0 = -Hy, y1 = Hy; void Take(P3 q) { x0 = Math.Min(x0, q.X); x1 = Math.Max(x1, q.X); y0 = Math.Min(y0, q.Y); y1 = Math.Max(y1, q.Y); }
                foreach (var q in L.Plates.Where(q => !q.Id.StartsWith("key", StringComparison.Ordinal))) { Take(q.O); Take(q.P(q.L, q.W, q.T)); }
                foreach (var a in Cleats) { Take(a.Heel); Take(End(a, a.Len, a.A, a.B)); }
                k = Math.Min(215 / (x1 - x0), 140 / (y1 - y0)); cx = 128 - k * (x0 + x1) / 2; cy = 110 + k * (y0 + y1) / 2; double left = Px(x0), right = Px(x1), top = Py(y1), low = Py(y0);
                var bp = L.Base;
                if (bp != null)
                {
                    double a = Px(bp.O.X), b = Py(bp.O.Y + bp.W), w = k * bp.L, h = k * bp.W;
                    if (L.Round) S.Poly(Sketch.Ngon(a + w / 2, b + h / 2, w / 2, 72), Sketch.Plate);
                    else if (L.Octagon) { double q = w * (1 - Math.Sqrt(0.5)); S.Poly(new[] { a + q, b, a + w - q, b, a + w, b + q, a + w, b + h - q, a + w - q, b + h, a + q, b + h, a, b + h - q, a, b + q }, Sketch.Plate); } else S.Rect(a, b, w, h, Sketch.Plate, true);
                }
                foreach (var a in Cleats) { Flat(End(a, 0, 0, 0), End(a, a.Len, 0, a.B)); Flat(End(a, 0, 0, 0), End(a, a.Len, 0, a.T)); }
                Section();
                foreach (var q in L.Plates.Where(q => q.Upright && !q.Id.StartsWith("key", StringComparison.Ordinal))) Strip(q);
                foreach (var q in L.Plates.Where(q => q.Id.StartsWith("chair", StringComparison.Ordinal) && !q.Upright)) Face(q);
                foreach (var a in L.Anchors) { double r = Math.Max(3, k * a.D / 2), w = Math.Max(5, k * X.Washer); S.Rect(Px(a.P.X) - w, Py(a.P.Y) - w, 2 * w, 2 * w, Sketch.Bolt, false, 1).Dot(Px(a.P.X), Py(a.P.Y), r, Sketch.Bolt); }
                foreach (var o in L.Bolts) { var e = o.P - o.N * o.Grip; S.Line(Px(o.P.X + 6 * o.N.X), Py(o.P.Y + 6 * o.N.Y), Px(e.X - 6 * o.N.X), Py(e.Y - 6 * o.N.Y), Sketch.Bolt, 2.4); }

                var xs = L.At.Select(q => q.x).Distinct().OrderBy(v => v).ToList(); var ys = L.At.Select(q => q.y).Distinct().OrderBy(v => v).ToList();
                if (bp != null)
                {
                    H(left, right, low + 20, "bl", low); V(right + 42, top, low, "bw", right);
                    if (X.AtEdge) EdgeDims(left, right, top, low, xs, ys);
                    if (xs.Count > 0 && Has("ex")) {
                        // a disc has the same distance all round: shown where the circle of the anchors is nearest to the side
                        bool ring = X.Circle && Code != "B7"; if (ring && X.CircleK > 0.999) H(left, Px(P.D("shx") - P.D("ax") / 2), top - 12, "ex", Py(P.D("shy")));
                        else H(left, Px(xs[0]), top - 12, "ex", ring ? Py(L.At.Where(q => Math.Abs(q.x - xs[0]) < 0.1).Max(q => q.y)) : top);
                    }
                    else H(left, Px(-Hx), top - 12, "ox", top);
                    if (X.Circle && Code != "B7")
                    {
                        // the circle of the anchors with its diameter at the right, e1 from the plate edge to an anchor itself
                        double r = k * P.D("ax") / 2; var pt = Sketch.Ngon(Px(P.D("shx")), Py(P.D("shy")), r, 72); for (int i = 0; i < 72; i += 2) { int j = 2 * i, n = (j + 2) % 144; S.Line(pt[j], pt[j + 1], pt[n], pt[n + 1], Sketch.Bolt, 1); }
                        V(right + 24, Py(P.D("shy")) - r, Py(P.D("shy")) + r, "ax", Px(P.D("shx")));
                    }
                    if (Has("ax")) { if (X.Circle) H(Px(-P.D("ax") / 2), Px(P.D("ax") / 2), top - 28, "ax", Py(0)); else if (xs.Count > 0) H(Px(xs[0]), Px(xs[xs.Count - 1]), top - (Has("ox") ? 26 : 12), "ax", top); }
                    if (ys.Count > 0 && Has("ey")) V(right + 14, top, Py(ys[ys.Count - 1]), "ey", right); else V(right + 14, top, Py(Hy), "oy", right);
                    if (ys.Count > 1) V(right + (Has("oy") ? 28 : 14), Py(ys[ys.Count - 1]), Py(ys[0]), "ay", right);
                    if (Has("ap")) V(right + 28, Py(P.D("ap") / 2), Py(-P.D("ap") / 2), "ap", right);
                }
                else if (Cleats.Any())
                {
                    bool along = Math.Abs(Cleats.First().Axis.Y) > 0.5; var a = Cleats.Last(); var an = L.Anchors.Last(); double inner = Math.Abs(an.P.X);
                    if (along)
                    {
                        var f = Cleats.First(); double fx = Px(Math.Sign(f.DirB.X) * Hx); V(right + 20, Py(P.D("la") / 2), Py(-P.D("la") / 2), "la", right); H(fx, Px(L.Anchors.First(q => q.Host == f.Id).P.X), top - 12, "ga", top);
                        if (P.I("na") > 1) V(right + 44, Py(P.D("ay") / 2), Py(-P.D("ay") / 2), "ay", right);
                    }
                    else
                    {
                        H(Px(Math.Min(f0(a).X, f1(a).X)), Px(Math.Max(f0(a).X, f1(a).X)), low + 20, "la", low); V(right + 16, Py(Math.Sign(an.P.Y) * Hy), Py(an.P.Y), "gt", right);
                        an = L.Anchors.OrderBy(o => o.P.X).Last(); double e = Math.Abs(f0(a).X - an.P.X) < Math.Abs(f1(a).X - an.P.X) ? f0(a).X : f1(a).X; H(Px(e), Px(an.P.X), top - 12, "ea", top);
                    }
                }
                // the drawing always looks with the angle on one side: the name says which side of the post that is in the model
                if (bp == null && P.S("face") != "" && (Code != "V3" || P.B("one")))
                {
                    var a = Cleats.First(); bool along = Math.Abs(a.Axis.Y) > 0.5; // two angles along the sides of a tube: between them, over the slab
                    double ax = along ? Px(End(a, 0, 0, a.B / 2).X) : (Px(Math.Sign(L.Anchors[0].P.X) * Hx) + Px(L.Anchors[0].P.X)) / 2; S.Caption(ax, along ? low + 13 : Py(0), P.S("face"), Sketch.Plate, true);
                }
                P3 f0(PAngle q) => End(q, 0, 0, 0); P3 f1(PAngle q) => End(q, q.Len, 0, 0);
                if (L.Bolts.Count > 0)
                {
                    var by = L.Bolts.Select(o => o.P.Y).Distinct().OrderBy(v => v).ToList(); var bx = L.Bolts.Select(o => o.P.X).Distinct().OrderBy(v => v).ToList(); bool alongX = Math.Abs(L.Bolts[0].N.X) > 0.5;
                    if (alongX && by.Count > 1) V(left - 22, Py(by[by.Count - 1]), Py(by[0]), "pb", left); else if (!alongX && bx.Count > 1) H(Px(bx[0]), Px(bx[bx.Count - 1]), low + (Has("bl") || Has("la") ? 34 : 18), "pb", low);
                    if (C.S == Shape.U) V(left - 22, Py(by[by.Count - 1]), Py(C.Web1), "gb", left);
                }
                var up = L.Plates.FirstOrDefault(q => q.Id == "up0"); if (up != null) { H(Px(-up.L / 2), Px(up.L / 2), low + 36, "wu", low); T(Px(-up.L / 2 + 4), Py(up.O.Y - up.N.Y * -up.T / 2), left - 14, low - 8, "tu"); }
                var trav = L.Plates.FirstOrDefault(q => q.Id == "trav0"); if (trav != null) T(Px(-trav.L / 2 + 6), Py(trav.P(0, 0, trav.T / 2).Y), left - 12, Py(0) + 14, "tv");
                var rib = L.Plates.FirstOrDefault(q => q.Role == Role.Rib && q.Id != "rib0") ?? L.Plates.FirstOrDefault(q => q.Role == Role.Rib);
                // round a tube: the rib nearest to the label, so that its line does not run across the section
                if (X.Circle && rib != null) rib = L.Plates.Where(q => q.Role == Role.Rib).OrderBy(q => { var m = q.P(q.L * 0.7, 0, q.T / 2); return Math.Pow(Px(m.X) - left, 2) + Math.Pow(Py(m.Y) - low, 2); }).First();
                if (rib != null) { var m = rib.P(rib.L * 0.7, 0, rib.T / 2); T(Px(m.X), Py(m.Y), left - 12, low - 14, "tr"); }
                if (Code == "B6") { double ax = P.D("ax") / 2; H(Px(ax - P.D("rx")), Px(ax), low + 34, "rx", low); }
                if (Code == "B7") { var an = L.Anchors.First(q => q.P.X > 0 && Math.Abs(q.P.Y) <= Hy); double y = L.Anchors.Where(q => q.P.X > Hx).Max(q => q.P.Y); V(right + 14, Py(y + P.D("rx")), Py(y), "rx", right); }
                return S;
            }
            /// <summary>Base at the edge of the foundation: the edge as a line with the name of its side, and the sizes that count from there.</summary>
            void EdgeDims(double left, double right, double top, double low, List<double> xs, List<double> ys)
            {
                double s = X.EdgeS, e = P.D("ee") * s;
                if (X.EdgeX)
                {
                    double at = s > 0 ? right : left, line = at + 6 * s; S.Line(line, top - 8, line, low + 8, Concrete, 3); S.Caption(line, low + 31, P.S("face"), Concrete, true);
                    if (s < 0) H(Px(xs[xs.Count - 1]), right, top - 12, "ex", top); H(Px(0), Px(e), top - 28, "ee", top); H(Px(Hx * s), at, top - (P.D("ee") > Hx - 1 ? 12 : 28), "ce", top);
                }
                else
                {
                    double at = s > 0 ? top : low, line = at - 6 * s; S.Line(left - 8, line, right + 8, line, Concrete, 3); S.Caption(right + 32, line - 3 * s, P.S("face"), Concrete, true);
                    if (s > 0) V(right + 14, Py(ys[0]), low, "ey", right); V(right + 28, Py(0), Py(e), "ee", right); V(left - 14, Py(Hy * s), at, "ce", left);
                }
            }
            static class Role { public const string Rib = PartRole.Rib; }
            void Flat(P3 a, P3 b) => S.Rect(Px(Math.Min(a.X, b.X)), Py(Math.Max(a.Y, b.Y)), k * Math.Abs(a.X - b.X), k * Math.Abs(a.Y - b.Y), Sketch.Plate, true);
            void Strip(PPlate q) { var a = q.O; var b = q.P(q.L, 0, 0); var c = q.P(q.L, 0, q.T); var d = q.P(0, 0, q.T); S.Poly(new[] { Px(a.X), Py(a.Y), Px(b.X), Py(b.Y), Px(c.X), Py(c.Y), Px(d.X), Py(d.Y) }, Sketch.Plate); }
            void Face(PPlate q) { var a = q.O; var b = q.P(q.L, 0, 0); var c = q.P(q.L, q.W, 0); var d = q.P(0, q.W, 0); S.Poly(new[] { Px(a.X), Py(a.Y), Px(b.X), Py(b.Y), Px(c.X), Py(c.Y), Px(d.X), Py(d.Y) }, Sketch.Plate); }
            void Section()
            {
                var (fill, line) = Sketch.MemberColors(Kind);
                if (C.S == Shape.O) { S.MemTube(Px(0), Py(0), k * C.H / 2, Math.Max(2, k * C.Wall), Kind); return; }
                if (C.S == Shape.Q) { double w = Math.Max(2, k * C.Wall); S.Mem(Px(-Hx), Py(Hy), k * C.H, k * C.B, Kind).MemPoly(new[] { Px(-Hx) + w, Py(Hy) + w, Px(Hx) - w, Py(Hy) + w, Px(Hx) - w, Py(-Hy) - w, Px(-Hx) + w, Py(-Hy) - w }, Sketch.Background, line); return; }
                double t = Math.Max(3 / k, C.Tf), a = C.Web0, b = Math.Max(C.Web1, C.Web0 + 3 / k); double[] P2(params double[] q) => q.Select((v, i) => i % 2 == 0 ? Px(v) : Py(v)).ToArray();
                S.MemPoly(C.S == Shape.U ? P2(-Hx, a, Hx, a, Hx, Hy, Hx - t, Hy, Hx - t, b, -Hx + t, b, -Hx + t, Hy, -Hx, Hy) : P2(-Hx, -Hy, -Hx + t, -Hy, -Hx + t, a, Hx - t, a, Hx - t, -Hy, Hx, -Hy, Hx, Hy, Hx - t, Hy, Hx - t, b, -Hx + t, b, -Hx + t, Hy, -Hx, Hy), fill, line);
            }

            // ---------------- from the side ----------------
            public Sketch Side()
            {
                double x0 = -Hx, x1 = Hx, high = 60; void Take(P3 q) { x0 = Math.Min(x0, q.X); x1 = Math.Max(x1, q.X); high = Math.Max(high, q.Z); }
                foreach (var q in L.Plates.Where(q => !q.Id.StartsWith("key", StringComparison.Ordinal))) { Take(q.O); Take(q.P(q.L, q.W, q.T)); }
                foreach (var a in Cleats) { Take(a.Heel); Take(End(a, a.Len, a.A, a.B)); }
                foreach (var a in L.Anchors) high = Math.Max(high, a.P.Z + a.Above);
                k = Math.Min(205 / (x1 - x0), 112 / high); cx = 125 - k * (x0 + x1) / 2; cy = 152; double left = Px(x0), right = Px(x1), bottom = 208, roof = 6;
                bool edge = Code == "V6"; double from = left - 14, to = right + 14; if (edge) { double e = Math.Sign(L.Anchors[0].P.X) * (Hx + P.D("ge")); if (e > 0) from = Px(e); else to = Px(e); }
                S.Rect(from, cy, to - from, 62, Grey, true, 0).Line(from, cy, to, cy, Concrete, 1.5); if (edge) { double e = from > 60 ? from : to; S.Line(e, cy, e, cy + 62, Concrete, 1.5); }
                if (L.GroutT > 0) { double a = L.Grout.Where((v, i) => i % 2 == 0).Min(), b = L.Grout.Where((v, i) => i % 2 == 0).Max(); S.Rect(Px(a), Py(L.GroutT), k * (b - a), k * L.GroutT, Concrete, true, 1); }
                double foot = L.Bottom is double z ? Py(z) : 218; S.Mem(Px(-Hx), roof, k * C.H, foot - roof, Kind);
                if (C.Open) S.MemLine(Px(-Hx + C.Tf), roof, Px(-Hx + C.Tf), foot, Kind).MemLine(Px(Hx - C.Tf), roof, Px(Hx - C.Tf), foot, Kind);
                if (Code == "V1" && L.Base != null) S.Rect(Px(L.Base.O.X), cy, k * L.Base.L, Math.Max(3, k * L.Base.T), Sketch.Plate, true);
                foreach (var q in L.Plates.Where(q => !(Code == "V1") && !q.Id.StartsWith("key", StringComparison.Ordinal)))
                {
                    if (!q.Upright) { double a = Math.Min(q.O.X, q.P(q.L, q.W, 0).X), b = Math.Max(q.O.X, q.P(q.L, q.W, 0).X); S.Rect(Px(a), Py(q.O.Z + q.T), k * (b - a), k * q.T, Sketch.Plate, true); continue; }
                    // the outline with its cut corners
                    var pts = new List<P3>(); foreach (var (u, v) in new[] { (false, false), (true, false), (true, true), (false, true) })
                    {
                        var cut = q.Cuts.FirstOrDefault(c => c.u == u && c.v == v); double du = u ? q.L : 0, dv = v ? q.W : 0; if (cut.cu < 1) { pts.Add(q.P(du, dv, 0)); continue; }
                        var a = q.P(du + (u ? -cut.cu : cut.cu), dv, 0); var b = q.P(du, dv + (v ? -cut.cv : cut.cv), 0); if (u == v) { pts.Add(b); pts.Add(a); } else { pts.Add(a); pts.Add(b); }
                        if (u == v && !u) { pts.RemoveRange(pts.Count - 2, 2); pts.Add(b); pts.Add(a); }
                    }
                    double wide = pts.Max(v => v.X) - pts.Min(v => v.X); if (wide < q.T + 1) S.Rect(Px(Math.Min(q.O.X, q.P(0, 0, q.T).X)), Py(q.Z1), Math.Max(2, k * q.T), k * (q.Z1 - q.Z0), Sketch.Plate, true);
                    else S.Poly(pts.SelectMany(v => new[] { Px(v.X), Py(v.Z) }).ToArray(), Sketch.Plate);
                }
                foreach (var a in Cleats)
                {
                    if (Math.Abs(a.Axis.Y) > 0.5) { Up(a.Heel, End(a, 0, a.A, a.T)); Up(a.Heel, End(a, 0, a.T, a.B)); } else Up(a.Heel, End(a, a.Len, a.A, 0));
                }
                foreach (var g in L.Anchors.GroupBy(a => Math.Round(a.P.X)))
                {
                    var a = g.First(); double x = Px(a.P.X), y = Py(a.P.Z), r = Math.Max(1.5, k * a.D / 2), w = Math.Max(4, k * X.Washer);
                    S.Line(x, y - Math.Max(8, k * a.Above), x, bottom - 6, Sketch.Bolt, 2 * r * 0.8).Solid(x - w, y - Math.Max(1.5, k * X.WasherT), 2 * w, Math.Max(1.5, k * X.WasherT), Sketch.Bolt).Solid(x - r * 1.7, y - Math.Max(6, k * (X.WasherT + X.An.M)), 3.4 * r, Math.Max(5, k * X.An.M), Sketch.Bolt);
                    if (X.LevelNut) S.Solid(x - w, Py(X.Grout) , 2 * w, 1.5, Sketch.Bolt).Solid(x - r * 1.7, Py(X.Grout) + 1.5, 3.4 * r, Math.Max(3, k * X.An.M), Sketch.Bolt);
                    if (X.Kind == Core.Families.AnchorKind.Plate) S.Solid(x - w, bottom - 8, 2 * w, 3, Sketch.Bolt);
                }
                foreach (var o in L.Bolts) if (Math.Abs(o.N.X) > 0.5) { double e = o.P.X - o.N.X * o.Grip; S.BoltH(Px(e), Px(o.P.X), Py(o.P.Z), 3); } else S.Dot(Px(o.P.X), Py(o.P.Z), 4, Sketch.Bolt);

                var last = L.Anchors.Count > 0 ? L.Anchors.OrderBy(a => a.P.X).Last() : null; var first = L.Anchors.Count > 0 ? L.Anchors.OrderBy(a => a.P.X).First() : null; var bp = L.Base; double side = right + 16;
                if (last != null) { V(Px(last.P.X) + Math.Max(16, k * X.Washer + 8), cy, bottom - 6, "hef", Px(last.P.X)); T(Px(first.P.X), Py(first.P.Z) - Math.Max(9, k * first.Above), Math.Max(14, Px(first.P.X) - 16), Py(first.P.Z) - Math.Max(9, k * first.Above) - 14, "anc"); }
                if (Code == "V1") { if (bp != null) V(side, cy, cy + Math.Max(3, k * bp.T), "tp", right); }
                else if (bp != null) { V(side, Py(bp.O.Z + bp.T), Py(bp.O.Z), "tp", right); V(side, Py(bp.O.Z), cy, "gth", right); }
                if (Code == "V5")
                {
                    var up = L.Plate("up0"); double b0 = Py(bp.O.Z + bp.T); V(side + 24, Py(up.Z1), b0, "hu", Px(up.L / 2)); double f = L.Bolts.Min(o => o.P.Z); V(left - 16, Py(f), b0, "zb", Px(-up.L / 2)); if (P.I("rows") > 1) V(left - 16, Py(f + P.D("pz")), Py(f), "pz", Px(-up.L / 2)); V(Px(Hx) + 10, foot, b0, "gap", Px(Hx));
                }
                else if (Cleats.Any())
                {
                    var a = Cleats.First(); double sg = Math.Sign(L.Anchors[0].P.X); bool right2 = sg > 0; double of = right2 ? left - 12 : right + 16; T(right2 ? right - 4 : left + 4, Py(a.T), right2 ? right + 16 : left - 12, Py(a.T) - 24, "angle");
                    if (L.Bottom != null) V(right2 ? Px(-Hx) - 12 : side, foot, cy, "gap", right2 ? Px(-Hx) : Px(Hx)); else H(Px(sg * Hx), Px(sg * (Hx + P.D("ge"))), cy + 40, "ge", cy);
                    if (L.Bolts.Count > 0) { double f = L.Bolts.Min(o => o.P.Z), bx = Px(-sg * Hx) - sg * 34; V(bx, Py(f), cy, "zb", Px(0)); if (P.I("rows") > 1) V(bx, Py(f + P.D("pz")), Py(f), "pz", Px(0)); }
                }
                if (L.Bolts.Count > 0) { var o = L.Bolts.OrderBy(v => v.P.Z).Last(); T(Px(o.P.X), Py(o.P.Z), Px(o.P.X) + 26, Py(o.P.Z) - 24, "bolt"); }
                double bz = bp == null ? cy : Py(bp.O.Z + bp.T);
                var rib = L.Plates.FirstOrDefault(q => q.Role == Role.Rib); if (rib != null) V(side + (Has("tch") ? 0 : 26), Py(rib.Z1), bz, "hr", right);
                var chair = L.Plates.FirstOrDefault(q => q.Id == "chair0"); if (chair != null) V(side, Py(chair.O.Z + chair.T), Py(chair.O.Z), "tch", right);
                var trav = L.Plates.FirstOrDefault(q => q.Id == "trav0"); if (trav != null) V(left - 18, Py(trav.Z1), bz, "hv", left);
                // welds
                if (P.B("welds"))
                {
                    double q = Math.Max(5, k * X.Kf); if (Code != "V2" && Code != "V4" && Code != "V5") foreach (var i in new[] { -1, 1 }) S.Weld(Px(i * Hx), foot, i * q, -q);
                    if (Code == "V2" || Code == "V4") { var a = Cleats.First(); double i = Math.Sign(a.DirB.X); S.Weld(Px(i * Hx), Py(a.A), i * q, -q); T(Px(i * Hx) + i * 3, Py(a.A) - 2, Px(i * Hx) + i * 26, Py(a.A) - 22, "kf"); }
                    else T(Px(Hx) + 3, foot - 3, Px(Hx) + 20, foot - (Has("hr") ? 0.6 * k * P.D("hr") + 26 : 34), "kf");
                    if (Has("kfr")) { var w = L.Welds.Where(v => v.What != "column" && v.Host == "base" && Math.Abs(v.Dir.X) > 0.9).OrderBy(v => v.Start.X).FirstOrDefault(); if (w != null) { double x = Px(w.Start.X + w.Dir.X * w.Len * (w.Dir.X > 0 ? 0.25 : 0.75)); T(x, bz - 2, left - 6, bz - 30, "kfr"); } }
                }
                return S;
            }
            void Up(P3 a, P3 b) => S.Rect(Px(Math.Min(a.X, b.X)), Py(Math.Max(a.Z, b.Z)), Math.Max(2, k * Math.Abs(a.X - b.X)), Math.Max(2, k * Math.Abs(a.Z - b.Z)), Sketch.Plate, true);
        }
    }
}

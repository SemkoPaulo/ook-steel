using System;
using System.Collections.Generic;
using System.Linq;
using Ook.Steel.Core;
using Ook.Steel.Core.Storage;
using Ook.Steel.Core.UI;
using P3 = Ook.Steel.Core.UI.Iso.P3;

namespace Ook.Steel.BeamBeam
{
    /// <summary>Dimension sketches of the joints (front, top, side), drawn from the same parts list as the model with the automatic sizes of these members. The layout says
    /// which size is measured where (Dims, Tags); here they get their places round the picture.</summary>
    public static class JointSketches
    {
        static readonly P3 Ex = new P3(1, 0, 0), Ey = new P3(0, 1, 0), Ez = new P3(0, 0, 1);

        /// <summary>Usual members for a type without picked ones.</summary>
        public static JointData Typical(string code)
        {
            Sec I(double h, double b, double tw, double tf, double r) => new Sec { S = Shape.I, H = h, B = b, Tw = tw, Tf = tf, TfTip = tf, R = r, Web0 = -tw / 2, Web1 = tw / 2 }; Sec Q(double a, double t) => new Sec { S = Shape.Q, H = a, B = a, Wall = t, Cr = 2 * t };
            var u = new Sec { S = Shape.U, H = 120, B = 55, Tw = 7, Tf = 9, TfTip = 8, R = 9, Web0 = -27.5, Web1 = -20.5 }; Sec m = I(400, 180, 8.6, 13.5, 21), s = I(300, 150, 7.1, 10.7, 15);
            if (code == "G8") m = Q(200, 8); if (code == "N1") { m = I(300, 150, 7.1, 10.7, 15); s = I(114, 120, 5, 8, 12); } if (code[0] == 'Q') { m = Q(100, 5); s = code == "Q3" ? Q(80, 5) : code == "Q7" ? u : Q(100, 5); } if (code == "G7" || code == "M2") s = I(240, 120, 6.2, 9.8, 15); if (code == "G8") s = I(200, 100, 5.6, 8.5, 12);
            Bar B(Sec c, P3 p, P3 a, P3 d, double t0, double t1, bool post = false) => new Bar { C = c, P = p, A = a, D = d, W = a.Cross(d), T0 = t0, T1 = t1, Post = post, Src = new object() };
            var deep = new Sec { S = Shape.U, H = 200, B = 80, Tw = 6, Tf = 11, TfTip = 11, R = 13, Web0 = -40, Web1 = -34 }; if (JointRules.Purlin(code)) { m = I(300, 150, 7.1, 10.7, 15); s = code == "L6" ? Q(100, 5) : deep; }
            double z = m.H / 2 - s.H / 2; bool ends = code == "Q5", over = JointRules.Lies(code); if (over) z = m.H / 2 + s.H / 2 + (code == "L5" || code == "L6" ? 10 : 0); if (code == "L3") z = -m.H / 2 - s.H / 2;
            if (code == "Q7") { var b = B(u, new P3(0, m.B / 2 + u.B / 2, 0), Ex, Ez, -1500, 1500); b.W = Ey; return JointData.Of(code, B(m, new P3(0, 0, 0), Ez, Ex, -1500, 1500, true), b); }
            if (code == "N1") return JointData.Of(code, B(m, new P3(0, 0, 0), Ey, Ez, -2000, 2000), B(s, new P3(0, 0, 0), Ez, Ey, m.H / 2, 3000, true));
            var main = B(m, new P3(0, 0, 0), Ey, Ez, ends ? 0 : -2000, 2000); var beam = B(s, new P3(0, 0, z), Ex, Ez, over && code != "L2" || code == "L3" ? -2000 : code == "L2" ? 5 : 0, 2000);
            return JointData.Of(code, main, beam, code[0] == 'M' || code == "L2" ? B(s, new P3(0, 0, z), Ex * -1, Ez, code == "L2" ? 5 : 0, 2000) : null);
        }

        /// <summary>typed: the values of the window, for the ticks that change the picture (Redraw).</summary>
        public static IList<(string name, Sketch sketch)> Of(string code, JointData d, ParamSet typed = null)
        {
            d = d ?? Typical(code); var p = JointRules.Defaults(code, d); if (typed != null && typed.B("bl2")) p.Set("bl2", true); var x = JointRules.Of(code, d, p); var l = x.Make(); var fields = JointRules.Fields(code, d);
            var syms = new Dictionary<string, string>(); foreach (var f in fields.Where(f => f.Sym != "" && f.Applies(fields, p))) if (!syms.ContainsKey(f.Key)) syms[f.Key] = f.Sym;
            var res = new List<(string, Sketch)>(); var done = new HashSet<string>();
            // every size once, in the view that shows it best: the views are taken in the order of the number of their sizes
            var views = new[] { 0, 1, 2 }.Select(v => (v, n: l.Dims.Where(q => q.view == v).Select(q => q.key).Concat(l.Tags.Where(q => q.view == v).Select(q => q.key)).Where(syms.ContainsKey).Distinct().ToList())).Where(v => v.n.Count > 0).ToList();
            var names = Math.Abs(x.J.Up.X) > 0.7 ? new[] { "Side", "Front", "Top" } : Math.Abs(x.J.Up.Y) > 0.7 ? new[] { "Top", "Front", "Side" } : new[] { "Front", "Top", "Side" };
            foreach (var v in views) if (v.n.Any(k => !done.Contains(k)))
            {
                if (l.Bolts.Count > 0 && syms.ContainsKey("bolt") && !v.n.Contains("bolt") && (l.Bolts.Any(b => Seen(v.v, b.N)) || v.v == views[views.Count - 1].v)) { var b = l.Bolts.FirstOrDefault(o => Seen(v.v, o.N)) ?? l.Bolts[0]; l.Tags.Add((v.v, "bolt", b.P)); }
                var s = new Draw { J = x.J, X = x, L = l, Syms = syms, View = v.v, Done = done }.Make(); res.Add((names[v.v], s)); }
            return res; bool Seen(int view, P3 n) => Math.Abs(view == 0 ? n.Y : view == 1 ? n.Z : n.X) > 0.9;
        }

        sealed class Draw
        {
            public Joint J; public JBuilder X; public JLayout L; public Dictionary<string, string> Syms; public int View; public HashSet<string> Done;
            readonly Sketch S = Sketch.Plain(); double k, cx, cy, x0, x1, y0, y1; const double L0 = 58, R0 = 262, T0 = 46, B0 = 176;   // the picture itself; the rest is for the sizes
            /// <summary>Position in the view and depth: larger is nearer to the eye.</summary>
            (double x, double y, double z) Flat(P3 p) => Math.Abs(J.Up.X) > 0.7 && View != 2 ? (View == 0 ? p.Z : p.Y, p.X * Math.Sign(J.Up.X), View == 0 ? -p.Y : p.Z)   // a post on a beam or under it stands upright
                : Math.Abs(J.Up.Y) > 0.7 && View == 2 ? (p.Z, p.Y * Math.Sign(J.Up.Y), p.X) : J.Up.Y < -0.7 && View == 1 ? (p.X, -p.Y, -p.Z) : View == 0 ? (p.X, p.Z, -p.Y) : View == 1 ? (p.X, p.Y, p.Z) : (p.Y, p.Z, p.X);
            double Px(double x) => cx + k * x; double Py(double y) => cy - k * y;

            sealed class Part { public P3[] C; public MemberKind? Kind; public double Depth; }
            /// <summary>Corners of a box from a point along three directions.</summary>
            static P3[] Box(P3 o, P3 u, P3 v, P3 w) => new[] { o, o + u, o + v, o + w, o + u + v, o + u + w, o + v + w, o + u + v + w };

            public Sketch Make()
            {
                // the window: the parts and what is measured, with a little of the members
                x0 = y0 = 1e9; x1 = y1 = -1e9; void Take(P3 q) { var (a, b, _) = Flat(q); x0 = Math.Min(x0, a); x1 = Math.Max(x1, a); y0 = Math.Min(y0, b); y1 = Math.Max(y1, b); }
                foreach (var q in L.Plates) if (q.Id != "x") foreach (var c in Box(q.O, q.U * q.L, q.V * q.W, q.N * q.T)) Take(c); foreach (var a in L.Angles) foreach (var c in Box(a.Heel, a.Axis * a.Len, a.DirA * a.A, a.DirB * a.B)) Take(c);
                foreach (var d in L.Dims.Where(d => d.view == View && Syms.ContainsKey(d.key))) { Take(d.a); Take(d.b); } foreach (var t in L.Tags.Where(t => t.view == View && Syms.ContainsKey(t.key))) Take(t.at); foreach (var b in L.Bolts) { Take(b.P); Take(b.P - b.N * b.Grip); } foreach (var w in L.Welds) Take(w.Start);
                // the section of the member that is seen from its end is shown whole
                foreach (var b in new[] { J.M, J.S }) { var (a, c, z) = Flat(b.A); if (Math.Abs(z) > 0.9) foreach (var v in new[] { -1, 1 }) foreach (var w in new[] { -1, 1 }) Take(b.At(0, v * b.C.H / 2, w * b.C.B / 2)); }
                double least = Math.Max(J.S.C.H, J.S.C.B) * 1.3, mx = (x0 + x1) / 2, my = (y0 + y1) / 2; if (x1 - x0 < least && y1 - y0 < least) { x0 = Math.Min(x0, mx - least * 0.75); x1 = Math.Max(x1, mx + least * 0.75); y0 = Math.Min(y0, my - least / 2); y1 = Math.Max(y1, my + least / 2); }
                double pad = 0.06 * Math.Max(x1 - x0, y1 - y0) + 8; x0 -= pad; x1 += pad; y0 -= pad; y1 += pad; k = Math.Min((R0 - L0) / (x1 - x0), (B0 - T0) / (y1 - y0)); cx = (L0 + R0) / 2 - k * (x0 + x1) / 2; cy = (T0 + B0) / 2 + k * (y0 + y1) / 2;

                var parts = new List<Part>(); Member(parts, J.M, 0, J.M.C.S == Shape.Q ? MemberKind.ColumnSquareTube : MemberKind.ColumnI); Member(parts, J.S, 1, Kind(J.S.C)); if (J.S2 != null) Member(parts, J.S2, 2, Kind(J.S2.C));
                foreach (var p in parts.OrderBy(p => p.Depth)) { var h = Hull(p.C.Select(Flat).Select(q => (q.x, q.y)).ToList()); h = Clip(h); if (h.Count < 3) continue; var (f, l) = Sketch.MemberColors(p.Kind.Value); S.MemPoly(h.SelectMany(q => new[] { Px(q.x), Py(q.y) }).ToArray(), f, l); }
                foreach (var a in L.Angles) { Steel(Box(a.Heel, a.Axis * a.Len, a.DirA * a.A, a.DirB * a.T)); Steel(Box(a.Heel, a.Axis * a.Len, a.DirB * a.B, a.DirA * a.T)); }
                foreach (var q in L.Plates) Plate(q);
                foreach (var b in L.Bolts) { var (a, c, _) = Flat(b.P); var (e, f, _) = Flat(b.P - b.N * b.Grip); double r = Math.Max(2.2, Math.Min(4.5, k * b.D / 2)); if (Math.Abs(e - a) + Math.Abs(f - c) < 0.5) S.Dot(Px(a), Py(c), r, Sketch.Bolt); else if (Math.Abs(f - c) < 0.5) S.BoltH(Px(a), Px(e), Py(c), r); else if (Math.Abs(e - a) < 0.5) S.BoltV(Px(a), Py(c), Py(f), r); else S.Line(Px(a), Py(c), Px(e), Py(f), Sketch.Bolt, r); }
                foreach (var w in L.Welds.Where(w => Math.Abs(Flat(w.Dir).z) > 0.9)) { var (a, b, _) = Flat(w.Start); double g = Math.Max(4, k * w.Leg); var (nx, ny, _) = Flat(w.N); var (sx, sy, _) = Flat(w.Side); if (Math.Abs(nx) > 0.9 && Math.Abs(sy) > 0.9) S.Weld(Px(a), Py(b), g * Math.Sign(nx), -g * Math.Sign(sy)); else if (Math.Abs(ny) > 0.9 && Math.Abs(sx) > 0.9) S.Weld(Px(a), Py(b), g * Math.Sign(sx), -g * Math.Sign(ny)); }
                Sizes(); return S;
            }
            static MemberKind Kind(Sec c) => c.S == Shape.I ? MemberKind.BeamI : c.S == Shape.U ? MemberKind.BeamChannel : MemberKind.BeamTube;

            // ---------------- members ----------------
            void Member(List<Part> parts, Bar b, int no, MemberKind kind)
            {
                var c = b.C; double far = 3 * Math.Max(x1 - x0, y1 - y0) + 500; bool cut = L.Trims.Any(t => t.bar == no); double a0 = Math.Max(b.T0, -far), a1 = Math.Min(b.T1, far); if (cut) foreach (var t in L.Trims.Where(t => t.bar == no)) if (b.A.Dot(t.n) > 0) a1 = far; else a0 = -far;
                double End(double v, double w, bool hi) { double e = hi ? a1 : a0; foreach (var t in L.Trims.Where(t => t.bar == no)) { double s = b.A.Dot(t.n); if (s > 0 == hi) { double q = (t.p - b.At(0, v, w)).Dot(t.n) / s; e = hi ? Math.Min(e, q) : Math.Max(e, q); } } return e; }
                void Add(double v0, double v1, double w0, double w1)
                {
                    // a notch: the strip above it starts further in
                    double vc = (v0 + v1) / 2; foreach (var n in L.Notches.Where(n => n.bar == no))
                    {
                        double up = n.n.Dot(b.D), inner = b.Reach((n.p + n.dir * n.len).X, vc), e = (n.p - b.At(inner, 0, 0)).Dot(n.n) * up; bool hi = up > 0; if (hi ? v1 <= e : v0 >= e) continue;
                        if (hi ? v0 >= e - 0.5 : v1 <= e + 0.5) { Piece(v0, v1, w0, w1, inner, double.NaN); return; }
                        if (hi) { Piece(e, v1, w0, w1, inner, double.NaN); v1 = e; } else { Piece(v0, e, w0, w1, inner, double.NaN); v0 = e; }
                    }
                    Piece(v0, v1, w0, w1, double.NaN, double.NaN);
                }
                void Piece(double v0, double v1, double w0, double w1, double from, double _)
                {
                    var pts = new List<P3>(); foreach (var v in new[] { v0, v1 }) foreach (var w in new[] { w0, w1 }) foreach (var hi in new[] { false, true }) { double e = End(v, w, hi); if (!hi && !double.IsNaN(from)) e = from; pts.Add(b.At(e, v, w)); }
                    parts.Add(new Part { C = pts.ToArray(), Kind = kind, Depth = pts.Max(q => Flat(q).z) });
                }
                double h = c.H / 2, g = c.B / 2;
                if (c.S == Shape.Q) { double t = c.Wall; Add(-h, -h + t, -g, g); Add(h - t, h, -g, g); Add(-h, h, -g, -g + t); Add(-h, h, g - t, g); return; }
                Add(-h, -h + c.Tf, -g, g); Add(h - c.Tf, h, -g, g); Add(-h + c.Tf, h - c.Tf, c.Web0, c.Web1);
            }
            static List<(double x, double y)> Hull(List<(double x, double y)> p)
            {
                p = p.OrderBy(q => q.x).ThenBy(q => q.y).ToList(); double Cr((double x, double y) o, (double x, double y) a, (double x, double y) b) => (a.x - o.x) * (b.y - o.y) - (a.y - o.y) * (b.x - o.x); var h = new List<(double x, double y)>();
                foreach (var pass in new[] { p, Enumerable.Reverse(p).ToList() }) { int start = h.Count; foreach (var q in pass) { while (h.Count >= start + 2 && Cr(h[h.Count - 2], h[h.Count - 1], q) <= 1e-9) h.RemoveAt(h.Count - 1); h.Add(q); } h.RemoveAt(h.Count - 1); } return h;
            }
            List<(double x, double y)> Clip(List<(double x, double y)> p)
            {
                double u0 = Math.Min(x0, (L0 - 26 - cx) / k), u1 = Math.Max(x1, (R0 + 26 - cx) / k), w0 = Math.Min(y0, (cy - B0 - 8) / k), w1 = Math.Max(y1, (cy - T0 + 8) / k);
                foreach (var f in new Func<(double x, double y), double>[] { q => q.x - u0, q => u1 - q.x, q => q.y - w0, q => w1 - q.y })
                {
                    var r = new List<(double x, double y)>(); for (int i = 0; i < p.Count; i++) { var a = p[i]; var b = p[(i + 1) % p.Count]; double da = f(a), db = f(b); if (da >= 0) r.Add(a); if (da >= 0 != db >= 0) { double s = da / (da - db); r.Add((a.x + (b.x - a.x) * s, a.y + (b.y - a.y) * s)); } } p = r; if (p.Count == 0) break;
                }
                return p;
            }

            // ---------------- parts ----------------
            void Steel(P3[] c) { var h = Hull(c.Select(Flat).Select(q => (q.x, q.y)).ToList()); if (h.Count >= 3) Red(h); }
            void Red(List<(double x, double y)> h)
            {
                double a = h.Min(q => q.x), b = h.Max(q => q.x), c = h.Min(q => q.y), d = h.Max(q => q.y); bool box = h.Count == 4 && h.All(q => (Math.Abs(q.x - a) < 0.01 || Math.Abs(q.x - b) < 0.01) && (Math.Abs(q.y - c) < 0.01 || Math.Abs(q.y - d) < 0.01));
                if (box) S.Rect(Px(a), Py(d), Math.Max(2, k * (b - a)), Math.Max(2, k * (d - c)), Sketch.Plate, true); else S.Poly(h.SelectMany(q => new[] { Px(q.x), Py(q.y) }).ToArray(), Sketch.Plate);
            }
            void Plate(PPlate q)
            {
                if (Math.Abs(Flat(q.N).z) < 0.9) { Steel(Box(q.O, q.U * q.L, q.V * q.W, q.N * q.T)); return; }
                // seen from its face: the outline with cut corners, planes and slots
                (double a, double b) At(P3 r) { var d = r - q.O; return (d.Dot(q.U), d.Dot(q.V)); } (double a, double b) To(P3 v) => (v.Dot(q.U), v.Dot(q.V));
                var pts = new List<(double x, double y)>(); void Corner(bool u, bool v)
                {
                    double a = u ? q.L : 0, b = v ? q.W : 0; var c = q.Cuts.FirstOrDefault(z => z.u == u && z.v == v); var alongU = (a + (u ? -c.cu : c.cu), b); var alongV = (a, b + (v ? -c.cv : c.cv)); if (c.cu < 0.5) { pts.Add((a, b)); return; }
                    if (u == v) { pts.Add(u ? alongV : alongV); pts.Add(alongU); } else { pts.Add(alongU); pts.Add(alongV); }
                }
                Corner(false, false); Corner(true, false); Corner(true, true); Corner(false, true);
                foreach (var (p, n) in q.Planes) { var o = At(p); var m = To(n); var r = new List<(double x, double y)>(); double F((double x, double y) z) => (o.a - z.x) * m.a + (o.b - z.y) * m.b; for (int i = 0; i < pts.Count; i++) { var a = pts[i]; var b = pts[(i + 1) % pts.Count]; double da = F(a), db = F(b); if (da >= 0) r.Add(a); if (da >= 0 != db >= 0) { double s = da / (da - db); r.Add((a.x + (b.x - a.x) * s, a.y + (b.y - a.y) * s)); } } if (r.Count > 2) pts = r; }
                foreach (var (p, n, dir, len, h) in q.Slots)
                {
                    // the slot takes a corner of the plate: its outline goes in to the inner corner of the slot instead
                    var o = At(p); var d = To(dir); var m = To(n); int i = Enumerable.Range(0, pts.Count).OrderByDescending(z => (pts[z].x - o.a) * d.a + (pts[z].y - o.b) * d.b + (pts[z].x - o.a) * m.a + (pts[z].y - o.b) * m.b).First();
                    (double x, double y) Hit((double x, double y) from, (double x, double y) to, (double a, double b) f) { double u = (from.x - o.a) * f.a + (from.y - o.b) * f.b, v = (to.x - o.a) * f.a + (to.y - o.b) * f.b, s = Math.Abs(u - v) < 1e-9 ? 0 : u / (u - v); s = Math.Max(0, Math.Min(1, s)); return (from.x + (to.x - from.x) * s, from.y + (to.y - from.y) * s); }
                    var c = pts[i]; var before = pts[(i - 1 + pts.Count) % pts.Count]; var after = pts[(i + 1) % pts.Count]; bool firstUp = Math.Abs((before.x - c.x) * m.a + (before.y - c.y) * m.b) > Math.Abs((before.x - c.x) * d.a + (before.y - c.y) * d.b);
                    var one = Hit(c, before, firstUp ? m : d); var two = Hit(c, after, firstUp ? d : m); pts.RemoveAt(i); pts.InsertRange(i, new[] { one, (o.a, o.b), two });
                }
                S.Poly(pts.SelectMany(z => { var f = Flat(q.P(z.x, z.y, 0)); return new[] { Px(f.x), Py(f.y) }; }).ToArray(), Sketch.Plate);
            }

            // ---------------- sizes ----------------
            void Sizes()
            {
                var taken = new List<(bool flat, bool first, int level, double a, double b)>(); double mx = (Px(x0) + Px(x1)) / 2, my = (Py(y0) + Py(y1)) / 2; double top = Math.Min(Py(y1), T0 + 6), low = Math.Max(Py(y0), B0 - 6), left = Px(x0), right = Px(x1);
                foreach (var g in L.Dims.Where(d => d.view == View && Syms.ContainsKey(d.key) && !Done.Contains(d.key)).GroupBy(d => d.key).ToList())
                {
                    var d = g.First(); var (ax, ay, _) = Flat(d.a); var (bx, by, _) = Flat(d.b); double u0 = Px(Math.Min(ax, bx)), u1 = Px(Math.Max(ax, bx)), w0 = Py(Math.Max(ay, by)), w1 = Py(Math.Min(ay, by)); if (u1 - u0 < 0.6 && w1 - w0 < 0.6) continue; Done.Add(g.Key);
                    if (u1 - u0 >= w1 - w0)
                    {
                        bool up = (w0 + w1) / 2 < my; int n = Level(true, up, u0 - 14, u1 + 14); if (n > 2) { up = !up; n = Level(true, up, u0 - 14, u1 + 14); } taken.Add((true, up, n, u0 - 14, u1 + 14));
                        S.DimH(u0, u1, up ? Math.Max(10, top - 6 - 13 * n) : Math.Min(214, low + 14 + 13 * n), g.Key, Syms[g.Key], up ? w0 : w1);
                    }
                    else
                    {
                        bool west = (u0 + u1) / 2 < mx; int n = Level(false, west, w0 - 7, w1 + 7); if (n > 1) { bool other = !west; int m = Level(false, other, w0 - 7, w1 + 7); if (m < n) { west = other; n = m; } } taken.Add((false, west, n, w0 - 7, w1 + 7));
                        S.DimV(west ? Math.Max(8, left - 30 - 24 * n) : Math.Min(300, right + 12 + 24 * n), w0, w1, g.Key, Syms[g.Key], west ? u0 : u1);
                    }
                }
                int Level(bool flat, bool first, double a, double b) { for (int n = 0; ; n++) if (!taken.Any(t => t.flat == flat && t.first == first && t.level == n && t.a < b && a < t.b)) return n; }
                // thicknesses, legs, bolt and angle sizes: a leader from the part to a free place round the picture
                var spots = new List<(double x, double y)>();
                foreach (var g in L.Tags.Where(t => t.view == View && Syms.ContainsKey(t.key) && !Done.Contains(t.key)).GroupBy(t => t.key).ToList())
                {
                    Done.Add(g.Key); var (ax, ay, _) = Flat(g.First().at); double x = Px(ax), y = Py(ay), best = 1e9; var at = (x: x + 24, y: y - 24);
                    for (int i = 0; i < 24; i++) foreach (var r in new[] { 26.0, 38, 52 })
                    {
                        double a = i * Math.PI / 12, u = x + r * Math.Cos(a), v = y - r * Math.Sin(a); if (u < 30 || u > 296 || v < 10 || v > 212) continue; double away = Math.Max(Math.Abs(u - mx) / (right - left), Math.Abs(v - my) / (low - top)), c = r * 0.4 - 30 * away; if (Math.Abs(Math.Cos(a)) < 0.2 || Math.Abs(Math.Sin(a)) < 0.2) c += 12;
                        foreach (var s in spots) { double q = Math.Abs(s.x - u) / 40 + Math.Abs(s.y - v) / 13; if (q < 1.6) c += 60 * (1.6 - q); }
                        foreach (var t in taken) { double line = t.flat ? t.first ? top - 6 - 13 * t.level : low + 14 + 13 * t.level : t.first ? left - 30 - 24 * t.level : right + 12 + 24 * t.level; if (t.flat ? Math.Abs(v - line) < 10 && u > t.a - 14 && u < t.b + 14 : Math.Abs(u - line) < 20 && v > t.a && v < t.b) c += 45; }
                        foreach (var b in L.Bolts) { var (p, q, _) = Flat(b.P); if (Math.Abs(Px(p) - u) < 14 && Math.Abs(Py(q) - v) < 9) c += 20; }
                        if (c < best) { best = c; at = (u, v); }
                    }
                    spots.Add(at); S.Tag(x, y, at.x, at.y, g.Key, Syms[g.Key]);
                }
            }
        }
    }
}

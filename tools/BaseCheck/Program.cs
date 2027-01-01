// Checks all column bases outside Revit: automatic sizes on many sections, then the parts of the layout against each other
// (overlaps, welds that touch nothing). dotnet build -p:OokDll=<Ook.Steel.dll of 2027>; run: BaseCheck [code] [section] [-v]
using System; using System.Collections.Generic; using System.Linq;
using Ook.Steel.ColumnBase; using Ook.Steel.Core; using Ook.Steel.Core.Families; using Ook.Steel.Core.Storage; using P3 = Ook.Steel.Core.UI.Iso.P3;

class Body { public string Name; public double[] Box; public Func<P3, bool> In; public object Src; }
static class Program
{
    static Sec I(double h, double b, double tw, double tf, double r) => new Sec { S = Shape.I, H = h, B = b, Tw = tw, Tf = tf, TfTip = tf, R = r, Web0 = -tw / 2, Web1 = tw / 2 };
    static Sec Ch(double h, double b, double tw, double tf, double r, double tip) => new Sec { S = Shape.U, H = h, B = b, Tw = tw, Tf = tf, TfTip = tip, R = r, Web0 = -b / 2, Web1 = -b / 2 + tw };
    static Sec Q(double h, double b, double t) => new Sec { S = Shape.Q, H = h, B = b, Wall = t, Cr = t > 6 ? 2.5 * t : 2 * t };
    static Sec O(double d, double t) => new Sec { S = Shape.O, H = d, B = d, Wall = t };
    static readonly (string, Sec)[] All = {
        ("IPE100", I(100,55,4.1,5.7,7)), ("IPE160", I(160,82,5,7.4,9)), ("HEA100", I(96,100,5,8,12)), ("HEA140", I(133,140,5.5,8.5,12)), ("HEB140", I(140,140,7,12,12)), ("HEB200", I(200,200,9,15,18)), ("IPE300", I(300,150,7.1,10.7,15)), ("HEA300", I(290,300,8.5,14,27)),  ("30K1", I(298,299,9,14,18)), ("HEB400", I(400,300,13.5,24,27)), ("IPE600", I(600,220,12,19,24)), ("HEA800", I(790,300,15,28,30)),
        ("UPN80", Ch(80,45,6,8,8,6.6)), ("UPN100", Ch(100,50,6,8.5,8.5,6.8)), ("UPN140", Ch(140,60,7,10,10,8)), ("UPE200", Ch(200,80,6,11,13,11)), ("UPN300", Ch(300,100,10,16,16,12)),
        ("SHS60x4", Q(60,60,4)), ("SHS80x5", Q(80,80,5)), ("SHS100x5", Q(100,100,5)), ("RHS150x100x6", Q(150,100,6)), ("SHS150x8", Q(150,150,8)), ("RHS100x200x8", Q(200,100,8)), ("SHS200x10", Q(200,200,10)), ("SHS300x10", Q(300,300,10)), ("SHS400x16", Q(400,400,16)),
        ("CHS76x4", O(76.1,4)), ("CHS114x5", O(114.3,5)), ("CHS168x8", O(168.3,8)), ("CHS219x8", O(219.1,8)), ("CHS323x10", O(323.9,10)), ("CHS508x12", O(508,12)) };

    static Body Prism(string n, P3 o, P3 u, P3 v, P3 w, double l, double b, double t, Func<double, double, bool> cut = null, object src = null)
    {
        double[] box = { 1e9, -1e9, 1e9, -1e9, 1e9, -1e9 };
        foreach (var a in new[] { 0, l }) foreach (var c in new[] { 0, b }) foreach (var e in new[] { 0, t }) { var q = o + u * a + v * c + w * e; box[0] = Math.Min(box[0], q.X); box[1] = Math.Max(box[1], q.X); box[2] = Math.Min(box[2], q.Y); box[3] = Math.Max(box[3], q.Y); box[4] = Math.Min(box[4], q.Z); box[5] = Math.Max(box[5], q.Z); }
        return new Body { Name = n, Box = box, Src = src, In = p => { var d = p - o; double x = d.Dot(u), y = d.Dot(v), z = d.Dot(w); return x > 0 && x < l && y > 0 && y < b && z > 0 && z < t && (cut == null || !cut(x, y)); } };
    }
    static Body Rod(string n, P3 a, P3 axis, double r, double len, object src = null, double inner = 0)
    {
        var b = a + axis * len; double[] box = { Math.Min(a.X, b.X) - r, Math.Max(a.X, b.X) + r, Math.Min(a.Y, b.Y) - r, Math.Max(a.Y, b.Y) + r, Math.Min(a.Z, b.Z) - r, Math.Max(a.Z, b.Z) + r };
        return new Body { Name = n, Box = box, Src = src, In = p => { var d = p - a; double z = d.Dot(axis); if (z <= 0 || z >= len) return false; var c = d - axis * z; double q = c.Dot(c); return q < r * r && q >= inner * inner; } };
    }
    static double Common(Body a, Body b)
    {
        var x = new double[6]; for (int i = 0; i < 6; i += 2) { x[i] = Math.Max(a.Box[i], b.Box[i]); x[i + 1] = Math.Min(a.Box[i + 1], b.Box[i + 1]); if (x[i + 1] - x[i] < 0.02) return 0; }
        const int n = 14; int k = 0; for (int i = 0; i < n; i++) for (int j = 0; j < n; j++) for (int m = 0; m < n; m++) { var p = new P3(x[0] + (x[1] - x[0]) * (i + .5) / n, x[2] + (x[3] - x[2]) * (j + .5) / n, x[4] + (x[5] - x[4]) * (m + .5) / n); if (a.In(p) && b.In(p)) k++; }
        return (x[1] - x[0]) * (x[3] - x[2]) * (x[5] - x[4]) * k / (n * n * n);
    }
    static Body Square(string id, PAnchor a, P3 p, double half, double t) { P3 u = a.Hook, v = Z.Cross(u); return Prism(id, p - u * half - v * half, u, v, Z, 2 * half, 2 * half, t); }
    static readonly P3 X = new P3(1, 0, 0), Y = new P3(0, 1, 0), Z = new P3(0, 0, 1);

    static List<string> Geometry(string code, Sec c, ParamSet p, Builder b, Layout l)
    {
        var bad = new List<string>(); var steel = new List<Body>(); double z0 = l.Bottom ?? -500, h = 1500;
        if (c.S == Shape.O) steel.Add(Rod("column", new P3(0, 0, z0), Z, c.H / 2, h, null, c.H / 2 - c.Wall));
        else if (c.S == Shape.Q) { var o = c.Rects()[0]; double w = c.Wall, r = c.Cr; steel.Add(Prism("column", new P3(o[0], o[2], z0), X, Y, Z, c.H, c.B, h, (x, y) => x > w && x < c.H - w && y > w && y < c.B - w || Corner(x, y, c.H, c.B, r))); }
        else { int k = 0; foreach (var r in c.Rects()) { double cx = (r[0] + r[1]) / 2; int kk = k++; steel.Add(Prism("column", new P3(r[0], r[2], z0), X, Y, Z, r[1] - r[0], r[3] - r[2], h, kk == 2 ? null : (x, y) => { double yy = y + r[2], s = yy > c.Web1 ? yy - c.Web1 : yy < c.Web0 ? c.Web0 - yy : 0, t = c.TfAt(s); return kk == 0 ? x > t : (r[1] - r[0]) - x > t; })); } }
        foreach (var q in l.Plates) steel.Add(Prism(q.Id, q.O, q.U, q.V, q.N, q.L, q.W, q.T, (x, y) => q.Cuts.Any(k => (k.u ? q.L - x : x) / k.cu + (k.v ? q.W - y : y) / k.cv < 1) || q.Round && Math.Pow(x - q.L / 2, 2) + Math.Pow(y - q.L / 2, 2) > q.L * q.L / 4, q));
        foreach (var a in l.Angles) { steel.Add(Prism(a.Id, a.Heel, a.Axis, a.DirA, a.DirB, a.Len, a.A, a.T, null, a)); steel.Add(Prism(a.Id, a.Heel, a.Axis, a.DirB, a.DirA, a.Len, a.B, a.T, null, a)); }
        for (int i = 0; i < steel.Count; i++) for (int j = 0; j < i; j++) if (steel[i].Name != steel[j].Name) { double v = Common(steel[i], steel[j]); if (v > 50) bad.Add($"{steel[j].Name} / {steel[i].Name} overlap {v:0} mm3"); }
        var fixings = new List<Body>(); int n = 0;
        foreach (var a in l.Anchors)
        {
            string id = "anchor" + n++; var hostOk = new Func<Body, bool>(s => s.Src is PPlate pl && !pl.Upright && !pl.Id.StartsWith("key") || s.Src is PAngle an && an.Id == a.Host);
            foreach (var s in steel.Where(s => !hostOk(s))) if (Common(s, Rod(id, a.P - Z * a.Below, Z, b.Dia / 2.0, a.Below + a.Above)) > 50) bad.Add($"{id} rod / {s.Name}");
            var up = new List<Body> { b.Drilled ? Rod(id, a.P, Z, b.Washer, b.WasherT) : Square(id, a, a.P, b.Washer, b.WasherT), Rod(id, a.P, Z, b.An.E / 2, a.Above) };
            if (b.LevelNut) up.Add(Rod(id, new P3(a.P.X, a.P.Y, b.Grout - b.An.H - b.An.M), Z, b.An.D2 / 2, b.An.H + b.An.M));
            if (b.Kind == AnchorKind.Plate) up.Add(Square(id, a, a.P - Z * (a.Below + b.An.EndT), b.An.End / 2, b.An.EndT));
            fixings.AddRange(up); if (b.LevelNut && b.Grout - b.An.H - b.An.M < 0) bad.Add(id + " levelling nut in the concrete");
            if (!steel.Any(bp => bp.In(a.P - Z * 1) && bp.Name == a.Host)) bad.Add(id + " beside its host");
        }
        n = 0; foreach (var k in l.Bolts) { var s = AnchorSizes.All[k.D]; string id = "bolt" + n++; fixings.Add(Rod(id, k.P, k.N, s.E / 2, s.H + s.M + 4)); fixings.Add(Rod(id, k.P - k.N * (k.Grip + s.H + s.M * .8), k.N, s.E / 2, s.H + s.M * .8)); if (!steel.Any(t => t.Name == k.Host && t.In(k.P - k.N * 1))) bad.Add(id + " beside its host"); if (steel.Any(t => t.In(k.P - k.N * (k.Grip + 0.5))) || !steel.Any(t => t.In(k.P - k.N * (k.Grip - (c.Tf - c.TfTip > 1 ? 3 : 0.5))))) bad.Add(id + " grip wrong"); }
        for (int i = 0; i < fixings.Count; i++) { foreach (var s in steel) if (Common(fixings[i], s) > 50) bad.Add($"{fixings[i].Name} nut or washer / {s.Name}"); for (int j = 0; j < i; j++) if (fixings[i].Name != fixings[j].Name && Common(fixings[i], fixings[j]) > 50) bad.Add($"{fixings[i].Name} / {fixings[j].Name}"); }
        var welds = new List<Body>(); n = 0;
        foreach (var w in l.Welds)
        {
            string id = "weld" + n++ + " " + w.What; welds.Add(Prism(id, w.Start, w.Dir, w.Side, w.N, w.Len, w.Leg, w.Leg, null)); var g = w.Leg; var wb = welds[welds.Count - 1]; var o = w.Start; var tri = wb.In; wb.In = q => tri(q) && (q - o).Dot(w.Side) + (q - o).Dot(w.N) < g;
            foreach (var t in new[] { 0.02, 0.5, 0.98 }) { var m = w.Start + w.Dir * (w.Len * t); bool h1 = steel.Any(s => s.Name == (w.Host == "col" ? "column" : w.Host) && s.In(m - w.N * .3 + w.Side * (g * .4))), h2 = steel.Any(s => s.In(m - w.Side * .3 + w.N * (g * .4)) || c.S == Shape.O && s.In(m - w.Side * 3.5 + w.N * (g * .4))); if (!h1 || !h2) { bad.Add($"{id} on {w.Host} touches nothing {(h1 ? "beside" : "below")} at {t}"); break; } }
        }
        for (int i = 0; i < welds.Count; i++) { foreach (var s in steel) if (Common(welds[i], s) > 100) bad.Add($"{welds[i].Name} in {s.Name} {Common(welds[i], s):0}"); foreach (var f in fixings) if (Common(welds[i], f) > 50) bad.Add($"{welds[i].Name} / {f.Name}"); for (int j = 0; j < i; j++) if (Common(welds[i], welds[j]) > 100) bad.Add($"{welds[i].Name} / {welds[j].Name} {Common(welds[i], welds[j]):0}"); }
        return bad.Distinct().ToList();
    }
    static bool Corner(double x, double y, double h, double b, double r) { double a = Math.Min(x, h - x), c = Math.Min(y, b - y); return a < r && c < r && (r - a) * (r - a) + (r - c) * (r - c) > r * r; }

    static int Main(string[] args)
    {
        string only = args.FirstOrDefault(a => BaseRules.Codes.Contains(a)), sec = args.FirstOrDefault(a => All.Any(s => s.Item1 == a)); bool verbose = args.Contains("-v"); int runs = 0, wrong = 0, notes = 0;
        if (args.Contains("follow"))   // what a larger or smaller anchor takes along: BaseCheck follow B4 HEB200
        {
            var c = All.First(s => s.Item1 == sec).Item2; var d = new BaseData { C = c, Name = sec, Now = 0 }; var fields = BaseRules.Fields(only, d); var auto = new AutoSize(fields, v => BaseRules.Evaluate(only, d, v)); var all = new HashSet<string>(fields.Where(f => f.Kind == FieldKind.Number || f.Kind == FieldKind.Choice).Select(f => f.Key)); all.Remove("anc"); all.Remove("akind"); var p0 = BaseRules.Defaults(only, d);
            foreach (var m in fields.First(f => f.Key == "anc").Options) foreach (var k in fields.First(f => f.Key == "akind").Options) { var v = new ParamSet(p0) { ["anc"] = m, ["akind"] = k }; var r = auto.Solve(new ParamSet(p0), v, all); Console.WriteLine($"{m} {k}: plate {r.D("bl")} x {r.D("bw")} x {r.S("tp")}, ax {r.S("ax")}, ay {r.S("ay")}, ex {r.S("ex")}, ey {r.S("ey")}, hef {r.S("hef")}, grout {r.S("gth")}  " + string.Join(" | ", BaseRules.Evaluate(only, d, r).Where(q => q.Level >= Severity.Warning).Select(q => q.Text))); }
            return 0;
        }
        if (args.Contains("hand"))   // every field typed by hand on all sections, the way the window does it: BaseCheck hand [edge] [code] [section] [-v]; edge: bases at the edge of the foundation
        {
            var say = new SortedDictionary<string, (int n, string first)>(); void Add(string key, string first) { say.TryGetValue(key, out var v); say[key] = (v.n + 1, v.first ?? first); }
            foreach (var code in BaseRules.Codes.Where(c => only == null || c == only)) foreach (var (name, c) in All.Where((s, i) => sec == null ? i % 2 == 0 : s.Item1 == sec))
            {
                var d = new BaseData { C = c, Name = name, Now = 0 }; if (BaseRules.Refuse(code, d) != null) continue; var fields = BaseRules.Fields(code, d); var auto = new AutoSize(fields, v => BaseRules.Evaluate(code, d, v)); var all = new HashSet<string>(fields.Where(f => f.Kind == FieldKind.Number || f.Kind == FieldKind.Choice).Select(f => f.Key));
                var p0 = BaseRules.Defaults(code, d); if (args.Contains("edge")) { if (!fields.Any(f => f.Key == "edge")) continue; all.Remove("face"); p0 = BaseRules.Defaults(code, d, false, new ParamSet { ["edge"] = "1", ["face"] = d.Sides[name.Length % 4] }); } var b = auto.Tune(p0, all); int had = BaseRules.Evaluate(code, d, b).Count(k => k.Level == Severity.Error);
                foreach (var f in fields.Where(f => f.Kind != FieldKind.Info && f.Inner == null && f.Applies(fields, b)))
                {
                    string now = b.S(f.Key); var vals = new List<string>(); if (f.Kind == FieldKind.Bool) vals.Add(b.B(f.Key) ? "0" : "1"); else if (f.Kind == FieldKind.Choice) { int i = f.Options.IndexOf(now); foreach (var t in new[] { i - 2, i - 1, i + 1, i + 2, f.Options.Count - 1 }) if (t >= 0 && t < f.Options.Count && t != i) vals.Add(f.Options[t]); }
                    else if (f.Count) foreach (var t in new[] { -1, 1, 2 }) { if (b.I(f.Key) + t >= 1) vals.Add((b.I(f.Key) + t).ToString()); } else foreach (var t in new[] { -20.0, -5, 5, 20, 50 }) { double v = Math.Round(b.D(f.Key) + t); if (v >= 0 || f.Key.StartsWith("sh")) vals.Add(U.F(v)); }
                    foreach (var t in vals.Distinct())
                    {
                        runs++; var v = new ParamSet(b) { [f.Key] = t }; var free = new HashSet<string>(all); free.Remove(f.Key); string id = $"{name}: {now}>{t}"; ParamSet r; List<Check> checks; List<string> bad;
                        try { r = auto.Solve(new ParamSet(p0), v, free); checks = BaseRules.Evaluate(code, d, r); var x = BaseRules.Of(code, d, r); bad = Geometry(code, c, r, x, x.Make()); } catch (Exception ex) { wrong++; Add($"{code} {f.Key} THROWS {ex.GetType().Name}", id + " " + ex.Message); continue; }
                        if (r.S(f.Key) != t && !(U.TryParse(r.S(f.Key), out var x1) && U.TryParse(t, out var x2) && Math.Abs(x1 - x2) < 0.01)) { wrong++; Add($"{code} {f.Key} NOT KEPT", id + " became " + r.S(f.Key)); }
                        var err = checks.Where(k => k.Level == Severity.Error).ToList(); if (bad.Count > 0 && err.Count == 0) { wrong++; Add($"{code} {f.Key} SILENT CLASH " + System.Text.RegularExpressions.Regex.Replace(bad[0], "[0-9.]+", "#"), id + ": " + string.Join("; ", bad.Take(3))); }
                        if (err.Count > had) { notes++; if (verbose) Add($"{code} {f.Key} refused: " + System.Text.RegularExpressions.Regex.Replace(err[0].Text, "-?[0-9.]+", "#"), id + ": " + err[0].Text); }
                    }
                }
            }
            foreach (var q in say) Console.WriteLine($"{q.Value.n} x {q.Key}   e.g. {q.Value.first}"); Console.WriteLine($"hand: {runs} changes, {wrong} faults, {notes} refused with a reason"); return wrong;
        }
        foreach (var code in BaseRules.Codes.Where(c => only == null || c == only)) foreach (var (name, c) in All.Where(s => sec == null || s.Item1 == sec))
        {
            var b = new BaseData { C = c, Name = name, Now = 0 }; string no = BaseRules.Refuse(code, b); if (no != null) { if (verbose) Console.WriteLine($"{code} {name}: - {no}"); continue; }
            var fields = BaseRules.Fields(code, b); var p0 = BaseRules.Defaults(code, b); var clock = System.Diagnostics.Stopwatch.StartNew();
            var auto = new AutoSize(fields, v => BaseRules.Evaluate(code, b, v)); var p = auto.Tune(p0, new HashSet<string>(fields.Where(f => f.Kind == FieldKind.Number || f.Kind == FieldKind.Choice).Select(f => f.Key)));
            var moved = fields.Where(f => f.Inner == null && f.Kind != FieldKind.Info && p.S(f.Key) != p0.S(f.Key)).Select(f => $"{f.Key} {p0.S(f.Key)}>{p.S(f.Key)}").ToList();
            var fail = BaseRules.Evaluate(code, b, p).Where(k => k.Level >= Severity.Warning).ToList();
            void Look(string what, ParamSet q) { runs++; var x = BaseRules.Of(code, b, q); var bad = Geometry(code, c, q, x, x.Make()); if (bad.Count > 0) { wrong++; Console.WriteLine($"{code} {name}{what}: BAD " + string.Join("; ", bad.Take(6))); } }
            Look("", p); if (fields.Any(f => f.Key == "key")) { var k = new ParamSet(p); k.Set("key", true); k.Set("cage", true); k.Set("cg2", true); k = auto.Tune(k, new HashSet<string>(fields.Where(f => f.Kind == FieldKind.Number || f.Kind == FieldKind.Choice).Select(f => f.Key))); var e = BaseRules.Evaluate(code, b, k).Where(z => z.Level == Severity.Error).ToList(); if (e.Count == 0) Look(" +key+cage", k); else if (verbose) Console.WriteLine($"{code} {name} +key: {e[0].Text}"); }
            // as the Revit test does it: key and cage switched on with the automatic sizes as they are
            var all = new HashSet<string>(fields.Where(f => f.Kind == FieldKind.Number || f.Kind == FieldKind.Choice).Select(f => f.Key));
            if (fields.Any(f => f.Key == "key")) { var k = new ParamSet(p); k.Set("key", true); if (BaseRules.Evaluate(code, b, k).FirstOrDefault(z => z.Level >= Severity.Error) is Check z1) { wrong++; Console.WriteLine($"{code} {name} key: BAD {z1.Text}"); } }
            // plate sizes typed by hand: reached, no end without a reason, and the same automatic sizes when they are read back with two decimals
            foreach (var f in fields.Where(f => f.Inner != null))
            {
                double s0 = p.D(f.Key); var free = new HashSet<string>(all); free.Remove(f.Key); var (lo, hi, loWhy, hiWhy) = auto.Range(p, f, free); if (!double.IsInfinity(hi) && string.IsNullOrEmpty(hiWhy)) { wrong++; Console.WriteLine($"{code} {name} {f.Key}: BAD ends at {hi} without a reason"); }
                double to = Math.Min(hi, s0 + 200); var v = new ParamSet(p); v.Set(f.Key, to); var r = auto.Solve(new ParamSet(p), v, free); if (Math.Abs(r.D(f.Key) - to) > 0.06) { wrong++; Console.WriteLine($"{code} {name} {f.Key}: BAD {to} typed, {r.D(f.Key)} comes out"); }
                var two = new ParamSet(p); foreach (var g in fields.Where(g => g.Kind == FieldKind.Number && g.Inner == null)) two.Set(g.Key, Math.Round(p.D(g.Key), 2)); BaseRules.Evaluate(code, b, two); if (Math.Abs(two.D(f.Key) - s0) > 0.005) { wrong++; Console.WriteLine($"{code} {name} {f.Key}: BAD {s0} becomes {two.D(f.Key)} when its parts are rounded"); }
            }
            // any number typed 10 larger: the sizes shown with two decimals give the same plate when the connection is opened again
            foreach (var g in fields.Where(g => g.Kind == FieldKind.Number && g.Inner == null && !g.Count && g.Applies(fields, p)))
            {
                var v = new ParamSet(p); v.Set(g.Key, Math.Round(p.D(g.Key)) + 10); var free = new HashSet<string>(all); free.Remove(g.Key); var r = auto.Solve(new ParamSet(p), v, free); BaseRules.Evaluate(code, b, r);
                var two = new ParamSet(r); foreach (var k in fields.Where(k => k.Kind == FieldKind.Number && k.Inner == null)) two.Set(k.Key, Math.Round(r.D(k.Key), 2)); BaseRules.Evaluate(code, b, two);
                foreach (var f in fields.Where(f => f.Inner != null)) if (Math.Abs(two.D(f.Key) - r.D(f.Key)) > 0.0051) { wrong++; Console.WriteLine($"{code} {name} {g.Key}+10: BAD {f.Key} {r.D(f.Key)} becomes {two.D(f.Key)} when opened again"); }
            }
            // every shape of the plate with 4, 6 and 8 anchors: the usual one follows the number of anchors, a chosen one stays
            if (fields.Any(f => f.Key == "psh")) foreach (var nk in Builder.Numbers) foreach (var sh in new[] { "" }.Concat(Builder.Shapes))
            {
                var v = new ParamSet(p); v["nk"] = nk; var free = new HashSet<string>(fields.Where(f => f.Kind == FieldKind.Number || f.Key == "psh" || f.Key == "tr").Select(f => f.Key)); if (sh != "") { v["psh"] = sh; free.Remove("psh"); } var r = auto.Solve(new ParamSet(p), v, free); string id = $" {nk[0]} {(sh == "" ? "auto" : sh)}";
                if (r.S("psh") != (sh == "" ? nk != Builder.Numbers[0] ? "Round" : "Square" : sh)) { wrong++; Console.WriteLine($"{code} {name}{id}: BAD shape {r.S("psh")}"); }
                var e = BaseRules.Evaluate(code, b, r).Where(z => z.Level >= Severity.Warning).ToList(); if (!e.Any(z => z.Level >= Severity.Error)) Look(id, r);   // eight anchors round a thin tube: the plugin refuses them
                if (e.Count > 0) Console.WriteLine($"{code} {name}{id}: " + string.Join(" | ", e.Select(z => z.Level + " " + z.Text)));
                if (verbose) Console.WriteLine($"{code} {name}{id}: L {r.D("bl")}, ax {r.D("ax")}, ex {r.D("ex")}");
            }
            // at the edge of the foundation, towards every side, as ticked in the window; with the foundation itself ending at the plate; 10 mm more in every size
            if (fields.Any(f => f.Key == "edge")) foreach (var side in b.EdgePlan().Names) foreach (var kind in new[] { null, "Bonded" })
            {
                var v = new ParamSet(p); v["face"] = side; v.Set("edge", true); var free = new HashSet<string>(fields.Where(f => f.Kind == FieldKind.Number || f.Kind == FieldKind.Choice && f.Key != "face").Select(f => f.Key)); if (kind != null) { v["akind"] = kind; free.Remove("akind"); }
                var r = auto.Solve(new ParamSet(p), v, free); string id = $" edge {side} {kind}"; Look(id, r); var x = BaseRules.Of(code, b, r); var l = x.Make(); double a = b.EdgePlan().Face(side, out _) * Math.PI / 2, cx = Math.Round(Math.Cos(a)), cy = Math.Round(Math.Sin(a)), half = (cx != 0 ? c.H : c.S == Shape.O ? c.H : c.B) / 2;
                double end = Math.Max((l.Base.O.X) * cx, (l.Base.O.X + l.Base.L) * cx) + Math.Max(l.Base.O.Y * cy, (l.Base.O.Y + l.Base.W) * cy);
                if (l.Anchors.Count != 4 || !x.AtEdge) { wrong++; Console.WriteLine($"{code} {name}{id}: BAD {l.Anchors.Count} anchors"); }
                if (Math.Abs(end - half - r.D("ce")) > 0.6 || l.At.Any(q => q.x * cx + q.y * cy > half + 0.1)) { wrong++; Console.WriteLine($"{code} {name}{id}: BAD plate ends {end - half:0.0} beyond the column, anchors at {string.Join(" ", l.At.Select(q => $"{q.x:0},{q.y:0}"))}"); }
                if (Math.Abs(r.D("bl") / 5 - Math.Round(r.D("bl") / 5)) > 0.01 || Math.Abs(r.D("bw") / 5 - Math.Round(r.D("bw") / 5)) > 0.01) { wrong++; Console.WriteLine($"{code} {name}{id}: BAD plate {r.D("bl")} x {r.D("bw")}"); }
                var e = BaseRules.Evaluate(code, b, r).Where(z => z.Level >= Severity.Warning).ToList(); if (e.Count > 0) Console.WriteLine($"{code} {name}{id}: " + string.Join(" | ", e.Select(z => z.Level + " " + z.Text)));
                if (verbose) Console.WriteLine($"{code} {name}{id}: plate {r.D("bl")} x {r.D("bw")}, ax {r.D("ax")} ay {r.D("ay")} ee {r.D("ee")} ce {r.D("ce")} ex {r.D("ex")} ey {r.D("ey")} {r.S("anc")} hef {r.D("hef")}");
                v.Set("edge", false); var off = auto.Solve(new ParamSet(p), v, free); if (kind == null && new[] { "ax", "ay", "ex", "ey", "bl", "bw" }.FirstOrDefault(k => Math.Abs(off.D(k) - p.D(k)) > 0.01) is string df) { wrong++; Console.WriteLine($"{code} {name}{id}: BAD the tick off again gives other sizes: {df} {p.D(df)} {off.D(df)}"); }
            }
            // every side; V3 also with one angle, through the same solver as the window
            if (code == "V3" || code == "V4" || code == "V6") foreach (var side in b.Plan().Names)
            {
                var v = new ParamSet(p); v["face"] = side; v.Set("one", true); var free = new HashSet<string>(fields.Where(f => f.Kind == FieldKind.Number).Select(f => f.Key)); var r = auto.Solve(new ParamSet(p), v, free);
                Look(" side " + side, r); var e = BaseRules.Evaluate(code, b, r).Where(z => z.Level >= Severity.Warning).ToList(); if (e.Count > fail.Count) Console.WriteLine($"{code} {name} side {side}: " + string.Join(" | ", e.Select(z => z.Level + " " + z.Text)));
                var l1 = BaseRules.Of(code, b, r).Make(); if (code != "V6" && (l1.Angles.Count != 1 || l1.Anchors.Count != 2)) { wrong++; Console.WriteLine($"{code} {name} side {side}: BAD {l1.Angles.Count} angles, {l1.Anchors.Count} anchors"); }
                double yaw = b.YawOf(side) * Math.PI / 180; var mid = l1.Angles[0]; if (code != "V6" && (mid.DirB.X * Math.Cos(yaw) + mid.DirB.Y * Math.Sin(yaw)) < 0.99) { wrong++; Console.WriteLine($"{code} {name} side {side}: BAD the angle is on another side"); }
                v.Set("one", false); var back = auto.Solve(new ParamSet(p), v, free); if (code == "V3" && (back.S("na") != p.S("na") || back.S("la") != p.S("la"))) { wrong++; Console.WriteLine($"{code} {name}: BAD the tick off again gives other sizes"); }
            }
            if (fail.Count > 0 || moved.Count > 0) { notes++; Console.WriteLine($"{code} {name}: {(moved.Count > 0 ? "auto " + string.Join(", ", moved) + " because " + string.Join(" | ", BaseRules.Evaluate(code, b, new ParamSet(p0)).Where(k => k.Level >= Severity.Warning).Select(k => k.Text)) : "")} ({clock.ElapsedMilliseconds} ms) {string.Join(" | ", fail.Select(k => k.Level + " " + k.Text))}"); }
            if (code == "V5") foreach (double g in new[] { 5.0, 10, 20 })   // no gap is the usual value; a typed one moves the bolts up
            {
                var v = new ParamSet(p); v.Set("gap", g); var free = new HashSet<string>(fields.Where(f => f.Kind == FieldKind.Number && f.Key != "gap").Select(f => f.Key)); var r = auto.Solve(new ParamSet(p), v, free);
                var bad = BaseRules.Evaluate(code, b, r).Where(x => x.Level == Severity.Error || x.Level == Severity.Warning).Select(x => x.Text).ToList(); Console.WriteLine($"{code} {name} gap {g}: zb {r.S("zb")} hu {r.S("hu")}" + (bad.Count > 0 ? " BAD " + string.Join("; ", bad) : ""));
            }
            if (verbose) Console.WriteLine($"{code} {name}: " + string.Join("; ", p.Where(k => !k.Key.StartsWith("info_mem")).Select(k => k.Key + "=" + k.Value)));
        }
        if (args.Contains("sides"))   // the choice of a side in the dimensions window, posts turned in plan: BaseCheck sides V4 out.html
        {
            var sb = new System.Text.StringBuilder();
            foreach (var sh in new[] { Shape.I, Shape.U, Shape.Q }) foreach (var turn in new[] { 0, 90, 20, 45, 200, 292.5 })
            {
                var b = BaseSketches.Typical("V4", sh); b.Turn = turn; for (int i = 0; i < 4; i++) b.Sides[i] = Ook.Steel.Core.UI.SidePlan.NameOf(turn + 90 * i);
                if (b.Sides.Distinct().Count() < 4) { wrong++; Console.WriteLine($"BAD {turn}: two sides with one name"); }
                sb.Append($"<figure>{b.Plan().Picture(b.Sides[2]).ToSvg(300)}<figcaption>{sh} {turn}°: {b.Sides[2]}</figcaption></figure>");
            }
            System.IO.File.WriteAllText(args.First(a => a.EndsWith(".html")), sb.ToString()); return wrong;
        }
        if (args.FirstOrDefault(a => a.EndsWith(".html")) is string html)   // dimension sketches with their numbers
        {
            var sb = new System.Text.StringBuilder(); int bad = 0;
            foreach (var code in BaseRules.Codes.Where(c => only == null || c == only)) foreach (var (name, c) in All.Where(s => sec == null || s.Item1 == sec))
            {
                var b = new BaseData { C = c, Name = name }; if (BaseRules.Refuse(code, b) != null) continue; var p = BaseRules.Defaults(code, b); var fields = BaseRules.Fields(code, b); BaseRules.Evaluate(code, b, p);
                Func<string, string> num = k => fields.FirstOrDefault(f => f.Key == k) is FieldDef f ? f.Shown(p.S(k)) : null; var views = BaseSketches.Of(code, b); var seen = new HashSet<string>(views.SelectMany(v => v.sketch.DimKeys));
                var none = fields.Where(f => f.Sym != "" && f.Kind != FieldKind.Info && f.Applies(fields, p) && !seen.Contains(f.Key)).Select(f => f.Key).ToList(); var (t, o) = (views.Sum(v => v.sketch.LabelProblems(null, num).touching), views.Sum(v => v.sketch.LabelProblems(null, num).leftOut));
                if (none.Count + t + o > 0) { bad++; Console.WriteLine($"sketch {code} {name}: not shown {string.Join(",", none)}; labels touching {t}, left out {o}"); }
                if (code == "V3" || code == "V4" || code == "V6") foreach (var side in b.Plan().Names)
                {
                    var q = new ParamSet(p); q["face"] = side; q.Set("one", true); var vs = BaseSketches.Of(code, b, q); var got = new HashSet<string>(vs.SelectMany(v => v.sketch.DimKeys)); var gone = fields.Where(f => f.Sym != "" && f.Kind != FieldKind.Info && f.Applies(fields, q) && !got.Contains(f.Key)).Select(f => f.Key).ToList(); int touch = vs.Sum(v => v.sketch.LabelProblems(null, num).touching);
                    if (gone.Count + touch > 0) { bad++; Console.WriteLine($"sketch {code} {name} side {side}: not shown {string.Join(",", gone)}; touching {touch}"); }
                    sb.Append($"<div>{code} {name} {side}<br>"); foreach (var (v, sk) in vs) sb.Append($"<figure>{sk.ToSvg(500, null, num)}<figcaption>{v}</figcaption></figure>"); sb.Append("</div>");
                }
                if (fields.Any(f => f.Key == "edge")) foreach (var side in b.EdgePlan().Names)
                {
                    var q = BaseRules.Defaults(code, b, false, new ParamSet { ["edge"] = "1", ["face"] = side }); var vs = BaseSketches.Of(code, b, q); var got = new HashSet<string>(vs.SelectMany(v => v.sketch.DimKeys)); Func<string, string> nq = k => fields.FirstOrDefault(f => f.Key == k) is FieldDef f ? f.Shown(q.S(k)) : null;
                    var gone = fields.Where(f => f.Sym != "" && f.Kind != FieldKind.Info && f.Applies(fields, q) && !got.Contains(f.Key) && !(f.Key == "ee" && q.D("ee") == 0)).Select(f => f.Key).ToList(); var pr = vs.Select(v => v.sketch.LabelProblems(null, nq)).ToList(); if (gone.Count + pr.Sum(v => v.touching + v.leftOut) > 0) { bad++; Console.WriteLine($"sketch {code} {name} edge {side}: not shown {string.Join(",", gone)}; touching {pr.Sum(v => v.touching)}, left out {pr.Sum(v => v.leftOut)}"); }
                    sb.Append($"<figure>{vs[0].sketch.ToSvg(500, null, nq)}<figcaption>{code} {name} edge {side}</figcaption></figure>"); if (side == b.Sides[0]) sb.Append($"<figure>{vs[1].sketch.ToSvg(500, null, nq)}<figcaption>{code} {name} edge {side}, side</figcaption></figure>");
                }
                if (fields.Any(f => f.Key == "psh")) foreach (var sh in Builder.Shapes) { var q = new ParamSet(p); q["psh"] = sh; BaseRules.Evaluate(code, b, q); sb.Append($"<figure>{BaseSketches.Of(code, b, q)[0].sketch.ToSvg(500, null, k => fields.FirstOrDefault(f => f.Key == k) is FieldDef f ? f.Shown(q.S(k)) : null)}<figcaption>{code} {sh}</figcaption></figure>"); }
                sb.Append($"<div>{code} {name}<br>"); foreach (var (v, sk) in views) sb.Append($"<figure>{sk.ToSvg(500, null, num)}<figcaption>{v}</figcaption></figure>"); sb.Append("</div>");
            }
            System.IO.File.WriteAllText(html, sb.ToString()); Console.WriteLine($"{bad} sketches with remarks");
        }
        Console.WriteLine($"{runs} layouts, {wrong} with geometry faults, {notes} with changed sizes or failed checks"); return wrong;
    }
}

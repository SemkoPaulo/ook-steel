// Checks all joints of beam to beam outside Revit: automatic sizes on many pairs of members, then the parts of the layout against each other
// (overlaps, bolts with a wrong grip, welds that touch nothing). dotnet build -p:OokDll=<Ook.Steel.dll of 2027>; run: JointCheck [code] [part of a name] [-v] [out.html]
using System; using System.Collections.Generic; using System.Linq;
using Ook.Steel.BeamBeam; using Ook.Steel.Core; using Ook.Steel.Core.Families; using Ook.Steel.Core.Storage; using P3 = Ook.Steel.Core.UI.Iso.P3;

class Body { public string Name; public double[] Box; public Func<P3, bool> In; }
static class Program
{
    static Sec I(double h, double b, double tw, double tf, double r) => new Sec { S = Shape.I, H = h, B = b, Tw = tw, Tf = tf, TfTip = tf, R = r, Web0 = -tw / 2, Web1 = tw / 2 };
    static Sec Ch(double h, double b, double tw, double tf, double r, double tip) => new Sec { S = Shape.U, H = h, B = b, Tw = tw, Tf = tf, TfTip = tip, R = r, Web0 = -b / 2, Web1 = -b / 2 + tw };
    static Sec Q(double h, double b, double t) => new Sec { S = Shape.Q, H = h, B = b, Wall = t, Cr = t > 6 ? 2.5 * t : 2 * t };
    static readonly Dictionary<string, Sec> S = new Dictionary<string, Sec> {
        ["IPE140"] = I(140,73,4.7,6.9,7), ["IPE200"] = I(200,100,5.6,8.5,12), ["IPE300"] = I(300,150,7.1,10.7,15), ["HEA200"] = I(190,200,6.5,10,18), ["HEB200"] = I(200,200,9,15,18), ["IPE400"] = I(400,180,8.6,13.5,21), ["HEB300"] = I(300,300,11,19,27), ["IPE600"] = I(600,220,12,19,24), ["HEA800"] = I(790,300,15,28,30), ["HEA120"] = I(114,120,5,8,12),
        ["UPN80"] = Ch(80,45,6,8.8,8,7.2), ["UPN100"] = Ch(100,50,6,9.4,8.5,7.6), ["UPN160"] = Ch(160,65,7.5,11.8,10.5,9.2), ["UPE200"] = Ch(200,80,6,11,13,11), ["UPN300"] = Ch(300,100,10,18,16,14),
        ["SHS60x4"] = Q(60,60,4), ["SHS80x5"] = Q(80,80,5), ["SHS100x5"] = Q(100,100,5), ["RHS150x100x6"] = Q(150,100,6), ["SHS150x8"] = Q(150,150,8), ["RHS300x200x10"] = Q(300,200,10), ["SHS200x10"] = Q(200,200,10) };
    static readonly P3 X = new P3(1, 0, 0), Y = new P3(0, 1, 0), Z = new P3(0, 0, 1);
    static P3 V(double x, double y, double z) => new P3(x, y, z);

    class Case { public string Name; public Bar A, B, C; }
    static Bar BarOf(string name, P3 p, P3 a, P3 d, double t0, double t1, bool post = false, bool flip = false) { var w = a.Cross(d) * (flip ? -1 : 1); return new Bar { C = S[name], Name = name, P = p, A = a, D = d, W = w, T0 = t0, T1 = t1, Post = post, Src = new object() }; }
    /// <summary>Beam from the middle of the main one along x: zTop its top at the main axis.</summary>
    static Bar Beam(string n, double zTop, double skew = 0, double slope = 0, bool flip = false, bool back = false, double t0 = 0, double t1 = 3000)
    {
        double k = skew * Math.PI / 180, s = slope * Math.PI / 180; var h = V(Math.Cos(k), Math.Sin(k), 0) * (back ? -1 : 1); var a = h * Math.Cos(s) + Z * Math.Sin(s); var d = h * -Math.Sin(s) + Z * Math.Cos(s); var c = S[n]; return BarOf(n, V(0, 0, zTop - c.H / 2 / Math.Cos(s)), a, d, t0, t1, false, flip);
    }
    /// <summary>The whole joint on a slope: turned about the axis of the upper member.</summary>
    static Bar Tilt(Bar b, double deg) { double k = deg * Math.PI / 180; P3 R(P3 p) => V(p.X, p.Y * Math.Cos(k) - p.Z * Math.Sin(k), p.Y * Math.Sin(k) + p.Z * Math.Cos(k)); b = b.Copy(); b.P = R(b.P); b.A = R(b.A); b.D = R(b.D); b.W = R(b.W); return b; }
    static Bar LieDown(Bar b) { var d = b.D; b.D = b.W; b.W = d * -1; return b; }
    static Bar Main(string n, bool flip = false, double t0 = -2500, double t1 = 2500) => BarOf(n, V(0, 0, 0), Y, Z, t0, t1, false, flip);
    static Bar Post(string n, double t0, double t1, bool turn = false, bool flip = false) => BarOf(n, V(0, 0, 0), Z, turn ? Y : X, t0, t1, true, flip);

    static IEnumerable<Case> Cases(string code)
    {
        Case C(string name, Bar a, Bar b, Bar c = null) => new Case { Name = name, A = a, B = b, C = c }; double H(string n) => S[n].H / 2;
        string[] mains = { "IPE300", "HEB200", "IPE400", "HEB300", "IPE600", "HEA800" }, secs = { "IPE140", "IPE200", "IPE300", "HEA200", "IPE400", "IPE600", "UPN160", "UPE200", "UPN300" };
        if (code[0] == 'G' || code[0] == 'M')
        {
            if (code == "G8") mains = new[] { "SHS150x8", "SHS200x10", "RHS300x200x10" }; else if (code == "G1" || code == "G5" || code == "G6") mains = mains.Concat(new[] { "UPN300" }).ToArray();
            foreach (var m in mains) foreach (var s in secs)
            {
                if (S[s].H > S[m].H + (code == "G8" ? 60 : 1)) continue; double t = H(m); string n = m + "+" + s; foreach (var f in m[0] == 'U' ? new[] { false, true } : new[] { false }) yield return C(n + (f ? " back" : ""), Main(m, f), Beam(s, t));
                yield return C(n + " both", Main(m), Beam(s, t), Beam(s, t, back: true, flip: s[0] == 'U')); if (code[0] == 'M') continue; yield return C(n + " low40", Main(m), Beam(s, t - 40)); yield return C(n + " up30", Main(m), Beam(s, t + 30));
                if (s[0] != 'U') { string o = secs.Where(q => S[q].H < S[s].H).LastOrDefault(); if (o != null && o[0] != 'U') yield return C(n + " both/" + o, Main(m), Beam(s, t), Beam(o, t, back: true)); } else yield return C(n + " flip", Main(m), Beam(s, t, flip: true));
                if (code == "G5") { foreach (var a in new[] { 2.0, 15, -30, 45 }) yield return C(n + " skew" + a, Main(m), Beam(s, t, a)); yield return C(n + " both skew", Main(m), Beam(s, t, 20), Beam(s, t, 20, back: true, flip: s[0] == 'U')); yield return C(n + " both vee", Main(m), Beam(s, t, 20), Beam(s, t, -20, back: true, flip: s[0] == 'U')); }
                if (code != "G1" && code != "G4" && code != "G8") continue;
                foreach (var a in new[] { 10.0, 28, -28 }) yield return C(n + " slope" + a, Main(m), Beam(s, t, 0, a)); foreach (var a in new[] { 15.0, -30, 45 }) yield return C(n + " skew" + a, Main(m), Beam(s, t, a)); yield return C(n + " skew20slope15", Main(m), Beam(s, t, 20, 15)); yield return C(n + " both skew", Main(m), Beam(s, t, 20), Beam(s, t, 20, back: true));
            }
            yield break;
        }
        if (JointRules.Purlin(code))
        {
            foreach (var m in new[] { "IPE200", "IPE300", "HEB200", "IPE400", "HEB300", "IPE600", "UPN300", "SHS100x5", "SHS150x8", "RHS300x200x10" }) foreach (var s in code == "L6" ? new[] { "SHS60x4", "SHS80x5", "SHS100x5", "RHS150x100x6", "SHS150x8", "IPE140", "IPE200", "HEA120", "UPN160" } : code == "L5" ? new[] { "UPN100", "UPN160", "UPE200", "UPN300" } : new[] { "UPN80", "UPN100", "UPN160", "UPE200", "UPN300", "SHS60x4", "SHS80x5", "SHS100x5", "RHS150x100x6", "SHS150x8" })
                foreach (var gap in new[] { 0.0, 10 }) foreach (var slope in new[] { 0.0, 12, -28 })
                {
                    double z = H(m) + S[s].H + gap; string n = m + "+" + s + (gap > 0 ? " gap" : "") + (slope != 0 ? " slope" + slope : ""); Case T(string more, Bar b, Bar c = null) => C(n + more, Tilt(Main(m), slope), Tilt(b, slope), c == null ? null : Tilt(c, slope));
                    yield return T("", Beam(s, z, t0: -2000)); yield return T(" joint", Beam(s, z, t0: 0), Beam(s, z, back: true, t0: 0, flip: s[0] == 'U')); if (slope == 12) { yield return T(" flip", Beam(s, z, t0: -2000, flip: true)); yield return T(" end", Beam(s, z, t0: 0)); if (s.StartsWith("RHS")) yield return T(" lying", LieDown(Beam(s, z - S[s].H / 2 + S[s].B / 2, t0: -2000))); }
                }
            yield return C("twisted", Tilt(Main("IPE300"), 12), Beam("UPE200", H("IPE300") / Math.Cos(12 * Math.PI / 180) + 200, t0: -2000)); yield break;
        }
        if (code[0] == 'L')
        {
            foreach (var m in mains.Concat(new[] { "UPN300", "IPE200" })) foreach (var s in secs) foreach (var gap in new[] { 0.0, 10 })
            { double t = code == "L3" ? -H(m) - gap : H(m) + S[s].H + gap; string n = m + "+" + s + (gap > 0 ? " gap" : ""); yield return code == "L2" ? C(n, Main(m), Beam(s, t, t0: 5), Beam(s, t, back: true, t0: 5, flip: s[0] == 'U')) : C(n, Main(m), Beam(s, t, t0: -2000)); if (gap == 0 && code != "L2") yield return C(n + " end", Main(m), Beam(s, t, t0: -100)); }
            yield break;
        }
        if (code == "N1")
        {
            foreach (var m in mains.Concat(new[] { "IPE200", "UPN300" })) foreach (var s in new[] { "HEA120", "HEA200", "HEB300", "SHS100x5", "SHS150x8", "UPN160", "IPE200" }) foreach (var turn in new[] { false, true }) { var p = Post(s, H(m), 3000, turn); yield return C(m + "+" + s + (turn ? " turned" : ""), Main(m), p); }
            yield return C("under", Main("IPE300"), Post("HEA120", -3000, -150, true)); yield break;
        }
        string[] small = { "SHS60x4", "SHS80x5", "SHS100x5", "RHS150x100x6", "SHS150x8", "UPN80", "UPN100", "UPN160" };
        if (code == "Q4") { foreach (var m in small.Concat(new[] { "IPE200", "IPE300", "HEB300" })) foreach (var s in small) { yield return C(m + "+" + s + " slope12", Tilt(Main(m), 12), Tilt(Beam(s, H(m) + S[s].H, t0: 0), 12)); yield return C(m + "+" + s, Main(m), Beam(s, H(m) + S[s].H, t0: -1500)); yield return C(m + "+" + s + " flip", Main(m, true), Beam(s, H(m) + S[s].H, t0: -1500, flip: true)); } yield break; }
        if (code == "Q5") { foreach (var m in small) { yield return C(m, Main(m, t0: 0), Beam(m, H(m))); yield return C(m + " post", Post(m, -3000, 0), Beam(m, H(m))); yield return C(m + " back", Main(m, t1: 0), Beam(m, H(m), back: true)); } yield break; }
        if (code == "Q7") { foreach (var m in small) foreach (var s in new[] { "UPN80", "UPN100", "UPN160", "UPE200" }) foreach (var turn in new[] { false, true }) foreach (var flip in new[] { false, true }) { var p = Post(m, -1500, 1500, turn, flip); double off = p.Half(Y) + S[s].B / 2; var b = BarOf(s, V(0, off, 0), X, Z, -1500, 1500); if (b.W.Y < 0) b.W = b.W * -1; yield return C($"{m}+{s}{(turn ? " turned" : "")}{(flip ? " flip" : "")}", p, b); } yield break; }
        foreach (var m in small.Concat(new[] { "IPE200", "HEB200", "IPE400" })) foreach (var s in code == "Q6" ? small.Concat(new[] { "HEA120" }) : small)
        {
            yield return C(m + "+" + s, Main(m), Beam(s, H(s))); yield return C(m + "+" + s + " back", Main(m, true), Beam(s, H(s), flip: true)); if (S[m].H > S[s].H + 30) yield return C(m + "+" + s + " level", Main(m), Beam(s, H(m)));
            foreach (var turn in new[] { false, true }) { yield return C(m + " post+" + s + (turn ? " turned" : ""), Post(m, -2000, 2000, turn, true), Beam(s, H(s))); yield return C(m + "+" + s + " on post" + (turn ? " turned" : ""), Main(m), Post(s, H(m), 2000, turn)); }
            if (code == "Q1" || code == "Q6") { yield return C(m + "+" + s + " ends", Main(m, t0: 0), Beam(s, H(s))); yield return C(m + "+" + s + " post ends", Post(m, -2000, 0), Beam(s, H(s))); }
        }
    }

    // ---------------- bodies ----------------
    static Body Solid(string n, P3 o, P3 u, P3 v, P3 w, double l, double b, double t, Func<double, double, double, bool> cut = null)
    {
        double[] box = { 1e9, -1e9, 1e9, -1e9, 1e9, -1e9 }; foreach (var a in new[] { 0, l }) foreach (var c in new[] { 0, b }) foreach (var e in new[] { 0, t }) { var q = o + u * a + v * c + w * e; box[0] = Math.Min(box[0], q.X); box[1] = Math.Max(box[1], q.X); box[2] = Math.Min(box[2], q.Y); box[3] = Math.Max(box[3], q.Y); box[4] = Math.Min(box[4], q.Z); box[5] = Math.Max(box[5], q.Z); }
        return new Body { Name = n, Box = box, In = p => { var d = p - o; double x = d.Dot(u), y = d.Dot(v), z = d.Dot(w); return x > E && x < l - E && y > E && y < b - E && z > E && z < t - E && (cut == null || !cut(x, y, z)); } };
    }
    static Body Rod(string n, P3 a, P3 axis, double r, double len)
    {
        var b = a + axis * len; double[] box = { Math.Min(a.X, b.X) - r, Math.Max(a.X, b.X) + r, Math.Min(a.Y, b.Y) - r, Math.Max(a.Y, b.Y) + r, Math.Min(a.Z, b.Z) - r, Math.Max(a.Z, b.Z) + r };
        return new Body { Name = n, Box = box, In = p => { var d = p - a; double z = d.Dot(axis); if (z <= 0 || z >= len) return false; var c = d - axis * z; return c.Dot(c) < r * r; } };
    }
    const double E = 1e-6;
    static double Common(Body a, Body b)
    {
        var x = new double[6]; for (int i = 0; i < 6; i += 2) { x[i] = Math.Max(a.Box[i], b.Box[i]); x[i + 1] = Math.Min(a.Box[i + 1], b.Box[i + 1]); if (x[i + 1] - x[i] < 0.05) return 0; }
        int[] n = new int[3]; for (int i = 0; i < 3; i++) n[i] = Math.Max(6, Math.Min(40, (int)((x[2 * i + 1] - x[2 * i]) / 4))); int k = 0;
        for (int i = 0; i < n[0]; i++) for (int j = 0; j < n[1]; j++) for (int m = 0; m < n[2]; m++) { var p = new P3(x[0] + (x[1] - x[0]) * (i + .4731) / n[0], x[2] + (x[3] - x[2]) * (j + .5213) / n[1], x[4] + (x[5] - x[4]) * (m + .4911) / n[2]); if (a.In(p) && b.In(p)) k++; }
        return (x[1] - x[0]) * (x[3] - x[2]) * (x[5] - x[4]) * k / (n[0] * n[1] * n[2]);
    }
    static bool Corner(double x, double y, double h, double b, double r) { double a = Math.Min(x, h - x), c = Math.Min(y, b - y); return a < r && c < r && (r - a) * (r - a) + (r - c) * (r - c) > r * r; }
    static Body Member(string name, Bar b, int i, JLayout l)
    {
        var c = b.C; bool cut = l.Trims.Any(t => t.bar == i); double t0 = Math.Max(cut ? b.T0 - 400 : b.T0, -900), t1 = Math.Min(cut ? b.T1 + 400 : b.T1, 900); var o = b.At(t0, -c.H / 2, -c.B / 2);
        return Solid(name, o, b.A, b.D, b.W, t1 - t0, c.H, c.B, (x, y, z) =>
        {
            if (JointRules.MemberGone(l, i, o + b.A * x + b.D * y + b.W * z)) return true;
            if (c.S == Shape.Q) return y > c.Wall && y < c.H - c.Wall && z > c.Wall && z < c.B - c.Wall || Corner(y, z, c.H, c.B, c.Cr);
            double w = z - c.B / 2, s = w > c.Web1 ? w - c.Web1 : w < c.Web0 ? c.Web0 - w : -1; if (s < 0) return false; double e = Math.Min(y, c.H - y), t = c.TfAt(s); if (e <= t) return false; double a = c.R - s, q = c.R - (e - t); return !(a > 0 && q > 0 && a * a + q * q > c.R * c.R);
        });
    }

    static List<string> Geometry(JBuilder x, JLayout l)
    {
        var bad = new List<string>(); var j = x.J; var steel = new List<Body> { Member("m", j.M, 0, l), Member("s0", j.S, 1, l) }; if (j.S2 != null) steel.Add(Member("s1", j.S2, 2, l));
        foreach (var q in l.Plates)
        {
            if (q.Plates3().Any(v => double.IsNaN(v.X + v.Y + v.Z))) bad.Add(q.Id + " NaN"); if (q.L < 5 || q.W < 5 || q.T < 2) bad.Add($"{q.Id} size {q.L:0} {q.W:0} {q.T:0}");
            steel.Add(Solid(q.Id, q.O, q.U, q.V, q.N, q.L, q.W, q.T, (a, b, t) => { if (q.Cuts.Any(k => (k.u ? q.L - a : a) / k.cu + (k.v ? q.W - b : b) / k.cv < 1)) return true; var r = q.P(a, b, t); return q.Planes.Any(k => (r - k.p).Dot(k.n) > 0) || q.Slots.Any(k => JointRules.InBox(r, k.p, k.n, k.dir, k.len, k.h)); }));
        }
        foreach (var a in l.Angles) { steel.Add(Solid(a.Id, a.Heel, a.Axis, a.DirA, a.DirB, a.Len, a.A, a.T)); steel.Add(Solid(a.Id, a.Heel, a.Axis, a.DirB, a.DirA, a.Len, a.B, a.T)); }
        for (int i = 0; i < steel.Count; i++) for (int k = 0; k < i; k++) if (steel[i].Name != steel[k].Name) { double v = Common(steel[i], steel[k]); if (v > 50) bad.Add($"{steel[k].Name} / {steel[i].Name} overlap {v:0} mm3"); }
        var fix = new List<Body>(); int n = 0;
        foreach (var k in l.Bolts)
        {
            var s = AnchorSizes.All[k.D]; string id = "bolt" + n++; fix.Add(Rod(id, k.P, k.N, s.E / 2, s.H + s.M + 4)); fix.Add(Rod(id, k.P - k.N * (k.Grip + s.H + s.M * .8), k.N, s.E / 2, s.H + s.M * .8));
            if (!steel.Any(t => t.Name == k.Host && t.In(k.P - k.N * 1))) bad.Add(id + " beside its host " + k.Host); var side = k.N.Cross(k.Ref) * 0.01; bool taper = j.M.C.Tf - j.M.C.TfTip > 1 || j.S.C.Tf - j.S.C.TfTip > 1; if (steel.Any(t => t.In(k.P - k.N * (k.Grip + 0.5) + side)) || !steel.Any(t => t.In(k.P - k.N * (k.Grip - (taper ? 3 : 0.5)) + side))) bad.Add(id + $" grip {k.Grip:0.#} wrong");
            int through = steel.Where(t => Enumerable.Range(0, 60).Any(i => t.In(k.P - k.N * (k.Grip * (i + .5) / 60) + side))).Select(t => t.Name).Distinct().Count(); if (through < 2) bad.Add(id + " joins nothing");
        }
        for (int i = 0; i < fix.Count; i++) { foreach (var s in steel) if (Common(fix[i], s) > 50) bad.Add($"{fix[i].Name} nut or washer / {s.Name}"); for (int k = 0; k < i; k++) if (fix[i].Name != fix[k].Name && Common(fix[i], fix[k]) > 50) bad.Add($"{fix[i].Name} / {fix[k].Name}"); }
        var welds = new List<Body>(); n = 0; bool Near(P3 p, string but) => new[] { 0, .5, 1.2, 2, 2.4 }.Any(e => Sphere.Any(d => steel.Any(s => (but == null || s.Name != but) && s.In(p + d * e))));
        foreach (var w in l.Welds)
        {
            string id = "weld" + n++ + " " + w.What; var o = w.Start; double g = w.Leg; var b = Solid(id, w.Start, w.Dir, w.Side, w.N, w.Len, g, g, (a, c, d) => c + d > g); welds.Add(b); if (Math.Abs(w.Dir.Dot(w.N)) + Math.Abs(w.Dir.Dot(w.Side)) + Math.Abs(w.Side.Dot(w.N)) > 1e-6 || Math.Abs(w.Side.Dot(w.Side) - 1) > 1e-6) bad.Add(id + " axes");
            foreach (var t in new[] { 0.02, 0.5, 0.98 }) { var m = w.Start + w.Dir * (w.Len * t); bool h1 = steel.Any(s => s.Name == w.Host && s.In(m - w.N * .3 + w.Side * (g * .4))), h2 = Near(m + w.N * (g * .4), w.Host) || Near(m + w.N * (g * .97), w.Host) || Near(m + w.N * (g * .03), w.Host); if (!h1 || !h2) { bad.Add($"{id} on {w.Host} touches nothing {(h1 ? "beside" : "below")} at {t}"); break; } }
        }
        foreach (var w in l.Butts)
        {
            string id = "butt" + n++ + " " + w.What; welds.Add(Solid(id, w.Start, w.Dir, w.Side, w.N, w.Len, w.T, w.G)); var m = w.Start + w.Dir * (w.Len / 2) + w.Side * (w.T / 2); bool h1 = steel.Any(s => s.Name == w.Host && s.In(m - w.N * .3)) || steel.Any(s => s.In(m + w.N * (w.G + .3))) /* over a rounded corner the other part carries it */ || x.Code == "Q5"; int touch = steel.Where(s => Enumerable.Range(0, 9).Any(q => Sphere.Any(d => s.In(w.Start + w.Dir * (w.Len / 2) + w.Side * (w.T * (q % 3) / 2) + w.N * (w.G * (q / 3) / 2) + d * 2.4)))).Select(s => s.Name).Distinct().Count(); if (!h1 || touch < 2) bad.Add($"{id} on {w.Host}: {(h1 ? "touches one part" : "beside its host")}");
        }
        for (int i = 0; i < welds.Count; i++) { foreach (var s in steel) if (Common(welds[i], s) > 100) bad.Add($"{welds[i].Name} in {s.Name} {Common(welds[i], s):0}"); foreach (var f in fix) if (Common(welds[i], f) > 50) bad.Add($"{welds[i].Name} / {f.Name}"); for (int k = 0; k < i; k++) if (Common(welds[i], welds[k]) > 100) bad.Add($"{welds[i].Name} / {welds[k].Name} {Common(welds[i], welds[k]):0}"); }
        return bad.Distinct().ToList();
    }
    static readonly P3[] Sphere = (from a in new[] { -1, 0, 1 } from b in new[] { -1, 0, 1 } from c in new[] { -1, 0, 1 } where a != 0 || b != 0 || c != 0 select V(a, b, c).Unit()).ToArray();
    static IEnumerable<P3> Plates3(this PPlate q) => new[] { q.O, q.U, q.V };

    static int Main(string[] args)
    {
        string only = args.FirstOrDefault(a => JointRules.Codes.Contains(a)), part = args.FirstOrDefault(a => a != only && !a.StartsWith("-") && !a.EndsWith(".html")); bool verbose = args.Contains("-v"); int runs = 0, wrong = 0, notes = 0; string html = args.FirstOrDefault(a => a.EndsWith(".html")); var why = new Dictionary<string, int>();
        if (args.Contains("hand"))   // every field typed by hand on a few pairs, the way the window does it: JointCheck hand [code] [-v]
        {
            var say = new SortedDictionary<string, (int n, string first)>(); void Add(string key, string first) { say.TryGetValue(key, out var v); say[key] = (v.n + 1, v.first ?? first); }
            foreach (var code in JointRules.Codes.Where(c => only == null || c == only))
            {
                var cases = new List<(Case k, JointData d)>(); foreach (var k in Cases(code)) { if (part != null && part != "hand" && !k.Name.Contains(part)) continue; try { cases.Add((k, JointData.Of(code, k.A, k.B, k.C))); } catch (OokException) { } }
                int want = args.Contains("-more") ? 24 : 8; double step = Math.Max(1, cases.Count / (double)want); var pick = Enumerable.Range(0, Math.Min(want, cases.Count)).Select(i => cases[(int)(i * step)]).ToList();
                foreach (var (k, d) in pick)
                {
                    var fields = JointRules.Fields(code, d); var auto = new AutoSize(fields, v => JointRules.Evaluate(code, d, v)); var all = new HashSet<string>(fields.Where(f => f.Kind == FieldKind.Number || f.Kind == FieldKind.Choice).Select(f => f.Key)); var p0 = JointRules.Defaults(code, d); var b = auto.Tune(p0, all); int had = JointRules.Evaluate(code, d, b).Count(c => c.Level == Severity.Error);
                    foreach (var f in fields.Where(f => f.Kind != FieldKind.Info && f.Inner == null && f.Applies(fields, b)))
                    {
                        string now = b.S(f.Key); var vals = new List<string>(); if (f.Kind == FieldKind.Bool) vals.Add(b.B(f.Key) ? "0" : "1"); else if (f.Kind == FieldKind.Choice) { int i = f.Options.IndexOf(now); foreach (var t in new[] { i - 2, i - 1, i + 1, i + 2, f.Options.Count - 1 }) if (t >= 0 && t < f.Options.Count && t != i) vals.Add(f.Options[t]); }
                        else if (f.Count) foreach (var t in new[] { -1, 1, 2 }) { if (b.I(f.Key) + t >= 1) vals.Add((b.I(f.Key) + t).ToString()); } else foreach (var t in new[] { -20.0, -10, -5, 5, 10, 20, 50 }) { double v = Math.Round(b.D(f.Key) + t); if (v >= 0) vals.Add(U.F(v)); }
                        foreach (var t in vals.Distinct())
                        {
                            runs++; var v = new ParamSet(b) { [f.Key] = t }; var free = new HashSet<string>(all); free.Remove(f.Key); ParamSet r; try { r = auto.Solve(new ParamSet(p0), v, free); } catch (Exception ex) { wrong++; Add($"{code} {f.Key} THROWS {ex.GetType().Name}", $"{k.Name} {now}>{t} {ex.Message}"); continue; }
                            string id = $"{k.Name}: {now}>{t}"; if (r.S(f.Key) != t && !(U.TryParse(r.S(f.Key), out var x1) && U.TryParse(t, out var x2) && Math.Abs(x1 - x2) < 0.01)) { wrong++; Add($"{code} {f.Key} NOT KEPT", id + " became " + r.S(f.Key)); }
                            List<Check> checks; List<string> bad; try { checks = JointRules.Evaluate(code, d, r); var x = JointRules.Of(code, d, r); bad = Geometry(x, x.Make()); } catch (Exception ex) { wrong++; Add($"{code} {f.Key} EVALUATE THROWS {ex.GetType().Name}", id + " " + ex.Message); continue; }
                            var err = checks.Where(c => c.Level == Severity.Error).ToList(); if (bad.Count > 0 && err.Count == 0 && code != "Q1") { wrong++; Add($"{code} {f.Key} SILENT CLASH " + System.Text.RegularExpressions.Regex.Replace(bad[0], "[0-9.]+", "#"), id + ": " + string.Join("; ", bad.Take(3))); }
                            if (err.Count > had) { notes++; if (verbose) Add($"{code} {f.Key} refused: " + System.Text.RegularExpressions.Regex.Replace(err[0].Text, "-?[0-9.]+", "#"), id + ": " + err[0].Text); }
                            if (r.Where(q => q.Key != f.Key && b.S(q.Key) != q.Value).Count() == 0 && f.Kind != FieldKind.Bool && bad.Count == 0 && err.Count == 0) { }
                        }
                    }
                }
            }
            foreach (var q in say) Console.WriteLine($"{q.Value.n} x {q.Key}   e.g. {q.Value.first}"); Console.WriteLine($"hand: {runs} changes, {wrong} faults, {notes} refused with a reason"); return wrong;
        }
        foreach (var code in JointRules.Codes.Where(c => only == null || c == only))
        {
            int r0 = runs, w0 = wrong, n0 = notes, no = 0; var reasons = new Dictionary<string, int>(); var fails = new Dictionary<string, (int n, string first)>(); long most = 0;
            foreach (var k in Cases(code).Where(k => part == null || k.Name.Contains(part)))
            {
                JointData d; try { d = JointData.Of(code, k.A, k.B, k.C); } catch (OokException ex) { no++; var key = System.Text.RegularExpressions.Regex.Replace(ex.Message, "[0-9.]+", "#"); reasons.TryGetValue(key, out int v); reasons[key] = v + 1; if (part != null) Console.WriteLine($"{code} {k.Name}: - {ex.Message}"); continue; }
                var clock = System.Diagnostics.Stopwatch.StartNew(); var fields = JointRules.Fields(code, d); ParamSet p0; try { p0 = JointRules.Defaults(code, d); } catch (OokException ex) { Console.WriteLine($"{code} {k.Name}: DEFAULTS {ex.Message}"); wrong++; continue; }
                foreach (var f in fields) if (f.Kind != FieldKind.Info && f.Inner == null && !p0.ContainsKey(f.Key)) { Console.WriteLine($"{code} {k.Name}: no value for {f.Key}"); wrong++; } else if (f.Kind == FieldKind.Choice && !f.Options.Contains(p0.S(f.Key))) { Console.WriteLine($"{code} {k.Name}: {f.Key} = {p0.S(f.Key)} not offered"); wrong++; }
                var auto = new AutoSize(fields, v => JointRules.Evaluate(code, d, v)); var free = new HashSet<string>(fields.Where(f => f.Kind == FieldKind.Number || f.Kind == FieldKind.Choice).Select(f => f.Key));
                void Look(string what, ParamSet start)
                {
                    var p = auto.Tune(start, free); most = Math.Max(most, clock.ElapsedMilliseconds); var checks = JointRules.Evaluate(code, d, p); var fail = checks.Where(c => c.Level >= Severity.Warning).ToList(); var moved = fields.Where(f => f.Inner == null && f.Kind != FieldKind.Info && p.S(f.Key) != start.S(f.Key)).Select(f => $"{f.Key} {start.S(f.Key)}>{p.S(f.Key)}").ToList();
                    runs++; var x = JointRules.Of(code, d, p); var bad = Geometry(x, x.Make()); bool error = fail.Any(c => c.Level == Severity.Error); if (bad.Count > 0 && !error) { wrong++; if (wrong - w0 < 12 || part != null) Console.WriteLine($"{code} {k.Name}{what}: BAD " + string.Join("; ", bad.Take(5))); }
                    if (fail.Count > 0) { notes++; foreach (var c in fail) { var key = c.Level + " " + System.Text.RegularExpressions.Regex.Replace(c.Text, "[0-9.]+", "#"); fails.TryGetValue(key, out var v); fails[key] = (v.n + 1, v.first ?? k.Name + what + ": " + c.Text); } }
                    if (verbose) { Console.WriteLine($"{code} {k.Name}{what}: " + string.Join("; ", p.Select(q => q.Key + "=" + q.Value)) + (moved.Count > 0 ? "\n   moved " + string.Join(", ", moved) : "")); foreach (var c in checks) Console.WriteLine($"   {c.Level} {c.Text}"); }
                }
                Look("", p0); foreach (var t in new[] { "blt", "gus", "side", "bl2" }) if (fields.Any(f => f.Key == t)) { var q = new ParamSet(p0); if (t == "side") q[t] = "Left"; else q.Set(t, !p0.B(t)); Look(" " + t, q); } if (d.Alt != null) { var q = new ParamSet(p0) { ["run"] = d.Run1 }; Look(" run", q); }
            }
            Console.WriteLine($"{code}: {runs - r0} layouts, {wrong - w0} with geometry faults, {notes - n0} with failed checks, {no} refused, slowest {most} ms"); foreach (var f in fails.OrderByDescending(f => f.Value.n).Take(verbose ? 99 : 8)) Console.WriteLine($"     {f.Value.n} × {f.Value.first}"); if (only != null) foreach (var r in reasons) Console.WriteLine($"     refused {r.Value} × {r.Key}");
        }
        if (args.Contains("-lang"))
        {
            // everything a user can read here, in Russian: Latin words that are left are not translated (the four files have the same English side)
            var texts = new HashSet<string>(Plugin.Types.SelectMany(t => new[] { t.Title, t.Description })); string Plain(string t) => System.Text.RegularExpressions.Regex.Replace(t, @"\d+([.,]\d+)?", "7");
            foreach (var code in JointRules.Codes.Where(c => only == null || c == only)) foreach (var k in Cases(code).Where((k, i) => i % 3 == 0))
                try { var d = JointData.Of(code, k.A, k.B, k.C); var p = JointRules.Defaults(code, d); foreach (var f in JointRules.Fields(code, d)) { texts.Add(f.Label); texts.Add(f.Group); } foreach (var c in JointRules.Evaluate(code, d, p)) { texts.Add(c.Text); if (c.Text.IndexOfAny("≥≤".ToCharArray()) > 0) texts.Add("Not met: " + Check.Negate(c.Text)); } } catch (OokException ex) { texts.Add(ex.Message); }
            Lang.Set("ru"); var once = new HashSet<string>(); foreach (var t in texts.OrderBy(t => t)) { var r = Lang.T(t); if (once.Add(Plain(r)) && System.Text.RegularExpressions.Regex.IsMatch(r.Replace("Beam to Column", ""), "[A-Za-z]{3,}(?<!SCI|DIN|DBN|min|max|Tab|SHS|RHS|IPE|HEA|HEB|UPN|UPE)")) Console.WriteLine(t + "   →   " + r); } return 0;
        }
        if (html != null)
        {
            var sb = new System.Text.StringBuilder("<meta charset=utf-8><style>figure{display:inline-block;margin:4px;border:1px solid #ccc}figcaption{font:12px sans-serif}</style>"); int bad = 0;
            if (args.Contains("cards"))
            {
                // every picture once, and whether the picture that is chosen shows the way the members really run
                foreach (var n in JointCards.Names.Where(n => only == null || n.Split('.')[0] == only)) sb.Append($"<figure>{JointCards.Named(n).ToSvg(330)}<figcaption>{n}</figcaption></figure>"); System.IO.File.WriteAllText(html, sb.ToString());
                var seen = new SortedDictionary<string, string>(); int wrongs = 0, all = 0;
                foreach (var code in JointRules.Codes.Where(c => only == null || c == only)) foreach (var k in Cases(code))
                {
                    JointData d; try { d = JointData.Of(code, k.A, k.B, k.C); } catch (OokException) { continue; }
                    var n = JointCards.Variant(code, d); JointCards.Named(n); all++; var w = n.Split('.'); var j = d.J; bool roof = Math.Abs(j.Up.Y) > 0.03 && j.Kind != Meet.End && j.Kind != Meet.Corner && !j.M.Post && !j.S.Post; if (!seen.ContainsKey(n)) seen[n] = code + " " + k.Name;
                    bool ok = (j.Slope > 1) == w.Contains("up") && (j.Slope < -1) == w.Contains("down") && (j.Skew > 1) == w.Contains("turn") && (j.Skew < -1) == w.Contains("skew") && roof == (w.Contains("slope") || n == "L5") && JointCards.Names.Contains(n);
                    if (!ok && wrongs++ < 20) Console.WriteLine($"card {n} for {code} {k.Name}: skew {j.Skew:0.#}, slope {j.Slope:0.#}, up {j.Up.Y:0.##}");
                }
                // beam to column: the types that take sloped beams have three different pictures
                foreach (var t in Ook.Steel.BeamColumn.Plugin.Types.Select(t => t.Kind.Substring(t.Kind.IndexOf('.') + 1)).Distinct())
                {
                    string Pic(double v) => Ook.Steel.BeamColumn.IsoCards.Card(t, new Ook.Steel.BeamColumn.IsoView { Slopes = new[] { v, v } }).ToSvg(330); try { string l = Pic(0), u = Pic(10), f = Pic(-10); Console.WriteLine($"  column {t}: {(l == u || l == f || u == f ? "ONE PICTURE" : "follows the slope")}"); } catch (Exception ex) { Console.WriteLine($"  column {t}: {ex.Message}"); }
                }
                foreach (var q in seen) Console.WriteLine($"  {q.Key}: {q.Value}"); Console.WriteLine($"{JointCards.Names.Length} cards, faces outside their plane {Ook.Steel.Core.UI.Iso.Folded}; {all} joints, {wrongs} with a wrong card"); return wrongs > 0 ? 1 : 0;
            }
            if (args.Contains("purlins")) { foreach (var n in PurlinCards.Names) sb.Append($"<figure>{JointCards.Named(n).ToSvg(330)}<figcaption>{n}</figcaption></figure>"); System.IO.File.WriteAllText(html, sb.ToString()); return 0; }
            foreach (var n in JointCards.Names.Where(n => only == null || n.Split('.')[0] == only)) sb.Append($"<figure>{JointCards.Named(n).ToSvg(330)}<figcaption>{n}</figcaption></figure>"); Console.WriteLine("card faces outside their plane: " + Ook.Steel.Core.UI.Iso.Folded);
            foreach (var code in JointRules.Codes.Where(c => only == null || c == only))
            {
                int no = 0; foreach (var k in new[] { new Case { Name = "typical" } }.Concat(Cases(code).Where((k, i) => part == null ? i % 7 == 0 : k.Name.Contains(part))))
                {
                    JointData d; try { d = k.A == null ? JointSketches.Typical(code) : JointData.Of(code, k.A, k.B, k.C); } catch (OokException) { if (k.A == null) throw; continue; }
                    var p = JointRules.Defaults(code, d); var fields = JointRules.Fields(code, d); JointRules.Evaluate(code, d, p); Func<string, string> num = q => fields.FirstOrDefault(f => f.Key == q) is FieldDef f ? f.Shown(p.S(q)) : null; var views = JointSketches.Of(code, d); var seen = new HashSet<string>(views.SelectMany(v => v.sketch.DimKeys));
                    var none = fields.Where(f => f.Sym != "" && f.Kind != FieldKind.Info && f.Applies(fields, p) && !seen.Contains(f.Key)).Select(f => f.Key).ToList(); var (t, o) = (views.Sum(v => v.sketch.LabelProblems(null, num).touching), views.Sum(v => v.sketch.LabelProblems(null, num).leftOut));
                    if (fields.Any(f => f.Key == "bl2"))   // the tick for a second line of bolts redraws the sketches
                    {
                        var q = new ParamSet(p); q.Set("bl2", true); q = new AutoSize(fields, v => JointRules.Evaluate(code, d, v)).Solve(new ParamSet(p), q, new HashSet<string>(fields.Where(f => f.Kind == FieldKind.Number).Select(f => f.Key))); Func<string, string> nq = z => fields.FirstOrDefault(f => f.Key == z) is FieldDef f ? f.Shown(q.S(z)) : null;
                        var w2 = JointSketches.Of(code, d, q); int touch = w2.Sum(v => v.sketch.LabelProblems(null, nq).touching); bool shown = w2.Any(v => v.sketch.DimKeys.Contains("p2")); if (touch > 0 || !shown) { bad++; Console.WriteLine($"sketch {code} {k.Name} two lines: p2 {(shown ? "shown" : "NOT SHOWN")}, labels touching {touch}"); }
                        if (no < 2) foreach (var (v, sk) in w2) sb.Append($"<figure>{sk.ToSvg(500, null, nq)}<figcaption>{code} {k.Name} two lines, {v}</figcaption></figure>");
                    }
                    if (none.Count + t > 0) { bad++; if (no < 6) Console.WriteLine($"sketch {code} {k.Name}: not shown {string.Join(",", none)}; labels touching {t}, left out {o}"); } if (no++ > 3 && part == null) continue;
                    sb.Append($"<div>{code} {k.Name}<br>"); foreach (var (v, sk) in views) sb.Append($"<figure>{sk.ToSvg(500, null, num)}<figcaption>{v}</figcaption></figure>"); sb.Append("</div>");
                }
            }
            System.IO.File.WriteAllText(html, sb.ToString()); Console.WriteLine($"{bad} sketches with remarks");
        }
        Console.WriteLine($"{runs} layouts, {wrong} with faults, {notes} with failed checks"); return wrong > 0 ? 1 : 0;
    }
}

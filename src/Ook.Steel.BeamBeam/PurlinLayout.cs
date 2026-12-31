using System;
using System.Collections.Generic;
using System.Linq;
using Ook.Steel.Core;
using Ook.Steel.Core.Families;
using Ook.Steel.Core.Storage;
using P3 = Ook.Steel.Core.UI.Iso.P3;

namespace Ook.Steel.BeamBeam
{
    /// <summary>L4 to L6: a purlin (or any light beam) lying on the main one, level or on a slope. Everything is drawn in the frame of the joint: x along the purlin, y along the main beam,
    /// z square to it, so that a slope changes nothing. One purlin that runs through, or two that meet over the main beam.</summary>
    public partial class JBuilder
    {
        /// <summary>Top of the main member, underside of the upper one, the space between them, half of the upper section along y and z, its middle along y.</summary>
        double Zm => J.Fy; double Hy => J.S.Half(Y); double Hz => J.S.Half(Z); double Zs => J.S.P.Z - Hz; public double Lift => Zs - Zm; double Y0 => J.S.At(J.S.Reach(0), 0, 0).Y;
        /// <summary>Flat width of the main member to each side of its middle.</summary>
        public double FlatX => J.Fx - (M.S == Shape.Q ? M.Cr : 1);
        bool Meeting2 => J.S2 != null;
        /// <summary>The side of the upper member that gets the angle or the plate: the back of a channel; a tube takes either.</summary>
        double Back => J.S.C.S == Shape.U ? -Math.Sign(J.S.W.Y) : P.S("side", "Right") == "Right" ? 1 : -1;
        /// <summary>Bolts along the purlin: on both sides of the middle, or in each of the two ends.</summary>
        double[] AlongX() { int n = Math.Max(1, P.I("nb", 1)); return Meeting2 ? Sg.SelectMany(i => Enumerable.Range(0, n).Select(k => i * (D("gap") / 2 + D("eb") + k * D("p1")))).OrderBy(v => v).ToArray() : Spread(n, D("p1")); }

        /// <summary>The ends of the upper members: two are cut to the gap between them; one that ends here is lengthened to the edge of the main flange. reach: how far the parts go along it.</summary>
        void UpperEnds(double[] xs, double reach)
        {
            if (Meeting2)
            {
                foreach (var s in Sides) End(s, D("gap") / 2); var b = J.S2; double off = Math.Max(Math.Abs(b.P.Z - J.S.P.Z), Math.Max(Math.Abs(b.C.H - J.S.C.H), Math.Abs(b.C.B - J.S.C.B)));
                Rule(off <= 1 && b.C.S == J.S.C.S, Severity.Error, $"Both beams of one depth and level: difference {F(off)} ≤ 1"); if (b.C.S == Shape.U) Rule(b.W.Dot(J.S.W) > 0.9, Severity.Error, "Both channels open to the same side"); return;
            }
            RunOut(xs, reach);
        }
        void RunOut(double[] xs, double reach)
        {
            double to = Math.Max(reach, J.Fx); foreach (var i in Sg) { double have = i < 0 ? -J.S.T0 : J.S.T1; if (have < reach - 0.05) L.Trims.Add((1, new P3(i * to, 0, J.S.P.Z), X * i)); }
        }
        /// <summary>The main member has to go on as far as the parts on it reach.</summary>
        void OnMain(double y0, double y1) { double lo = Math.Min(y0, y1), hi = Math.Max(y0, y1), room = Math.Min(lo - J.M.T0, J.M.T1 - hi); if (room < 200) Least("Parts on the main beam, room to its end", room, 0); }
        void Lifted(double most)
        {
            Rule(Lift > -1.5, Severity.Error, $"The members overlap by {F(-Lift)} ≤ 1.5"); Rule(Lift <= most + 0.05, Severity.Error, $"Gap between the members {F(Lift)} ≤ {F(most)}");
            if (Lift > 1.5) Note("The upper beam does not rest on the main one: the bolts carry all its load");
        }
        void Downhill() { if (J.S.C.S == Shape.U && Math.Abs(J.Up.Y) > 0.03 && J.S.W.Y * J.Up.Y < 0) Note("The channel opens down the slope: usually its flanges point up the slope, it twists less that way"); }
        /// <summary>Ribs in the main beam in line with the web of the upper one; off by default (Pavel 2026-12-31).</summary>
        void MainRib()
        {
            if (!M.Open) return; if (!P.B("ribM")) { Note("Without ribs the web under the beam has to be checked for crushing and buckling (EN 1993-1-5 section 6)"); return; }
            var c = J.S.C; double t = D("tr"), y = c.S == Shape.Q ? Y0 : Y0 + (c.Web0 + c.Web1) / 2 * J.S.W.Y; BothRibs("rm", new P3(0, y, 0), Z, J.M.W, M, t, Kr); WeldRule("Rib weld", Kr, t, M.Tw, M.H / 2); Tag(2, "tr", new P3(0, y, -M.H / 4)); Tag(2, "kfr", new P3(0, y, 0));
        }
        /// <summary>Free height of the upper web for bolts: from the underside of the beam.</summary>
        public static double Flange(Sec c) => c.S == Shape.Q ? c.Cr : c.Tf + c.R;
        void InWeb(double z0, double z1) { var c = J.S.C; double f = Flange(c); Least(c.S == Shape.Q ? "Bolts on the flat side of the tube, room" : "Bolts on the web of the upper beam, room to its flange", Math.Min(z0 - Zs, Zs + 2 * Hz - z1) - f, Nut(Dia)); }
        void EndBolts(double[] xs)
        {
            if (Meeting2) { Detailing.EdgeMin(L.Checks, "Bolt to beam end", D("eb"), Dia); if (P.I("nb", 1) * Rows < 2) Note("Only one bolt holds each beam: it can turn, take two where there is room"); }
            if (P.I("nb", 1) > 1) Detailing.Pitch(L.Checks, "Bolt pitch p1", D("p1"), Dia, true, Math.Min(J.S.C.Open ? J.S.C.Tw : J.S.C.Wall, 99), false); if (Rows > 1) Detailing.Pitch(L.Checks, "Bolt pitch p2", D("p2"), Dia, true, Math.Min(J.S.C.Open ? J.S.C.Tw : J.S.C.Wall, 99), false);
        }
        void AlongDims(double[] xs, double half, double e, string edge, double z)
        {
            int n = P.I("nb", 1); double a = xs.Where(v => v > 0).DefaultIfEmpty(0).Min(); if (Meeting2) { Dim(0, "gap", new P3(-D("gap") / 2, 0, z), new P3(D("gap") / 2, 0, z)); Dim(0, "eb", new P3(D("gap") / 2, 0, z), new P3(a, 0, z)); if (n > 1) Dim(0, "p1", new P3(a, 0, z), new P3(a + D("p1"), 0, z)); }
            else if (n > 1) Dim(0, "p1", new P3(xs[n - 2], 0, z), new P3(xs[n - 1], 0, z)); Dim(0, edge, new P3(half - e, 0, z), new P3(half, 0, z));
        }

        /// <summary>L4: an angle welded to the main beam, the web of the purlin bolted to it.</summary>
        void OnAngle()
        {
            var s = _plain; var c = J.S.C; var a = AngleDims.Parse(P.S("angle")); double e = Back, y = Y0 + e * Hy, wb = D("wb"), p2 = D("p2"); int d = Dia, rows = Rows; var xs = AlongX(); double half = xs.Max() + D("e1"); UpperEnds(xs, xs.Max() + 1.5 * Detailing.D0(d)); Lifted(20);
            Angle(s, "ang", a.Name, new P3(-half, y, Zm), X, Z, Y * e, 2 * half); double through = c.S == Shape.Q ? 2 * Hy : c.Tw, top = wb + (rows - 1) * p2;
            foreach (var x in xs) for (int k = 0; k < rows; k++) Bolt(s, "ang", new P3(x, y + e * a.T, Zm + wb + k * p2), Y * e, Z, a.T + through);
            Weld(s, "angle", "m", new P3(-half + 1, y + e * a.B, Zm), X, Z, Y * e, 2 * half - 2, Kf); foreach (var i in Sg) Weld(s, "angle", "m", new P3(i * half, y + e * (a.T + 2), Zm), Y * e, Z, X * i, FlatX - half >= Leg(Kf) ? a.B - a.T - 2 : 0, Kf);
            Least("Angle on the flat part of the main member, room", FlatX - half, 0); Detailing.ClearOfRoot(L.Checks, "Bolts in the angle", wb - a.T - a.R, d, Nut(d)); InWeb(Zm + wb, Zm + top); Detailing.EdgeMin(L.Checks, "Bolt to the edge of the angle", Math.Round(a.A - top, 2), d, Detailing.Rolled); Detailing.EdgeMin(L.Checks, "Bolt to the end of the angle", D("e1"), d);
            Most("Angle below the top of the upper beam", a.A, Lift + 2 * Hz); EndBolts(xs); WeldRule("Angle weld", Kf, a.T, M.S == Shape.Q ? M.Wall : M.TfTip, 2 * half - 2); OnMain(y, y + e * (a.B + Leg(Kf))); Downhill(); MainRib(); Tight(c);
            Dim(2, "wb", new P3(0, y, Zm), new P3(0, y, Zm + wb)); if (rows > 1) Dim(2, "p2", new P3(0, y, Zm + wb), new P3(0, y, Zm + wb + p2)); Dim(0, "info_H", new P3(-half, 0, Zm + a.A), new P3(half, 0, Zm + a.A)); AlongDims(xs, half, D("e1"), "e1", Zm + top); Tag(2, "angle", new P3(0, y + e * a.T / 2, Zm + a.A)); Tag(2, "kf", new P3(0, y + e * a.B, Zm));
        }

        /// <summary>L5: a plate standing on the main beam with a rib behind it, the web of a channel bolted to it.</summary>
        void OnPlate()
        {
            var s = _plain; var c = J.S.C; double e = Back, y = Y0 + e * Hy, t = D("tp"), tr = D("tst"), wb = D("wb"), p2 = D("p2"), bg = D("bg"), hr = D("hs"), q = Kf + 6; int d = Dia, rows = Rows; var xs = AlongX(); double half = xs.Max() + D("e2"), hp = wb + (rows - 1) * p2 + D("e1"), yo = y + e * t; UpperEnds(xs, xs.Max() + 1.5 * Detailing.D0(d)); Lifted(20);
            Slab(s, "up", new P3(-half, y, Zm), X, Z, 2 * half, hp, Y * e, t, PartRole.Cover); var rib = Slab(s, "gus", new P3(-tr / 2, yo, Zm), Y * e, Z, bg, hr, X, tr, PartRole.Rib); rib.Cut(false, false, q, q); rib.Cut(true, true, Math.Max(1, bg - 20), Math.Max(1, hr - 20));
            foreach (var x in xs) for (int k = 0; k < rows; k++) Bolt(s, "up", new P3(x, yo, Zm + wb + k * p2), Y * e, Z, t + c.Tw);
            Weld(s, "plate", "m", new P3(-half + 1, yo, Zm), X, Z, Y * e, 2 * half - 2, Kf); if (Lift >= Leg(Kf) + 1) Weld(s, "plate", "m", new P3(-half + 1, y, Zm), X, Z, Y * -e, 2 * half - 2, Kf);
            foreach (var i in Sg) { Weld(s, "gusset", "m", new P3(i * tr / 2, yo + e * (q + 1), Zm), Y * e, Z, X * i, bg - q - 3, Kf); Weld(s, "gusset", "up", new P3(i * tr / 2, yo, Zm + q + 1), Z, Y * e, X * i, hr - q - 3, Kf); }
            Least("Plate on the flat part of the main member, room", FlatX - half, 0); InWeb(Zm + wb, Zm + wb + (rows - 1) * p2); Detailing.EdgeMin(L.Checks, "Bolt to plate edge (vertical)", D("e1"), d); Detailing.EdgeMin(L.Checks, "Bolt to plate edge (horizontal)", D("e2"), d); Most("Plate below the top of the upper beam", hp, Lift + 2 * Hz); Most("Rib below the top of the plate", hr, hp);
            Most("Rib width", bg, 14 * tr, Severity.Warning); EndBolts(xs); WeldRule("Plate weld", Kf, Math.Min(t, tr), M.S == Shape.Q ? M.Wall : M.TfTip, Math.Min(2 * half - 2, bg - q - 3)); OnMain(y, y + e * (t + bg)); Downhill(); MainRib();
            Dim(2, "wb", new P3(0, y, Zm), new P3(0, y, Zm + wb)); if (rows > 1) Dim(2, "p2", new P3(0, y, Zm + wb), new P3(0, y, Zm + wb + p2)); Dim(2, "e1", new P3(0, y, Zm + hp - D("e1")), new P3(0, y, Zm + hp)); Dim(2, "bg", new P3(0, yo, Zm), new P3(0, yo + e * bg, Zm)); Dim(2, "hs", new P3(0, yo + e * bg, Zm), new P3(0, yo + e * bg, Zm + hr)); Tag(2, "tp", new P3(0, y + e * t / 2, Zm + hp)); Tag(2, "kf", new P3(0, yo + e * bg, Zm));
            Dim(0, "info_H", new P3(half, 0, Zm), new P3(half, 0, Zm + hp)); Dim(0, "info_W", new P3(-half, 0, Zm), new P3(half, 0, Zm)); AlongDims(xs, half, D("e2"), "e2", Zm + wb + (rows - 1) * p2); Tag(0, "tst", new P3(0, 0, Zm + hr / 2));
        }

        /// <summary>The purlin stands on a plate (as thick as the gap in the model), or lies on the beam itself: then two plates at its sides.</summary>
        public bool OnLugs => Lift <= 1.5;
        /// <summary>L6: plates welded to the underside or the sides of the purlin and bolted to the main flange.</summary>
        void BelowPlate()
        {
            var s = _plain; var c = J.S.C; bool lugs = OnLugs; double t = lugs ? D("tp") : Lift, gm = D("gm"), wy = D("ay") / 2 + D("e1"), top = Zm + t, r = c.S == Shape.Q ? c.Cr : 0; int d = Dia; var xs = FlangeRows(M, gm).Select(w => w * J.M.W.X).OrderBy(v => v).ToArray(); double hx = xs.Max(Math.Abs) + D("e2");
            UpperEnds(xs, hx); Rule(Lift > -1.5, Severity.Error, $"The members overlap by {F(-Lift)} ≤ 1.5"); if (!lugs) { Rule(Lift >= 4.95 && Lift <= 40.05, Severity.Error, $"Gap for the plate under the beam {F(Lift)}: 5…40"); if (Math.Abs(Lift - Math.Round(Lift)) > 0.05) Note($"The plate is as thick as the gap in the model: {F(Lift)}. Move the beam to get a usual thickness"); }
            // the weld root moves in to a rounded corner until its toe touches the tube
            double z1 = Math.Min(r, (lugs ? t : 0) + Kf), sh = r <= z1 ? 0 : r - Math.Sqrt(r * r - (r - z1) * (r - z1));
            foreach (var (x0, x1, k) in Meeting2 ? new[] { (D("gap") / 2, hx, "R"), (-hx, -D("gap") / 2, "L") } : new[] { (-hx, hx, "") })
            {
                if (!lugs) Slab(s, "base" + k, new P3(x0, Y0 - wy, Zm), X, Y, x1 - x0, 2 * wy, Z, t, PartRole.End);
                foreach (var i in Sg)
                {
                    string id = lugs ? "lug" + (i > 0 ? "B" : "A") + k : "base" + k; if (lugs) Slab(s, id, new P3(x0, i > 0 ? Y0 + Hy : Y0 - wy, Zm), X, Y, x1 - x0, wy - Hy, Z, t, PartRole.End);
                    Weld(s, "beam", id, new P3(x0 + 1, Y0 + i * (Hy - sh), top), X, Z, Y * i, x1 - x0 - 2, Kf); foreach (var x in xs.Where(v => v > x0 && v < x1)) Bolt(s, id, new P3(x, Y0 + i * D("ay") / 2, top), Z, X, t + FlangeAt(M, x * Math.Sign(J.M.W.X), d));
                }
                WeldRule("Beam weld", Kf, c.S == Shape.Q ? c.Wall : c.TfTip, t, x1 - x0 - 2);
            }
            if (r > 3) Note("The weld lies beside the rounded corner of the tube (flare weld): its throat is smaller than that of a fillet weld"); FlangeRule("Bolts in the main flange", M, gm, d); Detailing.EdgeMin(L.Checks, "Bolt to the plate side", D("e1"), d); Detailing.EdgeMin(L.Checks, "Bolt to plate edge (horizontal)", D("e2"), d); if (Meeting2) Detailing.EdgeMin(L.Checks, "Bolt to the inner end of the plate", Math.Round(xs.Max() - D("gap") / 2, 2), d);
            Least("Washer clear of the beam and its weld", D("ay") / 2 - Hy - Leg(Kf), AnchorSizes.All[d].D2 / 2 + 2); Most("Plate inside the main flange", hx, J.Fx + 20, Severity.Warning); OnMain(Y0 - wy, Y0 + wy); Downhill(); MainRib();
            double yb = D("ay") / 2; Dim(2, "ay", new P3(0, Y0 - yb, top), new P3(0, Y0 + yb, top)); Dim(2, "e1", new P3(0, Y0 + yb, top), new P3(0, Y0 + wy, top)); Dim(2, "info_L", new P3(0, Y0 - wy, Zm), new P3(0, Y0 + wy, Zm)); Tag(2, "tp", new P3(0, Y0 + wy, Zm + t / 2)); Tag(2, "kf", new P3(0, Y0 + Hy - sh, top));
            Dim(1, "gm", new P3(xs.Length > 1 ? xs[0] : J.M.W.X * M.Web1, Y0 - yb, top), new P3(xs[xs.Length - 1], Y0 - yb, top)); double far = xs.OrderByDescending(Math.Abs).First(), sg = Math.Sign(far); Dim(1, "e2", new P3(far, Y0 - yb, top), new P3(sg * hx, Y0 - yb, top)); if (Meeting2) Dim(1, "gap", new P3(-D("gap") / 2, Y0, top), new P3(D("gap") / 2, Y0, top)); Dim(1, "info_W", new P3(-hx, Y0 + wy, top), new P3(hx, Y0 + wy, top));
        }
    }
}

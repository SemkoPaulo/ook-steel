using System;
using System.Collections.Generic;
using System.Linq;
using Ook.Steel.Core;
using Ook.Steel.Core.Families;
using Ook.Steel.Core.Storage;
using P3 = Ook.Steel.Core.UI.Iso.P3;

namespace Ook.Steel.BeamBeam
{
    /// <summary>Which members suit L4 to L6, their usual sizes and fields.</summary>
    static class PurlinRules
    {
        static readonly int[] Dias = { 24, 20, 16, 12, 10 };
        static double C5(double v) => U.Ceil5(v);
        static string F(double v) => U.F(Math.Round(v, 1));
        public const string Turn = "turned about its axis against the lower one";

        /// <summary>Angle by which the sections of the two members are turned against each other about the axis of the upper one, degrees; 0: flat on each other.</summary>
        static double Twist(Bar b) { double a = Math.Atan2(b.D.Dot(new P3(b.A.Y, -b.A.X, 0)), b.D.Z) * 180 / Math.PI; a -= 90 * Math.Round(a / 90); return Math.Abs(a); }
        /// <summary>For every type where one member lies on the other: flat on each other, at most 30° of slope; null: fine.</summary>
        public static string Flat(Joint j)
        {
            double t = Math.Max(Math.Max(Twist(j.M), Twist(j.S)), j.S2 == null ? 0 : Twist(j.S2)), slope = Math.Acos(Math.Max(-1, Math.Min(1, Math.Abs(j.Up.Z)))) * 180 / Math.PI;
            if (t > 0.51) return $"The upper beam is {Turn}: {F(t)}°. In Revit set its Cross-Section Rotation so that it lies flat."; return slope > 30.5 ? $"Slope {F(slope)}° ≤ 30°" : null;
        }
        public static string Refuse(string code, Joint j)
        {
            Sec m = j.M.C, c = j.S.C; var x = new JBuilder(code, j, new ParamSet()); if (j.Up.Z < 0.7) return "The secondary beam has to lie on the main one."; if (m.Open && j.MWeb) return "The main beam has to touch with its flange.";
            if (c.Open && j.SWeb) return "The upper beam lies on its web: turn it upright."; if (x.Lift > 40.05) return $"The upper beam above the main one: {F(x.Lift)} ≤ 40"; if (j.S2 != null && (j.S2.C.Pair || j.S2.C.S != c.S)) return "The two beams that meet have different sections.";
            if (code == "L6")
            {
                if (!m.Open) return "Bolts need an open flange: on a tube use L4 or Q4."; if (FitDia(m) < 10) return "The flanges are too narrow for bolts M10."; if (x.OnLugs && c.Open) return "The beam lies right on the main one: use L1 or L4. For a plate under it leave a gap of its thickness, 5 to 40 mm.";
                if (j.S2 != null && m.S == Shape.U) return "Two beams that meet need an I section as the main beam: a channel has only one row of bolts."; return !x.OnLugs && x.Lift < 4.95 ? $"Gap under the upper beam {F(x.Lift)} mm: a plate needs 5 to 40 mm, or let the beam touch." : null;
            }
            if (x.Lift > 20.05) return $"The upper beam above the main one: {F(x.Lift)} ≤ 20"; if (c.S == Shape.I) return "The flange of an I section is in the way of a plate at its web: use L1 or L6.";
            if (code == "L5") { if (c.S != Shape.U) return "For channels. For tubes use L4 or L6."; if (c.H - 2 * JBuilder.Flange(c) < 2.4 * Detailing.D0(12) + 2 * JBuilder.Nut(12)) return "The channel is too low for two rows of bolts: use L4."; }
            return null;
        }
        static int FitDia(Sec c) => JointRules.FitDia(c);

        /// <summary>A light beam that a purlin usually is: it gets no ribs by default (Pavel 2026-12-31).</summary>
        public static bool Light(Joint j) => Math.Abs(j.Up.Z) < 0.9994 || j.S.C.H <= 240.5 && j.S.C.H <= 0.67 * j.M.C.H;

        public static void Sizes(string code, Joint j, ParamSet p, Func<string, List<string>> thick, int typed = 0, string angle = null)
        {
            var Dias = typed > 0 ? new[] { typed } : PurlinRules.Dias;
            Sec m = j.M.C, c = j.S.C; var x = new JBuilder(code, j, p); double hv = 2 * j.S.Half(new P3(0, 0, 1)), hy = j.S.Half(new P3(0, 1, 0)), fl = JBuilder.Flange(c), lift = Math.Max(0, x.Lift), wall = m.S == Shape.Q ? m.Wall : m.TfTip; bool two = j.S2 != null; var T = thick(null); string Plate(double t) => T.FirstOrDefault(v => int.Parse(v) >= t - 1e-6) ?? "40";
            p["side"] = j.Up.Y > 0.03 ? "Left" : "Right"; p.Set("gap", 10); p.Set("ribM", false); p["tr"] = Plate(Math.Max(8, m.Open ? m.Tw : 8)); p.Set("kfr", Detailing.DefaultLeg(p.D("tr"), m.Open ? m.Tw : 8)); int big = typed > 0 ? typed : hv <= 100.5 ? 12 : hv <= 220 ? 16 : 20;
            if (code == "L4")
            {
                double want = hv <= 85 ? 60 : hv <= 105 ? 70 : hv <= 145 ? 80 : hv <= 225 ? 100 : hv <= 305 ? 120 : 150, most = lift + hv; bool found = false; var angles = AngleFamily.Equal.Where(a => a.A >= 50 && a.A <= 150 && a.A <= most + 0.05).OrderBy(a => a.A < want ? 1 : 0).ThenBy(a => a.A < want ? -a.A : a.A).ThenBy(a => a.T).ToList(); if (angle != null) angles = AngleFamily.Equal.Where(a => a.Name == angle).ToList();
                foreach (var (rows, nb) in two ? new[] { (2, 1), (1, 2), (1, 1) } : new[] { (1, 2), (1, 1) })
                {
                    foreach (var d in Dias.Where(v => v <= big))
                    {
                        double d0 = Detailing.D0(d), nut = JBuilder.Nut(d), e = C5(1.5 * d0), p2 = C5(2.4 * d0), p1 = C5(3 * d0), half = two ? 5 + e + (nb - 1) * p1 + e : (nb - 1) * p1 / 2 + e; if (half > x.FlatX && nb > 1) { p1 = C5(2.4 * d0); half = two ? 5 + 2 * e + p1 : p1 / 2 + e; } if (half > x.FlatX) continue;
                        foreach (var a in angles.Where(v => angle != null || v.T >= (d <= 10 ? 5 : d <= 12 ? 7 : d <= 16 ? 9 : 10) && v.T <= 15))
                        {
                            double lo = Math.Ceiling(Math.Max(a.T + a.R + nut, lift + fl + nut)), hi = Math.Min(a.A - 1.3 * d0, lift + hv - fl - nut), w = rows > 1 ? C5(lo) : Math.Max(lo, Math.Min(C5(0.55 * a.A), Math.Floor(hi))); if (w + (rows - 1) * p2 > hi + 0.01) continue;
                            p["bolt"] = "M" + d; p["angle"] = a.Name; p.Set("wb", w); p.Set("p2", p2); p.Set("p1", p1); p.Set("e1", e); p.Set("eb", e); p.Set("nb", nb); p.Set("rows", rows); p.Set("kf", Detailing.DefaultLeg(a.T, wall)); found = true; break;
                        }
                        if (found) break;
                    }
                    if (found) return;
                }
                p["bolt"] = "M10"; p["angle"] = "L60x6"; p.Set("wb", 30); p.Set("p2", 30); p.Set("p1", 35); p.Set("e1", 20); p.Set("eb", 20); p.Set("nb", 1); p.Set("rows", 1); p.Set("kf", Detailing.DefaultLeg(6, wall)); return;
            }
            if (code == "L5")
            {
                if (big < 16 && typed == 0) big = 16; foreach (var d in Dias.Where(v => v <= big && (v >= 12 || typed > 0)))
                {
                    double d0 = Detailing.D0(d), nut = JBuilder.Nut(d), e = C5(1.5 * d0); p["bolt"] = "M" + d; p["tp"] = Plate(Math.Max(10, 0.6 * d)); p["tst"] = Plate(Math.Max(8, 0.8 * p.D("tp"))); p.Set("kf", Detailing.DefaultLeg(Math.Min(p.D("tp"), p.D("tst")), wall));
                    double lo = Math.Ceiling(Math.Max(lift + fl, p.D("kf") + 2) + nut), hi = lift + hv - fl - nut, span = hi - lo, p2 = Math.Max(C5(2.4 * d0), Math.Floor(Math.Min(Math.Min(C5(0.42 * hv), span), 14 * Math.Min(c.Tw, p.D("tp"))) / 5) * 5), clear = p.D("tst") + 2 * (nut + p.D("kf") + 3);
                    p.Set("rows", 2); p.Set("p2", p2); p.Set("wb", Math.Max(lo, Math.Min(C5(lo + (span - p2) / 2), Math.Floor(hi - p2)))); p.Set("e1", C5(1.5 * d0)); p.Set("e2", e); p.Set("nb", two ? 1 : 2); p.Set("p1", C5(Math.Max(3 * d0, clear))); p.Set("eb", C5(Math.Max(1.5 * d0, (clear - 10) / 2)));
                    double hp = p.D("wb") + p2 + p.D("e1"); if (hp > lift + hv) { hp = Math.Floor(lift + hv); p.Set("e1", hp - p.D("wb") - p2); } p.Set("hs", Math.Floor((hp - 10) / 5) * 5); p.Set("bg", Math.Min(C5(0.55 * hp), 14 * p.D("tst")));
                    double half = (two ? 5 + p.D("eb") : p.D("p1") / 2) + e; if (span >= p2 && half <= x.FlatX && p.D("e1") >= 1.3 * d0) break;
                }
                return;
            }
            {
                int d = Math.Min(hv <= 105 ? 12 : hv <= 200 ? 16 : 20, FitDia(m)); double d0 = Detailing.D0(d), t = x.OnLugs ? 0 : lift; p["bolt"] = "M" + d; p["tp"] = Plate(Math.Max(8, Math.Max(0.6 * d, 0.6 * (c.S == Shape.Q ? c.Cr : 0)))); if (t == 0) t = p.D("tp"); p.Set("kf", Detailing.DefaultLeg(Math.Min(t, c.S == Shape.Q ? c.Wall : c.TfTip), c.S == Shape.Q ? c.Wall : c.TfTip));
                p.Set("gm", JointRules.GaugeOf(m, d)); p.Set("ay", 2 * C5(hy + p.D("kf") + AnchorSizes.All[d].D2 / 2 + 3)); p.Set("e1", C5(1.5 * d0)); p.Set("e2", C5(1.5 * d0)); if (m.S == Shape.I) { double room = Math.Floor((m.B - p.D("gm")) / 2); if (room >= 1.3 * d0 && room < p.D("e2")) p.Set("e2", room); }
            }
        }

        public static void Fields(string code, JointData jd, List<string> dias, List<string> thick, List<FieldDef> L)
        {
            var j = jd.J; Sec m = j.M.C, c = j.S.C; bool two = jd.Two; void Fld(string g, string k, string label, string sym = "", params string[] needs) => L.Add(new FieldDef(g, k, label) { Sym = sym, Needs = needs.Length > 0 ? needs : null });
            void Pick(string g, string k, string label, List<string> o, string sym = "", params string[] needs) => L.Add(new FieldDef(g, k, label, FieldKind.Choice) { Options = o, Sym = sym, Needs = needs.Length > 0 ? needs : null }); void Count(string g, string k, string label) => L.Add(new FieldDef(g, k, label, FieldKind.Number, ""));
            void Side(string g, string label) { if (c.S != Shape.U) Pick(g, "side", label, new List<string> { "Right", "Left" }); } void Gap(string g) { if (two) Fld(g, "gap", "Gap between the beam ends", "g"); }
            string[] along = two ? new[] { "e1", "eb", "p1" } : new[] { "e1", "p1" };
            if (code == "L4")
            {
                Side("Angle", "Side with the angle"); Pick("Angle", "angle", "Angle", AngleFamily.Equal.Where(a => a.A >= 50 && a.A <= 150).Select(a => a.Name).ToList(), "A"); L.Add(FieldDef.Size("Angle", "info_H", "Angle length", "L", null, along)); Gap("Angle"); Pick("Bolts", "bolt", "Bolt size", dias, "d");
                Count("Bolts", "nb", two ? "Bolts along each beam" : "Bolts along the beam"); Count("Bolts", "rows", "Number of bolt rows"); Fld("Bolts", "wb", "Bolts from the heel", "w1"); Fld("Bolts", "p1", "Pitch along the beam", "p1"); Fld("Bolts", "p2", "Pitch across the beam", "p2"); Fld("Bolts", "e1", "Bolt to the end of the angle", "e1"); if (two) Fld("Bolts", "eb", "Bolt to beam end", "eb");
            }
            else if (code == "L5")
            {
                Pick("Plate", "tp", "Plate thickness", thick, "tp"); L.Add(FieldDef.Size("Plate", "info_H", "Plate length", "L", null, "wb", "p2", "e1")); L.Add(FieldDef.Size("Plate", "info_W", "Plate width", "W", null, two ? new[] { "e2", "eb", "p1" } : new[] { "e2", "p1" })); Gap("Plate");
                Pick("Rib of the plate", "tst", "Rib thickness", thick, "ts"); Fld("Rib of the plate", "bg", "Rib width along the main beam", "b1"); Fld("Rib of the plate", "hs", "Rib length (upright)", "hs"); Pick("Bolts", "bolt", "Bolt size", dias, "d"); Count("Bolts", "nb", two ? "Bolts along each beam" : "Bolts along the beam"); Count("Bolts", "rows", "Number of bolt rows");
                Fld("Bolts", "wb", "First row above the main beam", "w1"); Fld("Bolts", "p1", "Pitch along the beam", "p1"); Fld("Bolts", "p2", "Pitch across the beam", "p2"); Fld("Bolts", "e1", "Bolt to plate edge (vertical)", "e1"); Fld("Bolts", "e2", "Bolt to plate edge (horizontal)", "e2"); if (two) Fld("Bolts", "eb", "Bolt to beam end", "eb");
            }
            else
            {
                if (new JBuilder(code, j, new ParamSet()).OnLugs) Pick("Plate", "tp", "Plate thickness", thick, "tp"); else L.Add(new FieldDef("Plate", "info_tp", "Plate thickness (the gap in the model)", FieldKind.Info));
                L.Add(FieldDef.Size("Plate", "info_L", "Plate length", "L", null, "e1", "ay")); L.Add(FieldDef.Size("Plate", "info_W", "Plate width", "W", null, "e2")); Gap("Plate"); Pick("Bolts", "bolt", "Bolt size", dias, "d"); Fld("Bolts", "gm", m.S == Shape.U ? "Bolts from the web of the main beam" : "Gauge across the main flange", "p3"); Fld("Bolts", "ay", "Bolt spacing along the main member", "p1"); Fld("Bolts", "e1", "Bolt to plate edge (along the main beam)", "e1"); Fld("Bolts", "e2", "Bolt to plate edge (across the main beam)", "e2");
            }
            if (m.Open) { L.Add(new FieldDef("Ribs", "ribM", "Ribs in the main beam", FieldKind.Bool)); Pick("Ribs", "tr", "Rib thickness", thick, "tr", "ribM"); }
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using Ook.Steel.Core;
using Ook.Steel.Core.Families;
using Ook.Steel.Core.Storage;
using P3 = Ook.Steel.Core.UI.Iso.P3;

namespace Ook.Steel.BeamBeam
{
    /// <summary>What a joint needs to know about its members, without Revit types.</summary>
    public class JointData
    {
        public string Code; public Joint J;
        /// <summary>Another way to join the same two members: the other one runs through (both end here).</summary>
        public Joint Alt;
        /// <summary>Names of the choice "which member runs through": of J and of Alt.</summary>
        public string Run0 = "Member 1", Run1 = "Member 2";
        public Joint Now(ParamSet p) => Alt != null && p.S("run") == Run1 ? Alt : J;
        /// <summary>Usual sizes of J and of Alt.</summary>
        internal ParamSet Def0, Def1;
        public bool Two => J.S2 != null;

        /// <summary>The joint of this type between two members, or an exception with the reason why it does not suit them.</summary>
        public static JointData Of(string code, Bar a, Bar b, Bar second = null) => new JointData().Set(code, a, b, second);
        protected JointData Set(string code, Bar a, Bar b, Bar second)
        {
            var meet = second != null && JointRules.Purlin(code) ? Meet.Over : JointRules.MeetOf(code); Joint j;
            if (meet == Meet.Cross) { bool swap = code == "Q7" ? b.Post && !a.Post : Above(a, b) != (code == "L3"); j = JointGeo.Of(swap ? b : a, swap ? a : b, meet); }
            else if (meet == Meet.Over && second == null) throw new OokException("Two beams are needed that meet end to end over the main beam.");
            else j = JointGeo.Of(a, b, meet, second);
            var d = this; Code = code; J = j; var alt = JointRules.Turns(code) ? j.Other : null; string no = JointRules.Refuse(code, j), no2 = alt == null ? "" : JointRules.Refuse(code, alt);
            if (no != null && no2 != null) throw JointRules.Told(no, a.Post || b.Post); if (no != null) d.J = alt; else if (alt != null && no2 == null) d.Alt = alt;
            if (d.Alt != null) { if (d.J.M.Post != d.Alt.M.Post) { d.Run0 = d.J.M.Post ? "Post" : "Beam"; d.Run1 = d.J.M.Post ? "Beam" : "Post"; } }
            return d;
        }
        /// <summary>Does a lie above b where they cross?</summary>
        public static bool Above(Bar a, Bar b)
        {
            var n = a.A.Cross(b.A); double k = n.Dot(n); if (k < 0.03) return false; var d = b.P - a.P; double t = d.Cross(b.A).Dot(n) / k, s = d.Cross(a.A).Dot(n) / k; return (a.P + a.A * t).Z > (b.P + b.A * s).Z;
        }
    }

    /// <summary>Default sizes, fields and checks of all joints of beam to beam. No Revit types here.</summary>
    public static class JointRules
    {
        public static readonly string[] Codes = { "G1", "G3", "G4", "G5", "G6", "G7", "G8", "M2", "M4", "L1", "L2", "L3", "L4", "L5", "L6", "N1", "Q1", "Q2", "Q3", "Q4", "Q5", "Q6", "Q7" };
        public static Meet MeetOf(string code) => code == "L2" ? Meet.Over : code == "L1" || code == "L3" || Purlin(code) || code == "Q4" || code == "Q7" ? Meet.Cross : code == "Q5" ? Meet.Corner : Meet.End;
        /// <summary>L4 to L6 (PurlinRules): one member that runs through, or two that meet over the main one.</summary>
        public static bool Purlin(string code) => code == "L4" || code == "L5" || code == "L6";
        /// <summary>Types for a member that lies on the other one: the tab "Purlins".</summary>
        public static bool Lies(string code) => code == "L1" || code == "L2" || Purlin(code) || code == "Q4";
        public static bool Rigid(string code) => code[0] == 'M';
        public static bool Small(string code) => code[0] == 'Q';
        public static bool Turns(string code) => code == "Q1" || code == "Q6";
        /// <summary>Types that can take a beam on the other side too.</summary>
        public static bool Both(string code) => code[0] == 'G' || code[0] == 'M' || code == "L2" || Purlin(code);
        /// <summary>Types with a post, offered by Beam to Column as well.</summary>
        public static readonly string[] WithPost = { "Q1", "Q5", "Q6", "Q7", "N1" };
        /// <summary>A reason that is worth telling when no type fits at all (Flow.NoFit); beside a column the reasons of Beam to Column are the ones to tell.</summary>
        internal static OokException Told(string no, bool post)
        {
            if (no.StartsWith("For a beam at a column", StringComparison.Ordinal)) return new FixableException(no, "column"); if (post) return new OokException(no);
            if (no.Contains("° ≤") || no.StartsWith("Only for members at right angles", StringComparison.Ordinal) || no.StartsWith("Only for level beams", StringComparison.Ordinal)) return new FixableException(no, "angle", no.Contains("° ≤") ? 2 : 1);
            if (no.Contains(PurlinRules.Turn)) return new FixableException(no, "turned");
            return no.EndsWith("not supported in this category.", StringComparison.Ordinal) ? new FixableException(no, "section") : new OokException(no);
        }
        /// <summary>Types for a secondary beam that slopes or is turned in plan; their cards show it (JointCards).</summary>
        public static readonly string[] Slanting = { "G1", "G4", "G8" };
        static bool Slanted(string code) => Slanting.Contains(code) || code == "G5";   // G5: only turned in plan, its end plate is cut along the main web (Pavel 2027-01-01)
        static readonly List<string> Thick = new[] { 4, 5, 6, 8, 10, 12, 15, 20, 25, 30, 35, 40 }.Select(x => x.ToString()).ToList();

        /// <summary>Why a type does not suit these members; null: it does.</summary>
        public static string Refuse(string code, Joint j)
        {
            Sec m = j.M.C, c = j.S.C; bool q = Small(code), square = Math.Abs(j.Skew) < 0.51 && Math.Abs(j.Slope) < 0.51;
            if (m.S == Shape.O || c.S == Shape.O) return "Round tubes are not supported in this category."; if (m.Pair || c.Pair) return "Built-up or lipped sections are not supported in this category.";
            if (!square && !Slanted(code)) return $"Only for members at right angles: here {F(j.Skew)}° in plan, {F(j.Slope)}° in slope." + (j.M.Post || j.S.Post ? "" : " For sloped or skew beams use G1, G4 or G8.");
            if (code == "G5" && Math.Abs(j.Slope) > 0.51) return $"Only for level beams: here {F(j.Slope)}° in slope. For sloped beams use G1, G4 or G8.";
            if (Math.Abs(j.Skew) > 45.5) return $"Angle in plan {F(Math.Abs(j.Skew))}° ≤ 45°"; if (Math.Abs(j.Slope) > 30.5) return $"Slope {F(Math.Abs(j.Slope))}° ≤ 30°";
            if ((j.Kind == Meet.Cross || j.Kind == Meet.Over) && PurlinRules.Flat(j) is string not) { if (code != "Q7") return not; }
            var s = new Side(0, j.S); var x = new JBuilder(code, j, new ParamSet()); bool flat = x.Flat(s); if (Purlin(code)) return PurlinRules.Refuse(code, j);
            if (j.M.Post && (code[0] == 'G' || code[0] == 'M')) return "For a beam at a column use Beam to Column."; if (code == "Q6" && j.M.Post && c.S == Shape.I) return "For an I beam at a column use the end plates of Beam to Column.";
            if (code[0] == 'G' || code[0] == 'M')
            {
                if (!c.Open) return "The secondary beam has to be an I section or a channel. For tubes use Q1 to Q3."; if (Math.Abs(j.S.W.Z) > 0.02) return "The webs of both beams have to stand upright.";
                if (code == "G8") { if (m.S != Shape.Q) return "For a main beam of square or rectangular tube. For I sections use G1."; }
                else if (m.S == Shape.Q) return "The main beam is a tube: use G8."; else if (!j.MWeb) return "The beam meets a flange of the main member, not its web.";
                if ((code == "G3" || code == "G4") && flat) return "The beam comes to the back of a channel: there is no room for a stiffener. Use G1."; if (code[0] == 'M' && m.S == Shape.U) return "Rigid joints need an I section as the main beam: a channel twists.";
                if (c.H - 2 * (c.Tf + c.R) < 40) return "The secondary beam is too small for bolts in its web."; if (s.Top(0) - m.H / 2 > c.H / 2) return "The secondary beam lies mostly above the main beam.";
                if (code == "G3" && m.B / 2 - x.Xw(s) < 10 + 2 * 1.5 * 13) return "The flanges of the main beam are too narrow for bolts inside them. Use G1 or G4.";
                if (Rigid(code) && Math.Abs(s.Top(0) - m.H / 2) > 1.5) return $"The tops of the beams have to be level: here {F(Math.Abs(s.Top(0) - m.H / 2))} mm apart."; if (code == "M4" && s.Bot(0) < -x.Zin + 30 && Math.Abs(s.Bot(0) + m.H / 2) > 1.5) return "The lower flanges nearly meet: no room to weld. Use M2.";
                if ((code == "M2" || code == "G7") && s.Bot(0) + x.FlatHi(s) < 90) return "No room for a seat under the beam: it needs 90 mm above the lower flange of the main beam."; if (j.S2 != null && j.S2.C.Pair) return "Built-up or lipped sections are not supported in this category.";
                return null;
            }
            if (code[0] == 'L')
            {
                if (!m.Open || !c.Open) return "For I sections and channels. For tubes use L4, L6 or Q4."; if (j.MWeb || j.SWeb) return "The beams have to touch with their flanges."; if (code == "L3" ? j.Up.Z > -0.7 : j.Up.Z < 0.7) return code == "L3" ? "The secondary beam has to hang under the main one." : "The secondary beam has to lie on the main one.";
                return FitDia(m) < 12 || FitDia(c) < 12 ? "The flanges are too narrow for bolts M12." : null;
            }
            if (code == "N1") return !m.Open || j.MWeb ? "The post has to stand on a flange of an I section or a channel. On a tube use Q1 or Q6." : !j.S.Post && !j.M.Post && Math.Abs(j.Up.X) < 0.7 ? "For a post that stands on a beam." : Math.Abs(j.Up.X) < 0.7 ? "For a post that stands on a beam. For a beam at the side of a column use Beam to Column." : FitDia(m) < 12 ? "The flanges are too narrow for bolts M12." : null;
            // small beams and posts
            if (c.S == Shape.I && code != "Q6") return "The secondary member has to be a tube or a channel."; if (m.S != Shape.Q && MeetOf(code) == Meet.End && !flat && code != "Q1" && code != "Q2" && code != "Q3") return "The secondary member comes between the flanges of the main one: use Q1 to Q3.";
            if (MeetOf(code) == Meet.End && !flat && code != "Q2" && s.Half(new P3(0, 0, 1)) + Math.Abs(s.B.P.Z) + 5 > x.FlatHi(s)) return "The member does not fit between the flanges of the main one. Use Q2.";
            if (code == "Q1" && flat && s.Half(new P3(0, 0, 1)) + Math.Abs(s.B.P.Z) > j.Fy + 1) return "The main member is narrower than the other one: use Q6 or let the other member run through.";
            if (code == "Q2" && c.S != Shape.Q || code == "Q5" && (c.S != Shape.Q || m.S != Shape.Q)) return code == "Q2" ? "The secondary member has to be a tube. For channels use G1." : "The mitred corner is for two tubes of one size.";
            if (code == "Q5" && (Math.Abs(j.M.A.Dot(j.S.A)) > 0.01 || Math.Abs(j.M.Half(new P3(0, 0, 1)) - j.S.Half(new P3(0, 0, 1))) > 0.5 || Math.Abs(j.M.Half(new P3(1, 0, 0)) - j.S.Half(new P3(0, 1, 0))) > 0.5)) return "The mitred corner is for two tubes of one size at 90°.";
            if (code == "Q3" && c.S == Shape.U && Math.Abs(j.S.W.Y) < 0.7) return "The back of the channel has to face the side."; if (code == "Q3" && c.S == Shape.U && Math.Abs(j.Up.Y) > 0.5 && j.S.W.Dot(j.Up) < 0) return "The back of the channel has to face down.";
            if (code == "Q4") { if (m.Open && j.MWeb) return "The main beam has to touch with its flange."; if (c.S == Shape.U && j.SWeb) return "The channel lies on its web: use Q7."; if (j.Up.Z < 0.7) return "The secondary member has to lie on the main one."; }
            if (code == "Q7") { if (c.S != Shape.U || j.S.W.Z < 0.7) return "For a channel beam with its back to the post."; if (m.S == Shape.I || m.S == Shape.U && j.M.W.Z > -0.7) return "The post has to be a tube or a channel with its back to the beam."; }
            if (code == "Q6" && m.S != Shape.Q && !j.MWeb && FitDia(m) < 10) return "The flanges are too narrow for bolts M10.";
            return null;
        }
        /// <summary>The main member is a post, or runs steeply: room for a gusset below the beam.</summary>
        static bool Upright(Joint j) => Math.Abs(j.Up.Y) > 0.7;
        /// <summary>The main member ends at this joint too.</summary>
        static bool Ends(Joint j) => Math.Min(-j.M.T0, j.M.T1) < j.S.Half(new P3(0, 1, 0)) + 20;
        static string F(double v) => U.F(Math.Round(v, 1));

        // ---------------- defaults ----------------
        static double C5(double v) => U.Ceil5(v);
        static string Plate(double t) => Thick.FirstOrDefault(x => int.Parse(x) >= t - 1e-6) ?? "40";
        static int BoltFor(double h) => h < 140 ? 12 : h < 240 ? 16 : h <= 500 ? 20 : 24;
        static readonly int[] Dias = { 24, 20, 16, 12, 10 };
        /// <summary>Largest bolt that fits a flange: clear of the root with its nut and 1.2·d0 to the edge.</summary>
        public static int FitDia(Sec c) => Dias.FirstOrDefault(d => GaugeRoom(c, d) >= 0);
        static double GaugeRoom(Sec c, int d) => (c.S == Shape.U ? c.B - c.Tw : (c.B - c.Tw) / 2) - c.R - JBuilder.Nut(d) - 1.2 * Detailing.D0(d);
        /// <summary>I section: distance of the two rows; channel: distance from the web face.</summary>
        internal static double GaugeOf(Sec c, int d) => Gauge(c, d);
        static double Gauge(Sec c, int d)
        {
            double nut = JBuilder.Nut(d), d0 = Detailing.D0(d); if (c.S == Shape.U) { double lo = c.R + nut, hi = c.B - c.Tw - 1.2 * d0; return Math.Round(Math.Max(Math.Ceiling(lo), Math.Min(C5((c.B - c.Tw) * 0.5), Math.Floor(hi))), 1); }
            double min = c.Tw + 2 * (c.R + nut), max = c.B - 2.4 * d0, want = C5(0.55 * c.B); return want >= min && want <= max ? want : want < min ? Math.Min(C5(min), Math.Max(min, max)) : Math.Max(min, Math.Floor(max / 5) * 5);
        }
        static string AngleFor(int d) => d <= 12 ? "L80x8" : d <= 16 ? "L100x10" : d <= 20 ? "L120x10" : "L150x12";

        public static ParamSet Defaults(string code, JointData jd)
        {
            var p = Sizes(code, jd, jd.J); if (jd.Alt != null) { p["run"] = p["runOf"] = jd.Run0; jd.Def0 = p; jd.Def1 = Sizes(code, jd, jd.Alt); jd.Def1["run"] = jd.Def1["runOf"] = jd.Run1; } Evaluate(code, jd, p); return p;
        }
        /// <summary>The other member runs through now: the values that were not typed change to the usual ones of that joint.</summary>
        static void Turn(JointData jd, ParamSet p)
        {
            if (jd.Alt == null || p.S("run") == p.S("runOf") || jd.Def1 == null) return; var (old, now) = p.S("run") == jd.Run1 ? (jd.Def0, jd.Def1) : (jd.Def1, jd.Def0);
            foreach (var k in now.Keys.ToList()) if (k != "run" && old.S(k) == p.S(k)) p[k] = now[k]; p["runOf"] = p.S("run");
        }
        /// <summary>Usual values for a bolt or an angle that was typed by hand: its own edges, pitches, gauge and plate, not only the least ones that pass the checks. null: nothing was chosen differently.</summary>
        static Func<ParamSet, ParamSet> Usual(string code, JointData jd)
        {
            ParamSet plain = null, last = null; Joint of = null; string key = null;
            return p =>
            {
                var j = jd.Alt != null && p.S("run") == jd.Run1 ? jd.Alt : jd.J; if (plain == null || of != j) { plain = Sizes(code, jd, j); of = j; key = null; }
                var given = new ParamSet(); foreach (var k in new[] { "bolt", "angle", "bl2" }) if (plain.ContainsKey(k) && p.ContainsKey(k) && p.S(k) != plain.S(k)) given[k] = p.S(k);
                if (given.Count == 0) return null; string now = string.Join(";", given.Select(k => k.Key + "=" + k.Value)); if (now != key) { last = Sizes(code, jd, j, given); key = now; } return last.S("bolt") == p.S("bolt") && last.S("angle") == p.S("angle") || given.ContainsKey("bolt") && last.S("bolt") == p.S("bolt") ? last : null;
            };
        }
        static ParamSet Sizes(string code, JointData jd, Joint j, ParamSet given = null)
        {
             int typed = given != null && given.ContainsKey("bolt") ? int.Parse(given.S("bolt").Substring(1)) : 0; string angle = given != null && given.ContainsKey("angle") ? given.S("angle") : null; int F(int dia) => typed > 0 ? typed : dia; IEnumerable<int> Try(IEnumerable<int> dias) => typed > 0 ? new[] { typed } : dias;
             var p = new ParamSet(); Sec m = j.M.C, c = j.S.C; var s = new Side(0, j.S); double h = c.H; bool q = Small(code); int d = F(BoltFor(h)); JBuilder B(ParamSet v) => new JBuilder(code, j, v); var x = B(p); double wall = x.Wall;
            p.Set("welds", true); p["weldAt"] = "Shop"; p["side"] = "Right"; p.Set("gap", h > 610.5 && code != "L2" && code != "M2" ? 20 : 10 /* SCI P358 */); p.Set("nl", 10);
            void Bolt(int dia, double t) { d = dia; p["bolt"] = "M" + d; p.Set("e1", Detailing.DefaultEdge(d, t)); p.Set("e2", Detailing.DefaultEdge(d, t)); p.Set("eb", Detailing.DefaultEdge(d, t)); p.Set("p1", Detailing.DefaultPitch(d, t)); if (p.ContainsKey("bl2")) p.Set("p2", C5(3 * Detailing.D0(d))); }
            void Notches(double xEnd)
            {
                bool top = false, low = false; double nt = 0, nb = 0; foreach (var sd in B(p).Sides) { var (a, b) = B(p).Runs(sd, xEnd - 0); top |= a; low |= b; if (a) nt = Math.Max(nt, x.NotchNeed(sd, xEnd, true)); if (b) nb = Math.Max(nb, x.NotchNeed(sd, xEnd, false)); }
                double least = h >= 250 && !(top && low) ? 50 : 0; p.Set("dnt", top ? Math.Max(least, C5(nt - 0.01)) : 50); p.Set("dnb", low ? Math.Max(least, C5(nb - 0.01)) : 50);
            }
            // as many rows as the free part of the web takes; smaller bolts and distances where two do not fit
            void Rows(int min = 2, bool upper = false, bool twoOnly = false)
            {
                foreach (var dia in Try(Dias.Where(v => v <= d && v >= 12)).ToList()) foreach (var tight in new[] { false, true })
                {
                    Bolt(dia, 99); double d0 = Detailing.D0(dia); p["tp"] = Plate(0.5 * dia); if (code == "G5") p["tp"] = Plate(h >= 533 ? 12 : Math.Max(8, 0.5 * dia));   // SCI P358: 200 x 12 and a gauge of 140 from a depth of 533
                    if (tight) { p.Set("e1", C5(1.5 * d0)); p.Set("p1", C5(2.4 * d0)); } if (code == "G5" || code == "G6") Side2(dia, tight);
                    p.Set("rows", 2); p.Set("top", 0); var l = B(p).Make(); double room = l.Hi - l.Lo - 2 * p.D("e1"); int n = room < 0 ? 0 : (int)Math.Floor(room / p.D("p1") + 1e-6) + 1; if (n < min && !((dia == 12 || typed > 0) && tight)) continue;
                    n = Math.Max(1, Math.Min(twoOnly ? 2 : 10, n)); p.Set("rows", n); double hp = (n - 1) * p.D("p1") + 2 * p.D("e1"), at = code == "G3" || code == "G5" || code == "G6" ? s.Top(0) : SlopeTop(), tt = at - (l.Hi + l.Lo) / 2 - hp / 2;
                    p.Set("top", Math.Round(upper ? at - l.Hi : hp > l.Hi - l.Lo - 6 ? tt : Math.Round(tt), 2)); return;
                }
                double SlopeTop() { var bl = B(p); double xe = code == "G4" ? bl.Xf(s) + p.D("gap") : bl.Xw(s) + p.D("gap"); return s.Top(Math.Max(s.S(xe, c.Web0), s.S(xe, c.Web1)) + p.D("eb")); }
            }
            void Side2(int dia, bool tight)
            {
                double nut = JBuilder.Nut(dia), d0 = Detailing.D0(dia);
                if (code == "G5") { p.Set("kf", Detailing.DefaultLeg(p.D("tp"), c.Tw)); p.Set("g", Math.Max(C5(c.Tw + 2 * (p.D("kf") + nut + 2)), h >= 533 ? 140 : dia >= 20 ? 100 : dia >= 16 ? 90 : 70)); if (Math.Abs(j.Skew) > 0.1) p.Set("g", Math.Max(p.D("g"), C5(B(p).GaugeLeast(p.D("tp"), p.I("kf"), dia)))); p.Set("e2", C5(1.5 * d0)); }
                else { var a = AngleDims.Parse(angle ?? AngleFor(dia)); p["angle"] = a.Name; double w = Math.Max(C5(0.55 * a.A), Math.Ceiling(a.T + a.R + nut)); p.Set("wb", w); p.Set("wc", w); }
            }
            void Seat(int n)
            {
                int dia = Math.Min(d, FitDia(c)); if (dia < 12) dia = 12; dia = F(dia); p["bolt"] = "M" + dia; double d0 = Detailing.D0(dia), room = s.Bot(0) + x.FlatHi(s); p["ts"] = Plate(Math.Max(12, Math.Min(20, c.TfTip * 1.1))); p["tst"] = Plate(Math.Max(c.Tw, 10)); p.Set("es", C5(1.5 * d0)); p.Set("ps", C5(3 * d0)); p.Set("gb", Gauge(c, dia));
                p.Set("a", C5(p.D("gap") + p.D("es") + (n - 1) * p.D("ps") + 1.5 * d0 + 5)); p.Set("bs", Math.Ceiling((c.B + 20) / 10) * 10); p.Set("hs", Math.Max(50, Math.Min(Math.Floor((room - p.D("ts") - 5) / 5) * 5, Math.Max(100, Math.Ceiling(p.D("a") * 1.2 / 10) * 10)))); p.Set("kfr", Detailing.DefaultLeg(Math.Min(p.D("ts"), p.D("tst")), wall));
            }
            switch (code)
            {
                case "G1": case "G3": case "G4": case "G8":
                    p["tp"] = "10"; p.Set("kf", 6); p.Set("full", true); if (code != "G3") { p.Set("bl2", given != null && given.ContainsKey("bl2") && given.B("bl2")); } Notches(x.Xw(s) + 10);
                    if (code == "G3") { double w = x.Xf(s) - 3 - x.Xw(s) - 10; while (typed == 0 && d > 12 && w < 3 * Detailing.D0(d)) d = Dias.First(v => v < d); }
                    Rows(); p.Set("kf", Detailing.DefaultLeg(p.D("tp"), wall)); if (code == "G3") { double w = x.Xf(s) - 3 - x.Xw(s) - 10, d0 = Detailing.D0(d); p.Set("eb", Math.Min(p.D("eb"), Math.Max(C5(1.5 * d0), Math.Floor((w - 1.5 * d0) / 5) * 5))); }
                    if (Math.Abs(j.Slope) > 0.5 || Math.Abs(j.Skew) > 0.5) p.Set("full", Math.Abs(j.Skew) < 0.5); break;
                case "G5": p["tp"] = "10"; p.Set("kf", 6); Notches(x.Xw(s) + 10); Rows(); p.Set("kf", Detailing.DefaultLeg(p.D("tp"), c.Tw)); Notches(x.Xw(s) + p.D("tp")); break;
                case "G6": p["tp"] = "10"; Notches(x.Xw(s) + 10); Rows(); break;
                case "G7":
                    p["tp"] = "10"; p["tf2"] = "8"; Notches(x.Xw(s) + 10); Bolt(F(Math.Min(d, 20)), 99); Seat(1); d = int.Parse(p.S("bolt").Substring(1)); p.Set("kf", 6); Rows(2, true, true); p.Set("rows", 2); p["tf2"] = Plate(0.5 * d); p.Set("kf", Detailing.DefaultLeg(p.D("tf2"), wall)); p.Set("gb", Gauge(c, d)); break;
                case "M2":
                    Notches(x.Xw(s) + 10); p.Set("blt", false); Bolt(d, 99); Seat(2); d = int.Parse(p.S("bolt").Substring(1)); double dm = Detailing.D0(d); p.Set("frows", h < 240 ? 2 : h < 400 ? 3 : 4); p.Set("fp", C5(3 * dm)); p.Set("fe", C5(1.5 * dm)); p.Set("fe1", C5(1.5 * dm)); p.Set("fg", Gauge(c, d));
                    double wide = Math.Floor((c.B - 2 * 14) / 5) * 5; p.Set("fB", wide); p.Set("fw", Math.Min(wide, Math.Max(50, Math.Floor(0.65 * wide / 5) * 5))); p.Set("fL", Math.Max(120, Math.Ceiling(1.1 * c.B / 10) * 10)); p["tt"] = Plate(c.TfTip * c.B / wide); p.Set("kf", Math.Min(10, Detailing.DefaultLeg(p.D("tt"), c.TfTip))); break;
                case "M4":
                    p["tp"] = Plate(Math.Max(d, c.Tf * 1.2)); p["bolt"] = "M" + d; double mm = Detailing.D0(d), nm = JBuilder.Nut(d); p.Set("kf", Math.Min(8, Detailing.DefaultLeg(Math.Max(c.Tw, 6), Math.Min(c.TfTip, p.D("tp"))))); p.Set("Ls", Math.Max(150, C5(6 * d + 30))); p.Set("g", Math.Max(C5(c.Tw + 2 * (Math.Max(c.R, p.D("kf")) + nm + 2)), Math.Min(C5(0.55 * c.B), 140)));
                    p.Set("bj", Math.Max(Math.Ceiling(((c.S == Shape.U ? 2 * (c.B - c.Tw / 2) : c.B) + 10) / 10) * 10, C5(p.D("g") + 3 * mm))); p.Set("ov", C5(p.D("kf") + 5)); double mb = C5(c.Tf + Math.Max(c.R, p.D("kf")) + nm + 1); p.Set("bt", mb); p.Set("bb", mb); p.Set("bp", C5(3 * mm)); p.Set("nt", h - 2 * mb >= 5.5 * mm ? 2 : 1); p.Set("below", true); p.Set("mx", C5(p.D("kf") + nm + 3)); p.Set("ovb", C5(p.D("mx") + 1.5 * mm)); break;
                case "L1": case "L2": case "L3":
                    d = F(Math.Min(d, Math.Min(FitDia(m), FitDia(c)))); Bolt(d, 99); p.Set("gm", Gauge(m, d)); p.Set("gb", Gauge(c, d)); p["tr"] = Plate(Math.Max(8, Math.Max(m.Tw, c.Tw))); p.Set("kf", Detailing.DefaultLeg(p.D("tr"), Math.Min(m.Tw, c.Tw))); p.Set("ribM", code == "L3" || !PurlinRules.Light(j)); p.Set("ribS", code == "L3" || code == "L1" && !PurlinRules.Light(j)); p.Set("ep", C5(p.D("gm") / 2 + 1.5 * Detailing.D0(d)));
                    if (code == "L2")
                    {
                        double z = c.H - 2 * (c.Tf + c.R), d0 = Detailing.D0(d); while (typed == 0 && d > 12 && z < 2.4 * d0 + 3 * d0) { d = Dias.First(v => v < d); d0 = Detailing.D0(d); } Bolt(d, 99); p.Set("gb", Gauge(c, d)); p.Set("gm", Math.Max(Gauge(m, d), m.S == Shape.U ? 0 : C5(3 * d0 + 10))); p["tp"] = Plate(Math.Max(5, 0.6 * c.Tw)); p.Set("e1", C5(1.5 * d0)); p.Set("e2", C5(1.5 * d0)); p.Set("eb", C5(1.5 * d0)); p.Set("p2", C5(3 * d0)); p.Set("cols", 2);
                        int n = Math.Max(1, Math.Min(6, (int)Math.Floor((z - 2 * p.D("e1")) / p.D("p1")) + 1)); p.Set("rows", n); if (n > 1) p.Set("p1", Math.Min(C5(4 * d0), Math.Floor((z - 2 * p.D("e1")) / (n - 1) / 5) * 5));
                    }
                    break;
                case "L4": case "L5": case "L6": PurlinRules.Sizes(code, j, p, _ => Thick, typed, angle); break;
                case "N1":
                    d = F(Math.Min(h < 140 ? 16 : 20, FitDia(m))); p["bolt"] = "M" + d; p["tp"] = Plate(h < 140 ? 15 : 20); p.Set("kf", Detailing.DefaultLeg(p.D("tp"), c.Thin)); p.Set("g", Gauge(m, d)); p.Set("e1", C5(1.5 * Detailing.D0(d))); p.Set("ay", 2 * C5(s.Half(new P3(0, 1, 0)) + p.D("kf") + AnchorSizes.All[d].D2 / 2 + 5)); p.Set("bw2", Math.Max(Math.Floor(m.B / 10) * 10, C5(2 * s.Half(new P3(0, 0, 1)) + 2 * (p.D("kf") + 5)))); p.Set("ribM", true); p["tr"] = Plate(Math.Max(8, c.S == Shape.Q ? c.Wall : c.Tf * 0.8)); p.Set("kfr", Detailing.DefaultLeg(p.D("tr"), m.Tw)); break;
                case "Q1":
                    p.Set("kf", Detailing.DefaultLeg(c.Thin, wall)); p.Set("gus", false); p.Set("ovm", x.Flat(s) && s.Half(new P3(0, 0, 1)) + Math.Abs(s.B.P.Z) + p.D("kf") > x.FlatHi(s) + 0.5 ? 0 : 10); p["tg"] = Plate(Math.Max(5, Math.Min(10, c.Thin))); p.Set("kfr", Detailing.DefaultLeg(p.D("tg"), Math.Min(c.Thin, wall))); p.Set("hg", Math.Max(60, Math.Ceiling(0.9 * c.D / 10) * 10)); break;
                case "Q2":
                    {
                        var (v, n) = Math.Abs(j.Up.Y) > Math.Abs(j.Up.Z) ? (new P3(0, 1, 0), new P3(0, 0, 1)) : (new P3(0, 0, 1), new P3(0, 1, 0)); double room = 2 * Math.Min(s.Half(v), Math.Abs(v.Z) > 0.5 ? x.FlatHi(s) - Math.Abs(s.B.P.Z) : 1e9); d = c.D <= 80 ? 12 : c.D <= 160 ? 16 : 20;
                        foreach (var dia in Try(Dias.Where(z => z <= d)).ToList()) { d = dia; double z0 = Detailing.D0(dia); if (room >= 3 * z0 + 3 * z0) break; } double d0 = Detailing.D0(d); Bolt(d, 99); p.Set("e1", C5(1.5 * d0)); p.Set("e2", C5(1.5 * d0)); p.Set("p1", C5(room - 3 * d0 >= 3 * d0 ? 3 * d0 : 2.4 * d0));
                        int rows = Math.Max(1, Math.Min(4, (int)Math.Floor((room - 2 * p.D("e1")) / p.D("p1") + 1e-6) + 1)); p.Set("rows", rows); if (rows == 1) p.Set("e1", Math.Max(p.D("e1"), Math.Floor(Math.Min(room, 5 * d0) / 10) * 5));
                        p["tp"] = Plate(d <= 12 ? 8 : d <= 16 ? 10 : 12); p["tt2"] = p.S("tp"); p["tc2"] = p.S("tp"); p.Set("kf", Detailing.DefaultLeg(p.D("tc2"), c.Wall)); p.Set("kfr", Detailing.DefaultLeg(p.D("tp"), Math.Min(wall, 99))); p.Set("ov", p.D("kf") + 3); p.Set("gap", Math.Max(10, p.D("kfr") + 4));
                        double most = x.Flat(s) ? 0 : x.Xf(s) + 10 - x.Xw(s); p.Set("lc", C5(Math.Max(most, 2 * p.D("gap") + 2 * p.D("e2")))); break;
                    }
                case "Q3": case "Q4":
                    {
                        var side = new P3(0, 1, 0); double along = code == "Q3" ? 2 * (s.Half(new P3(0, 0, 1)) - (c.S == Shape.Q ? c.Cr : c.Tf + c.R)) : 1e9, main = code == "Q3" ? 2 * x.FlatHi(s) - 2 * Math.Abs(s.B.P.Z) : 2 * (j.Fx - (m.S == Shape.Q ? m.Cr : 1)) - 12; d = F(c.D <= 60 ? 10 : c.D <= 120 ? 12 : 16); double d0 = Detailing.D0(d);
                        Bolt(d, 99); p.Set("e1", C5(1.5 * d0)); p.Set("p1", C5(2.4 * d0)); int n = main >= 2 * p.D("e1") + p.D("p1") && along >= p.D("p1") + 2 * JBuilder.Nut(d) ? 2 : 1; p.Set("nb", n); if (n == 1) p.Set("e1", Math.Max(p.D("e1"), Math.Min(30, Math.Floor(main / 2 / 5) * 5)));
                        double hs = code == "Q4" ? 2 * s.Half(new P3(0, 0, 1)) : 1e9; string ang = d <= 10 ? "L60x6" : d <= 12 ? "L70x7" : "L90x9"; ang = angle ?? ang; var a = AngleDims.Parse(ang); double lo = a.T + a.R + JBuilder.Nut(d); p["angle"] = a.Name; p.Set("gap", 5); double w = Math.Max(C5(0.55 * a.A), Math.Ceiling(lo)); if (code == "Q3") w = Math.Max(w, C5(5 + 1.5 * d0)); p.Set("wb", w); p.Set("kf", code == "Q4" ? Detailing.DefaultLeg(c.Thin, wall) : Detailing.DefaultLeg(a.T, wall)); p.Set("blt", false); break;
                    }
                case "Q5": p.Set("kf", Detailing.DefaultLeg(c.Wall)); break;
                case "Q6":
                    {
                        bool fl = m.S != Shape.Q && !j.MWeb; d = c.D <= 80 ? 12 : c.D <= 160 ? 16 : 20; if (fl) d = Math.Min(d, FitDia(m)); d = F(d); double d0 = Detailing.D0(d); Bolt(d, 99); p["tp"] = Plate(d <= 12 ? 8 : d <= 16 ? 10 : 15); p.Set("kf", Detailing.DefaultLeg(p.D("tp"), c.Thin)); double hy = s.Half(new P3(0, 1, 0)), hz = s.Half(new P3(0, 0, 1)); p.Set("e1", C5(1.5 * d0)); p.Set("ay", 2 * C5(hy + p.D("kf") + AnchorSizes.All[d].D2 / 2 + 4));
                        double full = 2 * j.Fy; p.Set("nb", !fl && x.FlatHi(s) >= 1.5 * d0 + JBuilder.Nut(d) + 5 && full >= 140 ? 2 : 1); p.Set("g", fl ? Gauge(m, d) : C5(3 * d0)); double need = Math.Max(2 * hz + 2 * (p.D("kf") + 4), (fl && m.S == Shape.U ? 0 : p.I("nb") > 1 || fl ? p.D("g") : 0) + 3 * d0); p.Set("bw2", C5(need)); break;
                    }
                case "Q7":
                    {
                        double room = 2 * (s.Half(new P3(0, 1, 0)) - c.Tf - c.R), post = 2 * (m.S == Shape.Q ? j.Fx - m.Cr : j.Fx - m.Tf - m.R); d = c.H <= 100 ? 12 : 16; foreach (var dia in Try(Dias.Where(z => z <= d)).ToList()) { d = dia; if (room >= 2.2 * Detailing.D0(d) + 2 * JBuilder.Nut(d)) break; } double d0 = Detailing.D0(d); Bolt(d, 99);
                        double nut = 2 * JBuilder.Nut(d); int r = room >= 2.2 * d0 + nut ? 2 : 1, n = post >= 2.4 * d0 + nut ? 2 : 1; p.Set("rows", r); p.Set("cols", n); p.Set("p1", Math.Max(C5(2.2 * d0), Math.Min(C5(4 * d0), Math.Floor((room - nut) / 5) * 5))); p.Set("p2", Math.Max(C5(2.4 * d0), Math.Min(C5(4 * d0), Math.Floor((post - nut) / 5) * 5))); p.Set("blt", true); p.Set("kf", Detailing.DefaultLeg(c.Thin, m.S == Shape.Q ? m.Wall : m.Tw)); break;
                    }
            }
            return p;
        }

        // ---------------- fields ----------------
        public static List<FieldDef> Fields(string code, JointData jd)
        {
            var L = new List<FieldDef>(); var j = jd.J; Sec m = j.M.C, c = j.S.C; bool q = Small(code), u = c.S == Shape.U; var s = new Side(0, j.S); var x = new JBuilder(code, j, new ParamSet { ["nl"] = "10" });
            FieldDef Fld(string g, string k, string label, string sym = "", params string[] needs) { var f = new FieldDef(g, k, label) { Sym = sym, Needs = needs.Length > 0 ? needs : null }; L.Add(f); return f; }
            FieldDef Pick(string g, string k, string label, List<string> o, string sym = "", params string[] needs) { var f = new FieldDef(g, k, label, FieldKind.Choice) { Options = o, Sym = sym, Needs = needs.Length > 0 ? needs : null }; L.Add(f); return f; }
            void Tick(string g, string k, string label, params string[] needs) => L.Add(new FieldDef(g, k, label, FieldKind.Bool) { Needs = needs.Length > 0 ? needs : null });
            void Info(string g, string k, string label) => L.Add(new FieldDef(g, k, label, FieldKind.Info)); void Count(string g, string k, string label, params string[] needs) => L.Add(new FieldDef(g, k, label, FieldKind.Number, "") { Needs = needs.Length > 0 ? needs : null });
            var dias = new[] { 10, 12, 16, 20, 24 }.Select(v => "M" + v).ToList(); void Size(params string[] needs) { Pick("Bolts", "bolt", "Bolt size", dias, "d", needs); }
            Info("Members", "info_members", "Main / secondary member"); if (jd.Two) Info("Members", "info_beam2", "Opposite beam"); if (jd.Alt != null) Pick("Members", "run", "Member that runs through", new List<string> { jd.Run0, jd.Run1 });
            if (code != "L3" && code != "Q7" && code != "Q5") Info("Members", "info_cut", "Change of the beam length");
            bool notch = false, low = false; if ((code[0] == 'G' || code[0] == 'M') && code != "G4" && code != "M4") foreach (var sd in x.Sides) { var (a, b) = x.Runs(sd, x.Xw(sd) + 10); notch |= a; low |= b; }
            string t2 = code == "G7" ? "tf2" : "tp";
            switch (code)
            {
                case "G1": case "G3": case "G4": case "G7": case "G8":
                    if (!u) Pick("Plate", "side", "Side of the web", new List<string> { "Right", "Left" }); if (code == "G4") Tick("Plate", "full", "Plate over the full depth of the main beam"); Pick("Plate", t2, code == "G3" ? "Stiffener thickness" : "Plate thickness", Thick, "tp");
                    if (code != "G3") { L.Add(FieldDef.Size("Plate", "info_H", "Plate length", "L", "top", code == "G7" ? new[] { "p1", "e1" } : new[] { "rows", "p1", "e1" })); L.Add(FieldDef.Size("Plate", "info_W", "Plate width", "", null, "e2", "eb")); }
                    Fld("Plate", "gap", code == "G4" ? "Gap from the main flange to the beam" : "Gap from the main web to the beam", "g"); Fld("Plate", "top", code == "G3" ? "Edge of the bolt group below the beam top" : "Top below beam top", "t");
                    Size(); if (code != "G7") Count("Bolts", "rows", "Number of bolt rows"); if (code != "G7" && code != "G3") { Tick("Bolts", "bl2", "Second line of bolts"); L[L.Count - 1].Redraw = true; Fld("Bolts", "p2", "Distance of the bolt lines", "p2", "bl2"); } Fld("Bolts", "p1", "Pitch", "p1"); Fld("Bolts", "e1", code == "G3" ? "Bolt to the notch (vertical)" : "Bolt to plate edge (vertical)", "e1"); if (code != "G3") Fld("Bolts", "e2", "Bolt to plate edge (horizontal)", "e2"); Fld("Bolts", "eb", "Bolt to beam end", "eb"); break;
                case "G5": Pick("Plate", "tp", "End plate thickness", Thick, "tp"); L.Add(FieldDef.Size("Plate", "info_H", "Plate length", "L", "top", "rows", "p1", "e1")); L.Add(FieldDef.Size("Plate", "info_W", "Plate width", "W", null, "e2", "g")); Fld("Plate", "top", "Top below beam top", "t"); Size(); Count("Bolts", "rows", "Number of bolt rows (2 bolts each)"); Fld("Bolts", "p1", "Pitch", "p1"); Fld("Bolts", "g", "Gauge", "p2"); Fld("Bolts", "e1", "Bolt to plate edge (vertical)", "e1"); Fld("Bolts", "e2", "Bolt to plate edge (horizontal)", "e2"); break;
                case "G6": Pick("Angles", "angle", "Angle (2 pcs)", AngleFamily.Equal.Where(a => a.A >= 60 && a.A <= 150).Select(a => a.Name).ToList(), "A"); L.Add(FieldDef.Size("Angles", "info_H", "Angle length", "L", "top", "rows", "p1", "e1")); Fld("Angles", "gap", "Gap from the main web to the beam", "g"); Fld("Angles", "top", "Top below beam top", "t"); Size(); Count("Bolts", "rows", "Number of bolt rows"); Fld("Bolts", "p1", "Pitch", "p1"); Fld("Bolts", "e1", "Bolt to angle end (vertical)", "e1"); Fld("Bolts", "wb", "Beam bolts from the heel (leg on the beam web)", "w1"); Fld("Bolts", "wc", "Main beam bolts from the heel", "w2"); break;
                case "M2":
                    Tick("Top plate", "blt", "Bolted instead of welded"); Pick("Top plate", "tt", "Top plate thickness", Thick, "tt"); Fld("Top plate", "fB", "Top plate width", "b1"); Fld("Top plate", "fw", "Top plate width at the end", "b2", "!blt"); Fld("Top plate", "fL", "Top plate on the beam", "L1", "!blt");
                    Count("Top plate", "frows", "Bolt rows (2 bolts each)", "blt"); Fld("Top plate", "fp", "Pitch along the beam", "p3", "blt"); Fld("Top plate", "fg", u ? "Bolt line from the web" : "Gauge across the flange", "p4", "blt"); Fld("Top plate", "fe", "First row to the notch", "e3", "blt"); Fld("Top plate", "fe1", "Last row to plate end", "e4", "blt"); Fld("Top plate", "gap", "Gap from the main web to the beam", "g"); Size(); break;
                case "M4":
                    Fld("Stub", "Ls", "Stub length from the main flange", "Ls"); Pick("End plates", "tp", "End plate thickness", Thick, "tp"); Fld("End plates", "bj", "End plate width", "bp"); Fld("End plates", "ov", "End plate above the beam", "o1"); Tick("End plates", "below", "Bolt row below the beam (plate extended at the bottom)"); Fld("End plates", "ovb", "End plate below the beam", "o2", "below"); Info("End plates", "info_H", "End plate length");
                    Size(); Count("Bolts", "nt", "Upper bolt rows"); Fld("Bolts", "bt", "Upper row below the beam top", "e1"); Fld("Bolts", "bp", "Pitch of the upper rows", "p1"); Fld("Bolts", "bb", "Lowest row above the beam underside", "e2"); Fld("Bolts", "mx", "Row below the beam underside", "e3", "below"); Fld("Bolts", "g", "Gauge", "p2"); break;
                case "L1": case "L3": case "L2":
                    if (code == "L2") { Pick("Cover plates", "tp", "Cover plate thickness", Thick, "tp"); L.Add(FieldDef.Size("Cover plates", "info_H", "Cover plate width", "b", null, "p1", "e1")); L.Add(FieldDef.Size("Cover plates", "info_W", "Cover plate length", "L", null, "p2", "e2", "eb")); Fld("Cover plates", "gap", "Gap between the beam ends", "g"); }
                    Size(); Fld("Bolts", "gm", m.S == Shape.U ? "Bolts from the web of the main beam" : "Gauge across the main flange", "p3"); Fld("Bolts", "gb", u ? "Bolts from the web of the secondary beam" : "Gauge across the flange of the secondary beam", "p4");
                    if (code == "L2") { Count("Bolts", "rows", "Bolt rows in the web"); Count("Bolts", "cols", "Bolt columns on each side"); Fld("Bolts", "p1", "Pitch (vertical)", "p1"); Fld("Bolts", "p2", "Pitch (horizontal)", "p2"); Fld("Bolts", "e1", "Bolt to plate edge (vertical)", "e1"); Fld("Bolts", "e2", "Bolt to plate edge (horizontal)", "e2"); Fld("Bolts", "eb", "Bolt to beam end", "eb"); }
                    Tick("Ribs", "ribM", "Ribs in the main beam"); if (code != "L2") Tick("Ribs", "ribS", "Ribs in the secondary beam"); /* L2: the cover plates are there */ Pick("Ribs", "tr", "Rib thickness", Thick, "tr"); break;
                case "L4": case "L5": case "L6": PurlinRules.Fields(code, jd, dias, Thick, L); break;
                case "N1": case "Q6":
                    Pick("Plate", "tp", "Plate thickness", Thick, "tp"); L.Add(FieldDef.Size("Plate", "info_L", "Plate length", "L", null, "e1", "ay")); Fld("Plate", "bw2", "Plate width", "W"); Size(); Fld("Bolts", "ay", "Bolt spacing along the main member", "p1"); if (code == "Q6" && (m.S == Shape.Q || j.MWeb)) Count("Bolts", "nb", "Bolts in a row");
                    { var f = Fld("Bolts", "g", m.S == Shape.U && !j.MWeb ? "Bolts from the web of the main beam" : "Bolt spacing across the main member", "p2"); } Fld("Bolts", "e1", "Bolt to plate edge", "e1"); if (code == "N1") { Tick("Ribs", "ribM", "Ribs in the main beam"); Pick("Ribs", "tr", "Rib thickness", Thick, "tr", "ribM"); } break;
                case "Q1": if (Upright(j) || jd.Alt != null && Upright(jd.Alt)) { Tick("Gusset", "gus", "Gusset below the beam"); Fld("Gusset", "hg", "Gusset length", "h", "gus"); Pick("Gusset", "tg", "Gusset thickness", Thick, "tg", "gus"); } if (jd.Alt != null || Ends(j)) Fld("Members", "ovm", "Main member beyond the other one", "o"); break;
                case "Q2": Pick("Plate", "tp", "Plate thickness", Thick, "tp"); L.Add(FieldDef.Size("Plate", "info_H", "Plate width", "b", null, "rows", "p1", "e1")); Fld("Plate", "lc", "End cap from the main member", "L1"); Fld("Plate", "gap", "Gap at the plate ends", "g"); Pick("End cap", "tt2", "Tongue plate thickness", Thick, "tt"); Pick("End cap", "tc2", "End cap thickness", Thick, "tc"); Fld("End cap", "ov", "End cap beyond the tube", "o"); Size(); Count("Bolts", "rows", "Number of bolt rows"); Fld("Bolts", "p1", "Pitch", "p1"); Fld("Bolts", "e1", "Bolt to plate edge (across)", "e1"); Fld("Bolts", "e2", "Bolt to plate edge (along)", "e2"); break;
                case "Q3": case "Q4":
                    if (code == "Q4") Tick("Members", "blt", "Angle and bolts instead of welds"); if (!u && !(code == "Q3" && Math.Abs(j.Up.Y) > 0.5)) Pick("Angle", "side", "Side with the angle", new List<string> { "Right", "Left" });
                    Pick("Angle", "angle", "Angle", AngleFamily.Equal.Where(a => a.A >= 40 && a.A <= 120).Select(a => a.Name).ToList(), "A"); L.Add(FieldDef.Size("Angle", "info_H", "Angle length", "L", null, "e1", "p1")); if (code == "Q3") Fld("Angle", "gap", "Gap from the main member", "g"); Size(); Count("Bolts", "nb", "Number of bolts"); Fld("Bolts", "p1", "Pitch", "p1"); Fld("Bolts", "e1", "Bolt to the end of the angle", "e1"); Fld("Bolts", "wb", "Bolts from the heel", "w1"); break;
                case "Q7": Tick("Members", "blt", "Bolts instead of welds"); Size(); Count("Bolts", "rows", "Bolt rows across the beam"); Count("Bolts", "cols", "Bolts along the beam"); Fld("Bolts", "p1", "Pitch across the beam", "p1"); Fld("Bolts", "p2", "Pitch along the beam", "p2"); break;
            }
            if (code == "G7" || code == "M2")
            {
                Pick("Seat", "ts", "Seat thickness", Thick, "ts").Key = "ts"; Fld("Seat", "a", "Seat length from the web", "a"); Fld("Seat", "bs", "Seat width", "bs"); Pick("Seat", "tst", "Rib thickness", Thick, "tr"); Fld("Seat", "hs", "Rib length (upright)", "hs"); Fld("Seat", "es", "Seat bolt to the beam end", "e5"); if (code == "M2") Fld("Seat", "ps", "Pitch of the seat bolts", "p5"); Fld("Seat", "gb", u ? "Seat bolts from the web" : "Gauge of the seat bolts", "p6");
            }
            if (code != "Q1" && code != "Q5") Info("Bolts", "info_boltL", "Bolt length");
            if (notch) Fld("Notches", "dnt", "Top notch depth", "dt"); if (low) Fld("Notches", "dnb", "Bottom notch depth", "db"); if (notch || low) Fld("Notches", "nl", "Beam clear of the main flange", "c");
            if (code != "G6") { Tick("Welds", "welds", "Build welds"); Fld("Welds", "kf", code == "Q2" ? "Weld leg, end cap" : code == "M2" ? "Weld leg, top plate" : code == "N1" || code == "Q6" || code == "Q1" ? "Weld leg, member" : code == "L4" ? "Weld leg, angle" : code == "L5" ? "Weld leg, plates" : code == "L6" ? "Weld leg, member" : code[0] == 'L' ? "Weld leg, ribs" : code == "M4" ? "Weld leg, stub and end plates" : "Weld leg", "kf1"); string second = code == "Q2" ? "Weld leg, plates" : code == "G7" || code == "M2" ? "Weld leg, seat" : code == "N1" || Purlin(code) && m.Open ? "Weld leg, ribs" : code == "Q1" ? "Weld leg, gusset" : null; if (code == "Q1" && L.All(f => f.Key != "gus")) second = null; if (second != null) Fld("Welds", "kfr", second, "kf2", code == "Q1" ? new[] { "gus" } : code == "N1" || Purlin(code) ? new[] { "ribM" } : new string[0]); Pick("Welds", "weldAt", "Weld type", new List<string> { "Shop", "Site" }, "", "welds"); }
            if (code == "Q4" || code == "Q7") foreach (var f in L) { bool weld = f.Group == "Welds"; if (code == "Q4" ? !weld && f.Key != "blt" && f.Group != "Members" : f.Kind != FieldKind.Info && f.Key != "blt") f.Needs = (f.Needs ?? new string[0]).Concat(new[] { weld ? "!blt" : "blt" }).ToArray(); }
            var usual = Usual(code, jd); foreach (var f in L.Where(f => (f.Kind == FieldKind.Number || f.Kind == FieldKind.Choice) && f.Inner == null && f.Follow == null && f.Key != "bolt" && f.Key != "run" && f.Key != "side")) { string k = f.Key; f.Follow = v => usual(v) is ParamSet w && w.ContainsKey(k) ? w.S(k) : null; }
            return L;
        }

        // ---------------- checks ----------------
        public static JBuilder Of(string code, JointData d, ParamSet p) => new JBuilder(code, d.Now(p), p);

        public static List<Check> Evaluate(string code, JointData jd, ParamSet p)
        {
            Turn(jd, p); var x = Of(code, jd, p); var l = x.Make(); var L = l.Checks; var j = x.J; Sec c = j.S.C; int d = x.Dia; void Rule(bool ok, Severity s, string t) => L.Add(Check.Rule(ok, s, t));
            p["info_members"] = $"{j.M.Name} / {j.S.Name}"; if (j.S2 != null) p["info_beam2"] = j.S2.Name;
            foreach (var (key, min, max) in new[] { ("rows", 1, 12), ("cols", 1, 4), ("nb", 1, code == "Q6" ? 2 : 4), ("nt", 1, 6), ("frows", 1, 12) }) if (p.ContainsKey(key)) Rule(p.I(key) >= min && p.I(key) <= max, Severity.Error, $"Number of bolts or rows {p.I(key)}: {min}…{max}");
            PPlate Get(string id) => l.Plates.FirstOrDefault(q => q.Id == id); void Put(string k, double v) => p[k] = U.F(Math.Round(v, 2));
            switch (code)
            {
                case "G1": case "G4": case "G7": case "G8": Put("info_H", x.PlateH(code == "G7" ? 2 : Math.Max(1, p.I("rows")))); Put("info_W", Get("fin0").L); break;
                case "G5": Put("info_H", Get("ep0").W); Put("info_W", Get("ep0").L); break; case "G6": case "Q3": case "L4": Put("info_H", l.Angles[0].Len); break; case "L5": Put("info_H", Get("up").W); Put("info_W", Get("up").L); break;
                case "L6": { double wy = p.D("ay") / 2 + p.D("e1"); Put("info_L", 2 * wy); Put("info_W", l.Plates.Where(q => q.Role == PartRole.End).Max(q => Math.Max(Math.Abs(q.O.X), Math.Abs(q.P(q.L, 0, 0).X))) * 2); if (!x.OnLugs) Put("info_tp", x.Lift); break; } case "M4": Put("info_H", Get("e00").W); break; case "L2": Put("info_H", Get("covA").W); Put("info_W", Get("covA").L); break;
                case "N1": case "Q6": Put("info_L", Get("base").L); break; case "Q2": Put("info_H", Get("fin0").W); break; case "Q4": if (l.Angles.Count > 0) Put("info_H", l.Angles[0].Len); break;
            }
            // ends of the members: only shortened, or lengthened by up to 250 mm
            var texts = new List<string>(); foreach (var s in x.Sides) foreach (var t in l.Trims.Where(t => t.bar == s.K + 1)) { double cut = Cut(s.K == 0 ? j.S : j.S2, t.p, t.n); texts.Add((cut < -0.05 ? "+" : cut > 0.05 ? "-" : "") + F(Math.Abs(cut)) + " mm"); if (cut < -5) Rule(-cut <= Pairs.ReachMm, Severity.Error, $"Member lengthened by {F(-cut)} ≤ {U.F(Pairs.ReachMm)}"); if (cut > 1000) Rule(false, Severity.Error, $"Member shortened by {F(cut)} ≤ 1000"); }
            if (texts.Count == 0) texts.Add("0 mm"); p["info_cut"] = string.Join(" / ", texts); p[WeldButtFamily.SizesKey] = string.Join(";", l.Butts.Select(w => WeldButtFamily.Size(w.G, w.T)).Distinct());
            bool pur = Purlin(code); if (l.Bolts.Count > 0)
            {
                var set = AnchorSizes.All[d]; p["info_boltL"] = $"{l.Bolts.Count} × M{d}, L = " + string.Join(" / ", l.Bolts.Select(b => Detailing.BoltLength(b.Grip, set.H, set.M, d)).Distinct().OrderBy(v => v).Select(U.F));
                double t = Math.Min(p.D(code == "G7" ? "tf2" : code == "G6" ? "-" : "tp", 99), c.Open ? c.Tw : c.Wall); if (code == "G6") t = Math.Min(AngleDims.Parse(p.S("angle")).T, c.Tw); int n = code == "G7" ? 2 : code == "Q3" || code == "Q4" ? p.I("nb") : p.I("rows");
                if (n > 1 && !pur && code != "Q7" && code[0] != 'N' && code != "M2" && code != "M4" && code != "L1" && code != "L3") Detailing.Pitch(L, "Bolt pitch p1", p.D("p1"), d, false, t, !(code == "Q3" || code == "Q4" || code == "Q2"));
                if (p.ContainsKey("e1") && !pur && code != "N1" && code != "Q6" && code != "Q7" && code != "M4" && code[0] != 'M' && code != "L1" && code != "L3") Detailing.EdgeMin(L, code == "G6" || code == "Q3" || code == "Q4" ? "Bolt to the end of the angle" : "Bolt to plate edge (vertical)", p.D("e1"), d);
                if (code == "G1" || code == "G4" || code == "G5" || code == "G7" || code == "G8" || code == "L2" || code == "Q2") Detailing.EdgeMin(L, "Bolt to plate edge (horizontal)", p.D("e2"), d); if (code == "G1" || code == "G3" || code == "G4" || code == "G7" || code == "G8" || code == "L2") Detailing.EdgeMin(L, "Bolt to beam end", p.D("eb"), d); if (code == "G6") Detailing.EdgeMin(L, "Bolt to beam end", p.D("wb") - p.D("gap"), d);
                if (code == "G6") { var a = AngleDims.Parse(p.S("angle")); Detailing.EdgeMin(L, "Bolt to the edge of the angle", a.A - Math.Max(p.D("wb"), p.D("wc")), d, Detailing.Rolled); } if (code == "Q3" || code == "Q4" && l.Angles.Count > 0) { var a = AngleDims.Parse(p.S("angle")); Detailing.EdgeMin(L, "Bolt to the edge of the angle", a.A - p.D("wb"), d, Detailing.Rolled); }
                if (p.B("bl2")) Detailing.Pitch(L, "Distance of the bolt lines p2", p.D("p2"), d, true, t, false);
                if (code == "G5" || code == "M4") Detailing.Pitch(L, "Gauge", p.D("g"), d, true, 99, false); if (code == "M4") { Detailing.EdgeMin(L, "Bolt to the plate side", (p.D("bj") - p.D("g")) / 2, d); if (p.B("below")) Detailing.EdgeMin(L, "Lowest bolt to the plate edge", p.D("ovb") - p.D("mx"), d); }
                if ("G1 G3 G4 G8".Contains(code)) Detailing.PinnedPlate(L, p.D("tp"), d); if (code == "G5") Rule(p.D("tp") <= 0.6 * d + 0.01, Severity.Warning, $"Thin end plate t = {F(p.D("tp"))} ≤ 0.6d = {F(0.6 * d)} (rotation capacity of a pinned joint)");
                if (p.ContainsKey("gap") && code[0] == 'G') Rule(p.D("gap") >= 5, Severity.Warning, $"Gap at the beam end {F(p.D("gap"))} ≥ 5 for erection");
                Rule(Room(x, l, out string beside) is var free && free >= 0.5, Severity.Error, $"{(beside == "each other" ? "Nuts and washers clear of each other" : "Nuts and washers clear of " + beside)}: {F(free)} ≥ 0.5");
            }
            return L;
        }
        /// <summary>How much a member gets shorter (its end after the plane p, n; the member runs away from the joint).</summary>
        public static double Cut(Bar b, P3 p, P3 n) { double k = b.A.Dot(n); return Math.Abs(k) < 0.05 ? 0 : k > 0 ? b.T1 - (p - b.P).Dot(n) / k : (p - b.P).Dot(n) / k - b.T0; }

        // ---------------- room round nuts and heads ----------------
        sealed class Box { public P3 O, U, V, W; public double L, B, T; public string Name; public object Src; public Func<P3, bool> Gone; }
        /// <summary>Least distance of the nuts and heads from everything they do not clamp.</summary>
        static double Room(JBuilder x, JLayout l, out string beside)
        {
            var boxes = new List<Box>(); foreach (var q in l.Plates) boxes.Add(new Box { O = q.O, U = q.U, V = q.V, W = q.N, L = q.L, B = q.W, T = q.T, Name = "the plates", Src = q, Gone = r => PlateGone(q, r) });
            foreach (var a in l.Angles) { boxes.Add(new Box { O = a.Heel, U = a.Axis, V = a.DirA, W = a.DirB, L = a.Len, B = a.A, T = a.T, Name = "the angles", Src = a }); boxes.Add(new Box { O = a.Heel, U = a.Axis, V = a.DirB, W = a.DirA, L = a.Len, B = a.B, T = a.T, Name = "the angles", Src = a }); }
            var bars = new[] { x.J.M, x.J.S, x.J.S2 }; for (int i = 0; i < 3; i++) if (bars[i] != null) Member(boxes, bars[i], i, l);
            foreach (var w in l.Welds) boxes.Add(new Box { O = w.Start, U = w.Dir, V = w.Side, W = w.N, L = w.Len, B = w.Leg, T = w.Leg, Name = "the welds", Src = w });
            double best = 1e9; beside = "the parts beside them"; var ends = new List<(P3 a, P3 b, double r, PBolt k)>();
            foreach (var k in l.Bolts) { var s = AnchorSizes.All[k.D]; double h = s.H + s.M + 5, r = s.E / 2; ends.Add((k.P, k.P + k.N * h, r, k)); var f = k.P - k.N * k.Grip; ends.Add((f, f - k.N * h * 0.85, r, k)); }
            foreach (var (a, b, r, k) in ends) foreach (var q in boxes) { double e = Gap(q, a, b, r, k); if (e < best) { best = e; beside = q.Name; } }
            for (int i = 0; i < ends.Count; i++) for (int n = 0; n < i; n++) if (ends[i].k != ends[n].k) { double e = Apart(ends[i], ends[n]); if (e < best) { best = e; beside = "each other"; } }
            return best > 1e8 ? 99 : best;
        }
        static double Apart((P3 a, P3 b, double r, PBolt k) x, (P3 a, P3 b, double r, PBolt k) y)
        {
            P3 u = (x.b - x.a).Unit(), v = (y.b - y.a).Unit(); double Lx = (x.b - x.a).Dot(u), Ly = (y.b - y.a).Dot(v);
            if (Math.Abs(u.Dot(v)) > 0.99) { double p = (y.a - x.a).Dot(u), q = (y.b - x.a).Dot(u); if (Math.Max(p, q) < 0 || Math.Min(p, q) > Lx) return 1e9; var d = y.a - x.a; d = d - u * d.Dot(u); return Math.Sqrt(d.Dot(d)) - x.r - y.r; }
            // square to each other: the nuts as boxes
            var w = u.Cross(v).Unit(); var c = (y.a + y.b) * 0.5 - (x.a + x.b) * 0.5; return new[] { Math.Abs(c.Dot(u)) - Lx / 2 - y.r, Math.Abs(c.Dot(v)) - Ly / 2 - x.r, Math.Abs(c.Dot(w)) - x.r - y.r }.Max();
        }
        static double Gap(Box q, P3 a, P3 b, double r, PBolt k)
        {
            double best = 1e9; var axis = (b - a).Unit(); bool plate = q.Src is PWeld;
            for (int i = 0; i < 4; i++)
            {
                var m = a + (b - a) * (0.03 + 0.313 * i); var d = m - q.O; double u = d.Dot(q.U), v = d.Dot(q.V), w = d.Dot(q.W); double cu = Math.Max(0, Math.Min(q.L, u)), cv = Math.Max(0, Math.Min(q.B, v)), cw = Math.Max(0, Math.Min(q.T, w));
                var near = q.O + q.U * cu + q.V * cv + q.W * cw; var off = m - near; double along = off.Dot(axis); var side = off - axis * along; double s = Math.Sqrt(side.Dot(side));
                if (Math.Abs(along) > (b - a).Dot(axis) * 0.17 + 0.01) continue; if (s < 1e-6 && Math.Abs(along) > 1e-3) continue; if (q.Gone != null && q.Gone(near)) continue; best = Math.Min(best, s < 1e-6 ? -r : s - r);
            }
            return best;
        }
        static bool PlateGone(PPlate q, P3 r)
        {
            var d = r - q.O; double u = d.Dot(q.U), v = d.Dot(q.V); foreach (var k in q.Cuts) if ((k.u ? q.L - u : u) / k.cu + (k.v ? q.W - v : v) / k.cv < 1 - 1e-6) return true;
            foreach (var (p, n) in q.Planes) if ((r - p).Dot(n) > 1e-6) return true; foreach (var s in q.Slots) if (InBox(r, s.p, s.n, s.dir, s.len, s.h)) return true; return false;
        }
        public static bool InBox(P3 r, P3 p, P3 n, P3 dir, double len, double h) { var d = r - p; double a = d.Dot(dir), b = d.Dot(n); return a > -1e-6 && a < len + 1e-6 && b > -1e-6 && b < h + 1e-6; }
        /// <summary>Is this point of a member cut away?</summary>
        public static bool MemberGone(JLayout l, int bar, P3 r) => l.Trims.Any(t => t.bar == bar && (r - t.p).Dot(t.n) > 1e-6) || l.Notches.Any(t => t.bar == bar && InBox(r, t.p, t.n, t.dir, t.len, t.h));
        static void Member(List<Box> boxes, Bar b, int i, JLayout l)
        {
            double t0 = Math.Max(b.T0 - 300, -1500), t1 = Math.Min(b.T1 + 300, 1500); if (l.Trims.All(t => t.bar != i)) { t0 = Math.Max(b.T0, -1500); t1 = Math.Min(b.T1, 1500); } var c = b.C; string name = i == 0 ? "the main member" : "the beam"; if (t1 - t0 < 1) return;
            void Add(double v0, double v1, double w0, double w1) { if (v1 - v0 > 0.01 && w1 - w0 > 0.01) boxes.Add(new Box { O = b.At(t0, v0, w0), U = b.A, V = b.D, W = b.W, L = t1 - t0, B = v1 - v0, T = w1 - w0, Name = name, Src = b, Gone = r => MemberGone(l, i, r) }); }
            double h = c.H / 2, e = c.B / 2; if (c.S == Shape.Q) { double t = c.Wall; Add(-h, -h + t, -e, e); Add(h - t, h, -e, e); Add(-h + t, h - t, -e, -e + t); Add(-h + t, h - t, e - t, e); return; }
            Add(-h, -h + c.TfTip, -e, e); Add(h - c.TfTip, h, -e, e); Add(-h, h, c.Web0, c.Web1); double r2 = c.R * 0.999, tf = c.TfAt(c.R);   // the root as a square
            foreach (var s in new[] { -1, 1 }) { if (c.S == Shape.I) Add(s < 0 ? -h : h - tf - r2, s < 0 ? -h + tf + r2 : h, c.Web0 - r2, c.Web0); Add(s < 0 ? -h : h - tf - r2, s < 0 ? -h + tf + r2 : h, c.Web1, c.Web1 + r2); }
        }
    }
}

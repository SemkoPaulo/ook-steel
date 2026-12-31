using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Ook.Steel.Core;
using Ook.Steel.Core.Storage;

namespace Ook.Steel.BeamBeam
{
    public class Plugin : IOokPlugin
    {
        public static readonly JointNode[] Types = {
            new JointNode("G1", "Fin plate to the main beam web", "Pinned. A plate welded to the web of the main beam, the secondary beam bolted to it; its flanges are notched where they meet those of the main beam. Few parts and the easiest to erect."),
            new JointNode("G3", "Secondary beam bolted to a stiffener", "Pinned. The secondary beam goes between the flanges of the main beam and is bolted to a stiffener. Compact; both flanges of the secondary beam are notched."),
            new JointNode("G4", "Extended stiffener, bolts outside the flange", "Pinned. The stiffener runs out past the flange of the main beam and the secondary beam is bolted there: no notches. The longer lever arm turns the main beam more."),
            new JointNode("G5", "End plate bolted to the main beam web", "Pinned. A plate welded to the end of the secondary beam, bolted through the web of the main beam. Welds in the shop only; beams on both sides share the bolts."),
            new JointNode("G6", "Two angles bolted to both webs", "Pinned. Two angles bolted to the web of the secondary beam and to the web of the main beam. No welding at all."),
            new JointNode("G7", "Seat and fin plate", "Pinned. The secondary beam is set on a seat with a rib, a small fin plate holds its top. The beam can be released from the crane at once."),
            new JointNode("G8", "Fin plate to a rectangular tube", "Pinned. A plate welded to the wall of a square or rectangular tube, the secondary beam bolted to it. No bolts into the closed section."),
            new JointNode("M2", "Top plate over the main beam and seats", "Rigid. A plate over the main beam joins the upper flanges, the lower ones stand on seats with ribs. The secondary beam runs on as one continuous beam."),
            new JointNode("M4", "Welded stubs and end plates", "Rigid. Short pieces of the secondary beam are welded to the main beam in the shop, the beams are bolted to them with end plates outside. Only bolts on site."),
            new JointNode("L1", "Beam lying on the main beam", "Pinned. The secondary beam runs over the main one, the flanges are bolted together; ribs under the bearing. No cutting; it needs more height."),
            new JointNode("L2", "Two beams meet on the main beam", "Pinned. Two beams end on the flange of the main beam, bolted to it and joined by plates on their webs."),
            new JointNode("L3", "Beam hung under the main beam", "Pinned. The secondary beam hangs under the main one on bolts through the flanges; ribs in both beams. For crane runways, pipes and light hung beams."),
            new JointNode("L4", "Purlin on an angle", "Pinned. An angle welded to the main beam, the web of the purlin bolted to it. The usual joint of channels and tubes on a rafter; two purlins can meet on one angle."),
            new JointNode("L5", "Purlin on a plate with a rib", "Pinned. A plate with a rib stands on the main beam, the web of a channel is bolted to it. For deep purlins and steep roofs."),
            new JointNode("L6", "Purlin on a base plate", "Pinned. A plate welded under the purlin, or two plates at its sides, bolted to the flange of the main beam. For tubes and I sections."),
            new JointNode("N1", "Post on a beam", "Pinned. A post on a base plate with four bolts through the flange of the beam, ribs in the beam under the flanges of the post."),
            new JointNode("Q1", "Welded end to face", "Rigid. The end of one member is welded all round to the face of the other. The simplest joint of small tubes and channels; under a beam at a post a gusset can be added."),
            new JointNode("Q2", "Fin plate and end cap with a tongue", "Pinned. An end cap with a tongue closes the end of the tube, bolted to a fin plate on the main member. Bolted on site, the tube stays closed."),
            new JointNode("Q3", "Angle at the side", "Pinned. An angle welded to the main member, the secondary one bolted to it from the side. For tubes the bolts go through both walls."),
            new JointNode("Q4", "Tube lying on a beam or a tube", "Pinned. One member lies on the other, welded along the sides or fixed with an angle and bolts."),
            new JointNode("Q5", "Mitred corner", "Rigid. Two tubes of one size cut at 45° and welded all round. For frames, gates and railings."),
            new JointNode("Q6", "End plate bolted to the face", "Pinned. A plate welded to the end of one member and bolted to the other: a beam at a post, a post on a beam or under it."),
            new JointNode("Q7", "Channel lapped on the side of a post", "Pinned. The channel passes the post with its back to it, bolted through or welded. For wall girts, stair and platform frames.") };

        static bool Mine(string kind) => kind != null && kind.StartsWith(JointNode.Prefix, StringComparison.Ordinal);
        static string CodeOf(string kind) => kind.Substring(JointNode.Prefix.Length);
        /// <summary>A small member: the second group of the subtype window opens first.</summary>
        static bool Small(Sec c) => c.S == Shape.Q || c.S == Shape.U && c.H <= 140.5;

        public void Register()
        {
            foreach (var t in Types) { Registry.Add(t); Registry.Codes[t.Kind] = t.Code; }
            // the hooks of Registry are single functions: those of the other categories stay as they are, beam to beam is answered here
            var before = Registry.BeforeBuild; Registry.BeforeBuild = (doc, ctx, rec) => !Mine(rec.Kind) && before?.Invoke(doc, ctx, rec) == true;
            var shorter = Registry.TopShort; Registry.TopShort = (doc, ctx, rec) => Mine(rec.Kind) ? 0 : shorter?.Invoke(doc, ctx, rec) ?? 0;
            var slope = Registry.Slope; Registry.Slope = (kind, ctx) => Mine(kind) ? SlopeOf(CodeOf(kind), ctx as JointData) : slope?.Invoke(kind, ctx) ?? (double.NaN, 0, null);
            var card = Registry.Card; Registry.Card = (kind, ctx, many) => Mine(kind) ? JointCards.Of(CodeOf(kind), many ? null : ctx as JointData) : card?.Invoke(kind, ctx, many);
            var sample = Registry.Sample; if (sample != null) Registry.Sample = (kind, top, way) => Mine(kind) ? (null, null, null) : sample(kind, top, way);
            var slopes = Registry.Slopes; Registry.Slopes = ctx => ctx is JointData ? "" : slopes?.Invoke(ctx) ?? "";
            var titled = Registry.Titled; Registry.Titled = (kind, ctx) => Mine(kind) ? null : titled?.Invoke(kind, ctx);
            var beside = Registry.Beside; if (beside != null) Registry.Beside = (doc, t, ctx, others) => Mine(t.Kind) ? (null, null) : beside(doc, t, ctx, others.Where(o => !Mine(o.type.Kind)).ToList());
            var advice = Registry.Advice; if (advice != null) Registry.Advice = (a, b, pairs) => Mine(a.Kind) || Mine(b.Kind) ? new List<string>() : advice(a, b, pairs);
            var deeper = Registry.Deeper; if (deeper != null) Registry.Deeper = (doc, t, ctx, check) => Mine(t.Kind) ? null : deeper(doc, t, ctx, check);
            // Beam to Column shows its own types and the ones with posts: its own come first
            var best = Registry.Recommend; Registry.Recommend = (fits, ctxOf) =>
            {
                var l = fits.ToList(); var other = l.Where(t => !Mine(t.Kind)).ToList(); var res = other.Count == 0 ? null : best?.Invoke(other, ctxOf);
                return res != null && res.Count > 0 ? res : l.Any(t => Mine(t.Kind)) ? Recommend(l.OfType<JointNode>().ToList(), ctxOf) : res ?? new Dictionary<string, string>();
            };
            Registry.Groups["BeamBeam"] = new Registry.TypeGroups { Ask = "Joint of:", Names = new[] { "Beams", "Small tubes and channels", "Purlins" }, Takes = (kind, i) => i == 2 ? JointRules.Lies(CodeOf(kind)) : kind == JointNode.Prefix + "N1" || !JointRules.Purlin(CodeOf(kind)) && JointRules.Small(CodeOf(kind)) == (i == 1), First = ctx => ctx is JointData l && JointRules.Lies(l.Code) ? 2 : ctx is JointData d && (JointRules.Small(d.Code) || Small(d.J.S.C) && d.Code != "G8") ? 1 : 0 };
            Registry.Shared["BeamColumn"] = Types.Where(t => JointRules.WithPost.Contains(t.Code)).ToList<IConnectionType>();
            Loader.Commands["BeamBeam"] = ui => Flow.CreateJoint(ui, "Beam to Beam", Types, JointPairs.Order, JointPairs.Find); Loader.ArgCommands["BeamBeamTest"] = BeamBeamTest.Run;
            System.Threading.Tasks.Task.Run(() => { foreach (var t in Types) try { JointCards.Of(t.Code, null); } catch (Exception ex) { Log.Write("Card " + t.Code + ": " + ex.Message); } });
        }

        static (double max, double slope, bool? up) SlopeOf(string code, JointData d) =>
            JointRules.Small(code) || code == "N1" ? (double.NaN, 0, null) : JointRules.Lies(code) || code == "L3" ? (30, d == null ? 0 : Math.Acos(Math.Min(1, Math.Abs(d.J.Up.Z))) * 180 / Math.PI, null) : (code == "G1" || code == "G4" || code == "G8" ? 30 : 0, d == null ? 0 : Math.Abs(d.J.Slope), null);

        /// <summary>One pinned and one rigid type; the first whose automatic sizes pass every check, or the one with the fewest remarks.</summary>
        static Dictionary<string, string> Recommend(List<JointNode> fits, Func<IConnectionType, object> ctxOf)
        {
            var res = new Dictionary<string, string>(); var all = fits.ToDictionary(t => t.Code);
            void First(params (string code, bool ok, string why)[] list)
            {
                JointNode best = null; string text = null; int least = 1000;
                foreach (var (code, ok, why) in list)
                    if (ok && all.TryGetValue(code, out var t) && ctxOf(t) is JointCtx c)
                        try
                        {
                            var k = t.Evaluate(c, AutoSize.Defaults(t, c.E[0].Document, c)); int n = k.Sum(q => q.Level == Severity.Error ? 100 : q.Level == Severity.Warning ? 1 : 0); if (n < least && n < 100) { best = t; text = why; least = n; }
                            if (n == 0) break;
                        }
                        catch (OokException) { }
                if (best != null) res[best.Kind] = text;
            }
            var any = fits.Select(ctxOf).OfType<JointCtx>().FirstOrDefault(); if (any == null) return res; bool tube = any.J.S.C.S == Shape.Q || any.J.M.C.S == Shape.Q && any.J.S.C.S != Shape.I;
            bool steep = any.J.Kind != Meet.End && (Math.Abs(any.J.Up.Z) < 0.966 || any.J.S.C.H > 240);
            First(("N1", true, "four bolts through the flange, ribs under the post"),
                ("G1", !tube, "one plate and one line of bolts, the easiest to erect"), ("G8", true, "welded to the tube in the shop, no bolts into the closed section"), ("G4", true, "the notch would be too deep: here the flanges stay whole"),
                ("G5", !tube, "welds in the shop, only bolts on site"), ("G6", !tube, "no welding, only bolts"),
                ("L5", steep && any.J.S.C.S == Shape.U, "steep or deep: the rib holds the purlin upright"), ("L4", any.J.S.C.S == Shape.U, "the usual joint of channel purlins: one angle, bolts in the web"), ("L6", any.J.S.C.S == Shape.Q && any.J.M.C.Open, "welds in the shop, only bolts on site"),
                ("L2", true, "beams joined over the support"), ("L1", true, "no cutting, bolts through the flanges"), ("L3", true, "bolts through the flanges"),
                ("Q7", true, "the channel stays whole"), ("Q4", true, "no cutting, short welds"), ("Q2", true, "bolted on site, the tube stays closed"), ("Q3", true, "one angle, bolts from the side"), ("Q6", true, "welds in the shop, only bolts on site"));
            First(("Q5", true, "clean corner without open tube ends"), ("Q1", true, "the simplest joint, no extra parts"), ("M4", any.Two, "all welds in the shop, only bolts on site"), ("M2", any.Two, "the usual continuous beam: tension in the top plate, pressure on the seats"));
            return res;
        }
    }

    /// <summary>Which members meet, and which of the two is the main one.</summary>
    static class JointPairs
    {
        /// <summary>A column or post first (as Beam to Column stores them), of two beams the one that runs through, or the lower one where they cross.</summary>
        public static IList<Element> Order(Element a, Element b)
        {
            Bar x = JointCtx.Read(a), y = JointCtx.Read(b); Joint j;
            try { j = JointGeo.Of(x, y, Meet.End); }
            catch (OokException) { try { JointGeo.Of(x, y, Meet.Cross); j = null; } catch (OokException) { j = null; Refuse(x, y); } }
            if (x.Post != y.Post) return x.Post ? new[] { a, b } : new[] { b, a }; if (j != null) return j.M.Src == x.Src ? new[] { a, b } : new[] { b, a };
            return JointData.Above(x, y) ? new[] { b, a } : new[] { a, b };
        }
        static void Refuse(Bar x, Bar y) => JointGeo.Of(x, y, Meet.End);   // the reason why they do not meet

        /// <summary>All pairs of the selection that meet. A post with a beam counts only when a type of this category suits them: the usual ones belong to Beam to Column.</summary>
        public static List<IList<Element>> Find(Document doc, IList<Element> sel)
        {
            var res = new List<IList<Element>>(); double tol = U.Ft(Pairs.ReachMm); var all = sel.Select(e => (e, bb: e.get_BoundingBox(null))).Where(m => m.bb != null).ToList();
            bool Near(BoundingBoxXYZ a, BoundingBoxXYZ b) => a.Min.X <= b.Max.X + tol && b.Min.X <= a.Max.X + tol && a.Min.Y <= b.Max.Y + tol && b.Min.Y <= a.Max.Y + tol && a.Min.Z <= b.Max.Z + tol && b.Min.Z <= a.Max.Z + tol;
            using (Core.Geometry.Measure.Scope(doc))
                for (int i = 0; i < all.Count; i++)
                    for (int k = i + 1; k < all.Count; k++)
                        if (Near(all[i].bb, all[k].bb))
                            try
                            {
                                var m = Order(all[i].e, all[k].e); Bar a = JointCtx.Read(m[0]), b = JointCtx.Read(m[1]); if (a.Post && b.Post) continue;
                                if (!a.Post || JointRules.WithPost.Any(c => { try { JointData.Of(c, a, b); return true; } catch (OokException) { return false; } })) res.Add(m);
                            }
                            catch (OokException) { }
            return res;
        }
    }
}

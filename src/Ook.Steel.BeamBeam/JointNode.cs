using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Ook.Steel.Core;
using Ook.Steel.Core.Families;
using Ook.Steel.Core.Geometry;
using Ook.Steel.Core.Storage;
using P3 = Ook.Steel.Core.UI.Iso.P3;
using Sketch = Ook.Steel.Core.UI.Sketch;

namespace Ook.Steel.BeamBeam
{
    /// <summary>All joints of beam to beam: one builder that puts the parts list of JointLayout into the model.</summary>
    public class JointNode : IConnectionType, IDimViews, IMemberViews, ISwitchViews, IAllMembers
    {
        public const string Prefix = "BeamBeam.";
        public readonly string Code;
        public JointNode(string code, string title, string description) { Code = code; Title = title; Description = description; }

        public string Kind => Prefix + Code;
        public string Title { get; }
        public string Description { get; }
        public Sketch Preview => JointCards.Of(Code, null);
        public Sketch PreviewFor(object ctx) => JointCards.Of(Code, ctx as JointData);
        public bool ChannelBeams => false;
        public IList<(string name, Sketch sketch)> DimViews => JointSketches.Of(Code, null);
        public IList<(string name, Sketch sketch)> DimViewsFor(object ctx) => JointSketches.Of(Code, ctx as JointData);
        public IList<(string name, Sketch sketch)> DimViewsFor(object ctx, ParamSet p) => JointSketches.Of(Code, ctx as JointData, p);
        /// <summary>For the parts of the plugin that ask what a type joins; the members of this category are picked in any order (Flow.CreateJoint).</summary>
        public IList<(string prompt, BuiltInCategory cat)> MemberPrompts => new List<(string, BuiltInCategory)> { ("Click the first member", JointRules.WithPost.Contains(Code) ? BuiltInCategory.OST_StructuralColumns : BuiltInCategory.OST_StructuralFraming), ("Click the second member", BuiltInCategory.OST_StructuralFraming) };
        public IEnumerable<Element> AllMembers(object ctx) => ((JointCtx)ctx).E;

        public object Analyze(Document doc, IList<Element> members) => JointCtx.Of(doc, members, Code);
        public ParamSet Defaults(Document doc, object ctx) => JointRules.Defaults(Code, (JointCtx)ctx);
        public List<FieldDef> Fields(Document doc, object ctx) => JointRules.Fields(Code, (JointCtx)ctx);
        public List<Check> Evaluate(object ctx, ParamSet p) => JointRules.Evaluate(Code, (JointCtx)ctx, p);

        static AngleSize Size(string name) => AngleFamily.Parse(name) ?? throw new OokException("Unknown angle size: " + name);

        public void Prepare(Document doc, ParamSet p)
        {
            FamilyService.PrepareStandard(doc, p.B("welds")); CutterFamily.Ensure(doc);
            if (Code != "G6" && Code != "Q3" && Code != "L4" && !(Code == "Q4" && p.B("blt"))) return;
            var a = Size(p.S("angle")); using (var t = new Transaction(doc, "Load Ook angle families")) { t.Start(); AngleFamily.Ensure(doc, a.Equal, a.En); t.Commit(); }
        }

        public Element Build(Document doc, object ctx, ParamSet p, ConnectionRecord rec)
        {
            var c = (JointCtx)ctx; var j = c.Now(p); var l = JointRules.Of(Code, c, p).Make(); XYZ Pt(P3 q) => JointCtx.Pt(j, q); XYZ Dir(P3 q) => JointCtx.Dir(j, q);
            if (l.Plates.Count + l.Angles.Count + l.Bolts.Count + l.Welds.Count + l.Butts.Count == 0) throw new OokException("Without welds this connection has no parts: switch on \"Build welds\".");
            foreach (var e in c.E) if (!rec.Members.Contains(e.Id)) rec.Members.Add(e.Id);
            var bars = new[] { j.M, j.S, j.S2 }; Element Of(int bar) => (Element)bars[bar].Src; int No(int bar) => rec.Members.IndexOf(Of(bar).Id);
            var made = new Dictionary<string, Element> { ["m"] = Of(0), ["s0"] = Of(1) }; if (j.S2 != null) made["s1"] = Of(2); Element main = null;
            void Keep(Element e, string id = null) { rec.Parts.Add(e.Id); if (id != null) made[id] = e; if (main == null) main = e; }
            Element Host(string id) => made.TryGetValue(id, out var e) ? e : throw new OokException("Part not built: " + id);

            Members(doc, j, l, rec, bars, Of, No, Pt, Dir);

            foreach (var q in l.Plates)
            {
                var f = new LocalFrame { O = Pt(q.O), U = Dir(q.U), V = Dir(q.V), N = Dir(q.N) }; var inside = Pt(q.P(q.L / 2, q.W / 2, 0));
                // a plate takes a parallel face of a member as its host; where there is none it stands on a reference plane of its own
                var host = made.Where(k => k.Key == "m" || k.Key == "s0" || k.Key == "s1").Select(k => k.Value).FirstOrDefault(e => (GeoUtil.FaceAt(e, f.N, inside, U.Ft(2000)) ?? GeoUtil.FaceAt(e, -f.N, inside, U.Ft(2000))) != null);
                var fi = Place.Plate(doc, host, f, q.L, q.W, q.T, inside).As(q.Role); Keep(fi, q.Id);
                foreach (var (u, v, cu, cv) in q.Cuts) Place.Chamfer(doc, fi, Pt(q.P(u ? q.L : 0, v ? q.W : 0, q.T / 2)), f.U, cu, cv);
                foreach (var (at, n) in q.Planes) if (!Place.CutByPlane(doc, fi, Pt(at), Dir(n), Dir(q.N.Cross(n).Unit()), false)) throw new OokException("Revit could not cut a plate to its shape.");
                foreach (var (at, n, dir, len, h) in q.Slots) if (!Place.CutSlot(doc, fi, Pt(at), Dir(n), Dir(dir), len, h)) throw new OokException("Revit could not cut a plate to its shape.");
            }
            if (l.Angles.Count > 0) { var level = Place.LevelFor(doc, Of(0), Pt(new P3(0, 0, 0))); foreach (var a in l.Angles) Keep(Place.Angle(doc, a, Pt(a.Heel), Dir(a.Axis), Dir(a.DirA), Dir(a.DirB), level), a.Id); }
            doc.Regenerate();
            foreach (var o in l.Bolts) { var s = AnchorSizes.All[o.D]; Keep(Place.BoltEitherWay(doc, Host(o.Host), made.Where(k => k.Key == "m" || k.Key == "s0" || k.Key == "s1").Select(k => k.Value), Pt(o.P), Dir(o.N), Dir(o.Ref), o.D, o.Grip, Detailing.BoltLength(o.Grip, s.H, s.M, o.D))); }
            foreach (var w in l.Welds) if (Place.Weld(doc, Host(w.Host), Pt(w.Start), Dir(w.Dir), Dir(w.N), Dir(w.Side), w.Len, w.Leg, w.Site) is FamilyInstance fw) Keep(fw);
            foreach (var w in l.Butts) if (Place.WeldButt(doc, Host(w.Host), Pt(w.Start), Dir(w.Dir), Dir(w.N), Dir(w.Side), w.Len, w.G, w.T, w.Site) is FamilyInstance fb) Keep(fb);
            return main ?? throw new OokException("Without welds this connection has no parts: switch on \"Build welds\".");
        }

        /// <summary>New ends, cuts and notches of the members.</summary>
        static void Members(Document doc, Joint j, JLayout l, ConnectionRecord rec, Bar[] bars, Func<int, Element> of, Func<int, int> no, Func<P3, XYZ> pt, Func<P3, XYZ> dir)
        {
            MemberEnds.TakeCopings(doc, rec); int End(int bar, double sg) => dir(bars[bar].A * sg).DotProduct(Section.AxisOf(of(bar), out _, out _)) > 0 ? 1 : 0;
            var cuts = new List<(int bar, P3 p, P3 n)>();
            foreach (var (bar, p, n) in l.Trims)
            {
                var b = bars[bar]; double along = b.A.Dot(n), sg = Math.Sign(along), at = (p - b.P).Dot(n) / along, far = at; bool square = Math.Abs(along) > 0.999999;
                // a slanted end: the member first runs on to its farthest corner, then the plane cuts it
                if (!square) { foreach (var v in new[] { -1, 1 }) foreach (var w in new[] { -1, 1 }) far = sg * Math.Max(sg * far, sg * ((p - b.At(0, v * b.C.H / 2, w * b.C.B / 2)).Dot(n) / along)); far += sg * 2; cuts.Add((bar, p, n)); }
                double more = sg > 0 ? at - b.T1 : b.T0 - at; if (more > 5) Flow.Warnings.Add($"Member {Ids.Value(of(bar).Id)} lengthened along its axis: {U.F(Math.Round(more, 1))} mm");
                MemberEnds.Set(doc, rec, no(bar), End(bar, sg), pt(b.P + b.A * far), bar == 0);
            }
            // ends that are not touched but lie close by: Revit must not cut them back on its own
            for (int i = 0; i < bars.Length; i++) if (bars[i] != null) foreach (var (t, sg) in new[] { (bars[i].T0, -1.0), (bars[i].T1, 1.0) }) if (Math.Abs(t) < 600) MemberEnds.Free(doc, rec, no(i), End(i, sg));
            foreach (var (bar, p, n) in cuts) if (!Place.CutByPlane(doc, of(bar), pt(p), dir(n), dir(n.Cross(bars[bar].A).Unit()), false)) throw new OokException("Revit could not cut the end of a member.");
            // the box starts at the inner corner of the notch and runs out past the end of the beam
            foreach (var (bar, p, n, d, len, h) in l.Notches) if (!Place.CutSlot(doc, of(bar), pt(p + d * len), dir(n), dir(d * -1), len, h)) throw new OokException("Revit could not notch the beam.");
            doc.Regenerate();
        }

        public void Restore(Document doc, ConnectionRecord rec) => MemberEnds.Restore(doc, rec);
    }
}

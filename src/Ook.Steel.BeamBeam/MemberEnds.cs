using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Structure;
using Ook.Steel.Core;
using Ook.Steel.Core.Geometry;
using Ook.Steel.Core.Storage;

namespace Ook.Steel.BeamBeam
{
    /// <summary>Ends of the members of a joint: they are moved along the axis of the member only, and get their old state back when the joint goes. A joint has up to three
    /// members, so the state is kept for each end: key "t.(number of the member).(end)". A member never moves or turns.</summary>
    internal static class MemberEnds
    {
        const string Key = "t.", Need = "n.", Copes = "c.";
        /// <summary>Mode: ext (extension parameter), curve (end of the location line), offset (base or top offset of a column), join (only the join was switched off).
        /// Was: the old value of the parameter; Moved: how far the end was moved outward (feet).</summary>
        sealed class State
        {
            public string Mode; public bool Join; public double Was, Moved;
            public override string ToString() => string.Join("|", Mode, Join ? "1" : "0", Was.ToString("R", CultureInfo.InvariantCulture), Moved.ToString("R", CultureInfo.InvariantCulture));
            public static State Parse(string s) { var w = s.Split('|'); return new State { Mode = w[0], Join = w[1] == "1", Was = double.Parse(w[2], CultureInfo.InvariantCulture), Moved = double.Parse(w[3], CultureInfo.InvariantCulture) }; }
        }
        static string K(string key, int member, int end) => key + member + "." + end;

        static Parameter Ext(FamilyInstance fi, int end) => fi.StructuralType == StructuralType.Column ? null : fi.get_Parameter(end == 0 ? BuiltInParameter.START_EXTENSION : BuiltInParameter.END_EXTENSION);
        static Line Curve(Element e) => (e.Location as LocationCurve)?.Curve as Line;
        /// <summary>Direction out of the member at this end.</summary>
        static XYZ Out(Element e, int end) { var a = Section.AxisOf(e, out _, out _); return end == 1 ? a : -a; }

        /// <summary>The joint of this plugin that holds an end of a member, with the state from before.</summary>
        static (ConnectionRecord rec, string key, State state)? Holder(Document doc, ElementId id, int end, string but = null)
        {
            foreach (var r in Measure.Of(doc, "joints", () => ConnectionStore.All(doc).Where(r => r.Kind.StartsWith(JointNode.Prefix, StringComparison.Ordinal)).ToList()))
                for (int i = 0; i < r.Members.Count; i++) if (r.Id != but && r.Members[i] == id && r.State.TryGetValue(K(Key, i, end), out var s)) return (r, K(Key, i, end), State.Parse(s));
            return null;
        }

        /// <summary>Where the member ended before any joint of this plugin: distance along its axis from the origin of its axis (feet). A beam that Revit has cut back at a
        /// join counts with the length it was drawn with.</summary>
        public static double Drawn(Element e, int end)
        {
            var fi = (FamilyInstance)e; var axis = Section.AxisOf(e, out var o, out _); double sg = end == 1 ? 1 : -1; var h = Holder(e.Document, e.Id, end)?.state; double moved = h?.Mode == "curve" || h?.Mode == "offset" ? h.Moved : 0;
            if (Curve(e) is Line ln) { double ext = Math.Max(0, h?.Mode == "ext" ? h.Was : Ext(fi, end)?.AsDouble() ?? 0); return (ln.GetEndPoint(end) - o).DotProduct(axis) + sg * (ext - moved); }
            // a column end that the joint has moved and then cut (mitred corner) no longer shows where it stood: its level and old offset do
            if (h?.Mode == "offset" && Math.Abs(axis.Z) > 0.99 && e.get_Parameter(end == 0 ? BuiltInParameter.FAMILY_BASE_LEVEL_PARAM : BuiltInParameter.FAMILY_TOP_LEVEL_PARAM)?.AsElementId() is ElementId lid && e.Document.GetElement(lid) is Level lv) return (lv.ProjectElevation + h.Was - o.Z) / axis.Z;
            return Real(e, end) - sg * moved;
        }
        /// <summary>Where the steel ends now, along the axis from its origin (feet).</summary>
        static double Real(Element e, int end)
        {
            var axis = Section.AxisOf(e, out var o, out _); double lo = double.MaxValue, hi = double.MinValue;
            foreach (var so in GeoUtil.Solids(e)) foreach (Edge d in so.Edges) foreach (var q in d.Tessellate()) { double z = (q - o).DotProduct(axis); lo = Math.Min(lo, z); hi = Math.Max(hi, z); }
            if (lo > hi) throw new OokException("Member geometry not found: " + Ids.Value(e.Id)); return end == 1 ? hi : lo;
        }

        /// <summary>Puts an end at the point (on the axis of the member). main: another joint may need the same end further out, the longer one counts.</summary>
        public static void Set(Document doc, ConnectionRecord rec, int member, int end, XYZ point, bool main)
        {
            var fi = (FamilyInstance)doc.GetElement(rec.Members[member]); Section.AxisOf(fi, out var o, out _); double at = (point - o).DotProduct(Out(fi, end)); var held = Holder(doc, fi.Id, end, rec.Id);
            if (main) rec.State.Set(K(Need, member, end), at);
            if (held != null)
            {
                if (!main) throw new OokException($"This end of beam {Ids.Value(fi.Id)} already has a connection: delete it first.");
                if (Outward(fi, end) >= at - U.Ft(0.5)) return;   // long enough already
                Move(doc, fi, end, at, null); return;
            }
            var s = new State(); Move(doc, fi, end, at, s); rec.State[K(Key, member, end)] = s.ToString();
        }
        static double Outward(Element e, int end) => (end == 1 ? 1 : -1) * Real(e, end);

        /// <summary>at: distance of the new end from the origin of the axis, outward. s: filled with what was before (null: another joint keeps it).</summary>
        static void Move(Document doc, FamilyInstance fi, int end, double at, State s)
        {
            s = s ?? new State(); var dir = Out(fi, end); Section.AxisOf(fi, out var o, out _); string id = Ids.Value(fi.Id).ToString(CultureInfo.InvariantCulture); double got = double.NaN;
            if (Curve(fi) is Line ln)
            {
                var p = Ext(fi, end); if (p != null) { s.Join = StructuralFramingUtils.IsJoinAllowedAtEnd(fi, end); if (s.Join) { StructuralFramingUtils.DisallowJoinAtEnd(fi, end); doc.Regenerate(); p = Ext(fi, end); } }
                double line = (ln.GetEndPoint(end) - o).DotProduct(dir);
                if (p != null && !p.IsReadOnly)
                {
                    s.Mode = "ext"; s.Was = p.AsDouble(); p.Set(at - line); doc.Regenerate(); got = Outward(fi, end);
                    // measured: a family may add something of its own at the end
                    if (Math.Abs(U.Mm(got - at)) > 0.1 && Math.Abs(U.Mm(got - at)) < 300) { p.Set(p.AsDouble() - (got - at)); doc.Regenerate(); got = Outward(fi, end); }
                }
                else { s.Mode = "curve"; s.Moved = at - line; Slide(fi, end, s.Moved); doc.Regenerate(); got = Outward(fi, end); }
            }
            else
            {
                if (end == 1 && fi.get_Parameter(BuiltInParameter.COLUMN_TOP_ATTACHED_PARAM)?.AsInteger() == 1) throw new OokException("The column top is attached to another element (Attach Top/Base): detach it first.");
                if (end == 0 && fi.get_Parameter(BuiltInParameter.COLUMN_BASE_ATTACHED_PARAM)?.AsInteger() == 1) throw new OokException("The column base is attached to another element (Attach Top/Base): detach it first.");
                var p = Offset(fi, end); if (p == null || p.IsReadOnly) throw new OokException("The length of the column cannot be changed: its base or top offset is locked."); double was = Outward(fi, end), more = at - was;
                s.Mode = "offset"; s.Was = p.AsDouble(); s.Moved = more; p.Set(p.AsDouble() + (end == 1 ? more : -more)); doc.Regenerate(); got = Outward(fi, end);
            }
            Log.Write($"Member {id}, end {end}: {s.Mode}, {U.F(U.Mm(at))} mm along the axis, measured {U.F(U.Mm(got))}");
            if (Math.Abs(U.Mm(got - at)) > 1) throw new OokException($"Revit did not set the end of member {id} ({U.F(Math.Round(U.Mm(got - at), 1))} mm off).");
        }
        static Parameter Offset(FamilyInstance fi, int end) => fi.get_Parameter(end == 0 ? BuiltInParameter.FAMILY_BASE_LEVEL_OFFSET_PARAM : BuiltInParameter.FAMILY_TOP_LEVEL_OFFSET_PARAM);
        static void Slide(FamilyInstance fi, int end, double outward)
        {
            var lc = (LocationCurve)fi.Location; var a = lc.Curve.GetEndPoint(0); var b = lc.Curve.GetEndPoint(1); var d = Out(fi, end) * outward; lc.Curve = end == 0 ? Line.CreateBound(a + d, b) : Line.CreateBound(a, b + d);
        }

        /// <summary>A member that runs through but ends near the joint: Revit may cut it back as soon as the other one gets shorter. The join is switched off before that.</summary>
        public static void Free(Document doc, ConnectionRecord rec, int member, int end)
        {
            var fi = (FamilyInstance)doc.GetElement(rec.Members[member]); if (rec.State.ContainsKey(K(Key, member, end)) || Ext(fi, end) == null || Curve(fi) == null || Holder(doc, fi.Id, end, rec.Id) != null || !StructuralFramingUtils.IsJoinAllowedAtEnd(fi, end)) return;
            StructuralFramingUtils.DisallowJoinAtEnd(fi, end); rec.State[K(Key, member, end)] = new State { Mode = "join", Join = true }.ToString(); doc.Regenerate();
        }

        /// <summary>Copings (Revit, Tools > Coping) of the members by each other: the joint cuts them itself. Kept as numbers of the members, so a copied joint finds its own.</summary>
        public static void TakeCopings(Document doc, ConnectionRecord rec)
        {
            for (int i = 0; i < rec.Members.Count; i++)
            {
                if (!(doc.GetElement(rec.Members[i]) is FamilyInstance fi)) continue; var got = new List<int>();
                foreach (var id in fi.GetCopingIds().ToList()) { int k = rec.Members.IndexOf(id); if (k < 0) continue; try { fi.RemoveCoping((FamilyInstance)doc.GetElement(id)); got.Add(k); } catch (Exception ex) { Log.Write("Coping not removed: " + ex.Message); } }
                if (got.Count > 0) { rec.State[Copes + i] = string.Join(",", got); doc.Regenerate(); }
            }
        }

        public static void Restore(Document doc, ConnectionRecord rec)
        {
            var keys = rec.State.Keys.Where(k => k.StartsWith(Key, StringComparison.Ordinal)).ToList(); var others = keys.Count == 0 ? null : ConnectionStore.All(doc).Where(r => r.Id != rec.Id && r.Kind.StartsWith(JointNode.Prefix, StringComparison.Ordinal)).ToList();
            foreach (var key in keys)
            {
                var w = key.Split('.'); int i = int.Parse(w[1], CultureInfo.InvariantCulture), end = int.Parse(w[2], CultureInfo.InvariantCulture); var s = State.Parse(rec.State[key]); rec.State.Remove(key);
                if (i >= rec.Members.Count || !(doc.GetElement(rec.Members[i]) is FamilyInstance fi)) continue;
                // another joint needs this end too: it takes over what was before
                var next = others.Select(r => (r, k: r.Members.IndexOf(fi.Id))).FirstOrDefault(x => x.k >= 0 && x.r.State.ContainsKey(K(Need, x.k, end)));
                if (next.r != null && s.Mode != "join")
                {
                    double at = next.r.State.D(K(Need, next.k, end)), now = Outward(fi, end); Move(doc, fi, end, at, null); if (s.Mode == "curve" || s.Mode == "offset") s.Moved += at - now;
                    next.r.State[K(Key, next.k, end)] = s.ToString(); ConnectionStore.UpdateState(doc, next.r); continue;
                }
                if (s.Mode == "ext") { var p = Ext(fi, end); if (p != null && !p.IsReadOnly) p.Set(s.Was); }
                else if (s.Mode == "curve") Slide(fi, end, -s.Moved);
                else if (s.Mode == "offset") Offset(fi, end)?.Set(s.Was);
                if (s.Join && Ext(fi, end) != null && !StructuralFramingUtils.IsJoinAllowedAtEnd(fi, end)) StructuralFramingUtils.AllowJoinAtEnd(fi, end);
            }
            foreach (var k in rec.State.Keys.Where(k => k.StartsWith(Need, StringComparison.Ordinal)).ToList()) rec.State.Remove(k);
            doc.Regenerate();
            foreach (var key in rec.State.Keys.Where(k => k.StartsWith(Copes, StringComparison.Ordinal)).ToList())
            {
                int i = int.Parse(key.Substring(Copes.Length), CultureInfo.InvariantCulture); if (i < rec.Members.Count && doc.GetElement(rec.Members[i]) is FamilyInstance fi)
                    foreach (var w in rec.State[key].Split(',')) try { int k = int.Parse(w, CultureInfo.InvariantCulture); if (k < rec.Members.Count && doc.GetElement(rec.Members[k]) is FamilyInstance by && !fi.GetCopingIds().Contains(by.Id)) fi.AddCoping(by); } catch (Exception ex) { Log.Write("Coping not given back: " + ex.Message); }
                rec.State.Remove(key);
            }
            doc.Regenerate();
        }
    }
}

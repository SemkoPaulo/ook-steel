using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Autodesk.Revit.DB;

namespace Ook.Steel.Core.Families
{
    /// <summary>View filter that hides the cutting voids (OOK_Cutter) from the cursor and from selection windows; they cut all the same.
    /// Tick "Hide the cutting voids in all views" in the dimensions window, on from the start (Pavel 2027-01-01). The model itself remembers the choice:
    /// no filter yet = on; a filter that no view uses = off.</summary>
    public static class CutterFilter
    {
        public const string FilterName = "OOK Cutting voids";

        static ParameterFilterElement Find(Document doc) => new FilteredElementCollector(doc).OfClass(typeof(ParameterFilterElement)).Cast<ParameterFilterElement>().FirstOrDefault(x => x.Name == FilterName);
        static ParameterFilterElement Filter(Document doc)
        {
            var f = Find(doc); if (f != null) return f;
            var cats = new List<ElementId> { new ElementId(BuiltInCategory.OST_GenericModel) };
            foreach (var p in new[] { BuiltInParameter.ALL_MODEL_FAMILY_NAME, BuiltInParameter.SYMBOL_FAMILY_NAME_PARAM })
            {
#if REVIT2022
                var rule = ParameterFilterRuleFactory.CreateBeginsWithRule(new ElementId(p), CutterFamily.Name, true);
#else
                var rule = ParameterFilterRuleFactory.CreateBeginsWithRule(new ElementId(p), CutterFamily.Name);
#endif
                var ef = new ElementParameterFilter(rule);
                if (ParameterFilterElement.ElementFilterIsAcceptableForParameterFilterElement(doc, new HashSet<ElementId>(cats), ef)) return ParameterFilterElement.Create(doc, FilterName, cats, ef);
            }
            return null;
        }

        static List<Element> Voids(Document doc) => new FilteredElementCollector(doc).OfClass(typeof(FamilyInstance)).Where(CutterFamily.Is).ToList();

        static bool Takes(View v) => v.ViewType != ViewType.Schedule && v.ViewType != ViewType.DrawingSheet && v.ViewType != ViewType.Legend && v.ViewType != ViewType.DraftingView && v.AreGraphicsOverridesAllowed();

        /// <summary>Views and view templates, the templates first: a view whose template holds the filters gets them from there.</summary>
        static List<View> Views(Document doc) => new FilteredElementCollector(doc).OfClass(typeof(View)).Cast<View>().Where(Takes).OrderBy(v => v.IsTemplate ? 0 : 1).ToList();

        /// <summary>A view that a colleague holds in a shared model is left alone.</summary>
        static bool Free(Document doc, View v) => !doc.IsWorkshared || WorksharingUtils.GetCheckoutStatus(doc, v.Id) != CheckoutStatus.OwnedByOtherUser;

        /// <summary>Are the voids to be hidden in this model?</summary>
        public static bool IsOn(Document doc) { var f = Find(doc); return f == null || Views(doc).Any(v => v.GetFilters().Contains(f.Id)); }

        /// <summary>Hides the voids in every view and view template that has no such filter yet; a view where the user switched the filter off keeps it so. Inside a transaction.</summary>
        static (int done, int refused) Hide(Document doc, List<View> views)
        {
            var f = Filter(doc) ?? throw new OokException("Revit does not take the filter"); int done = 0, refused = 0;
            foreach (var v in views)
                try { if (v.GetFilters().Contains(f.Id) || !Free(doc, v)) continue; v.AddFilter(f.Id); v.SetFilterVisibility(f.Id, false); done++; }
                catch (Exception ex) { refused++; if (refused < 4) Log.Write($"Cutter filter, view '{v.Name}': {ex.Message}"); }
            return (done, refused);
        }

        /// <summary>After a connection with voids was built, or views were made: the filter goes to the views that have none yet. Own transaction; a failure is only logged.</summary>
        public static void Update(Document doc)
        {
            try
            {
                var f = Find(doc); var views = Views(doc); var without = f == null ? views : views.Where(v => !v.GetFilters().Contains(f.Id)).ToList();
                if (without.Count == 0 || f != null && without.Count == views.Count) return;   // nothing to do, or switched off
                if (!new FilteredElementCollector(doc).OfClass(typeof(FamilyInstance)).Any(CutterFamily.Is)) return;
                using (var t = new Transaction(doc, "Ook: hide the cutting voids")) { SelfTest.Quiet(t); t.Start(); var (done, refused) = Hide(doc, without); if (done > 0) { t.Commit(); Log.Write($"Cutter filter: {done} views and templates, {refused} refused"); } else t.RollBack(); }
            }
            catch (Exception ex) { Log.Write("Cutter filter: " + ex.Message); }
        }

        /// <summary>The tick of the dimensions window. Own transaction. Off: the filter stays in the model without views, and voids that older builds hid one by one are shown again.</summary>
        public static void Set(Document doc, bool on)
        {
            if (on == IsOn(doc)) return;
            using (var t = new Transaction(doc, on ? "Ook: hide the cutting voids" : "Ook: show the cutting voids"))
            {
                SelfTest.Quiet(t); t.Start(); var voids = Voids(doc);
                if (on) { if (voids.Count > 0) Hide(doc, Views(doc)); else if (Find(doc) is ParameterFilterElement f) doc.Delete(f.Id); }
                else
                {
                    var id = (Filter(doc) ?? throw new OokException("Revit does not take the filter")).Id;
                    foreach (var v in Views(doc))
                        try
                        {
                            if (!Free(doc, v)) continue; if (v.GetFilters().Contains(id)) v.RemoveFilter(id);
                            if (v.IsTemplate) continue; var hidden = voids.Where(e => e.IsHidden(v)).Select(e => e.Id).ToList(); if (hidden.Count > 0) v.UnhideElements(hidden);
                        }
                        catch (Exception ex) { Log.Write($"Cutter filter off, view '{v.Name}': {ex.Message}"); }
                }
                t.Commit();
            }
            Log.Write("Cutting voids " + (on ? "hidden" : "shown") + " in all views");
        }

        /// <summary>Developer command "CutterFilterTest": the tick on, off and on again, in all views: what is still to be seen, the volume of the cut members, what the
        /// model remembers, a view made later, and the tick in the window. Rolled back.</summary>
        public static Autodesk.Revit.UI.Result Test(Autodesk.Revit.UI.UIApplication ui)
        {
            var doc = ui.ActiveUIDocument.Document; var voids = Voids(doc); int bad = 0;
            var cut = voids.SelectMany(InstanceVoidCutUtils.GetElementsBeingCut).Distinct().Select(doc.GetElement).Where(e => e != null).ToList();
            int Seen(IEnumerable<View> vs) => vs.Sum(v => new FilteredElementCollector(doc, v.Id).OfClass(typeof(FamilyInstance)).Count(CutterFamily.Is));
            double Vol() => cut.Sum(e => { double s = 0; void Add(GeometryElement g) { if (g != null) foreach (var o in g) if (o is Solid q) s += q.Volume; else if (o is GeometryInstance i) Add(Geometry.Native.Keep(i.GetInstanceGeometry())); } Add(Geometry.Native.Keep(e.get_Geometry(new Options { DetailLevel = ViewDetailLevel.Fine }))); return s; }) * Math.Pow(304.8, 3) / 1000;
            void Line(bool ok, string text) { if (!ok) bad++; Log.Write("CUTTERFILTER " + (ok ? "OK " : "BAD ") + text); }
            using (var tg = new TransactionGroup(doc, "Cutter filter test"))
            {
                tg.Start();
                try
                {
                    var views = new FilteredElementCollector(doc).OfClass(typeof(View3D)).Cast<View3D>().Where(v => !v.IsTemplate).Take(12).Cast<View>().ToList(); double v0 = Vol(); var sw = new Stopwatch();
                    Log.Write($"CUTTERFILTER start: {voids.Count} voids, {cut.Count} members cut, {Views(doc).Count} views and templates, on {IsOn(doc)}, seen {Seen(views)}");
                    Set(doc, false); doc.Regenerate(); int s1 = Seen(views); Line(!IsOn(doc) && s1 > 0, $"off: on {IsOn(doc)}, seen {s1}");
                    Update(doc); Line(!IsOn(doc), "off stays off after a build");
                    sw.Start(); Set(doc, true); sw.Stop(); int s2 = Seen(views); double v2 = Vol(); Line(IsOn(doc) && s2 == 0 && Math.Abs(v2 - v0) < 1, $"on in {sw.ElapsedMilliseconds} ms: on {IsOn(doc)}, seen {s2}, volume {v0:0} -> {v2:0} cm³");
                    View made; using (var t = new Transaction(doc, "view")) { t.Start(); var vt = new FilteredElementCollector(doc).OfClass(typeof(ViewFamilyType)).Cast<ViewFamilyType>().First(x => x.ViewFamily == ViewFamily.ThreeDimensional); made = View3D.CreateIsometric(doc, vt.Id); t.Commit(); }
                    int s3 = Seen(new[] { made }); sw.Restart(); Update(doc); sw.Stop(); int s4 = Seen(new[] { made }); Line(s4 == 0, $"a new view: seen {s3}, after the next build {s4}, {sw.ElapsedMilliseconds} ms");
                    sw.Restart(); Update(doc); sw.Stop(); Log.Write($"CUTTERFILTER nothing to do: {sw.ElapsedMilliseconds} ms");
                }
                catch (Exception ex) { bad++; Log.Write("CUTTERFILTER BAD " + ex); }
                finally { tg.RollBack(); }
            }
            Log.Write($"CUTTERFILTER done: {bad} bad");
            return Autodesk.Revit.UI.Result.Succeeded;
        }
    }
}

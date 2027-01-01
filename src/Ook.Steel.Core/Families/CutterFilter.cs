using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Autodesk.Revit.DB;

namespace Ook.Steel.Core.Families
{
    /// <summary>View filter that hides the cutting voids (OOK_Cutter) from the cursor and from selection windows; they cut all the same.
    /// So far only tried by the command CutterFilterTest: Pavel decides whether it gets a tick (2027-01-01).</summary>
    public static class CutterFilter
    {
        public const string FilterName = "OOK Cutting voids";

        static ParameterFilterElement Filter(Document doc)
        {
            var f = new FilteredElementCollector(doc).OfClass(typeof(ParameterFilterElement)).Cast<ParameterFilterElement>().FirstOrDefault(x => x.Name == FilterName);
            if (f != null) return f;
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

        static bool Takes(View v) => v.ViewType != ViewType.Schedule && v.ViewType != ViewType.DrawingSheet && v.ViewType != ViewType.Legend && v.ViewType != ViewType.DraftingView && v.AreGraphicsOverridesAllowed();

        /// <summary>Hides the voids in every view and view template that has no such filter yet. A view whose template holds the filters gets it from the template. Inside a transaction.</summary>
        static (int done, int refused) Hide(Document doc)
        {
            var f = Filter(doc) ?? throw new OokException("Revit does not take the filter"); int done = 0, refused = 0;
            foreach (var v in new FilteredElementCollector(doc).OfClass(typeof(View)).Cast<View>().OrderBy(v => v.IsTemplate ? 0 : 1).ToList())
                try { if (!Takes(v) || v.GetFilters().Contains(f.Id)) continue; v.AddFilter(f.Id); v.SetFilterVisibility(f.Id, false); done++; }
                catch (Exception ex) { refused++; if (refused < 4) Log.Write($"Cutter filter, view '{v.Name}': {ex.Message}"); }
            return (done, refused);
        }

        /// <summary>Developer command "CutterFilterTest": hides the voids in all views, counts what is still to be seen, compares the volume of the cut members, rolls back.</summary>
        public static Autodesk.Revit.UI.Result Test(Autodesk.Revit.UI.UIApplication ui)
        {
            var doc = ui.ActiveUIDocument.Document;
            var voids = new FilteredElementCollector(doc).OfClass(typeof(FamilyInstance)).Where(CutterFamily.Is).ToList();
            var views = new FilteredElementCollector(doc).OfClass(typeof(View3D)).Cast<View3D>().Where(v => !v.IsTemplate).Take(12).ToList();
            var cut = voids.SelectMany(InstanceVoidCutUtils.GetElementsBeingCut).Distinct().Select(doc.GetElement).Where(e => e != null).ToList();
            int Seen() => views.Sum(v => new FilteredElementCollector(doc, v.Id).OfClass(typeof(FamilyInstance)).Count(CutterFamily.Is));
            double Vol(View v) => cut.Sum(e => { double s = 0; void Add(GeometryElement g) { if (g != null) foreach (var o in g) if (o is Solid q) s += q.Volume; else if (o is GeometryInstance i) Add(Geometry.Native.Keep(i.GetInstanceGeometry())); } Add(Geometry.Native.Keep(e.get_Geometry(v == null ? new Options { DetailLevel = ViewDetailLevel.Fine } : new Options { View = v }))); return s; }) * Math.Pow(304.8, 3) / 1000;
            using (var t = new Transaction(doc, "Cutter filter test"))
            {
                SelfTest.Quiet(t); t.Start();
                try
                {
                    int s0 = Seen(); double v0 = Vol(null), w0 = views.Count > 0 ? Vol(views[0]) : 0; var sw = Stopwatch.StartNew(); var (done, refused) = Hide(doc); doc.Regenerate(); long ms = sw.ElapsedMilliseconds;
                    int s1 = Seen(); double v1 = Vol(null), w1 = views.Count > 0 ? Vol(views[0]) : 0;
                    Log.Write($"CUTTERFILTER {voids.Count} voids, {cut.Count} members cut; views and templates {done}, refused {refused}, {ms} ms; seen in {views.Count} 3D views: {s0} before, {s1} after; volume {v0:0} -> {v1:0} cm³, in the view {w0:0} -> {w1:0} cm³" + (s1 == 0 && Math.Abs(v0 - v1) < 1 && Math.Abs(w0 - w1) < 1 ? " OK" : " BAD"));
                }
                catch (Exception ex) { Log.Write("CUTTERFILTER BAD " + ex); }
                finally { t.RollBack(); }
            }
            return Autodesk.Revit.UI.Result.Succeeded;
        }
    }
}

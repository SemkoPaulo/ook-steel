using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Ook.Steel.Core.Storage;

namespace Ook.Steel.Core
{
    /// <summary>Samples of the types in a test model (BeamBeamTest samples, BaseTest samples): their members carry a comment, so that a new run replaces them, and every sample has a 3D view.</summary>
    public static class Samples
    {
        const string Mark = "Ook sample ";

        /// <summary>Takes away the samples of these codes ("B1", or "B1 I" with the shape) that an earlier run has left. Only what carries the comment of a sample.</summary>
        public static int Clear(Document doc, Func<string, bool> code)
        {
            var old = new FilteredElementCollector(doc).WhereElementIsNotElementType().WherePasses(new ElementMulticategoryFilter(new List<BuiltInCategory> { BuiltInCategory.OST_StructuralColumns, BuiltInCategory.OST_StructuralFraming, BuiltInCategory.OST_Floors }))
                .Where(e => e.get_Parameter(BuiltInParameter.ALL_MODEL_INSTANCE_COMMENTS)?.AsString() is string s && s.StartsWith(Mark, StringComparison.Ordinal) && code(s.Substring(Mark.Length).Split(' ')[0])).Select(e => e.Id).ToList();
            if (old.Count == 0) return 0; var ids = new HashSet<ElementId>(old);
            using (var t = new Transaction(doc, "Remove old samples"))
            {
                SelfTest.Quiet(t); t.Start();
                foreach (var r in ConnectionStore.All(doc).Where(r => r.Members.Count > 0 && ids.Contains(r.Members[0])).ToList()) { if (Registry.Types.TryGetValue(r.Kind, out var type)) type.Restore(doc, r); Flow.DeleteParts(doc, r); }
                foreach (var id in old) if (doc.GetElement(id) != null) doc.Delete(id);
                if (t.Commit() != TransactionStatus.Committed) throw new OokException("The old samples could not be removed.");
            }
            return old.Count;
        }

        /// <summary>Steel members that stand where the samples are to go (mm in plan): nothing is put on top of them.</summary>
        public static int InTheWay(Document doc, double x0, double y0, double x1, double y1) => new FilteredElementCollector(doc).WhereElementIsNotElementType().WherePasses(new ElementMulticategoryFilter(new List<BuiltInCategory> { BuiltInCategory.OST_StructuralColumns, BuiltInCategory.OST_StructuralFraming }))
            .Select(e => e.get_BoundingBox(null)).Count(b => b != null && U.Mm(b.Max.X) > x0 && U.Mm(b.Min.X) < x1 && U.Mm(b.Max.Y) > y0 && U.Mm(b.Min.Y) < y1);

        /// <summary>Developer command "SampleShots": a picture of every sample view, next to the DLL.</summary>
        public static Autodesk.Revit.UI.Result Shots(Autodesk.Revit.UI.UIApplication ui)
        {
            var doc = ui.ActiveUIDocument.Document; var folder = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Log.PathName), "ui-shots", "samples"); System.IO.Directory.CreateDirectory(folder); int n = 0;
            foreach (var v in new FilteredElementCollector(doc).OfClass(typeof(View3D)).Cast<View3D>().Where(v => !v.IsTemplate && v.Name.StartsWith("Sample ", StringComparison.Ordinal)))
                try
                {
                    var o = new ImageExportOptions { ExportRange = ExportRange.SetOfViews, FilePath = System.IO.Path.Combine(folder, "s"), HLRandWFViewsFileType = ImageFileType.PNG, ShadowViewsFileType = ImageFileType.PNG, ZoomType = ZoomFitType.FitToPage, PixelSize = 700, FitDirection = FitDirectionType.Horizontal };
                    o.SetViewsAndSheets(new List<ElementId> { v.Id }); doc.ExportImage(o); n++; foreach (var f in System.IO.Directory.GetFiles(folder, "s*.png").Where(f => System.IO.Path.GetFileName(f).StartsWith("s", StringComparison.Ordinal) && !System.IO.Path.GetFileName(f).StartsWith("sample_", StringComparison.Ordinal))) { var to = System.IO.Path.Combine(folder, "sample_" + string.Concat(v.Name.Substring(7).Split('-')[0].Trim().Replace(' ', '_')) + ".png"); if (System.IO.File.Exists(to)) System.IO.File.Delete(to); System.IO.File.Move(f, to); }
                }
                catch (Exception ex) { Log.Write("Sample picture " + v.Name + ": " + ex.Message); }
            Log.Write("SAMPLES pictures: " + n); return Autodesk.Revit.UI.Result.Succeeded;
        }

        /// <summary>Marks the members (and the slab) of a sample and makes its 3D view, or sets the one from before. name: code first, "B1 I".</summary>
        public static void Show(Document doc, string name, string title, ConnectionRecord rec, IEnumerable<Element> made)
        {
            using (var t = new Transaction(doc, "Sample view"))
            {
                SelfTest.Quiet(t); t.Start(); var list = made.Where(e => e != null).ToList();
                foreach (var e in list) e.get_Parameter(BuiltInParameter.ALL_MODEL_INSTANCE_COMMENTS)?.Set(Mark + name);
                string full = "Sample " + name + " - " + new string(title.Select(c => "\\:{}[]|;<>?`~".IndexOf(c) >= 0 ? ' ' : c).ToArray()); var views = new FilteredElementCollector(doc).OfClass(typeof(View3D)).Cast<View3D>().Where(x => !x.IsTemplate).ToList();
                var v = views.FirstOrDefault(x => x.Name == full);
                if (v == null)
                {
                    // the view with the colours of the plugin is copied, if the model has one
                    var from = views.Where(x => !x.IsPerspective && !x.Name.StartsWith("Sample ", StringComparison.Ordinal) && x.CanViewBeDuplicated(ViewDuplicateOption.Duplicate)).OrderByDescending(x => x.GetFilters().Count).FirstOrDefault(x => x.GetFilters().Count > 0);
                    v = from != null ? (View3D)doc.GetElement(from.Duplicate(ViewDuplicateOption.Duplicate)) : View3D.CreateIsometric(doc, new FilteredElementCollector(doc).OfClass(typeof(ViewFamilyType)).Cast<ViewFamilyType>().First(x => x.ViewFamily == ViewFamily.ThreeDimensional).Id);
                    v.Name = full;
                }
                v.ViewTemplateId = ElementId.InvalidElementId; v.DetailLevel = ViewDetailLevel.Fine; v.DisplayStyle = DisplayStyle.ShadingWithEdges;
                // from the side of the second beam, where the joint is open to the eye
                double x = list.OfType<Floor>().Any() ? 1 : -1; if (!v.IsLocked) v.SetOrientation(new ViewOrientation3D(XYZ.Zero, new XYZ(x, 1, 2.5).Normalize(), new XYZ(x, 1, -0.8).Normalize())); doc.Regenerate();
                XYZ lo = null, hi = null;
                foreach (var b in rec.Parts.Select(doc.GetElement).Where(e => e != null).Select(e => e.get_BoundingBox(null)).Where(b => b != null))
                { lo = lo == null ? b.Min : new XYZ(Math.Min(lo.X, b.Min.X), Math.Min(lo.Y, b.Min.Y), Math.Min(lo.Z, b.Min.Z)); hi = hi == null ? b.Max : new XYZ(Math.Max(hi.X, b.Max.X), Math.Max(hi.Y, b.Max.Y), Math.Max(hi.Z, b.Max.Z)); }
                var m = new XYZ(1, 1, 1) * U.Ft(300); v.IsSectionBoxActive = true; v.SetSectionBox(new BoundingBoxXYZ { Min = lo - m, Max = hi + m });
                foreach (var e in list.OfType<Floor>()) v.SetElementOverrides(e.Id, new OverrideGraphicSettings().SetSurfaceTransparency(75));
                if (t.Commit() != TransactionStatus.Committed) throw new OokException("The view of the sample was not made.");
            }
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Autodesk.Revit.ApplicationServices;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Structure;

namespace Ook.Steel.Core
{
    /// <summary>For BeamBeamTest and BaseTest only: small square tubes as structural columns, drawn in the column template of the computer, because few models have them loaded.</summary>
    public static class TestPost
    {
        public static List<(double h, string file)> Files(Application app, params double[] sizes)
        {
            var list = new List<(double, string)>();
            try
            {
                string tpl = null;   // kept between the runs: every saved family can bring Revit 2027 down
                foreach (var h in sizes) { double wall = h < 200 ? 4 : 8; var path = Path.Combine(Path.GetTempPath(), "OokSteel", app.VersionNumber, $"Test post {h}x{wall}.rfa"); Directory.CreateDirectory(Path.GetDirectoryName(path)); if (!File.Exists(path)) { tpl = tpl ?? Template(app); if (tpl == null) { Log.Write("Test posts: no column template, upright beams are used"); list.Clear(); return list; } Build(app, tpl, path, h, wall); } list.Add((h, path)); }
            }
            catch (Exception ex) { Log.Write("Test posts, upright beams are used: " + ex); list.Clear(); }
            return list;
        }

        static string Template(Application app)
        {
            var root = app.FamilyTemplatePath; if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) return null;
            var words = new[] { "column", "колонн", "несущ", "stütze", "poteau", "słup" };
            foreach (var file in Directory.GetFiles(root, "*.rft", SearchOption.AllDirectories).Where(x => words.Any(w => Path.GetFileNameWithoutExtension(x).IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0)).Take(20))
            {
                Document fd = null;
                try { fd = app.NewFamilyDocument(file); if (Ids.Value(fd.OwnerFamily.FamilyCategory.Id) == (long)BuiltInCategory.OST_StructuralColumns) { Log.Write("Test posts: " + Path.GetFileName(file)); return file; } }
                catch (Exception ex) { Log.Write("Template " + Path.GetFileName(file) + ": " + ex.Message); }
                finally { try { fd?.Close(false); } catch { } }
            }
            return null;
        }

        static void Build(Application app, string tpl, string path, double h, double wall)
        {
            var fd = app.NewFamilyDocument(tpl);
            try
            {
                using (var t = new Transaction(fd, "Test post"))
                {
                    SelfTest.Quiet(t); t.Start();
                    if (fd.FamilyManager.CurrentType == null) fd.FamilyManager.NewType($"{h}x{wall}"); fd.OwnerFamily.get_Parameter(BuiltInParameter.FAMILY_STRUCT_MATERIAL_TYPE)?.Set((int)StructuralMaterialType.Steel);
                    var levels = new FilteredElementCollector(fd).OfClass(typeof(Level)).Cast<Level>().OrderBy(l => l.Elevation).ToList(); Level lo = levels.First(), hi = levels.Last();
                    var rings = new CurveArrArray(); rings.Append(Ring(h / 2, 2 * wall, lo.Elevation)); rings.Append(Ring(h / 2 - wall, wall, lo.Elevation));
                    var ex = fd.FamilyCreate.NewExtrusion(true, rings, SketchPlane.Create(fd, Plane.CreateByNormalAndOrigin(XYZ.BasisZ, new XYZ(0, 0, lo.Elevation))), hi.Elevation - lo.Elevation); fd.Regenerate();
                    var view = new FilteredElementCollector(fd).OfClass(typeof(View)).Cast<View>().First(v => !v.IsTemplate && v.ViewType == ViewType.Elevation);
                    foreach (var s in ex.get_Geometry(new Options { ComputeReferences = true }).OfType<Solid>()) foreach (var f in s.Faces.OfType<PlanarFace>().Where(f => Math.Abs(f.FaceNormal.Z) > 0.9)) fd.FamilyCreate.NewAlignment(view, (f.FaceNormal.Z > 0 ? hi : lo).GetPlaneReference(), f.Reference);
                    if (t.Commit() != TransactionStatus.Committed) throw new OokException("The test post could not be drawn.");
                }
                fd.SaveAs(path, new SaveAsOptions { OverwriteExistingFile = true });
            }
            finally { fd.Close(false); }
        }

        static CurveArray Ring(double half, double r, double z)
        {
            XYZ P(double x, double y) => new XYZ(U.Ft(x), U.Ft(y), z); var a = new CurveArray(); double q = half - r, k = r * Math.Sqrt(0.5);
            var n = new[] { (1, 0), (0, 1), (-1, 0), (0, -1) };
            for (int i = 0; i < 4; i++)
            {
                var (nx, ny) = n[i]; var (mx, my) = n[(i + 1) % 4]; double cx = q * (nx + mx), cy = q * (ny + my);
                a.Append(Line.CreateBound(P(half * nx - q * mx, half * ny - q * my), P(half * nx + q * mx, half * ny + q * my))); a.Append(Arc.Create(P(cx + r * nx, cy + r * ny), P(cx + r * mx, cy + r * my), P(cx + k * (nx + mx), cy + k * (ny + my))));
            }
            return a;
        }
    }
}

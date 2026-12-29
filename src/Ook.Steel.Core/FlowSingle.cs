using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Selection;
using Ook.Steel.Core.Storage;
using Ook.Steel.Core.UI;

namespace Ook.Steel.Core
{
    /// <summary>Connections of one member alone (column bases).</summary>
    public static partial class Flow
    {
        /// <summary>One column clicked or selected: its connection. Several selected before the button: the same type for all of them. A column that has
        /// such a connection already opens it.</summary>
        public static Result CreateSingle(UIApplication uiapp, string title, IEnumerable<IConnectionType> types)
        {
            var uidoc = uiapp.ActiveUIDocument; var doc = uidoc.Document; var mark = new Highlight(uidoc);
            try
            {
                Adopt.All(doc);
                var list = types.ToList(); var role = list[0].MemberPrompts[0].cat; string cat = Registry.Category(list[0].Kind) + "."; var parts = Pairs.Parts(doc);
                var has = ConnectionStore.All(doc).Where(r => r.Members.Count == 1 && r.Kind.StartsWith(cat, StringComparison.Ordinal) && Registry.Types.ContainsKey(r.Kind)).GroupBy(r => r.Members[0]).ToDictionary(g => g.Key, g => g.First());
                var pre = uidoc.Selection.GetElementIds().Select(doc.GetElement).Where(e => e != null && Pairs.Fits(e, role) && !parts.Contains(Ids.Value(e.Id))).ToList();
                if (pre.Count > 1)
                {
                    var fresh = pre.Where(e => !has.ContainsKey(e.Id)).ToList(); if (fresh.Count == 0) throw new OokException("Every selected column already has a base. To change one, use Edit Node.");
                    CheckGroups(doc, fresh); if (fresh.Count > 1) return CreateMany(doc, title, list, fresh.Select(e => (IList<Element>)new List<Element> { e }).ToList(), pre.Count - fresh.Count, mark);
                    pre = fresh;
                }
                Element col = pre.FirstOrDefault();
                while (col == null)
                {
                    var e = doc.GetElement(uidoc.Selection.PickObject(ObjectType.Element, new MemberFilter(parts), Lang.T(list[0].MemberPrompts[0].prompt) + ". " + Lang.T("For many columns at once, select them before pressing the button.")));
                    if (Pairs.Fits(e, role)) col = e; else Msg.Info(Lang.T("This is a beam. Click a column or a post (a vertical member)."));
                }
                if (has.TryGetValue(col.Id, out var old)) return Edit(uidoc, old, mark);   // one base for each column
                return CreateOne(doc, title, list, new List<Element> { col }, mark);
            }
            catch (Autodesk.Revit.Exceptions.OperationCanceledException) { return Result.Cancelled; }
            catch (OokException ex) { Msg.Info(Lang.T(ex.Message)); return Result.Cancelled; }
            catch (Exception ex) { Log.Write(ex.ToString()); Msg.Error(Lang.T("Error") + ": " + Lang.T(ex.Message) + "\n\n" + Lang.T("Details are in") + " " + Log.PathName); return Result.Failed; }
            finally { mark.Dispose(); }
        }
    }
}

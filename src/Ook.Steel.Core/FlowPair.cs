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
    /// <summary>Connections of two members of any kind that meet (beam to beam).</summary>
    public static partial class Flow
    {
        /// <summary>Two members clicked or selected in any order, or many of them selected before the button.</summary>
        /// <param name="order">Puts a pair in the order in which it is stored (the main member first); an exception with the reason when the two do not meet.</param>
        /// <param name="finder">Finds the pairs that meet in a selection, each in that order.</param>
        public static Result CreateJoint(UIApplication uiapp, string title, IEnumerable<IConnectionType> types, Func<Element, Element, IList<Element>> order, Func<Document, IList<Element>, List<IList<Element>>> finder)
        {
            var uidoc = uiapp.ActiveUIDocument; var doc = uidoc.Document; var mark = new Highlight(uidoc);
            try
            {
                Adopt.All(doc);
                var list = types.ToList(); var parts = Pairs.Parts(doc); bool Free(Element e) => Pairs.IsMember(e) && !parts.Contains(Ids.Value(e.Id));
                var got = uidoc.Selection.GetElementIds().Select(doc.GetElement).Where(e => e != null && Free(e)).ToList();
                if (got.Count > 2)
                {
                    var sets = finder(doc, got); if (sets.Count == 0) throw new OokException("No two members that meet were found in the selection. Select beams that end at another beam or lie on it (a gap of up to 250 mm is fine).");
                    var connected = Pairs.Connected(doc); var fresh = sets.Where(m => !Joined(connected, m)).ToList();
                    if (fresh.Count == 0) throw new OokException("Every place in the selection already has a connection. To change one, use Edit Node.");
                    CheckGroups(doc, fresh.SelectMany(m => m).GroupBy(e => e.Id).Select(g => g.First()).ToList());
                    if (fresh.Count > 1 || sets.Count > 1) return CreateMany(doc, title, list, fresh, sets.Count - fresh.Count, mark);
                    got = fresh[0].ToList();
                }
                while (got.Count < 2)
                {
                    if (got.Count > 0) mark.Show(got);
                    var e = doc.GetElement(uidoc.Selection.PickObject(ObjectType.Element, new MemberFilter(parts), Lang.T(got.Count == 0 ? "Click the two members that meet, in any order. To place many connections at once, box-select the members before pressing the button." : "Click the next member.")));
                    if (got.All(g => g.Id != e.Id)) got.Add(e);
                }
                var members = order(got[0], got[1]).ToList(); mark.Show(members);
                if ((AskConnected(uidoc, members, mark) ?? AskConnected(uidoc, new[] { members[1], members[0] }, mark)) is Result answered) return answered;
                return CreateOne(doc, title, list, members, mark);
            }
            catch (Autodesk.Revit.Exceptions.OperationCanceledException) { return Result.Cancelled; }
            catch (OokException ex) { Msg.Info(Lang.T(ex.Message)); return Result.Cancelled; }
            catch (Exception ex) { Log.Write(ex.ToString()); Msg.Error(Lang.T("Error") + ": " + Lang.T(ex.Message) + "\n\n" + Lang.T("Details are in") + " " + Log.PathName); return Result.Failed; }
            finally { mark.Dispose(); }
        }
        static bool Joined(HashSet<string> connected, IList<Element> m) => connected.Contains(Pairs.Key(m[0].Id, m[1].Id)) || connected.Contains(Pairs.Key(m[1].Id, m[0].Id));
    }
}

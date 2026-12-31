using System.Collections.Generic;

namespace Talaria.UI {

// A row of the open list of plans: a plan, or the heading (the mission) above
// the plans that follow it, then without `Item`.
internal struct PlanListRow {
  public string Heading;
  public LinkPlanItem Item;

  public bool IsSameAs(PlanListRow other) =>
      Heading == other.Heading && Item?.Key == other.Item?.Key;
}

internal enum PlanListPart {
  Name,
  Delete,
}

// What the open list of plans shows, and whether a click means what the user
// aimed at (PressedPart): the X deletes without a confirmation. Free of Unity,
// for the tests.
internal sealed class PlanListModel {
  // For so long [s] after the rows moved a press on an X does nothing: it was
  // aimed at the plan that stood there before, as the second click of a double
  // click is.
  public const double SettleTime = 0.4;

  private List<PlanListRow> rows_ = new List<PlanListRow>();
  private PlanSection section_;

  private readonly PressedPart<PlanListPart, string> pressed_ =
      new PressedPart<PlanListPart, string>();

  // The pause starts at the frame after the change, which is the first one the
  // user can have seen it in.
  private bool pause_starts_;
  private double pause_end_ = double.NegativeInfinity;

  public IReadOnlyList<PlanListRow> Rows => rows_;
  public string ShownKey => section_?.ShownKey;

  // Once per frame, and before a click is judged. `now` [s] is a clock of real
  // time. Returns whether the rows are to be drawn again.
  public bool Update(PlanSection section, double now) {
    if (pause_starts_) {
      pause_starts_ = false;
      pause_end_ = now + SettleTime;
    }
    if (section == section_) {
      return false;
    }
    bool first = section_ == null;
    section_ = section;
    List<PlanListRow> rows = RowsOf(section);
    // A new section is often the same list a minute of the game later.
    if (!first && !AreSame(rows, rows_)) {
      pressed_.Forget();
      pause_starts_ = true;
    }
    rows_ = rows;
    return true;
  }

  // The row of the plan with this key, -1 without one.
  public int IndexOf(string key) {
    for (int i = 0; i < rows_.Count; ++i) {
      if (key != null && rows_[i].Item?.Key == key) {
        return i;
      }
    }
    return -1;
  }

  public void Press(PlanListPart part, string key, double now) {
    bool paused = pause_starts_ || now < pause_end_;
    pressed_.Press(part, part == PlanListPart.Delete && paused ? null : key);
  }

  // The button came up on the part it went down on. `key`: of the plan now in
  // that row. Returns whether to do it: to choose the plan, or to delete it.
  public bool Click(PlanListPart part, string key) {
    bool same = pressed_.Release(part, key);
    int index = IndexOf(key);
    if (index < 0 || !same) {
      return false;
    }
    if (part == PlanListPart.Name) {
      return true;
    }
    if (!rows_[index].Item.CanDelete) {
      return false;
    }
    // The controller deletes it later: until then another click is no second
    // order.
    pause_starts_ = true;
    return true;
  }

  private static List<PlanListRow> RowsOf(PlanSection section) {
    var rows = new List<PlanListRow>(section.Items.Count + 1);
    string mission = null;
    foreach (LinkPlanItem item in section.Items) {
      if (rows.Count == 0 || item.Mission != mission) {
        mission = item.Mission;
        rows.Add(new PlanListRow {Heading = mission});
      }
      rows.Add(new PlanListRow {Item = item});
    }
    return rows;
  }

  private static bool AreSame(List<PlanListRow> a, List<PlanListRow> b) {
    if (a.Count != b.Count) {
      return false;
    }
    for (int i = 0; i < a.Count; ++i) {
      if (!a[i].IsSameAs(b[i])) {
        return false;
      }
    }
    return true;
  }
}

}  // namespace Talaria.UI

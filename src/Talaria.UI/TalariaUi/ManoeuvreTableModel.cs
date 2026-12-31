using System;
using System.Collections.Generic;

namespace Talaria.UI {

internal enum ManoeuvrePart {
  // Anywhere but on the check box.
  Row,
  Box,
}

// The table of manoeuvres: the rows it shows and which clicks count
// (PressedPart). Free of Unity, for the tests.
internal sealed class ManoeuvreTableModel {
  // More rows scroll.
  public const int MaxRows = 10;

  private readonly PressedPart<ManoeuvrePart, ManoeuvreRow> pressed_ =
      new PressedPart<ManoeuvrePart, ManoeuvreRow>();
  private List<ManoeuvreRow> rows_ = new List<ManoeuvreRow>();

  public IReadOnlyList<ManoeuvreRow> Rows => rows_;
  public int VisibleRows => Math.Min(rows_.Count, MaxRows);
  public bool Scrolls => rows_.Count > MaxRows;

  // The row a new plan is scrolled to: the first still ahead, or the first one.
  public int FirstAhead => Math.Max(rows_.FindIndex(row => !row.Past), 0);

  // Once per frame, and before a click is judged, with the controller's rows: a
  // plan has its own list of them. Returns whether they are other rows.
  public bool Update(List<ManoeuvreRow> rows) {
    if (rows == rows_) {
      return false;
    }
    rows_ = rows;
    pressed_.Forget();
    return true;
  }

  public void Press(ManoeuvrePart part, ManoeuvreRow row) =>
      pressed_.Press(part, row);

  // Returns whether to do it: to show the manoeuvre in the details, or to
  // check or uncheck it. A past one is only shown.
  public bool Click(ManoeuvrePart part, ManoeuvreRow row) =>
      pressed_.Release(part, row) && !row.IsTarget &&
      !(part == ManoeuvrePart.Box && row.Past);

  // Whether the wheel, turned by `delta` (up is positive), still moves a list
  // `content` high, seen through `view` and scrolled down by `offset`; if not,
  // it scrolls the window.
  public static bool WheelMoves(float delta, float offset, float content,
                                float view) =>
      delta > 0 ? offset > 0.5f
                : delta < 0 && offset < content - view - 0.5f;
}

// The texts of the sections "Manoeuvres" and "Principia flight plan" that
// depend on the plan.
internal static class ManoeuvreTexts {
  public static string Name(ManoeuvreRow row) =>
      !row.IsTarget                ? row.Name
      : row.ShortPeriapsis == null ? $"→ {row.Name} PE"
                                   : $"→ {row.Name} PE {row.ShortPeriapsis}";

  public static string Selected(int count, int all) =>
      $"{count} of {all} selected";

  public static string NewFlightPlan(int count) =>
      $"New flight plan ({count})";

  public static string NewFlightPlanTooltip(int count) =>
      $"Adds the {count} selected manoeuvre{(count == 1 ? "" : "s")} to a " +
      "new flight plan, without past manoeuvres.";
}

}  // namespace Talaria.UI

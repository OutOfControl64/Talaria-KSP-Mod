using System;

namespace Talaria.UI {

// The width and the place of a window with a panel at its right side. A width of
// the user's own is the one without the panel, whether that is open or not:
// opening and closing it any number of times gives the same window. Free of
// Unity, for the tests.
internal static class SideColumn {
  // `own`: the user's width, 0 for the `automatic` one; `side`: what the panel
  // adds, 0 while it is closed.
  public static float WindowWidth(float own, float automatic, float least,
                                  float side) =>
      Math.Max(own > 0 ? own : automatic, least) + side;

  // The user's width, of a window dragged to `window`.
  public static float OwnWidth(float window, float least, float side) =>
      Math.Max(window - side, least);

  // The left edge of a window of which the right one is to be on the screen: it
  // moves left only, and not over the screen's left edge.
  public static float Left(float left, float width, float screen_left,
                           float screen_right) {
    float over = left + width - screen_right;
    return over > 0 ? Math.Min(left, Math.Max(left - over, screen_left)) : left;
  }
}

}  // namespace Talaria.UI

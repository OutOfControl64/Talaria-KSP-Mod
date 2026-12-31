using System.Collections.Generic;

namespace Talaria.UI {

// The click on a button that acts on something which changes by itself (`T`:
// the plan shown, the vessel's corrections). It is for what the user saw when
// the button went down, and no click at all if that had only just come in: the
// user aimed before. Free of Unity, for the tests.
internal sealed class SettledPress<T> where T : class {
  // For so long [s] after a change a press does nothing.
  public const double SettleTime = PlanListModel.SettleTime;

  private T shown_;
  private T pressed_;

  // The pause starts at the frame after the change, which is the first one the
  // user can have seen it in.
  private bool pause_starts_;
  private double pause_end_ = double.NegativeInfinity;

  // Once per frame, with what the window shows from now on. `now` [s] is a
  // clock of real time.
  public void Update(T shown, double now) {
    if (pause_starts_) {
      pause_starts_ = false;
      pause_end_ = now + SettleTime;
    }
    if (!EqualityComparer<T>.Default.Equals(shown, shown_)) {
      pause_starts_ = true;
    }
    shown_ = shown;
  }

  public void Press(double now) {
    pressed_ = pause_starts_ || now < pause_end_ ? null : shown_;
  }

  // The button came up. Returns what was shown at the press, once; null: the
  // press was too early, do nothing.
  public T Release() {
    T pressed = pressed_;
    pressed_ = null;
    return pressed;
  }
}

}  // namespace Talaria.UI

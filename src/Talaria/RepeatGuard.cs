namespace Talaria {

// Keeps a second click from repeating an action that must not run twice by
// accident: none is taken from the click until the action is done and for
// `pause` [s] after. The pause starts at the frame after the action, not at the
// click: an action that takes long holds the game up, and the second click of a
// double click comes only then. Times are of a clock of real time, as of the
// frame.
internal sealed class RepeatGuard {
  public RepeatGuard(double pause) {
    pause_ = pause;
  }

  // A click: whether to do the action. The caller then calls Finish when it is
  // done, whatever came of it.
  public bool TryStart(double now) {
    if (running_ || pause_starts_ || now < pause_end_) {
      return false;
    }
    running_ = true;
    return true;
  }

  public void Finish() {
    running_ = false;
    pause_starts_ = true;
  }

  // Once per frame, before the actions waiting are carried out.
  public void Update(double now) {
    if (pause_starts_) {
      pause_starts_ = false;
      pause_end_ = now + pause_;
    }
  }

  private readonly double pause_;
  private bool running_;
  private bool pause_starts_;
  private double pause_end_ = double.NegativeInfinity;
}

}  // namespace Talaria

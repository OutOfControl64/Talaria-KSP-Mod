using System;
using KodeKit.Headless;

namespace Talaria.UI {

// Where in KodeKit's popup canvas (y up) the clicks are taken for a moment: the
// second click of a double click is not for what the first one uncovered or
// moved under the pointer. After a list (KodeKit's or PlanList) closed, that is
// the place of the list; after a click on a button that moved the window, the
// place the button had. Free of Unity, for the tests.
internal sealed class ClickShieldModel {
  // As long as a double click, or a click already on its way, takes [s].
  public const double Duration = 0.5;
  // How far from the first click the second one may be.
  public const float Reach = 10;

  private readonly Func<(float x, float y)> pointer_;
  private PopupLayer watched_;
  // The time starts at the frame after the one that closed the list, which may
  // take long.
  private bool fresh_;
  private bool starts_;
  private double end_;
  // A button that was clicked and has not moved yet.
  private FrameBox? button_;
  private double button_end_;

  // `pointer`: where the pointer is.
  public ClickShieldModel(Func<(float x, float y)> pointer) {
    pointer_ = pointer;
  }

  public bool IsUp { get; private set; }
  public FrameBox Area { get; private set; }

  // A button of which the click may move the window, where it is now.
  public void Click(FrameBox button, double now) {
    button_ = button;
    button_end_ = now + Duration;
  }

  // Once per frame, after everything that opens a list or moves the window.
  // `button`: where the button of the last Click is now. `now` [s] is a clock
  // of real time.
  public void Update(PopupLayers layers, FrameBox button, double now) {
    if (button_ is FrameBox before) {
      if (Math.Abs(button.Left - before.Left) > 0.5f ||
          Math.Abs(button.Top - before.Top) > 0.5f) {
        button_ = null;
        Raise(before);
      } else if (now >= button_end_) {
        button_ = null;
      }
    }
    if (fresh_) {
      fresh_ = false;
      starts_ = true;
    } else if (starts_) {
      starts_ = false;
      end_ = now + Duration;
    } else if (IsUp && now >= end_) {
      IsUp = false;
    }
    PopupLayer top = layers.Top;
    if (top != null && top != watched_) {
      Watch(top);
    }
  }

  // Apart from Update, which would allocate the closure on every frame.
  private void Watch(PopupLayer list) {
    watched_ = list;
    list.Dismissed += reason => Closed(list, reason);
  }

  private void Closed(PopupLayer list, PopupDismiss reason) {
    switch (reason) {
      case PopupDismiss.Program:
      case PopupDismiss.OwnerClosed:
        if (list.HasBox) {
          Raise(list.Box);
        }
        break;
      case PopupDismiss.OutsidePress:
        // The list's blocker took this click; the next one there would act on
        // what is under it.
        (float x, float y) = pointer_();
        Raise(new FrameBox(x - Reach, y + Reach, x + Reach, y - Reach));
        break;
    }
  }

  private void Raise(FrameBox area) {
    Area = area;
    IsUp = true;
    fresh_ = true;
  }
}

}  // namespace Talaria.UI

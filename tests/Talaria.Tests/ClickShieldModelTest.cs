using KodeKit.Headless;
using Talaria.UI;
using Xunit;

namespace Talaria.Tests {

public sealed class ClickShieldModelTest {
  private const double Frame = 0.02;
  private static readonly FrameBox list_box_ = new FrameBox(10, 90, 110, 40);
  private static readonly FrameBox button_ = new FrameBox(200, 20, 260, 0);

  private readonly PopupLayers layers_ = new PopupLayers();
  private readonly ClickShieldModel shield_;
  private (float x, float y) pointer_ = (300, 200);
  private FrameBox button_now_ = button_;
  private double now_ = 100;

  public ClickShieldModelTest() {
    shield_ = new ClickShieldModel(() => pointer_);
    Update();
  }

  private void Update(double seconds = 0) {
    double end = now_ + seconds;
    do {
      now_ += Frame;
      shield_.Update(layers_, button_now_, now_);
    } while (now_ < end);
  }

  private PopupLayer Open(bool modal = false) {
    PopupLayer list = layers_.Push(this, null, modal);
    list.Place(list_box_);
    Update(1);
    Assert.False(shield_.IsUp);
    return list;
  }

  private static (float, float, float, float) Edges(FrameBox box) =>
      (box.Left, box.Top, box.Right, box.Bottom);

  private void IsUpFor(FrameBox area) {
    Assert.True(shield_.IsUp);
    Assert.Equal(Edges(area), Edges(shield_.Area));
    Update(ClickShieldModel.Duration - 2 * Frame);
    Assert.True(shield_.IsUp);
    Update(4 * Frame);
    Assert.False(shield_.IsUp);
  }

  [Theory]
  [InlineData(PopupDismiss.Program)]  // A pick, or other entries.
  [InlineData(PopupDismiss.OwnerClosed)]  // The last plan was deleted.
  public void WhereAListClosed(PopupDismiss reason) {
    for (int i = 0; i < 2; ++i) {
      Open().Dismiss(reason);
      IsUpFor(list_box_);
    }
  }

  // It was moved while it was open.
  [Fact]
  public void WhereTheListWasLast() {
    PopupLayer list = Open();
    var moved = new FrameBox(20, 80, 120, 30);
    list.Place(moved);
    list.Dismiss(PopupDismiss.Program);
    IsUpFor(moved);
  }

  [Theory]
  [InlineData(PopupDismiss.Escape)]
  [InlineData(PopupDismiss.SceneChange)]
  public void NoClickClosedIt(PopupDismiss reason) {
    Open().Dismiss(reason);
    Update();
    Assert.False(shield_.IsUp);
  }

  // Only around the click: the rest of the window works at once.
  [Fact]
  public void AfterAClickOutsideTheList() {
    Open();
    Assert.True(layers_.OutsidePress(pointer_.x, pointer_.y));
    const float reach = ClickShieldModel.Reach;
    IsUpFor(new FrameBox(300 - reach, 200 + reach, 300 + reach, 200 - reach));
  }

  // The time starts when the user can see that the list is gone.
  [Fact]
  public void ALongFrameAfterThePick() {
    Open().Dismiss(PopupDismiss.Program);
    Update();
    now_ += 3;
    Update();
    IsUpFor(list_box_);
  }

  [Fact]
  public void WhereTheButtonWasThatMovedTheWindow() {
    shield_.Click(button_, now_);
    Update();
    Assert.False(shield_.IsUp);
    button_now_ = new FrameBox(120, 20, 180, 0);
    Update();
    IsUpFor(button_);
  }

  [Fact]
  public void TheWindowMovedOnlyLater() {
    shield_.Click(button_, now_);
    Update(1);
    button_now_ = new FrameBox(120, 20, 180, 0);
    Update();
    Assert.False(shield_.IsUp);
  }
}

}  // namespace Talaria.Tests

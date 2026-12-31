using Talaria.UI;
using Xunit;

namespace Talaria.Tests {

public sealed class SettledPressTest {
  private const double Frame = 0.02;
  private const double Pause = SettledPress<string>.SettleTime;

  private readonly SettledPress<string> press_ = new SettledPress<string>();
  private double now_ = 100;

  public SettledPressTest() {
    Show("a");
  }

  // Frames that show `shown`.
  private void Show(string shown, double seconds = 1) {
    for (double end = now_ + seconds; now_ < end;) {
      now_ += Frame;
      press_.Update(shown, now_);
    }
  }

  private string Click() {
    press_.Press(now_);
    return press_.Release();
  }

  [Fact]
  public void AClickIsForWhatIsShown() {
    Assert.Equal("a", Click());
    Assert.Equal("a", Click());
    // Once for a press.
    Assert.Null(press_.Release());
  }

  [Fact]
  public void AChangeWhileTheButtonIsDown() {
    press_.Press(now_);
    Show("b");
    Assert.Equal("a", press_.Release());
    Assert.Equal("b", Click());
  }

  [Fact]
  public void APressRightAfterAChangeDoesNothing() {
    Show("b", Frame / 2);
    Assert.Null(Click());
    Show("b", Pause - 2 * Frame);
    Assert.Null(Click());
    // Also if the button comes up when the pause is over.
    press_.Press(now_);
    Show("b");
    Assert.Null(press_.Release());
    Assert.Equal("b", Click());
  }

  // The user could not see it before the frame after.
  [Fact]
  public void ThePauseStartsAtTheFrameAfterALongOne() {
    Show("b", Frame / 2);
    now_ += 5 * Pause;
    press_.Update("b", now_);
    Assert.Null(Click());
    Show("b", Pause + 2 * Frame);
    Assert.Equal("b", Click());
  }

  [Fact]
  public void NothingShown() {
    Show(null);
    Assert.Null(Click());
    Show("a", Frame / 2);
    Assert.Null(Click());
  }
}

}  // namespace Talaria.Tests

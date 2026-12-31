using Xunit;

namespace Talaria.Tests {

// A double click on the button that adds a flight plan must not add two.
public class RepeatGuardTest {
  private const double Frame = 0.02;
  private readonly RepeatGuard guard_ = new RepeatGuard(pause: 0.5);

  [Fact]
  public void TakesNoClickUntilTheActionIsDone() {
    Assert.True(guard_.TryStart(0));
    // It waits in the queue, however long.
    guard_.Update(10);
    Assert.False(guard_.TryStart(10));
  }

  [Fact]
  public void AnActionThatHoldsTheGameUpIsNotRepeatedByTheSecondClick() {
    Assert.True(guard_.TryStart(0));
    guard_.Update(0);
    guard_.Finish();
    // The next frame, three seconds later, brings the second click: before or
    // after the controller's Update.
    double now = 3;
    Assert.False(guard_.TryStart(now));
    guard_.Update(now);
    Assert.False(guard_.TryStart(now));
    guard_.Update(now + 0.49);
    Assert.False(guard_.TryStart(now + 0.49));
  }

  [Fact]
  public void TakesAClickAfterThePause() {
    Assert.True(guard_.TryStart(0));
    guard_.Finish();
    guard_.Update(Frame);
    // A click refused does not make the pause longer.
    Assert.False(guard_.TryStart(0.4));
    Assert.True(guard_.TryStart(Frame + 0.5));
    Assert.False(guard_.TryStart(Frame + 0.5));
  }
}

}  // namespace Talaria.Tests

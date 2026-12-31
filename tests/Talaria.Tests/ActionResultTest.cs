using Xunit;

namespace Talaria.Tests {

public class ActionResultTest {
  [Fact]
  public void Severities() {
    Assert.Equal(MessageSeverity.Info, ActionResult.Done("a").Severity);
    ActionResult refused = ActionResult.Refused(Messages.NoVessel);
    Assert.Equal(MessageSeverity.Warning, refused.Severity);
    Assert.Equal("No active vessel known to Principia.", refused.Text);
    Assert.Equal(MessageSeverity.Error, ActionResult.Failed("c").Severity);
  }
}

}  // namespace Talaria.Tests

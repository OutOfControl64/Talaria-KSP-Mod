using Xunit;

namespace Talaria.Tests {

public class RcsRotationWarningTest {
  // The example's plan with DSM 1 (index 1, a finite burn) on RCS.
  private static HermesPlan Plan(string engine = "rcs") {
    HermesPlan plan = HermesPlan.Parse(HermesPlanTest.Example());
    plan.Manoeuvres[1].Finite.Engine = engine;
    return plan;
  }

  private static int Warning(HermesPlan plan, double game_now,
                             bool mechjeb = true, bool wheels = true) =>
      RcsRotationWarning.BurnIndex(plan, game_now, () => mechjeb,
                                   () => wheels);

  // Between the first manoeuvre and DSM 1.
  private static double BeforeDsm(HermesPlan plan) =>
      plan.Manoeuvres[1].EarliestStart - 1;

  [Fact]
  public void GivesTheIndexOfTheBurn() {
    HermesPlan plan = Plan();
    Assert.Equal(1, Warning(plan, BeforeDsm(plan)));
  }

  [Fact]
  public void TextNamesTheSetting() {
    Assert.Contains("SmartRcs", RcsRotationWarning.Text);
    Assert.Contains("Use RCS for rotation", RcsRotationWarning.Text);
  }

  [Theory]
  [InlineData(false, true)]
  [InlineData(true, false)]
  public void NoneWithoutMechJebOrWheels(bool mechjeb, bool wheels) {
    HermesPlan plan = Plan();
    Assert.Equal(-1, Warning(plan, BeforeDsm(plan), mechjeb, wheels));
  }

  [Theory]
  [InlineData("main")]
  [InlineData(null)]
  public void NoneForABurnOnEngines(string engine) {
    HermesPlan plan = Plan(engine);
    Assert.Equal(-1, Warning(plan, BeforeDsm(plan)));
  }

  // The vessel is not looked at for a burn on engines.
  [Fact]
  public void AsksTheGameOnlyForRcs() {
    HermesPlan plan = Plan("main");
    Assert.Equal(-1, RcsRotationWarning.BurnIndex(
        plan, BeforeDsm(plan),
        () => throw new Xunit.Sdk.XunitException("MechJeb read"),
        () => throw new Xunit.Sdk.XunitException("wheels read")));
  }

  [Fact]
  public void OnlyTheNextBurnCounts() {
    HermesPlan plan = Plan();
    Assert.Equal(-1,
                 Warning(plan, plan.Manoeuvres[0].EarliestStart - 1));
  }

  // It stays during the burn and goes at its end.
  [Fact]
  public void UntilTheEndOfTheBurn() {
    HermesPlan plan = Plan();
    PlannedManoeuvre dsm = plan.Manoeuvres[1];
    Assert.Equal(1, Warning(plan, dsm.EarliestStart + 1));
    Assert.Equal(-1, Warning(plan, dsm.End));
  }

  [Fact]
  public void NoneWithoutAPlan() => Assert.Equal(-1, Warning(null, 0));
}

}  // namespace Talaria.Tests

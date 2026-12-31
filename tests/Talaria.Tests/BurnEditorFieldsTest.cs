using Xunit;

namespace Talaria.Tests {

public class BurnEditorFieldsTest {
  [Fact]
  public void ImpulseStartsBeforeItsTime() {
    HermesPlan plan = HermesPlan.Parse(HermesPlanTest.Example());
    PlannedManoeuvre tcm = plan.Manoeuvres[0];
    BurnEditorFields fields = BurnEditorFields.From(tcm, 579000000);
    Assert.Equal("3.200", fields.Tangent);
    Assert.Equal("-0.400", fields.Normal);
    Assert.Equal("1.100", fields.Binormal);
    // The same ignition as the burn Talaria writes, whatever the mass.
    double half = BurnMath.Burn(2.0, tcm.DeltaV, 2000, 1000).TimeOfHalfDeltaV;
    Assert.Equal(1000000 - half, fields.CoastSeconds, 6);
    Assert.Equal(
        (1000000 - half).ToString(
            "0.000", System.Globalization.CultureInfo.InvariantCulture) +
            " s",
        fields.Time);
  }

  [Fact]
  public void FiniteBurnStartsAtItsStart() {
    HermesPlan plan = HermesPlan.Parse(HermesPlanTest.Example());
    BurnEditorFields fields =
        BurnEditorFields.From(plan.Manoeuvres[1], 584000000);
    Assert.Equal(999970, fields.CoastSeconds);
    Assert.Equal("999970.000 s", fields.Time);
  }

  [Fact]
  public void NoTimeBeforeTheFlightPlan() {
    HermesPlan plan = HermesPlan.Parse(HermesPlanTest.Example());
    BurnEditorFields fields =
        BurnEditorFields.From(plan.Manoeuvres[1], 585000000);
    Assert.Null(fields.Time);
    Assert.True(fields.CoastSeconds < 0);
  }
}

}  // namespace Talaria.Tests

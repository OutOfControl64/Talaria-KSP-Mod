using System;
using System.Collections.Generic;
using Xunit;

namespace Talaria.Tests {

public class BurnWarningsTest {
  // DSM 1 of the example: 60 s with 4 kN and an Isp of 320 s.
  private static PlannedManoeuvre Burn() =>
      HermesPlan.Parse(HermesPlanTest.Example()).Manoeuvres[1];

  private static List<string> Warnings(PlannedManoeuvre burn,
                                       double mass_factor,
                                       (double, double)? engines) =>
      BurnWarnings.For(
          burn, mass_factor * BurnWarnings.HermesInitialMassTonnes(burn),
          engines);

  [Fact]
  public void HermesMassSatisfiesTheRocketEquation() {
    PlannedManoeuvre dsm = Burn();
    double m0 = BurnWarnings.HermesInitialMassTonnes(dsm) * 1000;
    double exhaust_velocity = 320 * BurnMath.StandardGravity;
    double m1 = m0 - 4000 / exhaust_velocity * 60;
    Assert.Equal(dsm.DeltaV, exhaust_velocity * Math.Log(m0 / m1), 9);
  }

  [Theory]
  [InlineData(1.0, 4.0, 320.0)]
  [InlineData(1.019, 4.07, 326.0)]
  [InlineData(0.981, 3.93, 314.0)]
  public void NoneWithinTheTolerance(double mass_factor, double thrust,
                                     double isp) =>
      Assert.Empty(Warnings(Burn(), mass_factor, (thrust, isp)));

  [Theory]
  [InlineData(1.1, "2.225", "longer")]
  [InlineData(0.9, "1.821", "shorter")]
  public void AnotherMass(double mass_factor, string mass, string duration) =>
      Assert.Equal(
          $"Vessel mass {mass} t, Hermes assumed 2.023 t: DSM 1 will be " +
              $"{duration} than planned.",
          Assert.Single(Warnings(Burn(), mass_factor, null)));

  [Theory]
  [InlineData(4.1, 320.0, "4.100 kN, Isp 320 s")]
  [InlineData(4.0, 300.0, "4.000 kN, Isp 300 s")]
  [InlineData(100.0, 451.4, "100.0 kN, Isp 451 s")]
  public void OtherEngines(double thrust, double isp, string engines) =>
      Assert.Equal(
          $"Active engines {engines}; Hermes planned DSM 1 with 4.000 kN, " +
              "Isp 320 s.",
          Assert.Single(Warnings(Burn(), 1, (thrust, isp))));

  [Fact]
  public void MassFirstThenEngines() {
    List<string> warnings = Warnings(Burn(), 1.1, (100, 300));
    Assert.Equal(2, warnings.Count);
    Assert.StartsWith("Vessel mass", warnings[0]);
    Assert.StartsWith("Active engines", warnings[1]);
  }

  // It is usually ignited later.
  [Fact]
  public void NoneWithoutAnActiveEngine() =>
      Assert.Empty(Warnings(Burn(), 1, null));

  // The main engine often stays ignited during a correction on RCS.
  [Fact]
  public void EnginesAreNotComparedWithABurnOnRcs() {
    PlannedManoeuvre burn = Burn();
    burn.Finite.Engine = "rcs";
    Assert.Empty(Warnings(burn, 1, (100, 300)));
    Assert.StartsWith("Vessel mass",
                      Assert.Single(Warnings(burn, 1.1, (100, 300))));
  }

  [Fact]
  public void NoneForAnInstantImpulse() {
    PlannedManoeuvre tcm =
        HermesPlan.Parse(HermesPlanTest.Example()).Manoeuvres[0];
    Assert.Null(tcm.Finite);
    Assert.Empty(BurnWarnings.For(tcm, 1000, (100, 300)));
  }

  // Its duration tells no mass.
  [Fact]
  public void NoMassWarningWithoutADeltaV() {
    PlannedManoeuvre burn = Burn();
    burn.CurrentFrame.Tnb = new Vec3(0, 0, 0);
    Assert.True(double.IsNaN(BurnWarnings.HermesInitialMassTonnes(burn)));
    Assert.Empty(BurnWarnings.For(burn, 2, null));
  }
}

}  // namespace Talaria.Tests

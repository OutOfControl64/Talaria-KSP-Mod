using System;
using System.Collections.Generic;
using Xunit;

namespace Talaria.Tests {

public class BurnMathTest {
  [Fact]
  public void FollowsTheRocketEquation() {
    const double m0 = 10, dv = 1000, thrust = 50, isp = 300;
    BurnMath.Profile p = BurnMath.Burn(m0, dv, thrust, isp);
    double ve = isp * BurnMath.StandardGravity;
    Assert.Equal(m0 * Math.Exp(-dv / ve), p.FinalMassTonnes, 12);
    Assert.Equal((m0 - p.FinalMassTonnes) * ve / thrust, p.Duration, 9);
    // Δv reached after t_half is dv / 2.
    double m_half = m0 - thrust / ve * p.TimeOfHalfDeltaV;
    Assert.Equal(dv / 2, ve * Math.Log(m0 / m_half), 9);
    // Acceleration grows as mass drops, so half of Δv comes after half of
    // the duration.
    Assert.InRange(p.TimeOfHalfDeltaV, p.Duration / 2, p.Duration);
  }

  [Fact]
  public void ZeroDeltaVIsInstantaneous() {
    BurnMath.Profile p = BurnMath.Burn(5, 0, 10, 300);
    Assert.Equal(0, p.Duration);
    Assert.Equal(5, p.FinalMassTonnes);
  }

  [Fact]
  public void InstantImpulseIsPrincipias() {
    // BurnEditor.UseTheForceLuke: thrust = m0 · 1000, Isp = 1000.
    var (thrust, isp) = BurnMath.InstantImpulse(18.5);
    Assert.Equal(18500, thrust);
    Assert.Equal(1000, isp);
    // Whatever the Δv, the burn lasts less than g₀ / 1 s.
    foreach (double dv in new[] {0.01, 100, 3765, 20000}) {
      Assert.InRange(BurnMath.Burn(18.5, dv, thrust, isp).Duration, 0,
                     BurnMath.StandardGravity);
    }
  }
}

public class PlanConverterTest {
  private static readonly Dictionary<string, ulong> bodies =
      new Dictionary<string, ulong>(StringComparer.OrdinalIgnoreCase) {
          {"Sun", 0}, {"Mercury", 1}, {"Venus", 2}, {"Earth", 3},
      };

  private static ulong? BodyKeyOf(string name) =>
      bodies.TryGetValue(name, out ulong key) ? key : (ulong?)null;

  private static PlanConverter.Result ConvertAll(HermesPlan plan,
                                                 double now = 579000000) {
    var selected = plan.Select(null, now,
                               out double? horizon, out _);
    return PlanConverter.Convert(selected, horizon, now, 2.0, BodyKeyOf);
  }

  [Theory]
  [InlineData(null, Actuator.ActiveEngines)]
  [InlineData("main", Actuator.ActiveEngines)]
  [InlineData("stage", Actuator.ActiveEngines)]
  [InlineData("rcs", Actuator.ActiveRcs)]
  [InlineData("other", Actuator.ActiveEngines)]
  public void FiniteBurnActuatorFollowsTheEngine(string engine,
                                                 Actuator expected) {
    string json = HermesPlanTest.Example().Replace(
        "\"isp_s\": 320.0}",
        "\"isp_s\": 320.0" +
        (engine == null ? "" : $", \"engine\": \"{engine}\"") + "}");
    HermesPlan plan = HermesPlan.Parse(json);
    Assert.Equal(engine, plan.Manoeuvres[1].Finite.Engine);
    Assert.Equal(expected, ConvertAll(plan).Burns[1].Actuator);
  }

  [Fact]
  public void ConvertsTheExample() {
    HermesPlan plan = HermesPlan.Parse(HermesPlanTest.Example());
    PlanConverter.Result result = ConvertAll(plan);
    Assert.Equal(3, result.Burns.Count);
    Assert.Equal(new[] {"TCM 1", "DSM 1", "TCM 2"}, result.Names);

    // Impulse: Principia's instant impulse, half of the Δv at the impulse
    // time.
    BurnSpec tcm = result.Burns[0];
    Assert.Equal(FrameType.BodyCentredNonRotating, tcm.Frame);
    Assert.Equal(0UL, tcm.CentreBody);
    Assert.Equal(Actuator.InstantImpulse, tcm.Actuator);
    Assert.StartsWith("{\"actuator\":3,\"thrust_kN\":2000,", tcm.ToJson());
    Assert.StartsWith("{\"thrust_kN\":",
                      new BurnSpec {Actuator = null}.ToJson());
    // Unused bodies as -1, a city (since Lie) as an exact integer.
    Assert.Contains("\"centre_body\":0,\"primary_body\":-1,", tcm.ToJson());
    Assert.Contains(
        "\"centre_body\":18364758544493064720,",
        new BurnSpec {CentreBody = 0xFEDCBA9876543210}.ToJson());
    Assert.Equal(2000, tcm.ThrustKilonewtons);
    Assert.Equal(1000, tcm.SpecificImpulseSecondsG0);
    Assert.Equal(CoordinateSystem.CartesianTnb, tcm.CoordinateSystem);
    Assert.Equal(new Vec3(3.2, -0.4, 1.1), tcm.Tnb);
    double dv = plan.Manoeuvres[0].DeltaV;
    Assert.Equal(
        580000000 - BurnMath.Burn(2.0, dv, 2000, 1000).TimeOfHalfDeltaV,
        tcm.InitialTime, 6);

    // Finite burn: Hermes' engine and start time, N -> kN.
    BurnSpec dsm = result.Burns[1];
    Assert.Equal(FrameType.BodyCentredBodyDirection, dsm.Frame);
    Assert.Equal(2UL, dsm.PrimaryBody);
    Assert.Equal(0UL, dsm.SecondaryBody);
    Assert.Equal(BodyKey.None, dsm.CentreBody);
    Assert.Equal(Actuator.ActiveEngines, dsm.Actuator);
    Assert.Equal(4, dsm.ThrustKilonewtons);
    Assert.Equal(320, dsm.SpecificImpulseSecondsG0);
    Assert.Equal(584999970, dsm.InitialTime);

    // The second impulse's instant impulse scales with the mass left.
    BurnSpec tcm2 = result.Burns[2];
    Assert.True(tcm2.IsInertiallyFixed);
    Assert.Equal(1UL, tcm2.CentreBody);
    Assert.Equal(1000, tcm2.SpecificImpulseSecondsG0);
    Assert.InRange(tcm2.ThrustKilonewtons, 1000, 2000);

    // The mass decreases through the burns.
    double m = 2.0;
    for (int i = 0; i < 3; ++i) {
      BurnSpec b = result.Burns[i];
      m = BurnMath.Burn(m, plan.Manoeuvres[i].DeltaV, b.ThrustKilonewtons,
                        b.SpecificImpulseSecondsG0).FinalMassTonnes;
    }
    Assert.Equal(m, result.FinalMassTonnes, 12);

    // The plan runs one day past the last target's periapsis.
    Assert.Equal(592000000 + PlanConverter.Day, result.FinalTime);
  }

  [Fact]
  public void FinalTimeCoversTheLastBurnWithoutTargets() {
    HermesPlan plan = HermesPlan.Parse(HermesPlanTest.Example());
    plan.Targets.Clear();
    PlanConverter.Result result = ConvertAll(plan);
    Assert.InRange(result.FinalTime, 590000000 + PlanConverter.Day,
                   590000000 + PlanConverter.Day + 60);
  }

  [Fact]
  public void FinalTimeIsADayPastTheNextManoeuvreNotChosen() {
    HermesPlan plan = HermesPlan.Parse(HermesPlanTest.Example());
    const double now = 579000000;
    var selected = plan.Select(new[] {0}, now, out double? horizon, out _);
    Assert.Equal(585000000 + PlanConverter.Day,
                 PlanConverter.Convert(selected, horizon, now, 2.0, BodyKeyOf)
                     .FinalTime);
  }

  [Fact]
  public void FinalTimeIsNeverBeforeADayPastTheLastBurn() {
    HermesPlan plan = HermesPlan.Parse(HermesPlanTest.Example());
    PlannedManoeuvre dsm = plan.Manoeuvres[1];
    // Much heavier than Hermes assumed: the burn outlasts the horizon.
    const double mass = 200;
    double duration = BurnMath.Burn(mass, dsm.DeltaV, 4, 320).Duration;
    double horizon = dsm.End + 1000;
    Assert.InRange(horizon, dsm.Finite.StartTime,
                   dsm.Finite.StartTime + duration);
    PlanConverter.Result result = PlanConverter.Convert(
        new[] {dsm}, horizon, 579000000, mass, BodyKeyOf);
    Assert.Equal(dsm.Finite.StartTime + duration + PlanConverter.Day,
                 result.FinalTime, 6);
  }

  [Fact]
  public void RefusesUnknownBodies() {
    HermesPlan plan = HermesPlan.Parse(HermesPlanTest.Example());
    plan.Manoeuvres[2].CurrentFrame.Centre = "Vulcan";
    var e = Assert.Throws<InvalidOperationException>(() => ConvertAll(plan));
    Assert.Contains("TCM 2: no body named 'Vulcan'", e.Message);
  }

  [Fact]
  public void RefusesBurnsStartingInThePast() {
    HermesPlan plan = HermesPlan.Parse(HermesPlanTest.Example());
    // After the impulse's start (~1.7 ms before 580000000) but before its
    // time.
    double now = 580000000 - 0.001;
    var e = Assert.Throws<InvalidOperationException>(
        () => PlanConverter.Convert(plan.Manoeuvres, null, now, 2.0,
                                    BodyKeyOf));
    Assert.Contains("TCM 1 would start in the past", e.Message);
  }

  [Fact]
  public void AnImpulseIsPastOnceItsBurnHasStarted() {
    HermesPlan plan = HermesPlan.Parse(HermesPlanTest.Example());
    PlannedManoeuvre tcm = plan.Manoeuvres[0];
    Assert.Equal(PlanConverter.InitialTime(tcm), tcm.EarliestStart);
    Assert.InRange(tcm.EarliestStart, tcm.Time - 0.01, tcm.Time - 0.001);
    // Between the start of its burn and its time it is skipped, not refused.
    double now = 580000000 - 0.001;
    var selected = plan.Select(null, now, out _, out int skipped);
    Assert.Equal(1, skipped);
    Assert.DoesNotContain(tcm, selected);
    Assert.Equal(new[] {"DSM 1", "TCM 2"}, ConvertAll(plan, now).Names);
  }

  [Fact]
  public void RefusesAFrameBetweenABodyAndItself() {
    // Two names of one body pass the parser.
    HermesPlan plan = HermesPlan.Parse(HermesPlanTest.Example().Replace(
        "\"primary\": \"Venus\"", "\"primary\": \"Sol\""));
    var e = Assert.Throws<InvalidOperationException>(
        () => PlanConverter.Convert(
            plan.Manoeuvres, null, 579000000, 2.0,
            name => name == "Sol" ? 0 : BodyKeyOf(name)));
    Assert.Contains("DSM 1: the frame's primary and secondary are the same",
                    e.Message);
  }

  [Fact]
  public void RefusesOverlappingBurns() {
    HermesPlan plan = HermesPlan.Parse(HermesPlanTest.Example());
    // TCM 1 lasts ~3.4 ms centred on its time: it ends after the DSM starts.
    plan.Manoeuvres[0].Time = 584999970;
    var e = Assert.Throws<InvalidOperationException>(() => ConvertAll(plan));
    Assert.Contains("DSM 1 would start before the previous burn ends",
                    e.Message);
  }

  [Fact]
  public void RefusesAnEmptySelection() {
    Assert.Throws<InvalidOperationException>(
        () => PlanConverter.Convert(new List<PlannedManoeuvre>(), null, 0, 1,
                                    BodyKeyOf));
  }
}

}  // namespace Talaria.Tests

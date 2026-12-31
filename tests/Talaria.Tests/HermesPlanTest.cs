using System;
using System.IO;
using System.Linq;
using Xunit;

namespace Talaria.Tests {

public class HermesPlanTest {
  public static string Example() =>
      File.ReadAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,
                                    "data", "plan_example.json"));

  [Fact]
  public void ParsesExample() {
    HermesPlan plan = HermesPlan.Parse(Example());
    Assert.Equal("Mercury 1969", plan.Mission);
    Assert.Equal("0.8.0", plan.HermesVersion);
    Assert.Equal(3, plan.Manoeuvres.Count);
    Assert.Equal(2, plan.Targets.Count);

    PlannedManoeuvre tcm = plan.Manoeuvres[0];
    Assert.Equal("TCM 1", tcm.Name);
    Assert.Equal(PlannedFrameType.BodyCentredNonRotating, tcm.Frame);
    Assert.Equal("Sun", tcm.Centre);
    Assert.Equal(new Vec3(3.2, -0.4, 1.1), tcm.Tnb);
    Assert.Null(tcm.Finite);

    PlannedManoeuvre dsm = plan.Manoeuvres[1];
    Assert.Equal(PlannedFrameType.BodyCentredBodyDirection, dsm.Frame);
    Assert.Equal("Venus", dsm.Primary);
    Assert.Equal("Sun", dsm.Secondary);
    Assert.Equal(584999970.0, dsm.Finite.StartTime);
    Assert.Equal(4000.0, dsm.Finite.ThrustNewtons);

    Assert.True(plan.Manoeuvres[2].InertiallyFixed);
    Assert.Equal(12.5, plan.Targets[0].InclinationDegrees);
    Assert.Null(plan.Targets[1].InclinationDegrees);
  }

  [Theory]
  [InlineData("\"format\": \"talaria.plan\"", "\"format\": \"other\"",
              "format")]
  [InlineData("\"version\": 1", "\"version\": 2", "version 2")]
  [InlineData("\"centre\": \"Sun\"", "\"centre\": \"\"",
              "plan.maneuvers[0].frame.centre")]
  [InlineData("\"time\": 590000000.0", "\"time\": 584000000.0",
              "maneuvers[2] is not after")]
  [InlineData("[3.2, -0.4, 1.1]", "[3.2, -0.4]", "tnb_m_s")]
  [InlineData("\"body_centred_non_rotating\", \"centre\": \"Sun\"",
              "\"barycentric_rotating\", \"centre\": \"Sun\"",
              "unknown frame type")]
  [InlineData("\"secondary\": \"Sun\"", "\"secondary\": \"Venus\"",
              "must differ")]
  [InlineData("\"secondary\": \"Sun\"", "\"secondary\": \"venus\"",
              "must differ")]
  [InlineData("\"time\": 590000000.0", "\"time\": 1e300",
              "maneuvers[2].time: is not a game time")]
  [InlineData("\"periapsis_time\": 592000000.0", "\"periapsis_time\": -2e11",
              "targets[1].periapsis_time: is not a game time")]
  [InlineData("\"duration_s\": 60.0", "\"duration_s\": 1e12",
              "duration_s: is too long")]
  [InlineData("\"thrust_n\": 4000.0", "\"thrust_n\": 0",
              "thrust_n: must be positive")]
  [InlineData("\"start_time\": 584999970.0", "\"start_time\": 585000030.0",
              "after the burn time")]
  [InlineData("\"inertially_fixed\": true", "\"inertially_fixed\": 1",
              "not a boolean")]
  public void RejectsInvalidPlans(string original, string replacement,
                                  string expected_message) {
    string json = Example();
    Assert.Contains(original, json);
    var e = Assert.Throws<FormatException>(
        () => HermesPlan.Parse(json.Replace(original, replacement)));
    Assert.Contains(expected_message, e.Message);
  }

  [Fact]
  public void HorizonIsAManoeuvreNotChosenBeforeTheTarget() {
    HermesPlan plan = HermesPlan.Parse(Example());
    var selected = plan.Select(new[] {0}, 579000000,
                               out double? horizon, out int skipped);
    Assert.Equal(new[] {"TCM 1"}, selected.Select(m => m.Name));
    // DSM 1, then Venus.
    Assert.Equal(585000000.0, horizon);
    Assert.Equal(0, skipped);
  }

  [Fact]
  public void SelectsChosenManoeuvresInPlanOrder() {
    HermesPlan plan = HermesPlan.Parse(Example());
    var selected = plan.Select(new[] {2, 0, 2}, 579000000,
                               out double? horizon, out int skipped);
    Assert.Equal(new[] {"TCM 1", "TCM 2"}, selected.Select(m => m.Name));
    Assert.Equal(592000000.0, horizon);
    Assert.Equal(0, skipped);
  }

  [Fact]
  public void HorizonIsATargetBeforeTheNextManoeuvre() {
    HermesPlan plan = HermesPlan.Parse(Example());
    plan.Select(new[] {0, 1}, 579000000, out double? horizon, out _);
    // Venus, then TCM 2.
    Assert.Equal(587000000.0, horizon);
  }

  [Fact]
  public void HorizonIsTheFirstTargetWithoutManoeuvresBetween() {
    HermesPlan plan = HermesPlan.Parse(Example());
    plan.Manoeuvres.RemoveAt(2);
    // Whatever their order in the file.
    plan.Targets.Reverse();
    plan.Select(new[] {1}, 579000000, out double? horizon, out _);
    // Venus, not Mercury after it.
    Assert.Equal(587000000.0, horizon);
  }

  [Fact]
  public void HorizonIsAfterTheEndOfTheLastBurn() {
    HermesPlan plan = HermesPlan.Parse(Example());
    // During DSM 1, which ends at 585000030.
    plan.Targets[0].PeriapsisTime = 585000020;
    plan.Select(new[] {1}, 579000000, out double? horizon, out _);
    Assert.Equal(590000000.0, horizon);
  }

  [Fact]
  public void SelectsAllAndSkipsPastManoeuvres() {
    HermesPlan plan = HermesPlan.Parse(Example());
    // The DSM starts 30 s before its middle: at that instant it is past.
    var selected = plan.Select(null, 584999980,
                               out double? horizon, out int skipped);
    Assert.Equal(new[] {"TCM 2"}, selected.Select(m => m.Name));
    Assert.Equal(592000000.0, horizon);
    Assert.Equal(2, skipped);
  }

  [Fact]
  public void SkipsChosenPastManoeuvres() {
    HermesPlan plan = HermesPlan.Parse(Example());
    var selected = plan.Select(new[] {0, 1}, 584999980,
                               out double? horizon, out int skipped);
    Assert.Empty(selected);
    Assert.Null(horizon);
    Assert.Equal(2, skipped);
  }

  [Fact]
  public void NoHorizonWithoutTargetsAndLaterManoeuvres() {
    HermesPlan plan = HermesPlan.Parse(Example());
    plan.Targets.Clear();
    var selected = plan.Select(null, 0, out double? horizon, out _);
    Assert.Equal(3, selected.Count);
    Assert.Null(horizon);
    // But with a manoeuvre after the last one chosen.
    plan.Select(new[] {0, 1}, 0, out horizon, out _);
    Assert.Equal(590000000.0, horizon);
  }

  [Fact]
  public void LabelsAManoeuvreWithoutNameAndKind() {
    HermesPlan plan = HermesPlan.Parse(
        Example()
            .Replace("\"name\": \"DSM 1\",", "")
            .Replace("\"kind\": \"dsm\",", "")
            .Replace("\"name\": \"TCM 2\",", ""));
    Assert.Equal("TCM 1", plan.Manoeuvres[0].Label);
    Assert.Equal("Manoeuvre 2", plan.Manoeuvres[1].Label);
    // Only the kind: it stays the label.
    Assert.Equal("tcm", plan.Manoeuvres[2].Label);
  }

  [Fact]
  public void RejectsIndicesOutOfRange() {
    HermesPlan plan = HermesPlan.Parse(Example());
    Assert.Throws<ArgumentOutOfRangeException>(
        () => plan.Select(new[] {3}, 0, out _, out _));
  }

  // The example as a correction of the next manoeuvre only: "TCM 1"
  // recomputed, the DSM and "TCM 2" taken over from nbody.json.
  private static string NextWithPlanRest() =>
      Example()
          .Replace("\"format\": \"talaria.plan\",",
                   "\"format\": \"talaria.plan\", \"request_id\": \"r1\", " +
                   "\"plan_base\": \"nbody.json\",")
          .Replace("\"name\": \"TCM 1\",",
                   "\"name\": \"TCM 1\", \"origin\": \"recomputed\",")
          .Replace("\"name\": \"DSM 1\",",
                   "\"name\": \"DSM 1\", \"origin\": \"plan\",")
          .Replace("\"name\": \"TCM 2\",",
                   "\"name\": \"TCM 2\", \"origin\": \"plan\",");

  [Fact]
  public void ManoeuvresWithoutOriginAreRecomputed() {
    HermesPlan plan = HermesPlan.Parse(Example());
    Assert.All(plan.Manoeuvres,
               m => Assert.Equal(ManoeuvreOrigin.Recomputed, m.Origin));
    Assert.Null(plan.PlanBase);
    Assert.False(plan.RestNeedsRecompute);
  }

  [Fact]
  public void ParsesTheRestOfThePlan() {
    HermesPlan plan = HermesPlan.Parse(NextWithPlanRest());
    Assert.Equal("nbody.json", plan.PlanBase);
    Assert.Equal(new[] {ManoeuvreOrigin.Recomputed, ManoeuvreOrigin.Plan,
                        ManoeuvreOrigin.Plan},
                 plan.Manoeuvres.Select(m => m.Origin));
    Assert.True(plan.RestNeedsRecompute);
  }

  [Fact]
  public void ARequestIdAloneMakesACorrection() {
    HermesPlan plan = HermesPlan.Parse(
        NextWithPlanRest().Replace("\"plan_base\": \"nbody.json\",", ""));
    Assert.Null(plan.PlanBase);
    Assert.NotNull(plan.RequestId);
    Assert.True(plan.RestNeedsRecompute);
  }

  [Fact]
  public void APlanFromTheNBodyComputationNeedsNoRecompute() {
    // Hermes marks every manoeuvre of a plain n-body plan "plan".
    HermesPlan plan = HermesPlan.Parse(
        Example().Replace("\"kind\":", "\"origin\": \"plan\", \"kind\":"));
    Assert.All(plan.Manoeuvres,
               m => Assert.Equal(ManoeuvreOrigin.Plan, m.Origin));
    Assert.False(plan.RestNeedsRecompute);
  }

  [Fact]
  public void RejectsAnUnknownOrigin() {
    var e = Assert.Throws<FormatException>(
        () => HermesPlan.Parse(
            NextWithPlanRest().Replace("\"origin\": \"plan\"",
                                       "\"origin\": \"guess\"")));
    Assert.Contains("plan.maneuvers[1].origin: unknown origin 'guess'",
                    e.Message);
  }

  [Fact]
  public void SelectsUpcomingManoeuvresOfAMixedPlan() {
    HermesPlan plan = HermesPlan.Parse(NextWithPlanRest());
    var selected = plan.Select(null, 579000000,
                               out double? horizon, out int skipped);
    Assert.Equal(new[] {"TCM 1", "DSM 1", "TCM 2"},
                 selected.Select(m => m.Name));
    Assert.Equal(2, selected.Count(m => m.Origin == ManoeuvreOrigin.Plan));
    Assert.Equal(592000000.0, horizon);
    Assert.Equal(0, skipped);
  }

  [Theory]
  [InlineData("\"exact\": true", true)]
  [InlineData("\"exact\": false", false)]
  [InlineData("\"phase\": \"cruise\"", null)]
  public void ReadsWhetherTheTcmWasKeptAtItsTime(string summary,
                                                 bool? exact) {
    HermesPlan plan = HermesPlan.Parse(Example().Replace(
        "\"format\": \"talaria.plan\",",
        "\"format\": \"talaria.plan\", \"summary\": {" + summary + "}, "));
    Assert.Equal(exact, plan.Summary.Exact);
  }

  [Fact]
  public void ReadsAlternativeFrames() {
    HermesPlan plan = HermesPlan.Parse(Example().Replace(
        "\"tnb_m_s\": [3.2, -0.4, 1.1],",
        "\"tnb_m_s\": [3.2, -0.4, 1.1], \"alternative_frames\": [" +
        "{\"frame\": {\"type\": \"body_centred_body_direction\", " +
        "\"primary\": \"Earth\", \"secondary\": \"Sun\"}, " +
        "\"tnb_m_s\": [1, 2, 3]}, " +
        "{\"frame\": {\"type\": \"body_centred_non_rotating\", " +
        "\"centre\": \"Earth\"}, \"tnb_m_s\": [4, 5, 6]}],"));
    PlannedManoeuvre tcm = plan.Manoeuvres[0];
    Assert.Equal(new[] {"Sun-centred non-rotating",
                        "Earth–Sun body direction",
                        "Earth-centred non-rotating"},
                 tcm.Frames.Select(f => f.Name));
    Assert.Equal(0, tcm.FrameIndex);
    Assert.Equal("Sun", tcm.Centre);

    tcm.UseFrame(1);
    Assert.Equal(PlannedFrameType.BodyCentredBodyDirection, tcm.Frame);
    Assert.Equal("Earth", tcm.Primary);
    Assert.Equal("Sun", tcm.Secondary);
    Assert.Equal(new Vec3(1, 2, 3), tcm.Tnb);
    Assert.Same(tcm.Frames[1], tcm.CurrentFrame);

    tcm.UseFrame(2);
    Assert.Equal(PlannedFrameType.BodyCentredNonRotating, tcm.Frame);
    Assert.Equal("Earth", tcm.Centre);
    Assert.Equal(new Vec3(4, 5, 6), tcm.Tnb);
    Assert.Throws<ArgumentOutOfRangeException>(() => tcm.UseFrame(3));

    // A plan without alternatives has one frame per manoeuvre.
    Assert.All(HermesPlan.Parse(Example()).Manoeuvres,
               m => Assert.Single(m.Frames));
  }

  [Fact]
  public void RejectsABadAlternativeFrame() {
    var e = Assert.Throws<FormatException>(() => HermesPlan.Parse(
        Example().Replace(
            "\"tnb_m_s\": [3.2, -0.4, 1.1],",
            "\"tnb_m_s\": [3.2, -0.4, 1.1], \"alternative_frames\": [" +
            "{\"frame\": {\"type\": \"body_centred_non_rotating\", " +
            "\"centre\": \"Earth\"}, \"tnb_m_s\": [4, 5]}],")));
    Assert.Contains("plan.maneuvers[0].alternative_frames[0].tnb_m_s",
                    e.Message);
  }

  [Fact]
  public void FindsManoeuvresAtTargets() {
    HermesPlan plan = HermesPlan.Parse(Example());
    // Venus at 587000000, Mercury at 592000000: no burn within an hour.
    Assert.False(plan.HasManoeuvreAt(plan.Targets[0]));
    Assert.False(plan.HasManoeuvreAt(plan.Targets[1]));

    // The finite DSM 1 burns from 584999970 for 60 s.
    var target = new PlannedTarget {Body = "Venus"};
    target.PeriapsisTime = 584999970 - 3600;
    Assert.True(plan.HasManoeuvreAt(target));
    target.PeriapsisTime = 584999970 - 3601;
    Assert.False(plan.HasManoeuvreAt(target));
    target.PeriapsisTime = 585000030 + 3600;
    Assert.True(plan.HasManoeuvreAt(target));
    target.PeriapsisTime = 585000030 + 3601;
    Assert.False(plan.HasManoeuvreAt(target));
    // The impulse TCM 2 at 590000000.
    target.PeriapsisTime = 590000000 + 1800;
    Assert.True(plan.HasManoeuvreAt(target));
  }

  [Fact]
  public void NothingLeftWhenEverythingIsPast() {
    HermesPlan plan = HermesPlan.Parse(Example());
    var selected = plan.Select(null, 6e8,
                               out double? horizon, out int skipped);
    Assert.Empty(selected);
    Assert.Null(horizon);
    Assert.Equal(3, skipped);
  }
}

}  // namespace Talaria.Tests

using System.Linq;
using Xunit;

namespace Talaria.Tests {

public class SelfTestTest {
  private const string Levy =
      "2026091103-Lévy-0-gc6db14e961191ce8fd931d3302bfa7f7e80d0ecd";

  private static SelfTestReport Passing() => new SelfTestReport {
      Version = Levy,
      BuildDate = "2026-09-11",
      Platform = "Windows x64",
      VersionTested = true,
      PlannerProblem = null,
  };

  [Fact]
  public void AllChecksPassing() {
    SelfTestReport report = Passing();
    Assert.True(report.CanRead);
    Assert.True(report.CanWrite);
    Assert.Null(report.ReadOnlyReason);
    var lines = report.Lines();
    Assert.Contains(lines, l => l.Contains("commit c6db14e961191ce8"));
    Assert.Equal("Result: read and write.", lines.Last());
  }

  [Fact]
  public void TestedVersionIgnoresTheSafeModeChoice() {
    SelfTestReport report = Passing();
    foreach (string off_for in new[] {null, Levy, "other"}) {
      report.SafeModeOffFor = off_for;
      Assert.False(report.SafeMode);
      Assert.False(report.SafeModeTurnedOff);
      Assert.True(report.CanWrite);
      Assert.Null(report.ReadOnlyReason);
      Assert.Contains("Version: tested.", report.Lines());
      Assert.Equal("Result: read and write.", report.Lines().Last());
    }
  }

  [Fact]
  public void UntestedVersionStartsInSafeMode() {
    SelfTestReport report = Passing();
    report.VersionTested = false;
    Assert.True(report.CanRead);
    Assert.True(report.SafeMode);
    Assert.False(report.SafeModeTurnedOff);
    Assert.False(report.CanWrite);
    Assert.Equal("untested version", report.ReadOnlyReason);
    Assert.Contains("Version: not on the tested list, safe mode " +
                    "(automatic reads and writes off).", report.Lines());
    Assert.Equal("Result: safe mode, read-only (untested version).",
                 report.Lines().Last());
  }

  [Fact]
  public void SafeModeOffEnablesReadsAndWrites() {
    SelfTestReport report = Passing();
    report.VersionTested = false;
    report.SafeModeOffFor = Levy;
    Assert.False(report.SafeMode);
    Assert.True(report.SafeModeTurnedOff);
    Assert.True(report.CanWrite);
    Assert.Null(report.ReadOnlyReason);
    Assert.Contains("Version: not on the tested list, safe mode turned off " +
                    "by the user (reads and writes).", report.Lines());
    Assert.Equal("Result: read and write.", report.Lines().Last());
  }

  [Fact]
  public void SafeModeOffForAnotherVersionDoesNotApply() {
    SelfTestReport report = Passing();
    report.VersionTested = false;
    foreach (string off_for in new[] {
                 "2026081218-Levi-Civita-0-gc6615048e",
                 // A prefix of the installed version is another version.
                 "2026091103-Lévy-0-gc6db14e9"}) {
      report.SafeModeOffFor = off_for;
      Assert.True(report.SafeMode);
      Assert.False(report.SafeModeTurnedOff);
      Assert.False(report.CanWrite);
      Assert.Equal("untested version", report.ReadOnlyReason);
      Assert.Equal("Result: safe mode, read-only (untested version).",
                   report.Lines().Last());
    }
  }

  [Fact]
  public void SafeModeOffStillBlockedByWriteProblems() {
    SelfTestReport report = Passing();
    report.VersionTested = false;
    report.SafeModeOffFor = Levy;
    report.WriteProblems.Add("Burn fields (new foo)");
    Assert.False(report.SafeMode);
    Assert.True(report.SafeModeTurnedOff);
    Assert.False(report.CanWrite);
    Assert.Equal("changed: Burn fields (new foo)", report.ReadOnlyReason);
    Assert.Equal("Result: read-only (changed: Burn fields (new foo)).",
                 report.Lines().Last());
  }

  [Fact]
  public void NoSafeModeWhenDisabled() {
    SelfTestReport report = Passing();
    report.VersionTested = false;
    report.ReadProblems.Add("Interface.CurrentTime(IntPtr) -> Double");
    Assert.False(report.SafeMode);
    Assert.False(report.CanWrite);
    report.SafeModeOffFor = Levy;
    Assert.False(report.SafeMode);
    Assert.False(report.CanWrite);
    Assert.Equal("Principia cannot be read", report.ReadOnlyReason);
    Assert.Equal("Result: disabled.", report.Lines().Last());
  }

  [Theory]
  [InlineData(Levy, null, false)]
  [InlineData(Levy, Levy, true)]
  [InlineData(Levy, "2026091103-Lévy-0-gc6db14e9", false)]
  [InlineData(Levy, "other", false)]
  [InlineData(null, null, false)]
  public void SafeModeOffMatches(string version, string off_for,
                                 bool matches) {
    Assert.Equal(matches, SafeModeOff.Matches(version, off_for));
  }

  [Fact]
  public void WriteProblemsMakeItReadOnly() {
    SelfTestReport report = Passing();
    report.VersionTested = false;
    report.WriteProblems.Add("Burn fields (new foo)");
    Assert.True(report.CanRead);
    Assert.False(report.CanWrite);
    Assert.Equal("untested version; changed: Burn fields (new foo)",
                 report.ReadOnlyReason);
    Assert.Contains(report.Lines(),
                    l => l.StartsWith("Result: safe mode, read-only"));
  }

  [Fact]
  public void TestedVersionWithWriteProblemsIsReadOnly() {
    SelfTestReport report = Passing();
    report.WriteProblems.Add("Burn fields (new foo)");
    Assert.False(report.SafeMode);
    Assert.False(report.CanWrite);
    Assert.Equal("changed: Burn fields (new foo)", report.ReadOnlyReason);
    Assert.Equal("Result: read-only (changed: Burn fields (new foo)).",
                 report.Lines().Last());
  }

  [Fact]
  public void ReadProblemsDisable() {
    SelfTestReport report = Passing();
    report.ReadProblems.Add("Interface.CurrentTime(IntPtr) -> Double");
    Assert.False(report.CanRead);
    Assert.False(report.CanWrite);
    Assert.Equal("Result: disabled.", report.Lines().Last());
  }

  [Fact]
  public void PlannerProblemsDoNotBlockWrites() {
    SelfTestReport report = Passing();
    report.PlannerProblem = "FlightPlanner.ClearBurnEditors()";
    Assert.True(report.CanWrite);
    Assert.Contains(
        "Flight planner refresh: FlightPlanner.ClearBurnEditors().",
        report.Lines());
  }

  [Fact]
  public void MaxFlightPlans() {
    SelfTestReport report = Passing();
    Assert.Equal(SelfTestReport.DefaultMaxFlightPlans, report.MaxFlightPlans);
    Assert.Contains(report.Lines(), l => l.StartsWith(
        "Max flight plans: 10 (default; FlightPlanner.max_flight_plans"));
    report.PrincipiaMaxFlightPlans = 12;
    Assert.Equal(12, report.MaxFlightPlans);
    Assert.Contains("Max flight plans: 12 (Principia).", report.Lines());
  }

  [Fact]
  public void SameShape() {
    // Intensity as generated: the enum is stored in `coordinate_system_`.
    Assert.Null(ShapeCheck.Difference(
        "Intensity",
        new[] {"coordinate_system", "xyz", "spherical_coordinates"},
        new[] {"coordinate_system_", "xyz", "spherical_coordinates"}));
  }

  [Fact]
  public void BurnShapeWithAndWithoutActuator() {
    // Burn as generated in Lévy and in Lichnerowicz (plain fields: Burn is a
    // class with a marshaler).
    string[] levy = {
        "thrust_in_kilonewtons", "specific_impulse_in_seconds_g0", "frame",
        "initial_time", "intensity", "is_inertially_fixed",
    };
    string[] lichnerowicz = new[] {"actuator"}.Concat(levy).ToArray();
    Assert.Null(ShapeCheck.Difference(
        "Burn", ShapeCheck.BurnFields(with_actuator: false), levy));
    Assert.Null(ShapeCheck.Difference(
        "Burn", ShapeCheck.BurnFields(with_actuator: true), lichnerowicz));
    // An actuator the bridge did not bind would be sent as 0.
    Assert.Equal(
        "Burn fields (new actuator)",
        ShapeCheck.Difference(
            "Burn", ShapeCheck.BurnFields(with_actuator: false),
            lichnerowicz));
  }

  [Fact]
  public void ChangedShape() {
    Assert.Equal(
        "Burn fields (new delta_v, mass; no is_inertially_fixed)",
        ShapeCheck.Difference(
            "Burn",
            new[] {"thrust_in_kilonewtons", "is_inertially_fixed"},
            new[] {"thrust_in_kilonewtons", "mass", "delta_v"}));
  }

  [Theory]
  [InlineData(Levy, "c6db14e961191ce8fd931d3302bfa7f7e80d0ecd")]
  [InlineData("2026101203-Lorentz-3-gabc1234", "abc1234")]
  [InlineData("Lévy", null)]
  [InlineData("2026091103-Lévy-0-gnothex", null)]
  [InlineData(null, null)]
  public void CommitOfVersion(string version, string commit) {
    Assert.Equal(commit, PrincipiaVersion.Commit(version));
  }
}

}  // namespace Talaria.Tests

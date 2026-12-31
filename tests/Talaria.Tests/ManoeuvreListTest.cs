using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace Talaria.Tests {

public class ManoeuvreListTest {
  const double VenusRadius = 6.052e5;

  static double? Radii(string body) =>
      body == "Venus" ? VenusRadius : (double?)null;

  static double? NoBodies(string body) => null;

  static HermesPlan Plan(params (string, string)[] replacements) {
    string json = HermesPlanTest.Example();
    foreach ((string original, string replacement) in replacements) {
      Assert.Contains(original, json);
      json = json.Replace(original, replacement);
    }
    return HermesPlan.Parse(json);
  }

  // The rows' "in …" at `game_now`.
  static string[] Times(List<ManoeuvreRow> rows, double game_now) {
    ManoeuvreList.RefreshTimes(rows, game_now);
    return rows.Select(row => row.ShortTime).ToArray();
  }

  const string VenusTime = "\"periapsis_time\": 587000000.0";
  const string MercuryTime = "\"periapsis_time\": 592000000.0";

  [Fact]
  public void RowsAreInTimeOrder() {
    HermesPlan plan = Plan((VenusTime, "\"periapsis_time\": 584000000.0"));
    List<ManoeuvreRow> rows = ManoeuvreList.Rows(plan, true, Radii);
    Assert.Equal(new[] {580000000.0, 584000000.0, 585000000.0, 590000000.0,
                        592000000.0},
                 rows.Select(row => row.Time));
    Assert.Equal(new[] {0, -1, 1, 2, -1}, rows.Select(row => row.Index));
  }

  [Fact]
  public void ManoeuvreComesBeforeTargetAtTheSameTime() {
    HermesPlan plan = Plan((MercuryTime, "\"periapsis_time\": 590000000.0"));
    List<ManoeuvreRow> rows = ManoeuvreList.Rows(plan, false, Radii);
    Assert.Equal(new[] {0, 1, 2, -1}, rows.Select(row => row.Index));
    Assert.Equal(rows[2].Time, rows[3].Time);
  }

  [Fact]
  public void TargetsWithoutBurnNearAreHiddenUnlessFlybysAreShown() {
    HermesPlan plan = Plan();
    Assert.Equal(new[] {0, 1, 2},
                 ManoeuvreList.Rows(plan, false, Radii).Select(r => r.Index));
    Assert.Equal(5, ManoeuvreList.Rows(plan, true, Radii).Count);
  }

  [Fact]
  public void TargetWithBurnNearIsShown() {
    // Within ManoeuvreAtTargetSeconds of the end of the finite burn.
    double time = 585000030.0 + HermesPlan.ManoeuvreAtTargetSeconds - 1;
    HermesPlan plan = Plan(
        (VenusTime, FormattableString.Invariant(
             $"\"periapsis_time\": {time:F1}")));
    List<ManoeuvreRow> rows = ManoeuvreList.Rows(plan, false, Radii);
    Assert.Equal(new[] {0, 1, -1, 2}, rows.Select(row => row.Index));
    // One second further it is not.
    time += 2;
    plan = Plan((VenusTime, FormattableString.Invariant(
                     $"\"periapsis_time\": {time:F1}")));
    Assert.Equal(new[] {0, 1, 2},
                 ManoeuvreList.Rows(plan, false, Radii).Select(r => r.Index));
  }

  [Fact]
  public void TargetTextShowsTheAltitudeOfAKnownBody() {
    HermesPlan plan = Plan();
    ManoeuvreRow row = ManoeuvreList.Rows(plan, true, Radii)
        .Single(r => r.Time == 587000000.0);
    Assert.Equal(-1, row.Index);
    Assert.Equal(row.Time, row.PastFrom);
    Assert.True(row.IsTarget);
    Assert.Equal("Venus", row.Name);
    Assert.Equal("6 194.80 km", row.ShortPeriapsis);
    Assert.Equal(new[] {"past"},
                 Times(new List<ManoeuvreRow> {row}, row.Time));
  }

  [Fact]
  public void TargetTextShowsTheRadiusOfAnUnknownBody() {
    HermesPlan plan = Plan();
    ManoeuvreRow row = ManoeuvreList.Rows(plan, true, NoBodies)
        .Single(r => r.Time == 587000000.0);
    Assert.Equal("r 6 800.00 km", row.ShortPeriapsis);
    Assert.Equal(new[] {"in 1 min 05 s"},
                 Times(new List<ManoeuvreRow> {row}, row.Time - 65));
  }

  [Fact]
  public void TargetTextHasNoDistanceWithoutPeriapsisRadius() {
    HermesPlan plan = Plan(
        (", \"periapsis_radius_m\": 2.6e6", ""));
    ManoeuvreRow row = ManoeuvreList.Rows(plan, true, Radii)
        .Single(r => r.Time == 592000000.0);
    Assert.Null(row.ShortPeriapsis);
    Assert.Equal(new[] {"past"},
                 Times(new List<ManoeuvreRow> {row}, row.Time + 1));
  }

  [Fact]
  public void ManoeuvreText() {
    HermesPlan plan = Plan();
    List<ManoeuvreRow> rows = ManoeuvreList.Rows(plan, false, Radii);
    Assert.Equal(new[] {"in 1 h 00 min", "in 57 d 21 h", "in 115 d 18 h"},
                 Times(rows, 580000000.0 - 3600));
    Assert.Equal(new[] {"TCM 1", "DSM 1", "TCM 2"},
                 rows.Select(row => row.Name));
    Assert.Equal(new[] {false, false, false}, rows.Select(row => row.OnRcs));
    Assert.Equal(plan.Manoeuvres[1].DeltaV, rows[1].DeltaV);
    Assert.Equal(580000000.0, rows[0].Time);
    Assert.Equal(plan.Manoeuvres[0].EarliestStart, rows[0].PastFrom);
    Assert.Equal(584999970.0, rows[1].PastFrom);
  }

  [Theory]
  [InlineData("rcs", true)]
  [InlineData("main", false)]
  public void ManoeuvreOnRcsFollowsTheEngine(string engine, bool expected) {
    HermesPlan plan = Plan(
        ("\"isp_s\": 320.0}",
         $"\"isp_s\": 320.0, \"engine\": \"{engine}\"}}"));
    List<ManoeuvreRow> rows = ManoeuvreList.Rows(plan, false, Radii);
    // Only DSM 1 has a "finite" block.
    Assert.Equal(new[] {false, expected, false}, rows.Select(row => row.OnRcs));
  }

  [Fact]
  public void TextsSayPastFromTheStartOfABurn() {
    HermesPlan plan = Plan();
    List<ManoeuvreRow> rows = ManoeuvreList.Rows(plan, false, Radii);
    // The finite burn started 20 s ago, though its middle is 10 s ahead.
    double now = 584999990.0;
    Assert.Equal(new[] {"past", "past",
                        "in " + Format.ShortDuration(590000000.0 - now)},
                 Times(rows, now));
  }

  [Fact]
  public void ShortTextsHaveTwoUnitsAndTwoDecimals() {
    HermesPlan plan = Plan();
    double radius = plan.Targets[0].PeriapsisRadiusMetres.Value;
    List<ManoeuvreRow> rows =
        ManoeuvreList.Rows(plan, true, _ => radius - 9850);
    Assert.Equal("9.85 km", rows.First(row => row.IsTarget).ShortPeriapsis);
    string At(double seconds_before) {
      ManoeuvreList.RefreshTimes(rows, rows[0].Time - seconds_before);
      return rows[0].ShortTime;
    }
    string InColumn(double seconds_before) {
      At(seconds_before);
      return rows[0].ColumnTime;
    }
    Assert.Equal("in 57 d 20 h", At(57 * 86400 + 20 * 3600 + 300));
    Assert.Equal("in 1 h 00 min", At(3599.7));
    Assert.Equal("in 59 min 59 s", At(3599));
    Assert.Equal("past", At(0));
    Assert.Equal("57 d 20 h", InColumn(57 * 86400 + 20 * 3600 + 300));
    Assert.Equal("59 min 59 s", InColumn(3599));
    Assert.Equal("past", InColumn(0));
  }

  [Fact]
  public void ShowsPastManoeuvresUnchecked() {
    List<ManoeuvreRow> rows = ManoeuvreList.Rows(Plan(), true, Radii);
    Assert.Equal(new[] {0, 1, -1, 2, -1}, rows.Select(row => row.Index));
    var chosen = new[] {true, true, false};
    // The finite burn has just started.
    ManoeuvreList.Refresh(rows, 584999970.0, chosen, details_index: 2);
    Assert.Equal(new[] {true, true, false, false, false},
                 rows.Select(row => row.Past));
    Assert.All(rows, row => Assert.False(row.Checked));
    Assert.Equal(new[] {false, false, false, true, false},
                 rows.Select(row => row.InDetails));
    // The check boxes themselves are left alone.
    Assert.Equal(new[] {true, true, false}, chosen);

    ManoeuvreList.Refresh(rows, 584999969.0, chosen, details_index: -1);
    Assert.Equal(new[] {false, true, false, false, false},
                 rows.Select(row => row.Checked));
    Assert.All(rows, row => Assert.False(row.InDetails));
  }
}

}  // namespace Talaria.Tests

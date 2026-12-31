using System.Linq;
using Xunit;

namespace Talaria.Tests {

public class ManoeuvreTicksTest {
  // Impulses at 1000, 2000 and 3000 s, the last one of origin "plan".
  private static HermesPlan Plan(double last = 3000) =>
      HermesPlan.Parse(LinkFolder.Plan(
          "correction_1969-10-26_18-01-11.json",
          burns: new[] {LinkFolder.Burn("A", 1000), LinkFolder.Burn("B", 2000),
                        LinkFolder.Burn("C", last, "plan")}));

  private static string Text(ManoeuvreTicks ticks) =>
      string.Concat(ticks.Values.Select(v => v ? 'x' : '.'));

  [Fact]
  public void OnlyTheNextIsCheckedAtFirst() {
    var ticks = new ManoeuvreTicks(Plan(), 1500);
    Assert.Equal(".x.", Text(ticks));
    Assert.Equal(1, ticks.Count);
    Assert.Equal(new[] {1}, ticks.Indices());
  }

  [Fact]
  public void NoneWhenAllArePast() =>
      Assert.Equal("...", Text(new ManoeuvreTicks(Plan(), 3000)));

  [Fact]
  public void TheDefaultFollowsTheTime() {
    var ticks = new ManoeuvreTicks(Plan(), 0);
    Assert.Equal("x..", Text(ticks));
    ticks.Follow(1000);
    Assert.Equal(".x.", Text(ticks));
    ticks.Follow(2500);
    Assert.Equal("..x", Text(ticks));
    ticks.Follow(3500);
    Assert.Equal("...", Text(ticks));
    ticks.Follow(500);
    Assert.Equal("x..", Text(ticks));
  }

  [Fact]
  public void TheNextIsTheOneThatStartsFirst() {
    // The second one is a long finite burn: it starts before the first.
    string long_burn = LinkFolder.Burn("B", 2000).TrimEnd('}') +
        ", \"finite\": {\"start_time\": 500, \"duration_s\": 1600, " +
        "\"thrust_n\": 1000, \"isp_s\": 300}}";
    var ticks = new ManoeuvreTicks(HermesPlan.Parse(LinkFolder.Plan(
        "nbody.json",
        burns: new[] {LinkFolder.Burn("A", 1000), long_burn})), 0);
    Assert.Equal(".x", Text(ticks));
    ticks.Follow(500);
    Assert.Equal("x.", Text(ticks));
  }

  [Fact]
  public void AfterSetItNoLongerMovesByItself() {
    var ticks = new ManoeuvreTicks(Plan(), 0);
    // The time passed since the last look: the next one is that of now.
    ticks.Set(2, true, 1500);
    Assert.Equal(".xx", Text(ticks));
    ticks.Follow(2500);
    Assert.Equal("..x", Text(ticks));
    ticks.Follow(0);
    Assert.Equal(".xx", Text(ticks));
  }

  [Fact]
  public void AfterCheckUpcomingItNoLongerMovesByItself() {
    var ticks = new ManoeuvreTicks(Plan(), 1500);
    ticks.CheckUpcoming(1500);
    ticks.Follow(0);
    // The one past at the click was unchecked only for that.
    Assert.Equal("xxx", Text(ticks));
  }

  [Fact]
  public void AfterClearNothingIsCheckedLater() {
    var ticks = new ManoeuvreTicks(Plan(), 0);
    ticks.Clear();
    ticks.Follow(1500);
    Assert.Equal("...", Text(ticks));
    ticks.Follow(0);
    Assert.Equal("...", Text(ticks));
  }

  [Fact]
  public void ARefusedSetLeavesTheDefault() {
    var ticks = new ManoeuvreTicks(Plan(), 1500);
    ticks.Set(0, true, 1500);  // Past.
    ticks.Follow(2500);
    Assert.Equal("..x", Text(ticks));
  }

  [Fact]
  public void SetClearAndCheckUpcoming() {
    var ticks = new ManoeuvreTicks(Plan(), 1500);
    ticks.CheckUpcoming(1500);
    ticks.Set(2, false, 1500);
    Assert.Equal(".x.", Text(ticks));
    ticks.Set(0, true, 1500);  // Past.
    Assert.Equal(".x.", Text(ticks));
    ticks.Clear();
    Assert.Equal("...", Text(ticks));
    ticks.CheckUpcoming(1500);
    Assert.Equal(".xx", Text(ticks));
  }

  [Fact]
  public void PastOnesAreUnchecked() {
    var ticks = new ManoeuvreTicks(Plan(), 0);
    ticks.CheckUpcoming(0);
    ticks.Follow(2500);
    Assert.Equal("..x", Text(ticks));
  }

  // After a quickload: what the user unchecked stays unchecked.
  [Fact]
  public void EarlierAgainTheyAreCheckedAsBefore() {
    var ticks = new ManoeuvreTicks(Plan(), 0);
    ticks.CheckUpcoming(0);
    ticks.Set(0, false, 0);
    ticks.Follow(2500);
    ticks.Follow(500);
    Assert.Equal(".xx", Text(ticks));
    ticks.Follow(2500);
    ticks.Clear();
    ticks.Follow(500);
    Assert.Equal("...", Text(ticks));
  }

  [Fact]
  public void AreForTheSameManoeuvresOnly() {
    var ticks = new ManoeuvreTicks(Plan(), 0);
    Assert.True(ticks.IsFor(Plan()));
    Assert.False(ticks.IsFor(Plan(last: 3001)));
    Assert.False(ticks.IsFor(HermesPlan.Parse(LinkFolder.Plan(
        "nbody.json", burns: new[] {LinkFolder.Burn("A", 1000)}))));
  }
}

}  // namespace Talaria.Tests

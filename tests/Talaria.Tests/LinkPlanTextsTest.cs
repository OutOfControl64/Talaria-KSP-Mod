using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace Talaria.Tests {

// The texts of the window's plan section.
public sealed class LinkPlanTextsTest : IDisposable {
  private readonly LinkFolder folder_ = new LinkFolder();
  private readonly GameCalendar calendar_ = GameCalendar.Parse("JD2433647.5");

  public void Dispose() => folder_.Dispose();

  private double At(string date) =>
      calendar_.GameTime(DateTime.Parse(
          date, System.Globalization.CultureInfo.InvariantCulture));

  // Three corrections and a mission plan.
  private LinkPlans MockUp() {
    string[] dsm_tcm = {
        LinkFolder.Burn("DSM 1", At("1969-12-30"), "plan"),
        LinkFolder.Burn("TCM after flyby 1", At("1970-02-25"), "plan"),
    };
    Add(1, "1969-10-21 09:12:40", "correction_1969-10-21_09-12-40_next.json",
        "\"plan_base\": \"nbody.json\", ",
        new[] {LinkFolder.Burn("Escape burn", At("1969-10-21 12:00")),
               LinkFolder.Burn("TCM → flyby 1", At("1969-11-02 07:07"),
                               "plan")}.Concat(dsm_tcm).ToArray());
    Add(2, "1969-10-26 18:20:11", "correction_1969-10-26_18-20-11.json",
        "\"summary\": {\"scope\": \"all\", \"target\": \"Venus\", " +
        "\"miss_after_m\": 12000, \"miss_before_m\": 4310000}, ",
        LinkFolder.Burn("TCM → flyby 1", At("1969-11-02 07:07")),
        LinkFolder.Burn("DSM 1", At("1969-12-30")),
        LinkFolder.Burn("TCM after flyby 1", At("1970-02-25")));
    Add(3, "1969-11-02 03:57:00", "correction_1969-11-02_03-57-00_next.json",
        "\"plan_base\": \"nbody.json\", ",
        new[] {LinkFolder.Burn("TCM → flyby 1", At("1969-11-02 07:32"))}
            .Concat(dsm_tcm).ToArray());
    folder_.Write("plan.json", LinkFolder.Plan(
        "nbody.json", created: "2026-10-15T11:00:00Z",
        burns: LinkFolder.Burn("Escape burn", At("1969-10-21 12:00"),
                               "plan")));
    return folder_.Plans();
  }

  private void Add(int minute, string date, string source, string extra,
                   params string[] burns) {
    string id = LinkFolder.Id(minute);
    folder_.Request(id, time: At(date));
    folder_.Result(id, source, extra, burns: burns);
  }

  private LinkPlanHeader Header(LinkPlans plans, int index, string now) =>
      LinkPlanHeader.Of(plans, plans.Plans[index], calendar_, At(now), null);

  private static void Is(string text, string note, NotedText? actual) {
    Assert.Equal(text, actual?.Text);
    Assert.Equal(note, actual?.Note);
  }

  [Fact]
  public void NamesInTheList() {
    LinkPlans plans = MockUp();
    double now = At("1969-11-02 04:22");
    Assert.Equal(new[] {
        "1969-11-02 03:57 · next manoeuvre · TCM → flyby 1",
        "1969-10-26 18:20 · TCM → flyby 1",
        "1969-10-21 09:12 · next manoeuvre · Escape burn · past",
        "Mission plan",
    }, plans.Plans.Select(
        p => LinkPlanTexts.ListName(p, calendar_, now)));
    Assert.Equal("1969-10-21 09:12 · next manoeuvre · Escape burn",
                 LinkPlanTexts.Name(plans.Plans[2], calendar_));
    Assert.Equal("Mercury 1969", LinkPlanTexts.Mission(plans.Newest));
  }

  [Fact]
  public void LineForTheLog() {
    LinkPlan plan = MockUp().Plans[2];
    Assert.Equal(
        "Mercury 1969, 1969-10-21 09:12 · next manoeuvre · Escape burn: " +
        HermesPlan.ManoeuvreCount(plan.Plan.Manoeuvres.Count),
        LinkPlanTexts.LogLine(plan, calendar_));
  }

  [Fact]
  public void PastCorrectionsInTheList() {
    LinkPlans plans = MockUp();
    PlanSection section = PlanSection.Of(plans, plans.Newest, null, calendar_,
                                         At("1969-11-02 04:22"), null);
    // Never the mission plan, whose first manoeuvre is past too.
    Assert.Equal(new[] {false, false, true, false},
                 section.Items.Select(i => i.IsPast));
  }

  [Fact]
  public void HeaderOfTheNextManoeuvre() {
    LinkPlanHeader header = Header(MockUp(), 0, "1969-11-02 04:22");
    Assert.Equal("Mercury 1969", header.Title);
    Assert.Null(header.Hint);
    Assert.Equal("1969-11-02 03:57 · next manoeuvre · TCM → flyby 1",
                 header.Name);
    Assert.True(header.IsNewest);
    Assert.Equal("newest", header.Newest);
    Is("1969-11-02 03:57", "(25 min ago)", header.VesselState);
    Is("TCM → flyby 1", null, header.Recomputed);
    Is("DSM 1, TCM after flyby 1", "(from the mission plan)",
       header.NotRecomputed);
    Assert.Equal("Recompute the whole plan after TCM → flyby 1.",
                 header.Warning);
    Assert.Equal(2, header.OldCount);
    Assert.Equal("Delete old (2)", header.DeleteOld);
  }

  [Fact]
  public void HeaderOfTheWholePlan() {
    LinkPlanHeader header = Header(MockUp(), 1, "1969-11-02 04:22");
    Assert.False(header.IsNewest);
    Assert.Equal("not the newest", header.Newest);
    Is("1969-10-26 18:20", "(6 d 10 h ago)", header.VesselState);
    Is("all 3 manoeuvres", null, header.Recomputed);
    Assert.Null(header.NotRecomputed);
    Assert.Null(header.Warning);
    // The plan shown counts too: only the newest stays.
    Assert.Equal("Delete old (2)", header.DeleteOld);
  }

  [Fact]
  public void HeaderOfTheMissionPlan() {
    LinkPlanHeader header = Header(MockUp(), 3, "1969-11-02 04:22");
    Assert.Equal("not the newest", header.Newest);
    Is("not used: the flight as planned in Hermes", null, header.VesselState);
    Is("nothing", null, header.Recomputed);
    Assert.Null(header.NotRecomputed);
    Assert.Null(header.Warning);
    Assert.Equal("Delete old (2)", header.DeleteOld);
  }

  [Fact]
  public void HeaderOfAPastManoeuvre() {
    LinkPlanHeader header = Header(MockUp(), 2, "1969-11-02 04:22");
    // On the closed list without the "past" of the open one.
    Assert.Equal("1969-10-21 09:12 · next manoeuvre · Escape burn",
                 header.Name);
    Is("1969-10-21 09:12", "(11 d 19 h ago)", header.VesselState);
    Is("Escape burn", "(past)", header.Recomputed);
    Is("TCM → flyby 1, DSM 1, TCM after flyby 1", "(from the mission plan)",
       header.NotRecomputed);
    Assert.Equal("Escape burn is past: recompute the whole plan.",
                 header.Warning);
  }

  [Fact]
  public void HeaderWithoutAPlan() {
    LinkPlanHeader header = LinkPlanHeader.Of(folder_.Plans(), null,
                                              calendar_, 0, null);
    Assert.Equal("No plan", header.Title);
    Assert.Equal(
        "Use \"Send to KSP\" in Hermes. The plan shows up here by itself.",
        header.Hint);
    Assert.Equal(0, header.OldCount);
  }

  [Fact]
  public void HeaderOfAnUnreadablePlan() {
    folder_.Write("plan.json", "{}");
    LinkPlanHeader header = LinkPlanHeader.Of(folder_.Plans(), null,
                                              calendar_, 0, null);
    Assert.Equal("No plan", header.Title);
    Assert.StartsWith("Cannot read the plan: ", header.Hint);
  }

  // The files that could not be deleted, each with its reason.
  [Fact]
  public void NotDeleted() {
    Assert.Equal(
        "Cannot delete request_a.json: in use. Cannot delete corrections: " +
            "no such folder.",
        LinkPlanTexts.NotDeleted(new List<StoppedDeletion> {
            new StoppedDeletion {
                Id = "a", FileName = "request_a.json", Message = "in use."},
            new StoppedDeletion {Message = "no such folder."},
        }));
  }

  [Fact]
  public void Card() {
    LinkPlan plan = MockUp().Plans[1];
    Assert.Equal(new[] {
        "Correction of the whole plan",
        "Miss at Venus 12 km (without it 4 310 km)",
        "correction_1969-10-26_18-20-11.json",
        "Received " + plan.ReceivedUtc.ToLocalTime().ToString(
            "yyyy-MM-dd HH:mm",
            System.Globalization.CultureInfo.InvariantCulture),
    }, LinkPlanTexts.Card(plan));
  }

  [Fact]
  public void MissIsOptional() {
    Assert.Null(LinkPlanTexts.Miss(null));
    Assert.Null(LinkPlanTexts.Miss(
        new TcmSummary {Target = "Venus", MissBeforeMetres = 1}));
    Assert.Equal("Miss 816 m", LinkPlanTexts.Miss(
        new TcmSummary {MissAfterMetres = 815.7}));
    // Without a miss the card has one line less.
    Assert.Equal(3, LinkPlanTexts.Card(MockUp().Newest).Count);
  }

  // plan.json has no request: the date is in the name of Hermes' file.
  [Theory]
  [InlineData("correction_1969-10-26_18-20-11.json",
              "1969-10-26 18:20 · TCM", "(1 h 00 min ago)")]
  [InlineData("correction_1969-10-26_18-20-11_next.json",
              "1969-10-26 18:20 · next manoeuvre · TCM", "(1 h 00 min ago)")]
  [InlineData("correction_1969-10-26_18-20-11_2_next.json",
              "1969-10-26 18:20 · next manoeuvre · TCM", "(1 h 00 min ago)")]
  [InlineData("correction_1969-13-26_18-20-11.json",
              "correction_1969-13-26_18-20-11.json · TCM", null)]
  [InlineData("correction_mine.json",
              "correction_mine.json · TCM", null)]
  public void DateOfAPlanFile(string source, string name, string ago) {
    folder_.Write("plan.json", LinkFolder.Plan(source));
    LinkPlan plan = folder_.Plans(null).Newest;
    Assert.Equal(name, LinkPlanTexts.Name(plan, calendar_));
    Assert.Equal(ago, LinkPlanTexts.VesselState(
        plan, calendar_, At("1969-10-26 19:20:11")).Note);
  }

  [Theory]
  [InlineData(null, "Mission plan")]
  [InlineData("nbody.json", "Mission plan")]
  [InlineData("other.json", "other.json")]
  public void NameOfAnotherPlanFile(string source, string name) {
    folder_.Write("plan.json", LinkFolder.Plan(source));
    Assert.Equal(name, LinkPlanTexts.Name(folder_.Plans(null).Newest,
                                          calendar_));
  }

  [Theory]
  [InlineData("nbody.json", "(from the mission plan)")]
  [InlineData("correction_1969-10-26_18-20-11.json",
              "(from the correction of 1969-10-26 18:20)")]
  [InlineData("old.json", "(from old.json)")]
  [InlineData("", null)]
  public void WhereTheRestIsFrom(string plan_base, string note) {
    folder_.Write("plan.json", LinkFolder.Plan(
        "correction_1969-11-02_03-57-00_next.json",
        Json.Field("plan_base", plan_base) + ", ",
        burns: new[] {LinkFolder.Burn("TCM", 1),
                      LinkFolder.Burn("DSM 1", 2, "plan")}));
    Is("DSM 1", note, LinkPlanTexts.NotRecomputed(
        folder_.Plans(null).Newest));
  }

  // A date of KSP before the state (after a quickload), no game time, and no
  // calendar.
  [Fact]
  public void VesselStateWithoutAnAge() {
    LinkPlan plan = MockUp().Newest;
    Is("1969-11-02 03:57", null, LinkPlanTexts.VesselState(
        plan, calendar_, At("1969-11-01")));
    Is("1969-11-02 03:57", null,
       LinkPlanTexts.VesselState(plan, calendar_, null));
    Is("1969-11-02 03:57", null,
       LinkPlanTexts.VesselState(plan, null, null));
    Assert.False(LinkPlanTexts.IsPast(plan, null));
  }

  [Theory]
  [InlineData(0, "0 min")]
  [InlineData(1500, "25 min")]
  [InlineData(3599.6, "1 h 00 min")]
  [InlineData(11400, "3 h 10 min")]
  [InlineData(554400, "6 d 10 h")]
  public void ShortDurations(double seconds, string expected) {
    Assert.Equal(expected, Format.ShortDuration(seconds));
  }

  // Game times of requests and the dates Hermes named its corrections with.
  [Theory]
  [InlineData(935275403.91072166, "1980-08-20 22:43:23")]
  [InlineData(842323356.417415, "1977-09-10 02:42:36")]
  [InlineData(842323356.9999999, "1977-09-10 02:42:37")]
  public void ClockDatesAreThoseOfHermes(double seconds, string date) {
    DateTime expected = DateTime.Parse(
        date, System.Globalization.CultureInfo.InvariantCulture);
    Assert.Equal(expected, calendar_.ClockDate(seconds));
    Assert.Equal(Math.Floor(seconds + 0.001), calendar_.GameTime(expected));
  }

  [Theory]
  [InlineData(1e11)]   // Before year 9999.
  [InlineData(-1e11)]  // Before year 1.
  [InlineData(1e300)]
  [InlineData(double.NaN)]
  public void ClockDatesDoNotThrow(double seconds) {
    Assert.Equal(seconds == 1e11, calendar_.ClockDate(seconds) != null);
  }
}

}  // namespace Talaria.Tests

using System;
using System.IO;
using System.Linq;
using Talaria.UI;
using Xunit;

namespace Talaria.Tests {

public sealed class PlanSessionTest : IDisposable {
  public PlanSessionTest() {
    session_ = new PlanSession(folder_.Path);
    context_ = new PlanContext {
        VesselGuid = LinkFolder.Vessel, KeepCorrections = 10,
        Calendar = GameCalendar.Parse("JD2433647.5"),
    };
  }

  public void Dispose() => folder_.Dispose();

  private void Refresh() => session_.Refresh(context_, every_file: true);

  // Flies another vessel: its plans are looked at.
  private void Fly(string vessel) {
    context_.VesselGuid = vessel;
    Refresh();
  }

  private void Corrections(int first, int last) {
    for (int i = first; i <= last; ++i) {
      folder_.Correction(i);
    }
  }

  // plan.json, older than the corrections unless `created` says otherwise.
  private void PlanFile(string created = "2026-10-15T11:00:00Z",
                        string source = "nbody.json",
                        params string[] burns) =>
      folder_.Write("plan.json", LinkFolder.Plan(source, created: created,
                                                 burns: burns));

  private void Choose(string key) => Assert.True(
      session_.Choose(context_, session_.Plans.VesselGuid, key));

  private string[] Messages() {
    string[] texts = session_.Messages.Select(m => m.Text).ToArray();
    session_.Messages.Clear();
    return texts;
  }

  private string Shown => session_.Shown?.Key;
  // What the window has for "Delete old".
  private ListedCorrections Listed =>
      session_.Section(context_, 0).Corrections;
  private static string Id(int minute) => LinkFolder.Id(minute);

  private const string NewPlan = "New plan from Hermes: Mercury 1969.";
  private const string Ready = "Hermes: correction ready.";
  private const string Later = "2026-10-15T13:00:00Z";

  // Which plan is shown.

  [Fact]
  public void NothingToShow() {
    Refresh();
    Assert.Null(session_.Shown);
    Assert.Null(session_.Ticks);
    Assert.Equal("No plan", session_.Section(context_, 0).Header.Title);
    Assert.Empty(Messages());
  }

  [Fact]
  public void TheNewestAtFirst() {
    PlanFile();
    Corrections(1, 2);
    Refresh();
    Assert.Equal(Id(2), Shown);
    Assert.Empty(Messages());
  }

  [Fact]
  public void TheNewestMayBeThePlanFile() {
    Corrections(1, 2);
    PlanFile(Later);
    Refresh();
    Assert.Equal(session_.Plans.PlanFileKey, Shown);
    Assert.Empty(Messages());
  }

  [Fact]
  public void AnotherVesselShowsItsNewest() {
    Corrections(1, 2);
    folder_.Correction(3, LinkFolder.OtherVessel);
    Refresh();
    Fly(LinkFolder.OtherVessel);
    Assert.Equal(Id(3), Shown);
    Fly(LinkFolder.Vessel);
    Assert.Equal(Id(2), Shown);
    Assert.Empty(Messages());
  }

  [Fact]
  public void AVesselWithoutPlansShowsNone() {
    folder_.Correction(1);
    Refresh();
    Fly(LinkFolder.OtherVessel);
    Assert.Null(session_.Shown);
  }

  [Fact]
  public void TheChoiceIsKeptForTheVessel() {
    Corrections(1, 3);
    folder_.Correction(4, LinkFolder.OtherVessel);
    Refresh();
    Choose(Id(1));
    Refresh();
    Assert.Equal(Id(1), Shown);
    Fly(LinkFolder.OtherVessel);
    // Not even a correction that comes in meanwhile changes it.
    folder_.Correction(5);
    Refresh();
    Assert.Equal(Id(4), Shown);
    Fly(LinkFolder.Vessel);
    Assert.Equal(Id(1), Shown);
  }

  [Fact]
  public void AChoiceThatIsGoneMeanwhileIsForgotten() {
    Corrections(1, 3);
    Refresh();
    Choose(Id(1));
    Fly(LinkFolder.OtherVessel);
    File.Delete(folder_.File($"result_{Id(1)}.json"));
    Fly(LinkFolder.Vessel);
    Assert.Equal(Id(3), Shown);
  }

  [Fact]
  public void ANewCorrectionIsShownAtOnce() {
    Corrections(1, 2);
    Refresh();
    Choose(Id(1));
    folder_.Correction(3);
    Refresh();
    Assert.Equal(Id(3), Shown);
    Assert.Equal(new[] {Ready}, Messages());
    // The choice before it is over.
    Fly(LinkFolder.OtherVessel);
    Fly(LinkFolder.Vessel);
    Assert.Equal(Id(3), Shown);
  }

  [Fact]
  public void ANewPlanFileIsShownAtOnceWithAMessage() {
    PlanFile();
    Corrections(1, 2);
    Refresh();
    // By its time it is still older than the corrections.
    PlanFile("2026-10-15T11:30:00Z");
    Refresh();
    Assert.Equal(session_.Plans.PlanFileKey, Shown);
    Assert.Equal(new[] {NewPlan}, Messages());
    Refresh();
    Assert.Empty(Messages());
  }

  // "Send to KSP" of a correction the list has.
  [Fact]
  public void ANewPlanFileMayBeACorrectionOfTheList() {
    Corrections(1, 2);
    Refresh();
    PlanFile(Later, "correction_1969-10-26_18-01-11.json");
    Refresh();
    Assert.Equal(Id(1), Shown);
    Assert.Equal(new[] {NewPlan}, Messages());
    Assert.Equal(2, session_.Section(context_, 0).Items.Count);
  }

  [Fact]
  public void OfTwoNewPlansTheNewerIsShown() {
    Refresh();
    folder_.Correction(1);
    PlanFile(Later);
    Refresh();
    Assert.Equal(session_.Plans.PlanFileKey, Shown);
    folder_.Correction(2);
    PlanFile("2026-10-15T11:59:00Z");
    Refresh();
    Assert.Equal(Id(2), Shown);
    Assert.Equal(new[] {Ready, NewPlan, Ready, NewPlan}, Messages());
  }

  // The session outlives the scene; nobody calls it in between.
  [Fact]
  public void AfterAChangeOfSceneOnlyNewOnesAreNew() {
    PlanFile();
    Corrections(1, 2);
    Refresh();
    Choose(Id(1));
    Refresh();
    Assert.Equal(Id(1), Shown);
    PlanFile(Later);
    Refresh();
    Assert.Equal(session_.Plans.PlanFileKey, Shown);
    Assert.Equal(new[] {NewPlan}, Messages());
  }

  [Fact]
  public void APlanThatComesBackIsNotNew() {
    PlanFile();
    folder_.Correction(1);
    Refresh();
    Choose(session_.Plans.PlanFileKey);
    string moved = folder_.File("moved.txt");
    File.Move(folder_.File($"result_{Id(1)}.json"), moved);
    Refresh();
    File.Move(moved, folder_.File($"result_{Id(1)}.json"));
    Refresh();
    Assert.Equal(2, session_.Plans.Plans.Count);
    Assert.Equal(session_.Plans.PlanFileKey, Shown);
  }

  [Fact]
  public void WhenTheShownOneDisappearsTheNewestIsShown() {
    Corrections(1, 3);
    Refresh();
    Choose(Id(1));
    File.Delete(folder_.File($"request_{Id(1)}.json"));
    Refresh();
    Assert.Equal(Id(3), Shown);
    foreach (int i in new[] {2, 3}) {
      File.Delete(folder_.File($"request_{Id(i)}.json"));
    }
    Refresh();
    Assert.Null(session_.Shown);
    Assert.Null(session_.Ticks);
  }

  [Fact]
  public void WithoutAVesselThePlansStay() {
    Corrections(1, 2);
    Refresh();
    Fly(null);
    Assert.Equal(Id(2), Shown);
    Assert.False(session_.Delete(context_, null, Id(1)));
    Assert.Equal(2, session_.Plans.Plans.Count);
  }

  [Fact]
  public void AClickInTheListOfAnotherVesselShowsNothing() {
    PlanFile();
    folder_.Correction(1);
    Refresh();
    Fly(LinkFolder.OtherVessel);
    Assert.False(session_.Choose(context_, LinkFolder.Vessel, Id(1)));
    Assert.Equal(session_.Plans.PlanFileKey, Shown);
  }

  // Told once, and not for a file that is only locked for a moment.
  [Fact]
  public void AnUnreadablePlanFileIsTold() {
    folder_.Correction(1);
    Refresh();
    folder_.Write("plan.json", "{}");
    Refresh();
    Assert.Empty(Messages());
    Refresh();
    Refresh();
    Assert.StartsWith("Cannot read the plan: ", Assert.Single(Messages()));
    Assert.Equal(Id(1), Shown);
  }

  // Plans that are not in the list.

  private static LinkPlan Legacy(string created) => LinkPlan.PlanFile(
      HermesPlan.Parse(LinkFolder.Plan("nbody.json", created: created)),
      DateTime.UtcNow);

  [Fact]
  public void APlanFromElsewhereUntilOneComesIn() {
    Refresh();
    Assert.True(session_.TakesOutsidePlan);
    LinkPlan legacy = Legacy(Later);
    session_.ShowOutside(context_, legacy);
    Refresh();
    Assert.Same(legacy, session_.Shown);
    PlanSection section = session_.Section(context_, 0);
    Assert.Equal(legacy.Key, section.ShownKey);
    Assert.False(Assert.Single(section.Items).CanDelete);
    Assert.True(section.Header.IsNewest);
    // Read again in the next scene: the same object, or the new plan.
    Assert.True(session_.TakesOutsidePlan);
    session_.ShowOutside(context_, Legacy(Later));
    Assert.Same(legacy, session_.Shown);
    session_.ShowOutside(context_, Legacy("2026-10-15T14:00:00Z"));
    Assert.NotSame(legacy, session_.Shown);

    folder_.Correction(1);
    Refresh();
    Assert.Equal(Id(1), Shown);
    Assert.False(session_.TakesOutsidePlan);
  }

  [Fact]
  public void APlanFileTakesThePlaceOfTheOneFromElsewhere() {
    PlanFile();
    Refresh();
    Assert.False(session_.TakesOutsidePlan);
  }

  private HermesPlan Result(int minute) {
    string id = Id(minute);
    return HermesPlan.Parse(LinkFolder.Plan(
        "correction_1969-10-26_18-01-11.json",
        Json.Field("request_id", id) + ", "));
  }

  [Fact]
  public void AResultInTheListIsShownOnce() {
    folder_.Correction(1);
    Refresh();
    folder_.Correction(2);
    session_.ShowResult(context_, Id(2), LinkFolder.Vessel, Result(2),
                        DateTime.UtcNow);
    LinkPlan shown = session_.Shown;
    Assert.Same(session_.Plans.Newest, shown);
    Refresh();
    Assert.Same(shown, session_.Shown);
    Assert.Equal(2, session_.Section(context_, 0).Items.Count);
  }

  // It is not taken away from the user who chose another one since.
  [Fact]
  public void AResultListedBeforeChangesNothing() {
    Corrections(1, 2);
    Refresh();
    Choose(Id(1));
    session_.ShowResult(context_, Id(2), LinkFolder.Vessel, Result(2),
                        DateTime.UtcNow);
    Assert.Equal(Id(1), Shown);
  }

  [Fact]
  public void AResultMissingInTheListIsShownByItself() {
    folder_.Correction(1);
    Refresh();
    session_.ShowResult(context_, Id(2), LinkFolder.Vessel, Result(2),
                        DateTime.UtcNow);
    Assert.Equal(Id(2), Shown);
    PlanSection section = session_.Section(context_, 0);
    Assert.Equal(2, section.Items.Count);
    Assert.Equal(new[] {true, false}, section.Items.Select(i => i.CanDelete));
    session_.Ticks.Clear();
    // In the list later, it is there once, with its check boxes.
    folder_.Request(Id(2));
    folder_.Result(Id(2), "correction_1969-10-26_18-01-11.json");
    Refresh();
    Assert.Same(session_.Plans.Newest, session_.Shown);
    Assert.Equal(2, session_.Section(context_, 0).Items.Count);
    Assert.Equal(0, session_.Ticks.Count);
  }

  [Fact]
  public void AResultForAnotherVesselIsNotShown() {
    folder_.Correction(1, LinkFolder.OtherVessel);
    Fly(LinkFolder.OtherVessel);
    folder_.Correction(2);
    session_.ShowResult(context_, Id(2), LinkFolder.Vessel, Result(2),
                        DateTime.UtcNow);
    Assert.Equal(Id(1), Shown);
    Fly(LinkFolder.Vessel);
    Assert.Equal(Id(2), Shown);
  }

  // What is told about a correction request.

  // The request for the correction of this minute, once Hermes wrote `state`.
  private TcmSession Ended(int minute, string state,
                           string vessel = LinkFolder.Vessel) {
    string id = Id(minute);
    folder_.Write($"status_{id}.json",
                  "{\"format\": \"talaria.status\", \"version\": 1, " +
                  Json.Field("id", id) + ", " + Json.Field("state", state) +
                  ", \"message\": \"Why.\", " +
                  Json.Field("result", $"result_{id}.json") + "}");
    var request = new TcmSession(id, DateTime.UtcNow, vessel_guid: vessel);
    request.Poll(folder_.Path, DateTime.UtcNow);
    Assert.False(request.Active);
    return request;
  }

  private void End(TcmSession request) =>
      session_.EndRequest(context_, request, DateTime.UtcNow);

  [Fact]
  public void AResultIsToldOnce() {
    folder_.Correction(1);
    Refresh();
    folder_.Correction(2);
    End(Ended(2, "done"));
    Refresh();
    Assert.Equal(new[] {Ready}, Messages());
    Assert.Equal(Id(2), Shown);
  }

  // The list may find the result before the status is read.
  [Fact]
  public void AResultListedFirstIsToldOnce() {
    folder_.Correction(1);
    Refresh();
    folder_.Correction(2);
    Refresh();
    Assert.Equal(MessageSeverity.Info, session_.Messages.Peek().Severity);
    Assert.Equal(new[] {Ready}, Messages());
    End(Ended(2, "done"));
    Assert.Empty(Messages());
  }

  // E.g. the game was restarted while Hermes computed: nobody has the request.
  [Fact]
  public void AResultWithoutItsRequestIsTold() {
    folder_.Correction(1);
    Refresh();
    Assert.Empty(Messages());
    folder_.Request(Id(2));
    folder_.Result(Id(2), "correction_1969-10-26_18-02-11_next.json",
                   "\"summary\": {\"scope\": \"next\"}, ");
    Refresh();
    Refresh();
    Assert.Equal(new[] {"Hermes: next manoeuvre ready."}, Messages());
  }

  // It is told when it comes in, and not again as part of the list of its
  // vessel.
  [Fact]
  public void AResultForAnotherVesselIsToldOnce() {
    folder_.Correction(1, LinkFolder.OtherVessel);
    Fly(LinkFolder.OtherVessel);
    folder_.Correction(2);
    End(Ended(2, "done"));
    Assert.Equal(new[] {Ready}, Messages());
    Assert.Equal(Id(1), Shown);
    Fly(LinkFolder.Vessel);
    Assert.Empty(Messages());
  }

  [Theory]
  [InlineData("error", "Hermes: failed.", MessageSeverity.Error)]
  [InlineData("cancelled", "Hermes: cancelled.", MessageSeverity.Info)]
  public void ARequestWithoutAResultIsTold(string state, string text,
                                           MessageSeverity severity) {
    Refresh();
    End(Ended(1, state));
    Refresh();
    PlanMessage message = Assert.Single(session_.Messages);
    Assert.Equal(text, message.Text);
    Assert.Equal(severity, message.Severity);
  }

  [Fact]
  public void AResultThatCannotBeUsedIsTold() {
    Refresh();
    folder_.Result(Id(1), "a.json", "\"targets\": 1, ");
    TcmSession request = Ended(1, "done");
    End(request);
    PlanMessage message = Assert.Single(session_.Messages);
    Assert.Equal(MessageSeverity.Error, message.Severity);
    Assert.Equal(RequestTexts.Unusable(request.ResultFailure), message.Text);
  }

  // The check boxes.

  private static string[] Burns(double last = 3000) => new[] {
      LinkFolder.Burn("A", 1000), LinkFolder.Burn("B", 2000),
      LinkFolder.Burn("C", last, "plan"),
  };

  [Fact]
  public void TicksAreKeptByPlan() {
    PlanFile(burns: Burns());
    folder_.Correction(1);
    context_.Now = 1500;
    Refresh();
    Assert.Equal(new[] {0}, session_.Ticks.Indices());
    Choose(session_.Plans.PlanFileKey);
    Assert.Equal(new[] {1}, session_.Ticks.Indices());
    session_.Ticks.CheckUpcoming(1500);
    session_.Ticks.Set(1, false, 1500);
    Choose(Id(1));
    Assert.Equal(new[] {0}, session_.Ticks.Indices());
    Choose(session_.Plans.PlanFileKey);
    Assert.Equal(new[] {2}, session_.Ticks.Indices());
    // Also over another vessel.
    Fly(LinkFolder.OtherVessel);
    Assert.Equal(new[] {2}, session_.Ticks.Indices());
  }

  [Fact]
  public void TicksOfAChangedPlanStartAnew() {
    PlanFile(burns: Burns());
    Refresh();
    string key = Shown;
    session_.Ticks.Clear();
    ManoeuvreTicks ticks = session_.Ticks;
    // Written again with the same manoeuvres.
    PlanFile(burns: Burns());
    Refresh();
    Assert.Same(ticks, session_.Ticks);
    PlanFile(burns: Burns(last: 3500));
    Refresh();
    Assert.Equal(key, Shown);
    Assert.Equal(new[] {0}, session_.Ticks.Indices());
  }

  // The plan of plan.json is listed as a correction once its result is there.
  [Fact]
  public void TicksGoOnUnderAnotherKey() {
    PlanFile(source: "correction_1969-10-26_18-01-11.json");
    Refresh();
    Choose(Shown);
    session_.Ticks.Clear();
    folder_.Correction(1);
    Refresh();
    Assert.Equal(Id(1), Shown);
    Assert.Equal(0, session_.Ticks.Count);
  }

  // Deleting.

  [Fact]
  public void DeletingThePlanShownShowsTheNewest() {
    Corrections(1, 3);
    Refresh();
    Choose(Id(2));
    Assert.True(session_.Delete(context_, LinkFolder.Vessel, Id(2)));
    Assert.Equal(Id(3), Shown);
    Assert.Equal(new[] {"Deleted the correction of 1951-01-01 00:18."},
                 Messages());
    Assert.Empty(folder_.NamesOf(Id(2)));
  }

  [Fact]
  public void DeletingAnotherPlanKeepsTheOneShown() {
    Corrections(1, 3);
    Refresh();
    Choose(Id(1));
    Assert.True(session_.Delete(context_, LinkFolder.Vessel, Id(3)));
    Assert.Equal(Id(1), Shown);
  }

  [Fact]
  public void DeleteOldAlsoDeletesThePlanShown() {
    Corrections(1, 3);
    Refresh();
    Choose(Id(1));
    Assert.Equal("Delete old (2)",
                 session_.Section(context_, 0).Header.DeleteOld);
    Assert.True(session_.DeleteOld(context_, Listed));
    Assert.Equal(Id(3), Shown);
    Assert.Equal(Id(3), Assert.Single(session_.Plans.Plans).Key);
    Assert.Equal(new[] {"Deleted 2 old corrections."}, Messages());
    Assert.Equal("Delete old (0)",
                 session_.Section(context_, 0).Header.DeleteOld);
  }

  [Fact]
  public void DeleteOldKeepsThePlanFileShown() {
    PlanFile();
    Corrections(1, 2);
    Refresh();
    Choose(session_.Plans.PlanFileKey);
    session_.DeleteOld(context_, Listed);
    Assert.Equal(session_.Plans.PlanFileKey, Shown);
    Assert.Equal(new[] {"Deleted 1 old correction."}, Messages());
  }

  [Fact]
  public void DeletesNothingForAnotherVessel() {
    Corrections(1, 3);
    Refresh();
    ListedCorrections listed = Listed;
    int files = folder_.Names().Length;
    // The vessel changed after the click, before or after the list was looked
    // at for it.
    context_.VesselGuid = LinkFolder.OtherVessel;
    for (int i = 0; i < 2; ++i) {
      Assert.False(session_.Delete(context_, LinkFolder.Vessel, Id(1)));
      Assert.False(session_.DeleteOld(context_, listed));
      Refresh();
    }
    Assert.Equal(files, folder_.Names().Length);
    Assert.Empty(Messages());
  }

  // As the window does it, frame by frame: the button goes down, something
  // comes in and is shown, the button comes up.
  [Fact]
  public void DeleteOldIsForTheListTheUserSaw() {
    Corrections(1, 2);
    Refresh();
    var press = new SettledPress<ListedCorrections>();
    press.Update(Listed, 0);
    press.Update(Listed, 1);
    press.Update(Listed, 2);
    press.Press(2);
    folder_.Correction(3);
    Refresh();
    press.Update(Listed, 2.1);
    Assert.False(session_.DeleteOld(context_, press.Release()));
    Assert.Equal(3, session_.Plans.Plans.Count);

    // Just after it came in: the press was aimed before.
    press.Press(2.2);
    Assert.Null(press.Release());
    // Seen by now, also with a section made anew meanwhile.
    PlanSection section = session_.Section(context_, 0);
    press.Update(section.Corrections, 2.3);
    context_.Now += 100;
    Assert.NotSame(section, session_.Section(context_, 10));
    press.Update(Listed, 3);
    press.Press(3);
    Assert.True(session_.DeleteOld(context_, press.Release()));
    Assert.Equal(Id(3), Assert.Single(session_.Plans.Plans).Key);
  }

  // The late result of an older request, while the button is down: the newest
  // is the same, and the one the user has not seen stays.
  [Fact]
  public void DeleteOldLeavesWhatCameInSince() {
    folder_.Correction(1);
    folder_.Correction(3);
    Refresh();
    ListedCorrections listed = Listed;
    folder_.Correction(2);
    Refresh();
    Assert.NotEqual(listed, Listed);
    Assert.True(session_.DeleteOld(context_, listed));
    Assert.Equal(new[] {Id(3), Id(2)},
                 session_.Plans.Plans.Select(p => p.Key));
  }

  // Its result was locked when the vessel was first looked at.
  [Fact]
  public void ACorrectionThatWasThereIsNotNewOnceItCanBeRead() {
    Corrections(1, 4);
    context_.KeepCorrections = 2;
    using (folder_.LockForAll($"result_{Id(4)}.json")) {
      Refresh();
      Assert.Equal(Id(3), Shown);
    }
    Refresh();
    Assert.Equal(4, session_.Plans.Plans.Count);
    Assert.Equal(Id(3), Shown);
    Assert.Empty(Messages());
    folder_.Correction(5);
    Refresh();
    Assert.Equal(Id(5), Shown);
    Assert.Equal(new[] {Ready}, Messages());
  }

  [Fact]
  public void TheRequestInProgressIsNotDeleted() {
    Corrections(1, 3);
    context_.InProgress = Id(1);
    Refresh();
    PlanSection section = session_.Section(context_, 0);
    Assert.Equal(1, section.Header.OldCount);
    Assert.Equal(new[] {true, true, false},
                 section.Items.Select(i => i.CanDelete));
    session_.Delete(context_, LinkFolder.Vessel, Id(1));
    Assert.Equal(MessageSeverity.Warning, session_.Messages.Peek().Severity);
    Assert.Equal(new[] {"A correction request is running."}, Messages());
    session_.DeleteOld(context_, Listed);
    Assert.Equal(new[] {Id(3), Id(1)},
                 session_.Plans.Plans.Select(p => p.Key));
  }

  [Fact]
  public void AStoppedDeletionNamesTheFile() {
    Corrections(1, 3);
    Refresh();
    string name = $"request_{Id(1)}.json";
    using (folder_.Lock(name)) {
      session_.DeleteOld(context_, Listed);
    }
    PlanMessage message = Assert.Single(session_.Messages);
    Assert.Equal(MessageSeverity.Error, message.Severity);
    Assert.StartsWith($"Deleted 1 old correction. Cannot delete {name}: ",
                      message.Text);
  }

  // The limit.

  [Fact]
  public void TheLimitIsAppliedWhenACorrectionComesIn() {
    Corrections(1, 12);
    Refresh();
    Refresh();
    Assert.Equal(12, session_.Plans.Plans.Count);
    folder_.Correction(13);
    Refresh();
    Assert.Equal(Enumerable.Range(4, 10).Reverse().Select(Id),
                 session_.Plans.Plans.Select(p => p.Key));
    Assert.Equal(Id(13), Shown);
    Assert.Equal(new[] {Ready}, Messages());
  }

  // The user may be looking at the oldest one: it stays until the next one
  // comes in.
  [Fact]
  public void TheLimitKeepsTheOneShownWhenACorrectionComesIn() {
    Corrections(1, 10);
    Refresh();
    Choose(Id(1));
    folder_.Correction(11);
    Refresh();
    Assert.Equal(Id(11), Shown);
    Assert.Equal(11, session_.Plans.Plans.Count);
    folder_.Correction(12);
    Refresh();
    Assert.Equal(Enumerable.Range(3, 10).Reverse().Select(Id),
                 session_.Plans.Plans.Select(p => p.Key));
  }

  [Fact]
  public void ANewPlanFileDeletesNothing() {
    Corrections(1, 12);
    Refresh();
    PlanFile(Later);
    Refresh();
    Assert.Equal(13, session_.Plans.Plans.Count);
  }

  [Fact]
  public void NoLimit() {
    context_.KeepCorrections = 0;
    Corrections(1, 12);
    Refresh();
    folder_.Correction(13);
    Refresh();
    Assert.Equal(13, session_.Plans.Plans.Count);
  }

  [Fact]
  public void TheLimitSpeaksOnlyWhenStopped() {
    Corrections(1, 10);
    Refresh();
    folder_.Correction(11);
    string name = $"request_{Id(1)}.json";
    using (folder_.Lock(name)) {
      Refresh();
    }
    string[] messages = Messages();
    Assert.Equal(2, messages.Length);
    Assert.Equal(Ready, messages[0]);
    Assert.StartsWith($"Cannot delete {name}: ", messages[1]);
    Assert.Equal(Id(11), Shown);
  }

  // The section for the window.

  [Fact]
  public void TheSectionIsMadeAnewOnlyWhenItChanges() {
    Corrections(1, 2);
    context_.Now = 1500;
    Refresh();
    PlanSection section = session_.Section(context_, 0);
    Assert.Equal(Id(2), section.ShownKey);
    context_.Now += 59;
    Refresh();
    Assert.Same(section, session_.Section(context_, 59));
    context_.Now += 1;
    PlanSection later = session_.Section(context_, 60);
    Assert.NotSame(section, later);
    // In time warp once a second.
    context_.Now += 1000;
    Assert.Same(later, session_.Section(context_, 60.5));
    section = session_.Section(context_, 61);
    Assert.NotSame(later, section);
    Choose(Id(1));
    Assert.Equal(Id(1), session_.Section(context_, 61).ShownKey);
    section = session_.Section(context_, 61);
    context_.InProgress = Id(1);
    Assert.False(session_.Section(context_, 61).Items[1].CanDelete);
  }

  private readonly LinkFolder folder_ = new LinkFolder();
  private readonly PlanSession session_;
  private PlanContext context_;
}

}  // namespace Talaria.Tests

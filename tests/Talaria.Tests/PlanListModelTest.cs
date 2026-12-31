using System;
using System.Linq;
using Talaria.UI;
using Xunit;

namespace Talaria.Tests {

// The open list of plans: its rows, and which clicks count. The X deletes
// without a confirmation, so a doubtful click must do nothing.
public sealed class PlanListModelTest : IDisposable {
  private const double Frame = 0.02;
  private const PlanListPart X = PlanListPart.Delete;
  private const PlanListPart Name = PlanListPart.Name;

  private readonly LinkFolder folder_ = new LinkFolder();
  private readonly PlanListModel model_ = new PlanListModel();
  private double now_ = 100;

  public PlanListModelTest() {
    folder_.Write("plan.json", LinkFolder.Plan(
        "nbody.json", created: "2026-10-15T11:00:00Z"));
    folder_.Correction(1);
    folder_.Correction(2);
    folder_.Correction(3);
    Update();
  }

  public void Dispose() => folder_.Dispose();

  private static string Id(int minute) => LinkFolder.Id(minute);

  // A new section of what the folder has.
  private PlanSection Section(string in_progress = null, double now = 2000) {
    LinkPlans plans = folder_.Plans();
    return PlanSection.Of(plans, plans.Newest, null, null, now, in_progress);
  }

  // A frame that brings a new section, then `seconds` of frames without one.
  private bool Update(PlanSection section = null, double seconds = 0) {
    section ??= Section();
    now_ += Frame;
    bool changed = model_.Update(section, now_);
    for (double end = now_ + seconds; now_ < end;) {
      now_ += Frame;
      Assert.False(model_.Update(section, now_));
    }
    return changed;
  }

  private void Press(PlanListPart part, string key) =>
      model_.Press(part, key, now_);

  private bool Click(PlanListPart part, string key) {
    Press(part, key);
    return model_.Click(part, key);
  }

  private void Delete(int minute) {
    foreach (string name in folder_.NamesOf(Id(minute))) {
      System.IO.File.Delete(folder_.File(name));
    }
  }

  private string[] Rows() =>
      model_.Rows.Select(r => r.Heading ?? r.Item.Key).ToArray();

  [Fact]
  public void PlansUnderTheirMission() {
    string mission_plan = model_.Rows.Last().Item.Key;
    Assert.Equal(new[] {"Mercury 1969", Id(3), Id(2), Id(1), mission_plan},
                 Rows());
    Assert.Equal(Id(3), model_.ShownKey);
    Assert.Equal(1, model_.IndexOf(Id(3)));
    Assert.Equal(-1, model_.IndexOf(Id(4)));
    Assert.Equal(-1, model_.IndexOf(null));
  }

  [Fact]
  public void AHeadingForEachRunOfAMission() {
    string file = folder_.File($"result_{Id(2)}.json");
    folder_.Write($"result_{Id(2)}.json",
                  System.IO.File.ReadAllText(file).Replace("Mercury 1969",
                                                           "Venus 1970"));
    Update();
    Assert.Equal(new[] {"Mercury 1969", Id(3), "Venus 1970", Id(2),
                        "Mercury 1969", Id(1)}, Rows().Take(6));
  }

  [Fact]
  public void AClickOnANameAndOnAnX() {
    Assert.True(Click(Name, Id(1)));
    Assert.True(Click(X, Id(1)));
  }

  [Fact]
  public void OnlyAnUnchangedSectionNeedsNoDrawing() {
    PlanSection section = Section();
    Assert.True(Update(section));
    Assert.False(Update(section));
  }

  [Fact]
  public void PressedOnOneRowReleasedOnAnother() {
    Press(X, Id(1));
    Assert.False(model_.Click(X, Id(2)));
    // The press is spent.
    Assert.False(model_.Click(X, Id(1)));
  }

  [Fact]
  public void PressedOnTheNameReleasedOnTheX() {
    Press(Name, Id(1));
    Assert.False(model_.Click(X, Id(1)));
    Press(X, Id(1));
    Assert.False(model_.Click(Name, Id(1)));
  }

  [Fact]
  public void AClickWithoutAPress() {
    Assert.False(model_.Click(X, Id(1)));
    Assert.False(model_.Click(X, null));
    Press(X, null);
    Assert.False(model_.Click(X, null));
  }

  [Fact]
  public void ANewCorrectionBetweenPressAndRelease() {
    Press(X, Id(1));
    folder_.Correction(4);
    Update();
    Assert.False(model_.Click(X, Id(1)));
    Assert.False(model_.Click(X, Id(2)));
    Press(Name, Id(1));
    folder_.Correction(5);
    Update();
    Assert.False(model_.Click(Name, Id(1)));
  }

  [Fact]
  public void TheSameListAMinuteLaterKeepsThePress() {
    Press(X, Id(1));
    // "… ago" and "past" changed.
    Assert.True(Update(Section(now: 9000)));
    Assert.True(model_.Rows[1].Item.IsPast);
    Assert.True(model_.Click(X, Id(1)));
  }

  [Fact]
  public void AnXAimedAtTheRowsBeforeAChange() {
    folder_.Correction(4);
    Update();
    // The frame of the change, the next one, and until the rows settled.
    Assert.False(Click(X, Id(2)));
    Update();
    Assert.False(Click(X, Id(2)));
    Update(seconds: PlanListModel.SettleTime - 3 * Frame);
    Assert.False(Click(X, Id(2)));
    Update(seconds: 4 * Frame);
    Assert.True(Click(X, Id(2)));
  }

  [Fact]
  public void ALongFrameAfterTheChange() {
    PlanSection section = Section();
    Update(section);
    folder_.Correction(4);
    section = Section();
    Update(section);
    // The press came while the change was being drawn.
    now_ += 5 * PlanListModel.SettleTime;
    Assert.False(Click(X, Id(2)));
    model_.Update(section, now_);
    Assert.False(Click(X, Id(2)));
  }

  [Fact]
  public void ANameNeedsNoPause() {
    folder_.Correction(4);
    Update();
    Assert.True(Click(Name, Id(2)));
  }

  [Fact]
  public void ADoubleClickDeletesOne() {
    Assert.True(Click(X, Id(3)));
    // Before the controller deleted it, and after: the next row is there now.
    Assert.False(Click(X, Id(3)));
    Delete(3);
    Update();
    Assert.False(Click(X, Id(2)));
    Update(seconds: 0.2);
    Assert.False(Click(X, Id(2)));
    Update(seconds: PlanListModel.SettleTime);
    Assert.True(Click(X, Id(2)));
  }

  [Fact]
  public void AfterADeletionThatFailedTheXWorksAgain() {
    Assert.True(Click(X, Id(3)));
    Update(seconds: PlanListModel.SettleTime + 2 * Frame);
    Assert.True(Click(X, Id(3)));
  }

  [Fact]
  public void NoXForTheMissionPlanAndARunningRequest() {
    string mission_plan = model_.Rows.Last().Item.Key;
    Assert.False(Click(X, mission_plan));
    Assert.True(Click(Name, mission_plan));
    // The request started between the press and the release.
    Press(X, Id(3));
    Update(Section(in_progress: Id(3)));
    Assert.False(model_.Click(X, Id(3)));
  }

  [Theory]
  [InlineData("DSM 1", null, "DSM 1")]
  [InlineData("DSM 1", "(past)", "DSM 1 <color=#99A8B8>(past)</color>")]
  [InlineData("a<b>", "(<i>)",
              "a<noparse><</noparse>b> " +
              "<color=#99A8B8>(<noparse><</noparse>i>)</color>")]
  public void NamesAreNoTags(string text, string note, string expected) {
    Assert.Equal(expected, RichText.Of(new NotedText(text, note), "99A8B8"));
  }
}

}  // namespace Talaria.Tests

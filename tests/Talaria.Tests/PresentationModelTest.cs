using System;
using System.IO;
using System.Linq;
using System.Text;
using Talaria.UI;
using Xunit;

namespace Talaria.Tests {

[Collection("WindowSession")]
public class PresentationModelTest : IDisposable {
  public PresentationModelTest() {
    directory_ = Path.Combine(Path.GetTempPath(),
                              "talaria-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(directory_);
  }

  public void Dispose() => Directory.Delete(directory_, recursive: true);

  private static readonly DateTime sent_ =
      new DateTime(2026, 9, 30, 20, 0, 0, DateTimeKind.Utc);

  private void WriteStatus(string state, string extra = "") =>
      File.WriteAllText(Path.Combine(directory_, "status_r1.json"),
                        "{\"format\": \"talaria.status\", \"version\": 1, " +
                        $"\"id\": \"r1\", \"state\": \"{state}\"{extra}}}",
                        new UTF8Encoding(false));

  [Fact]
  public void NothingToWarnAbout() {
    Assert.Empty(Banner.All(null, true, null, null));
  }

  // The banner of the safe mode says it, and offers the way out.
  [Fact]
  public void TheUntestedVersionIsToldOnceInSafeMode() {
    var report = new SelfTestReport {Version = "2026091012-Name"};
    Assert.True(report.SafeMode);
    string warning = Banner.ReadOnlyPrefix + report.ReadOnlyReason;
    Assert.Equal(BannerKind.SafeMode,
                 Banner.All(warning, true, report.Version, null)
                     .Single().Kind);
    Assert.Equal("Read-only: untested version",
                 Banner.All(warning, true, null, null).Single().Text);
    report.WriteProblems.Add("Burn");
    warning = Banner.ReadOnlyPrefix + report.ReadOnlyReason;
    Assert.Equal(2, Banner.All(warning, true, report.Version, null).Count);
  }

  [Fact]
  public void PrincipiaMissingIsAnError() {
    Banner banner =
        Banner.All("Principia unavailable: gone", false, null, null).Single();
    Assert.Equal(BannerKind.Error, banner.Kind);
    Assert.Equal("Principia unavailable: gone", banner.Text);
  }

  [Fact]
  public void BannersInTheOrderShown() {
    var banners = Banner.All("Read-only: untested version; changed: Burn",
                             true, "2026091012-Name", "no such field");
    Assert.Equal(new[] {BannerKind.Warning, BannerKind.SafeMode,
                        BannerKind.Warning},
                 banners.Select(banner => banner.Kind));
    Assert.Equal(new[] {
        "Read-only: untested version; changed: Burn",
        "Principia 2026091012-Name is not tested with Talaria. Safe mode: " +
            "automatic reads and writes are off.",
        "Answers to Hermes' queries are off until the next flight scene " +
            "after an error: no such field (see KSP.log).",
    }, banners.Select(banner => banner.Text));
    Assert.Equal(new[] {false, true, false},
                 banners.Select(banner => banner.Kind == BannerKind.SafeMode));
  }

  private static HermesPlan Plan(string fields, bool rest_from_plan) {
    string json = HermesPlanTest.Example().Replace(
        "\"format\": \"talaria.plan\",",
        "\"format\": \"talaria.plan\", " + fields);
    return HermesPlan.Parse(
        rest_from_plan
            ? json.Replace("\"name\": \"TCM 2\",",
                           "\"name\": \"TCM 2\", \"origin\": \"plan\",")
            : json);
  }

  [Fact]
  public void EverythingIsEnabledWithAPlanAndAManoeuvre() {
    ActionStates actions =
        ActionStates.From(null, null, true, 1);
    Assert.True(actions.AddSelected.Enabled);
    Assert.Null(actions.AddSelected.Reason);
    Assert.True(actions.Diagnostics.Enabled);
    Assert.True(ActionStates.ForRecompute(null, null).Enabled);
    // But there is nothing to cancel.
    Assert.Equal(ActionStates.NoRequestReason,
                 ActionStates.ForCancel(null).Reason);
  }

  [Theory]
  [InlineData("off", true, 1, "off")]
  [InlineData("off", false, 0, "off")]
  [InlineData(null, false, 0, ActionStates.NoPlanReason)]
  [InlineData(null, true, 0, ActionStates.NothingSelectedReason)]
  [InlineData(null, true, 1, null)]
  public void AddSelectedNeedsWritesAPlanAndAManoeuvre(
      string no_writes, bool has_plan, int chosen, string expected) {
    ActionStates actions =
        ActionStates.From(null, no_writes, has_plan, chosen);
    Assert.Equal(expected, actions.AddSelected.Reason);
    Assert.Equal(expected == null, actions.AddSelected.Enabled);
    // Reading does not need them.
    Assert.True(actions.Diagnostics.Enabled);
  }

  [Fact]
  public void NothingWorksWithoutPrincipia() {
    ActionStates actions = ActionStates.From("gone", "gone", true, 1);
    Assert.Equal("gone", actions.AddSelected.Reason);
    Assert.Equal("gone", ActionStates.ForRecompute("gone", null).Reason);
    Assert.Equal("gone", actions.Diagnostics.Reason);
  }

  [Fact]
  public void OneRequestAtATime() {
    var session = new TcmSession("r1", sent_);
    WriteStatus("running");
    session.Poll(directory_, sent_);
    Assert.Equal(ActionStates.RequestRunningReason,
                 ActionStates.ForRecompute(null, session).Reason);
    Assert.True(ActionStates.ForCancel(session).Enabled);

    session.Cancel(directory_, sent_);
    Assert.False(ActionStates.ForRecompute(null, session).Enabled);
    Assert.Equal(ActionStates.CancellingReason,
                 ActionStates.ForCancel(session).Reason);
    // Hermes does not confirm.
    session.Poll(directory_, sent_.AddSeconds(16));
    Assert.True(ActionStates.ForRecompute(null, session).Enabled);
    Assert.False(ActionStates.ForCancel(session).Enabled);

    WriteStatus("cancelled");
    session.Poll(directory_, sent_.AddSeconds(17));
    Assert.True(ActionStates.ForRecompute(null, session).Enabled);
    Assert.Equal(ActionStates.NoRequestReason,
                 ActionStates.ForCancel(session).Reason);
  }

  [Fact]
  public void RequestInFields() {
    CorrectionRequest none = CorrectionRequest.From(null, 0);
    Assert.Equal(RequestPhase.None, none.Phase);

    var session = new TcmSession("r1", sent_);
    CorrectionRequest request = CorrectionRequest.From(session, 0);
    Assert.Equal(RequestPhase.WaitingForPickup, request.Phase);
    Assert.False(request.Cancelling);
    Assert.Null(request.Progress);
    Assert.Equal("", request.Message);

    WriteStatus("running", ", \"progress\": 0.5, \"message\": \"Step 2.\"");
    session.Poll(directory_, sent_);
    session.Cancel(directory_, sent_);
    request = CorrectionRequest.From(session, 0);
    Assert.Equal(RequestPhase.Computing, request.Phase);
    Assert.True(request.Cancelling);
    Assert.False(request.Unanswered);
    Assert.Equal(0.5, request.Progress);
    Assert.Equal("Step 2.", request.Message);
    Assert.Null(request.Problem);
    Assert.Null(request.Summary);

    WriteStatus("cancelled");
    session.Poll(directory_, sent_);
    request = CorrectionRequest.From(session, 0);
    Assert.Equal(RequestPhase.Cancelled, request.Phase);
    Assert.False(request.Cancelling);
  }

  [Theory]
  [InlineData("queued", RequestPhase.Queued)]
  [InlineData("error", RequestPhase.Failed)]
  // The result is missing.
  [InlineData("done", RequestPhase.ReadingResult)]
  public void Phases(string state, object expected) {
    WriteStatus(state, ", \"result\": \"result_r1.json\"");
    var session = new TcmSession("r1", sent_);
    session.Poll(directory_, sent_);
    Assert.Equal((RequestPhase)expected,
                 CorrectionRequest.From(session, 0).Phase);
  }

  [Fact]
  public void SummaryInFields() {
    HermesPlan result = Plan(
        "\"request_id\": \"r1\", \"summary\": {\"scope\": \"next\", " +
        "\"tcm_time\": 580000000, \"tcm_dv_m_s\": 3.43, \"target\": " +
        "\"Venus\", \"miss_before_m\": 1234000, \"miss_after_m\": 800, " +
        "\"plan_rest\": 2}, ", rest_from_plan: false);
    CorrectionSummary summary =
        CorrectionSummary.Of(result, false, 580000000 - 60);
    Assert.False(summary.ExactIgnored);
    Assert.Equal(3, summary.ManoeuvreCount);
    Assert.Equal("TCM", summary.FirstName);
    Assert.Equal(3.43, summary.DeltaV);
    Assert.Equal(60, summary.TimeLeft);
    Assert.Equal(800, summary.MissAfterMetres);
    Assert.Equal(1234000, summary.MissBeforeMetres);
    Assert.Equal("Venus", summary.Target);
  }

  [Theory]
  [InlineData("\"summary\": {\"exact\": true}, ", false)]
  [InlineData("\"summary\": {\"exact\": false}, ", true)]
  [InlineData("\"summary\": {}, ", true)]
  [InlineData("", true)]
  public void ExactIsIgnoredUnlessHermesSaysItKeptIt(string summary,
                                                    bool ignored) {
    HermesPlan result = Plan("\"request_id\": \"r1\", " + summary,
                             rest_from_plan: false);
    Assert.Equal(ignored,
                 CorrectionSummary.Of(result, true, 0).ExactIgnored);
    Assert.False(CorrectionSummary.Of(result, false, 0).ExactIgnored);
  }

  [Fact]
  public void HistoryKeepsTheLastMessages() {
    var history = new MessageHistory();
    Assert.Null(history.Newest);
    for (int i = 0; i < MessageHistory.Capacity; ++i) {
      history.Add(sent_.AddSeconds(i), MessageSeverity.Info,
                  MessageKind.Note, $"{i}");
    }
    Assert.Equal(MessageHistory.Capacity, history.Messages.Count);
    history.Add(sent_, MessageSeverity.Error, MessageKind.ActionResult,
                "Failed");
    Assert.Equal(MessageHistory.Capacity, history.Messages.Count);
    Assert.Equal("1", history.Messages[0].Text);
    Assert.Equal("Failed", history.Newest.Text);
    HistoryMessage newest = history.Newest;
    Assert.Same(history.Messages.Last(), newest);
    Assert.Equal(sent_, newest.Time);
    Assert.Equal(MessageSeverity.Error, newest.Severity);
    Assert.Equal(MessageKind.ActionResult, newest.Kind);
  }

  [Fact]
  public void TheSettingsPageHidesTheListAndThePanelUntilItIsClosed() {
    WindowSession session = WindowSession.For("settings page test");
    session.DetailsOpen = true;
    session.SettingsOpen = true;
    Assert.False(session.ListShown);
    Assert.False(session.DetailsShown);
    session.SettingsOpen = false;
    Assert.True(session.ListShown);
    Assert.True(session.DetailsShown);
  }

  [Fact]
  public void WhatIsUnfoldedOutlivesAChangeOfSceneInTheSameSave() {
    WindowSession session = WindowSession.For("unfolded test");
    session.HistoryOpen = true;
    session.DiagnosticsOpen = true;
    WindowSession next = WindowSession.For("unfolded test");
    Assert.True(next.HistoryOpen);
    Assert.True(next.DiagnosticsOpen);
    Assert.False(WindowSession.For("another save").HistoryOpen);
  }

  private readonly string directory_;
}

}  // namespace Talaria.Tests

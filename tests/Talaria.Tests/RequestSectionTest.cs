using System;
using System.IO;
using System.Linq;
using Xunit;

namespace Talaria.Tests {

// The texts of the section "Recompute in Hermes", by the state of the request.
public sealed class RequestSectionTest : IDisposable {
  public void Dispose() => folder_.Dispose();

  // The ignition of the correction is in 3 h 10 min.
  private const double Ignition = 580000000;
  private const double Now = Ignition - 3 * 3600 - 10 * 60;

  private static readonly DateTime sent_ =
      new DateTime(2026, 9, 30, 20, 0, 0, DateTimeKind.Utc);

  private void WriteStatus(string state, string extra = "") =>
      folder_.Write("status_r1.json",
                    "{\"format\": \"talaria.status\", \"version\": 1, " +
                    $"\"id\": \"r1\", \"state\": \"{state}\"{extra}}}");

  private static RequestSection Section(TcmSession session, double now = Now,
                                        string no_principia = null) =>
      RequestSection.Of(CorrectionRequest.From(session, now),
                        ActionStates.ForRecompute(no_principia, session),
                        ActionStates.ForCancel(session));

  // A request polled `seconds` after it was sent.
  private TcmSession Polled(double seconds = 1) {
    var session = new TcmSession("r1", sent_);
    session.Poll(folder_.Path, sent_.AddSeconds(seconds));
    return session;
  }

  private TcmSession WithStatus(string state, string extra = "") {
    WriteStatus(state, extra);
    return Polled();
  }

  private void Cancel(TcmSession session, double seconds = 2) =>
      session.Cancel(folder_.Path, sent_.AddSeconds(seconds));

  private const string HasResult = ", \"result\": \"result_r1.json\"";

  private void WriteResult(string summary, string id = "r1") =>
      folder_.Write("result_r1.json", HermesPlanTest.Example().Replace(
          "\"format\": \"talaria.plan\",",
          $"\"format\": \"talaria.plan\", \"request_id\": \"{id}\", " +
          (summary != null ? "\"summary\": {" + summary + "}, " : "")));

  // The section of a result with this summary (null: without one).
  private RequestSection Done(string summary, double now = Now) {
    WriteResult(summary);
    return Section(WithStatus("done", HasResult), now);
  }

  private static void Check(RequestSection section, string header, string text,
                            bool recompute, bool cancel,
                            RequestTone tone = RequestTone.Dim,
                            string warning = null) {
    Assert.Equal(header, section.Header);
    Assert.Equal(tone, section.HeaderTone);
    Assert.Equal(text, section.Text);
    Assert.Equal(recompute, section.Recompute.Enabled);
    Assert.Equal(cancel, section.Cancel.Enabled);
    // While it is cancelled, the button stays, blocked.
    Assert.Equal(cancel || header == "cancelling", section.HasCancel);
    Assert.InRange(section.Rows.Count, 0, RequestSection.MaxRows);
    Assert.Equal(warning, section.Warning);
  }

  // "label: text note", with "!" for a manoeuvre that is past.
  private static string[] Rows(RequestSection section) =>
      section.Rows.Select(
          r => $"{r.Label}: {r.Value.Text}" +
               (r.Value.Note != null ? " " + r.Value.Note : "") +
               (r.IsPast ? " !" : "")).ToArray();

  private const string Burn =
      "\"tcm_time\": 580000000, \"tcm_dv_m_s\": 1.85, " +
      "\"first_name\": \"TCM → flyby 1\"";
  private const string Miss =
      "\"miss_after_m\": 12000, \"miss_before_m\": 4310000";

  private static readonly string[] rows_ = {
      "TCM → flyby 1: Δv 1.85 m/s, in 3 h 10 min",
      "Miss at Venus: 12 km (without it 4 310 km)",
  };

  [Fact]
  public void NothingRequested() {
    Check(Section(null), "", null, recompute: true, cancel: false);
    Assert.Empty(Section(null).Rows);
    Assert.Equal("", RequestSection.Empty.Header);
  }

  [Fact]
  public void WithoutPrincipia() {
    RequestSection section = Section(null, no_principia: "Unavailable.");
    Assert.Equal("Unavailable.", section.Recompute.Reason);
  }

  [Fact]
  public void Waiting() {
    Check(Section(Polled()), "waiting",
          "Waiting for Hermes to pick up the request…",
          recompute: false, cancel: true);
  }

  [Fact]
  public void NotPickedUp() {
    Check(Section(Polled(16)), "no answer",
          "Hermes has not picked up the request. Is Hermes running with the " +
          "mission's result open?",
          recompute: true, cancel: true, RequestTone.Caution);
  }

  [Theory]
  [InlineData(1)]
  [InlineData(16)]
  public void CancelledBeforeThePickup(double seconds) {
    TcmSession session = Polled(seconds);
    Cancel(session, seconds + 1);
    Check(Section(session), "cancelled",
          "Cancelled before Hermes picked up the request.",
          recompute: true, cancel: false);
    session.Poll(folder_.Path, sent_.AddSeconds(40));
    Assert.Null(Section(session).Warning);
  }

  [Fact]
  public void Queued() {
    RequestSection section =
        Section(WithStatus("queued", ", \"message\": \"Second.\""));
    Check(section, "queued", "Hermes: queued", recompute: false, cancel: true);
    Assert.Equal("Second.", section.Message);
  }

  [Theory]
  [InlineData("0.62", 0.62, "62 %")]
  [InlineData("0", 0.0, "0 %")]
  [InlineData("1.5", 1.0, "100 %")]
  public void ComputingWithProgress(string progress, double bar,
                                    string text) {
    RequestSection section =
        Section(WithStatus("running", ", \"progress\": " + progress));
    Check(section, "computing", "Hermes: computing",
          recompute: false, cancel: true);
    Assert.Equal(bar, section.Progress);
    Assert.Equal(text, section.ProgressText);
    Assert.Null(section.Message);
  }

  [Fact]
  public void ComputingWithoutProgress() {
    RequestSection section = Section(WithStatus("running"));
    Check(section, "computing", "Hermes: computing…",
          recompute: false, cancel: true);
    Assert.Null(section.Progress);
    Assert.Null(section.ProgressText);
  }

  [Fact]
  public void CancellingAndNotConfirmed() {
    TcmSession session = WithStatus(
        "running", ", \"progress\": 0.5, \"message\": \"Step 2.\"");
    Cancel(session);
    RequestSection section = Section(session);
    Check(section, "cancelling", "Cancelling…",
          recompute: false, cancel: false);
    Assert.Null(section.Progress);
    Assert.Equal("Step 2.", section.Message);

    session.Poll(folder_.Path, sent_.AddSeconds(18));
    Check(Section(session), "no answer",
          "Hermes has not confirmed the cancellation. A new request can be " +
          "sent.",
          recompute: true, cancel: false, RequestTone.Caution);
  }

  [Fact]
  public void ReadingTheResult() {
    TcmSession session = WithStatus("done", HasResult);
    Check(Section(session), "reading result",
          "Hermes: done, reading the result…",
          recompute: false, cancel: true, warning: session.Problem);
    Assert.StartsWith("Cannot read Hermes' result: ", session.Problem);
  }

  [Fact]
  public void AWholePlan() {
    RequestSection section =
        Done(Burn + ", " + Miss + ", \"target\": \"Venus\"");
    Check(section, "correction ready", null, recompute: true, cancel: false);
    Assert.Equal(rows_, Rows(section));
  }

  // As Talaria before 0.26 could ask for: shown as any other.
  [Fact]
  public void AResultOfTheNextManoeuvreOnly() {
    RequestSection section = Done(
        "\"scope\": \"next\", \"plan_rest\": 2, " + Burn + ", " + Miss +
            ", \"target\": \"Venus\"");
    Check(section, "correction ready", null, recompute: true, cancel: false);
    Assert.Equal(rows_, Rows(section));
  }

  [Theory]
  // Not asked for, and missing from an older Hermes.
  [InlineData(false, "", null)]
  [InlineData(true, "\"exact\": true", null)]
  [InlineData(true, "", "Hermes may have moved the TCM (update Hermes).")]
  [InlineData(true, null, "Hermes may have moved the TCM (update Hermes).")]
  public void WarnsWhenHermesIgnoresExact(bool exact, string summary,
                                          string warning) {
    WriteResult(summary);
    WriteStatus("done", HasResult);
    var session = new TcmSession("r1", sent_, exact: exact);
    session.Poll(folder_.Path, sent_.AddSeconds(1));
    Assert.Equal(warning, Section(session).Warning);
  }

  [Fact]
  public void APastManoeuvre() {
    Assert.Equal(new[] {"TCM → flyby 1: Δv 1.85 m/s, already past !"},
                 Rows(Done(Burn, now: Ignition)));
  }

  [Theory]
  [InlineData(Burn, new[] {"TCM → flyby 1: Δv 1.85 m/s, in 3 h 10 min"})]
  [InlineData(Miss, new[] {"Miss: 12 km (without it 4 310 km)"})]
  [InlineData("\"miss_after_m\": 800, \"target\": \"Venus\"",
              new[] {"Miss at Venus: 800 m"})]
  [InlineData("\"tcm_dv_m_s\": 1.85", new[] {"TCM: Δv 1.85 m/s"})]
  [InlineData("\"tcm_time\": 580000000", new[] {"TCM: in 3 h 10 min"})]
  public void PartOfASummary(string summary, string[] rows) {
    RequestSection section = Done(summary);
    Check(section, "correction ready", null, recompute: true, cancel: false);
    Assert.Equal(rows, Rows(section));
  }

  [Theory]
  [InlineData(null)]
  [InlineData("")]
  [InlineData("\"miss_before_m\": 4310000")]
  public void WithoutASummary(string summary) {
    RequestSection section = Done(summary);
    Check(section, "correction ready", "3 manoeuvres",
          recompute: true, cancel: false);
    Assert.Empty(section.Rows);
  }

  [Fact]
  public void FailedInHermes() {
    RequestSection section = Section(
        WithStatus("error", ", \"message\": \"No mission result is open.\""));
    Check(section, "failed", "Hermes: failed.", recompute: true, cancel: false,
          RequestTone.Bad);
    Assert.Equal("No mission result is open.", section.Message);
  }

  [Fact]
  public void CancelledByHermes() {
    Check(Section(WithStatus("cancelled")), "cancelled", "Hermes: cancelled.",
          recompute: true, cancel: false);
  }

  [Fact]
  public void AResultThatCannotBeUsed() {
    WriteResult(null, id: "r0");
    Check(Section(WithStatus("done", HasResult)), "failed",
          "Hermes' result cannot be used: Hermes' result is for request r0, " +
          "not r1. A new request can be sent.",
          recompute: true, cancel: false, RequestTone.Bad);

    folder_.Write("result_r1.json", "{\"format\": \"talaria.request\"}");
    TcmSession session = Polled();
    Assert.False(session.ResultFailure.StartsWith("Cannot read"));
    Assert.Equal("Hermes' result cannot be used: " +
                 session.ResultFailure.TrimEnd('.') +
                 ". A new request can be sent.",
                 Section(session).Text);
  }

  [Fact]
  public void AStatusThatCannotBeRead() {
    const string problem = "Cannot read Hermes' status: status.state: " +
                           "unknown state 'asleep'";
    Check(Section(WithStatus("asleep")), "waiting",
          "Waiting for Hermes to pick up the request…",
          recompute: false, cancel: true, warning: problem);
    TcmSession session = WithStatus("queued");
    WriteStatus("asleep");
    session.Poll(folder_.Path, sent_.AddSeconds(2));
    Check(Section(session), "queued", "Hermes: queued",
          recompute: false, cancel: true, warning: problem);
  }

  // Bound by reference: another object only after a change.

  [Fact]
  public void TheSameObjectUntilAChange() {
    TcmSession session = WithStatus("running", ", \"progress\": 0.5");
    RequestSection section = Section(session);
    session.Poll(folder_.Path, sent_.AddSeconds(2));
    Assert.Same(section, section.Updated(Section(session)));
    WriteStatus("running", ", \"progress\": 0.6");
    session.Poll(folder_.Path, sent_.AddSeconds(3));
    RequestSection next = Section(session);
    Assert.Same(next, section.Updated(next));
    Cancel(session);
    Assert.NotSame(next, next.Updated(Section(session)));
  }

  [Fact]
  public void AnotherObjectForAnotherRequest() {
    RequestSection section = Section(Polled());
    RequestSection next = Section(new TcmSession("r2", sent_));
    Assert.Equal(section.Text, next.Text);
    Assert.Same(next, section.Updated(next));
    Assert.Equal("r1", section.RequestId);
    Assert.Equal("r2", next.RequestId);
    Assert.Null(Section(null).RequestId);
  }

  [Fact]
  public void AnotherObjectForAnotherMinute() {
    RequestSection section = Done(Burn);
    TcmSession session = Polled();
    Assert.Same(section, section.Updated(Section(session, Now + 0.4)));
    RequestSection next = section.Updated(Section(session, Now + 60));
    Assert.Equal(new[] {"TCM → flyby 1: Δv 1.85 m/s, in 3 h 09 min"},
                 Rows(next));
    Assert.NotSame(next, next.Updated(Section(session, Ignition + 1)));
  }

  [Theory]
  [InlineData(3600, "Correction requested (in 1 h 00 min).")]
  [InlineData(95400, "Correction requested (in 1 d 2 h 30 min).")]
  public void Requested(double delay, string expected) {
    Assert.Equal(expected, RequestTexts.Requested(delay));
  }

  private readonly LinkFolder folder_ = new LinkFolder();
}

}  // namespace Talaria.Tests

using System;
using System.IO;
using System.Linq;
using System.Text;
using Xunit;

namespace Talaria.Tests {

public class LinkStatusTest {
  private static string Status(string state, string extra = "") =>
      "{\"format\": \"talaria.status\", \"version\": 1, " +
      "\"id\": \"r1\", \"state\": \"" + state + "\"" + extra + "}";

  [Fact]
  public void ParsesRunning() {
    LinkStatus s = LinkStatus.Parse(
        Status("running", ", \"message\": \"TCM leg 1\", \"progress\": 0.25"));
    Assert.Equal("r1", s.Id);
    Assert.Equal(LinkStatus.Running, s.State);
    Assert.Equal("TCM leg 1", s.Message);
    Assert.Equal(0.25, s.Progress);
    Assert.False(s.Finished);
  }

  [Fact]
  public void ParsesDoneWithItsResult() {
    LinkStatus s = LinkStatus.Parse(
        Status("done", ", \"result\": \"result_r1.json\""));
    Assert.True(s.Finished);
    Assert.Equal("result_r1.json", s.Result);
    Assert.Equal("", s.Message);
  }

  [Theory]
  [InlineData("{\"format\": \"talaria.plan\", \"version\": 1, " +
              "\"id\": \"r1\", \"state\": \"done\"}", "format")]
  [InlineData("{\"format\": \"talaria.status\", \"version\": 2, " +
              "\"id\": \"r1\", \"state\": \"done\"}", "version")]
  [InlineData("{\"format\": \"talaria.status\", \"version\": 1, " +
              "\"id\": \"r1\", \"state\": \"sleeping\"}", "unknown state")]
  [InlineData("{\"format\": \"talaria.status\", \"version\": 1, " +
              "\"id\": \"r1\", \"state\": \"done\"}", "result")]
  public void RejectsInvalidStatuses(string json, string expected) {
    var e = Assert.Throws<FormatException>(() => LinkStatus.Parse(json));
    Assert.Contains(expected, e.Message);
  }
}

public class CorrectionDelayTest {
  [Theory]
  [InlineData("0", "1", "0", 1.0)]
  [InlineData("1", "2", "30", 26.5)]
  [InlineData("", "", "45", 0.75)]
  [InlineData(" 2 ", "", "", 48.0)]
  [InlineData("0", "1.5", "0", 1.5)]
  public void AddsDaysHoursAndMinutes(string days, string hours,
                                      string minutes, double expected) {
    double? total = CorrectionDelay.Hours(days, hours, minutes,
                                          out string error);
    Assert.Null(error);
    Assert.Equal(expected, total.Value, 12);
  }

  [Theory]
  [InlineData("0", "0", "0", "enter a time after now")]
  [InlineData("", "", "", "enter a time after now")]
  [InlineData("1", "-1", "0", "hours must be a non-negative number, not '-1'")]
  [InlineData("x", "1", "0", "days must be a non-negative number, not 'x'")]
  [InlineData("0", "1", "1,5", "minutes must be a non-negative number")]
  public void RejectsInvalidDelays(string days, string hours, string minutes,
                                   string expected) {
    Assert.Null(CorrectionDelay.Hours(days, hours, minutes,
                                      out string error));
    Assert.Contains(expected, error);
  }

  [Theory]
  [InlineData(null, true)]
  [InlineData(" ", true)]
  [InlineData(" 1.5 ", true)]
  [InlineData("0", true)]
  [InlineData("-1", false)]
  [InlineData("1,5", false)]
  [InlineData("NaN", false)]
  [InlineData("1 h", false)]
  public void SaysWhetherAFieldCanBeRead(string text, bool readable) {
    Assert.Equal(readable, CorrectionDelay.IsReadable(text));
  }

  [Fact]
  public void RejectsADelayBeyondThePlanLimit() {
    Assert.Null(CorrectionDelay.Hours("1e9", "", "", out string error));
    Assert.Equal("Correction delay: too long.", error);
    Assert.Equal(24000.0,
                 CorrectionDelay.Hours("1000", "", "", out error).Value);
    Assert.Null(error);
  }
}

public class TcmSessionTest : IDisposable {
  public TcmSessionTest() {
    directory_ = Path.Combine(Path.GetTempPath(),
                              "talaria_tcm_" + Guid.NewGuid());
    Directory.CreateDirectory(directory_);
  }

  public void Dispose() => Directory.Delete(directory_, recursive: true);

  private void WriteFile(string name, string text) =>
      File.WriteAllText(Path.Combine(directory_, name), text,
                        new UTF8Encoding(false));

  private void WriteStatus(string state, string extra = "",
                           string id = "r1") =>
      WriteFile("status_r1.json",
                "{\"format\": \"talaria.status\", \"version\": 1, " +
                $"\"id\": \"{id}\", \"state\": \"{state}\"{extra}}}");

  private static string ResultJson(string request_id, string scope = "") =>
      HermesPlanTest.Example().Replace(
          "\"format\": \"talaria.plan\",",
          "\"format\": \"talaria.plan\", \"request_id\": \"" + request_id +
          "\", \"summary\": {" + scope +
          "\"phase\": \"cruise\", \"tcm_time\": 580000000," +
          " \"tcm_dv_m_s\": 3.43, \"target\": \"Venus\"," +
          " \"miss_before_m\": 1234000, \"miss_after_m\": 800},");

  private static readonly DateTime sent_ =
      new DateTime(2026, 9, 30, 20, 0, 0, DateTimeKind.Utc);

  // What the window says about the request.
  private static RequestSection Section(TcmSession session,
                                        double game_now = 0) =>
      RequestSection.Of(CorrectionRequest.From(session, game_now),
                        ActionStates.ForRecompute(null, session),
                        ActionStates.ForCancel(session));

  [Fact]
  public void KeepsWhetherTheExactTimeWasAskedFor() {
    Assert.False(new TcmSession("r1", sent_).Exact);
    Assert.True(new TcmSession("r1", sent_, exact: true).Exact);
  }

  [Fact]
  public void WaitsThenReportsThatHermesDoesNotAnswer() {
    var session = new TcmSession("r1", sent_);
    session.Poll(directory_, sent_.AddSeconds(5));
    Assert.True(session.Active);
    Assert.False(session.Replaceable);
    Assert.Null(session.Problem);
    Assert.StartsWith("Waiting", Section(session).Text);
    session.Poll(directory_, sent_.AddSeconds(20));
    Assert.True(session.Active);
    Assert.True(session.Unanswered);
    Assert.True(session.Replaceable);
    Assert.Contains("has not picked up", session.Problem);
    // Hermes starts late: the session carries on.
    WriteStatus("running", ", \"progress\": 0.5");
    session.Poll(directory_, sent_.AddSeconds(21));
    Assert.Null(session.Problem);
    Assert.False(session.Replaceable);
    RequestSection section = Section(session);
    Assert.Equal("Hermes: computing", section.Text);
    Assert.Equal("50 %", section.ProgressText);
  }

  [Fact]
  public void CancelledBeforePickupIsReplaceableAtOnce() {
    var session = new TcmSession("r1", sent_);
    session.Poll(directory_, sent_.AddSeconds(2));
    session.Cancel(directory_, sent_.AddSeconds(3));
    Assert.True(session.Active);
    Assert.True(session.Replaceable);
    Assert.Equal("Cancelled before Hermes picked up the request.",
                 Section(session).Text);
    // Hermes picks it up late and confirms.
    WriteStatus("cancelled");
    session.Poll(directory_, sent_.AddSeconds(4));
    Assert.False(session.Active);
    Assert.False(session.Unanswered);
    Assert.True(session.Replaceable);
  }

  [Fact]
  public void CancelWithoutConfirmationIsReplaceableAfterTheTimeout() {
    var session = new TcmSession("r1", sent_);
    WriteStatus("running");
    session.Poll(directory_, sent_.AddSeconds(1));
    session.Cancel(directory_, sent_.AddSeconds(10));
    Assert.False(session.Replaceable);
    Assert.Equal("Cancelling…", Section(session).Text);
    // Hermes was closed while computing: no "cancelled" status comes.
    session.Poll(directory_, sent_.AddSeconds(20));
    Assert.False(session.Replaceable);
    session.Poll(directory_, sent_.AddSeconds(26));
    Assert.True(session.Active);
    Assert.True(session.Replaceable);
    Assert.Contains("has not confirmed the cancellation",
                    Section(session).Text);
  }

  [Fact]
  public void RunningWithoutCancelIsNotReplaceable() {
    var session = new TcmSession("r1", sent_);
    WriteStatus("running");
    session.Poll(directory_, sent_.AddHours(1));
    Assert.False(session.Replaceable);
  }

  [Fact]
  public void ReadsTheResultWhenDone() {
    var session = new TcmSession("r1", sent_);
    WriteFile("result_r1.json", ResultJson("r1"));
    WriteStatus("done", ", \"result\": \"result_r1.json\"");
    session.Poll(directory_, sent_.AddSeconds(30));
    Assert.False(session.Active);
    Assert.NotNull(session.Result);
    Assert.Equal(3, session.Result.Manoeuvres.Count);
    TcmSummary s = session.Result.Summary;
    Assert.Equal("cruise", s.Phase);
    Assert.Equal(3.43, s.TcmDeltaV);
    Assert.Equal(800, s.MissAfterMetres);
    RequestSection section = Section(session, 580000000 - 3600);
    Assert.Equal("correction ready", section.Header);
    Assert.Equal(new[] {"TCM", "Miss at Venus"},
                 section.Rows.Select(row => row.Label));
    Assert.Equal("Δv 3.43 m/s, in 1 h 00 min", section.Rows[0].Value.Text);
    Assert.Equal(Format.LongDistance(800), section.Rows[1].Value.Text);
    Assert.Equal($"(without it {Format.LongDistance(1234000)})",
                 section.Rows[1].Value.Note);
  }

  [Fact]
  public void ReadsAResultOfTheNextManoeuvreOnly() {
    var session = new TcmSession("r1", sent_);
    WriteFile("result_r1.json", ResultJson("r1", "\"scope\": \"next\", "));
    WriteStatus("done", ", \"result\": \"result_r1.json\"");
    session.Poll(directory_, sent_.AddSeconds(30));
    Assert.True(session.Result.IsNextOnly);
    Assert.Equal("Hermes: next manoeuvre ready.",
                 RequestTexts.Ready(session.Result));
    RequestSection section = Section(session, 580000000 - 3600);
    Assert.StartsWith("Δv 3.43 m/s,", section.Rows[0].Value.Text);
  }

  [Fact]
  public void NamesTheFirstManoeuvreAndTheRestOfThePlan() {
    var session = new TcmSession("r1", sent_);
    WriteFile("result_r1.json",
              ResultJson("r1", "\"scope\": \"next\", \"first_name\": " +
                               "\"Escape burn\", \"plan_rest\": 2, "));
    WriteStatus("done", ", \"result\": \"result_r1.json\"");
    session.Poll(directory_, sent_.AddSeconds(30));
    TcmSummary s = session.Result.Summary;
    Assert.Equal("Escape burn", s.FirstName);
    Assert.Equal(2, s.PlanRest);
    RequestSection section = Section(session, 580000000 - 3600);
    Assert.Equal("Escape burn", section.Rows[0].Label);
  }

  [Fact]
  public void LeavesOutAnEmptyRestOfThePlan() {
    var session = new TcmSession("r1", sent_);
    WriteFile("result_r1.json",
              ResultJson("r1", "\"scope\": \"next\", \"first_name\": " +
                               "\"TCM → flyby 1\", \"plan_rest\": 0, "));
    WriteStatus("done", ", \"result\": \"result_r1.json\"");
    session.Poll(directory_, sent_.AddSeconds(30));
    RequestSection section = Section(session, 580000000 - 3600);
    Assert.Equal(0, session.Result.Summary.PlanRest);
    Assert.Equal("TCM → flyby 1", section.Rows[0].Label);
    Assert.Null(section.Warning);
  }

  [Fact]
  public void RejectsAFractionalPlanRest() {
    var session = new TcmSession("r1", sent_);
    WriteFile("result_r1.json",
              ResultJson("r1", "\"plan_rest\": 1.5, "));
    WriteStatus("done", ", \"result\": \"result_r1.json\"");
    session.Poll(directory_, sent_.AddSeconds(30));
    Assert.Null(session.Result);
    Assert.Contains("plan.summary.plan_rest: must be a non-negative integer",
                    session.Problem);
  }

  [Fact]
  public void RetriesAResultThatCannotBeReadYet() {
    var session = new TcmSession("r1", sent_);
    WriteStatus("done", ", \"result\": \"result_r1.json\"");
    session.Poll(directory_, sent_);
    Assert.True(session.Active);
    Assert.Contains("Cannot read Hermes' result", session.Problem);
    WriteFile("result_r1.json", ResultJson("r1"));
    session.Poll(directory_, sent_);
    Assert.NotNull(session.Result);
    Assert.Null(session.Problem);
  }

  [Fact]
  public void IgnoresFilesOfOtherRequests() {
    var session = new TcmSession("r1", sent_);
    WriteStatus("running", id: "r0");
    session.Poll(directory_, sent_);
    Assert.Null(session.Status);
    Assert.Contains("request r0", session.Problem);

    WriteStatus("done", ", \"result\": \"result_r1.json\"");
    WriteFile("result_r1.json", ResultJson("r0"));
    session.Poll(directory_, sent_);
    Assert.Null(session.Result);
    Assert.Contains("result is for request r0", session.Problem);
  }

  private TcmSession PollDone(string result_name) {
    var session = new TcmSession("r1", sent_);
    WriteStatus("done", $", \"result\": \"{result_name}\"");
    session.Poll(directory_, sent_.AddSeconds(30));
    return session;
  }

  private static void AssertFailed(TcmSession session) {
    Assert.True(session.ResultFailed);
    Assert.False(session.Active);
    Assert.True(session.Replaceable);
    Assert.Null(session.Result);
    Assert.Contains("cannot be used", Section(session).Text);
  }

  [Fact]
  public void AResultThatDoesNotParseEndsTheSession() {
    WriteFile("result_r1.json", "{not json");
    AssertFailed(PollDone("result_r1.json"));
    WriteFile("result_r1.json",
              ResultJson("r1").Replace("talaria.plan", "other"));
    AssertFailed(PollDone("result_r1.json"));
  }

  [Fact]
  public void AResultForAnotherRequestEndsTheSession() {
    WriteFile("result_r1.json", ResultJson("r0"));
    AssertFailed(PollDone("result_r1.json"));
  }

  [Fact]
  public void AMissingResultIsRetried() {
    TcmSession session = PollDone("result_r1.json");
    Assert.True(session.Active);
    Assert.False(session.ResultFailed);
    WriteFile("result_r1.json", ResultJson("r1"));
    session.Poll(directory_, sent_.AddSeconds(31));
    Assert.NotNull(session.Result);
  }

  [Fact]
  public void AnIllegalResultNameEndsTheSession() {
    AssertFailed(PollDone("a|b.json"));
  }

  [Fact]
  public void StopsOnErrorWithHermesMessage() {
    var session = new TcmSession("r1", sent_);
    WriteStatus("error", ", \"message\": \"No mission result is open.\"");
    session.Poll(directory_, sent_);
    Assert.False(session.Active);
    Assert.Null(session.Result);
    RequestSection section = Section(session);
    Assert.Equal(RequestTexts.Failed, section.Text);
    Assert.Equal("No mission result is open.", section.Message);
  }

  [Fact]
  public void WritesACancelRequest() {
    var session = new TcmSession("r1", sent_);
    session.Cancel(directory_, sent_);
    Assert.True(session.CancelRequested);
    Assert.Equal(new[] {Path.Combine(directory_, "cancel_r1.json")},
                 Directory.GetFiles(directory_));
    Assert.Equal("r1",
                 ((System.Collections.Generic.Dictionary<string, object>)
                      JsonReader.Parse(File.ReadAllText(
                          Path.Combine(directory_, "cancel_r1.json"))))["id"]);
    WriteStatus("cancelled");
    session.Poll(directory_, sent_);
    Assert.False(session.Active);
    Assert.Equal(RequestTexts.Cancelled, Section(session).Text);
  }

  private readonly string directory_;
}

}  // namespace Talaria.Tests

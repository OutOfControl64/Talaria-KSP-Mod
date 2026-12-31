using System;
using System.Collections.Generic;
using System.IO;
using Xunit;

namespace Talaria.Tests {

public class QueryResponderTest : IDisposable {
  private static readonly DateTime now_ =
      new DateTime(2026, 10, 5, 10, 15, 10, DateTimeKind.Utc);

  private readonly string directory_ = Path.Combine(
      Path.GetTempPath(), "talaria_responder_" + Guid.NewGuid().ToString("N"));
  private readonly List<string> log_ = new List<string>();
  private readonly QueryResponder responder_;

  public QueryResponderTest() {
    Directory.CreateDirectory(directory_);
    responder_ = new QueryResponder(
        directory_, "0.15.5", m => log_.Add("I " + m),
        m => log_.Add("W " + m), m => log_.Add("E " + m));
  }

  public void Dispose() {
    Directory.Delete(directory_, recursive: true);
  }

  private void WriteQuery(string id, string kind = "state") =>
      File.WriteAllText(
          Path.Combine(directory_, $"query_{id}.json"),
          "{\"format\": \"hermes.query\", \"version\": 1, \"kind\": \"" +
          kind + "\", \"id\": \"" + id +
          "\", \"created_utc\": \"2026-10-05T10:15:00Z\"}");

  private bool Exists(string name) =>
      File.Exists(Path.Combine(directory_, name));

  private string ReplyMessage(string id) =>
      (string)((Dictionary<string, object>)JsonReader.Parse(File.ReadAllText(
          Path.Combine(directory_, $"reply_{id}.json"))))["message"];

  private static StateRequest State() =>
      new StateRequest {
          Id = "new-id",
          VesselName = "Probe",
          Vessel = new RelativeState {Centre = "Earth"},
      };

  [Fact]
  public void AnswersWithTheStateUnderTheQueryId() {
    WriteQuery("q1");
    string sent = responder_.Poll(now_, () => null, State);
    Assert.True(Exists("request_q1.json"));
    Assert.False(Exists("request_new-id.json"));
    Assert.StartsWith("State of Probe sent to Hermes", sent);
    // Answered once.
    int reads = 0;
    Assert.Null(responder_.Poll(now_, () => null, () => {
      ++reads;
      return State();
    }));
    Assert.Equal(0, reads);
  }

  [Fact]
  public void RepliesWithTheRefusalWithoutReadingTheState() {
    WriteQuery("q1");
    responder_.Poll(now_, () => "Talaria is in safe mode.",
                    () => throw new InvalidOperationException());
    Assert.Equal("Talaria is in safe mode.", ReplyMessage("q1"));
    Assert.False(Exists("request_q1.json"));
  }

  [Fact]
  public void RepliesToAnUnknownKindOrAnUnknownVessel() {
    WriteQuery("q1", kind: "orbit");
    WriteQuery("q2");
    responder_.Poll(now_, () => null, () => null);
    Assert.Equal("Unsupported query kind \"orbit\".", ReplyMessage("q1"));
    Assert.Equal(Messages.NoVessel, ReplyMessage("q2"));
  }

  [Fact]
  public void RetriesAfterAnIOError() {
    WriteQuery("q1");
    Assert.Null(responder_.Poll(
        now_, () => null, () => throw new IOException("disk full")));
    Assert.False(Exists("request_q1.json"));
    Assert.Contains(log_, l => l.StartsWith("W ") && l.Contains("retrying"));
    Assert.Null(responder_.StoppedBecause);
    responder_.Poll(now_.AddSeconds(1), () => null, State);
    Assert.True(Exists("request_q1.json"));
  }

  [Fact]
  public void AnotherExceptionStopsTheAnswersWithTheState() {
    WriteQuery("q1");
    responder_.Poll(now_, () => null,
                    () => throw new InvalidOperationException("boom"));
    Assert.Equal("boom", responder_.StoppedBecause);
    Assert.StartsWith("Failed: boom", ReplyMessage("q1"));
    Assert.Contains(log_, l => l.StartsWith("E "));
    // Later queries are refused without reading the state.
    WriteQuery("q2");
    responder_.Poll(now_, () => null,
                    () => throw new InvalidOperationException("again"));
    Assert.Contains("stopped answering queries after an error (boom)",
                    ReplyMessage("q2"));
  }
}

}  // namespace Talaria.Tests

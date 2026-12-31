using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Xunit;

namespace Talaria.Tests {

public class HermesQueryTest : IDisposable {
  private static readonly DateTime now_ =
      new DateTime(2026, 10, 5, 10, 15, 10, DateTimeKind.Utc);

  private readonly string directory_ = Path.Combine(
      Path.GetTempPath(), "talaria_query_" + Guid.NewGuid().ToString("N"));

  public HermesQueryTest() {
    Directory.CreateDirectory(directory_);
  }

  public void Dispose() {
    Directory.Delete(directory_, recursive: true);
  }

  private static string Query(string id, string created = null,
                              string kind = "state",
                              string format = "hermes.query",
                              int version = 1) =>
      "{\"format\": \"" + format + "\", \"version\": " + version +
      ", \"kind\": \"" + kind + "\", \"id\": \"" + id + "\"" +
      (created != null ? ", \"created_utc\": \"" + created + "\"" : "") +
      ", \"hermes_version\": \"0.24.0\"}";

  private void WriteQuery(string id, string json) =>
      File.WriteAllText(Path.Combine(directory_, $"query_{id}.json"), json);

  [Fact]
  public void ParsesAQuery() {
    HermesQuery query = HermesQuery.Parse(
        Query("20261005T101500Z-1a2b3c", "2026-10-05T10:15:00Z"),
        file_time_utc: DateTime.MinValue);
    Assert.Equal("20261005T101500Z-1a2b3c", query.Id);
    Assert.Equal("state", query.Kind);
    Assert.Equal(new DateTime(2026, 10, 5, 10, 15, 0, DateTimeKind.Utc),
                 query.CreatedUtc);
    Assert.Equal(DateTimeKind.Utc, query.CreatedUtc.Kind);
  }

  [Fact]
  public void RejectsAnotherFormatOrVersion() {
    Assert.Throws<FormatException>(
        () => HermesQuery.Parse(Query("a", format: "talaria.request"),
                                now_));
    Assert.Throws<FormatException>(
        () => HermesQuery.Parse(Query("a", version: 2), now_));
    Assert.Throws<FormatException>(() => HermesQuery.Parse("[]", now_));
  }

  [Fact]
  public void WithoutCreatedUtcTakesTheFileTime() {
    HermesQuery query = HermesQuery.Parse(Query("a"), now_);
    Assert.Equal(now_, query.CreatedUtc);
  }

  [Fact]
  public void ReturnsEachQueryOnceOldestFirst() {
    WriteQuery("b", Query("b", "2026-10-05T10:15:05Z"));
    WriteQuery("a", Query("a", "2026-10-05T10:15:00Z"));
    var handled = new HashSet<string>();
    var pending = HermesQuery.Pending(directory_, handled, now_);
    Assert.Equal(new[] {"a", "b"}, pending.Select(p => p.id));
    Assert.All(pending, p => Assert.Null(p.error));
    Assert.Equal("state", pending[0].query.Kind);
    Assert.Empty(HermesQuery.Pending(directory_, handled, now_));
  }

  [Fact]
  public void SkipsTemporaryAnsweredAndOldQueries() {
    File.WriteAllText(Path.Combine(directory_, "query_t.json.123.tmp"),
                      Query("t", "2026-10-05T10:15:00Z"));
    WriteQuery("r", Query("r", "2026-10-05T10:15:00Z"));
    File.WriteAllText(Path.Combine(directory_, "request_r.json"), "{}");
    WriteQuery("e", Query("e", "2026-10-05T10:15:00Z"));
    File.WriteAllText(Path.Combine(directory_, "reply_e.json"), "{}");
    WriteQuery("old", Query("old", "2026-10-05T10:14:00Z"));
    WriteQuery("new", Query("new", "2026-10-05T10:14:30Z"));
    var pending =
        HermesQuery.Pending(directory_, new HashSet<string>(), now_);
    Assert.Equal(new[] {"new"}, pending.Select(p => p.id));
  }

  [Fact]
  public void LeavesALockedFileForTheNextCall() {
    WriteQuery("a", Query("a", "2026-10-05T10:15:00Z"));
    var handled = new HashSet<string>();
    using (new FileStream(Path.Combine(directory_, "query_a.json"),
                          FileMode.Open, FileAccess.Read, FileShare.None)) {
      Assert.Empty(HermesQuery.Pending(directory_, handled, now_));
    }
    Assert.Equal(new[] {"a"},
                 HermesQuery.Pending(directory_, handled, now_)
                     .Select(p => p.id));
  }

  [Fact]
  public void ReturnsABadQueryAsAnError() {
    WriteQuery("v", Query("v", "2026-10-05T10:15:00Z", version: 2));
    WriteQuery("x", "not json");
    WriteQuery("m", Query("other", "2026-10-05T10:15:00Z"));
    // Without a readable created_utc the file time decides the age.
    var pending = HermesQuery.Pending(directory_, new HashSet<string>(),
                                      DateTime.UtcNow);
    Assert.Equal(new[] {"m", "v", "x"},
                 pending.Select(p => p.id).OrderBy(id => id));
    Assert.All(pending, p => {
      Assert.Null(p.query);
      Assert.NotNull(p.error);
    });
  }

  [Fact]
  public void ReturnsAnUnknownKindAsAQuery() {
    WriteQuery("k", Query("k", "2026-10-05T10:15:00Z", kind: "plan"));
    var pending =
        HermesQuery.Pending(directory_, new HashSet<string>(), now_);
    Assert.Single(pending);
    Assert.Null(pending[0].error);
    Assert.Equal("plan", pending[0].query.Kind);
  }

  [Fact]
  public void MissingDirectoryHasNoQueries() {
    Assert.Empty(HermesQuery.Pending(Path.Combine(directory_, "missing"),
                                     new HashSet<string>(), now_));
  }

  [Fact]
  public void WritesTheReplyAtomically() {
    var reply = new QueryReply {
        Id = "20261005T101500Z-1a2b3c",
        Message = "No active vessel known to Principia.\nSecond \"line\"",
        CreatedUtc = "2026-10-05T10:15:01Z",
        TalariaVersion = "0.11.0",
    };
    string path = reply.Write(directory_);
    Assert.Equal(Path.Combine(directory_,
                              "reply_20261005T101500Z-1a2b3c.json"),
                 path);
    Assert.Equal(new[] {path}, Directory.GetFiles(directory_));
    var root = (Dictionary<string, object>)JsonReader.Parse(
        File.ReadAllText(path));
    Assert.Equal("talaria.reply", root["format"]);
    Assert.Equal(1.0, root["version"]);
    Assert.Equal("20261005T101500Z-1a2b3c", root["id"]);
    Assert.Equal("error", root["state"]);
    Assert.Equal(reply.Message, root["message"]);
    Assert.Equal("2026-10-05T10:15:01Z", root["created_utc"]);
    Assert.Equal("0.11.0", root["talaria_version"]);
  }

  [Fact]
  public void AnAnsweredQueryIsSkipped() {
    WriteQuery("q", Query("q", "2026-10-05T10:15:00Z"));
    new StateRequest {
        Id = "q", Vessel = new RelativeState {Centre = "Earth"},
    }.Write(directory_);
    Assert.True(File.Exists(Path.Combine(directory_, "request_q.json")));
    Assert.Empty(
        HermesQuery.Pending(directory_, new HashSet<string>(), now_));
  }
}

}  // namespace Talaria.Tests

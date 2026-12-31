using System;
using System.IO;
using Xunit;

namespace Talaria.Tests {

public sealed class OutsidePlanFileTest : IDisposable {
  private readonly LinkFolder folder_ = new LinkFolder();
  private readonly OutsidePlanFile file_;
  private DateTime written_ =
      new DateTime(2026, 10, 15, 12, 0, 0, DateTimeKind.Utc);
  private double now_ = 100;

  public OutsidePlanFileTest() {
    file_ = new OutsidePlanFile(folder_.File("old.json"));
  }

  public void Dispose() => folder_.Dispose();

  // A minute after the last time.
  private void Write(string text) {
    written_ += TimeSpan.FromMinutes(1);
    folder_.Write("old.json", text);
    System.IO.File.SetLastWriteTimeUtc(folder_.File("old.json"), written_);
  }

  private static string Plan(string created) =>
      LinkFolder.Plan("nbody.json", created: created);

  private string Look() {
    now_ += 1.01;
    return file_.Look(now_);
  }

  [Fact]
  public void EachNewPlan() {
    Assert.Null(Look());
    Assert.Null(file_.Plan);
    Write(Plan("2026-10-15T11:00:00Z"));
    Assert.Null(Look());
    LinkPlan first = file_.Plan;
    Assert.NotNull(first);
    Assert.Null(first.CorrectionId);
    Assert.Null(Look());
    Assert.Same(first, file_.Plan);
    Write(Plan("2026-10-15T12:00:00Z"));
    Assert.Null(Look());
    Assert.NotEqual(first.Key, file_.Plan.Key);
    System.IO.File.Delete(folder_.File("old.json"));
    Assert.Null(Look());
    Assert.Null(file_.Plan);
  }

  [Fact]
  public void OnceASecond() {
    Look();
    Write(Plan("2026-10-15T11:00:00Z"));
    file_.Look(now_ + 0.9);
    Assert.Null(file_.Plan);
    file_.Look(now_ + 1.1);
    Assert.NotNull(file_.Plan);
  }

  [Fact]
  public void ABrokenFileIsReportedOnceForEachWriteTime() {
    Write(Plan("2026-10-15T11:00:00Z"));
    Look();
    LinkPlan before = file_.Plan;
    for (int i = 0; i < 2; ++i) {
      Write("{");
      Assert.NotNull(Look());
      Assert.Null(Look());
      Assert.Null(Look());
      Assert.Same(before, file_.Plan);
    }
  }

  [Fact]
  public void ALockedFileIsTriedAgain() {
    Write(Plan("2026-10-15T11:00:00Z"));
    using (folder_.LockForAll("old.json")) {
      Assert.NotNull(Look());
      Assert.Null(Look());
    }
    Assert.Null(Look());
    Assert.NotNull(file_.Plan);
  }
}

}  // namespace Talaria.Tests

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Xunit;

namespace Talaria.Tests {

// A link folder of its own for each test, with made-up files.
public sealed class LinkFolder : IDisposable {
  public const string Vessel = "96616226-8c66-48cd-94d3-127b20d23448";
  public const string OtherVessel = "15109a32-0000-48cd-94d3-127b20d23448";

  public LinkFolder() {
    Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(),
                                  "talaria-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(Path);
  }

  public string Path { get; }

  public void Dispose() => Directory.Delete(Path, recursive: true);

  // Ids in the order of `minute`.
  public static string Id(int minute) =>
      $"20261015T{10 + minute / 60:D2}{minute % 60:D2}00Z-0a1b2c";

  public string File(string name) => System.IO.Path.Combine(Path, name);

  // The names of the files, sorted.
  public string[] Names() =>
      Directory.GetFiles(Path).Select(System.IO.Path.GetFileName)
               .OrderBy(n => n, StringComparer.Ordinal).ToArray();

  public string[] NamesOf(string id) =>
      Names().Where(n => n.Contains(id)).ToArray();

  // Every file a second after the one before: the tests write files of the
  // same size faster than the clock of the file system ticks.
  public void Write(string name, string text) {
    System.IO.File.WriteAllText(File(name), text);
    written_ = written_.AddSeconds(1);
    System.IO.File.SetLastWriteTimeUtc(File(name), written_);
  }

  public void Request(string id, string vessel = Vessel, string kind = "tcm",
                      double time = 1000) =>
      Write($"request_{id}.json",
            "{\"format\": \"talaria.request\", \"version\": 1, \"kind\": \"" +
            kind + "\", " + Json.Field("id", id) + ", " +
            Json.Field("time", time) + ", \"vessel\": {\"name\": \"V\", " +
            Json.Field("guid", vessel) + "}}");

  // A manoeuvre for Plan.
  public static string Burn(string name, double time,
                            string origin = "recomputed") =>
      "{" + Json.Field("name", name) + ", " + Json.Field("time", time) + ", " +
      Json.Field("origin", origin) + ", \"frame\": {\"type\": " +
      "\"body_centred_non_rotating\", \"centre\": \"Sun\"}, " +
      "\"tnb_m_s\": [1, 0, 0]}";

  public static string Plan(string source, string extra = "",
                            string created = "2026-10-15T12:00:00Z",
                            params string[] burns) =>
      "{\"format\": \"talaria.plan\", \"version\": 1, " +
      "\"mission\": \"Mercury 1969\", " +
      (source == null ? "" : Json.Field("source", source) + ", ") +
      Json.Field("created_utc", created) + ", " + extra +
      "\"maneuvers\": [" +
      string.Join(", ", burns.Length > 0 ? burns
                                         : new[] {Burn("TCM", 5000)}) + "]}";

  public void Result(string id, string source, string extra = "",
                     string created = "2026-10-15T12:00:00Z",
                     params string[] burns) =>
      Write($"result_{id}.json",
            Plan(source, Json.Field("request_id", id) + ", " + extra, created,
                 burns));

  // The pair, its status and its cancel_ file.
  public string Correction(int minute, string vessel = Vessel) {
    string id = Id(minute);
    Request(id, vessel, time: 1000 + 60 * minute);
    Result(id, $"correction_1969-10-26_18-{minute % 60:D2}-11.json",
           created: $"2026-10-15T12:{minute % 60:D2}:00Z");
    Write($"status_{id}.json", "{}");
    Write($"cancel_{id}.json", "{}");
    return id;
  }

  // Keeps anyone from deleting the file; it can still be read.
  public FileStream Lock(string name) =>
      new FileStream(File(name), FileMode.Open, FileAccess.Read,
                     FileShare.Read);

  // Not even to be read.
  public FileStream LockForAll(string name) =>
      new FileStream(File(name), FileMode.Open, FileAccess.Read,
                     FileShare.None);

  public LinkPlans Plans(string vessel = Vessel) {
    var plans = new LinkPlans(Path);
    plans.Refresh(vessel);
    return plans;
  }

  private DateTime written_ = new DateTime(2026, 10, 15, 12, 0, 0,
                                           DateTimeKind.Utc);
}

public class LinkFilesTest {
  [Fact]
  public void AcceptsTheIdsOfRequests() {
    for (int i = 0; i < 50; ++i) {
      Assert.True(LinkFiles.IsId(StateRequest.NewId(DateTime.UtcNow)));
    }
  }

  [Theory]
  [InlineData(null)]
  [InlineData("")]
  [InlineData(".")]
  [InlineData("*")]
  [InlineData("20261015T214605Z-*")]
  [InlineData("20261015T214605Z-38788")]
  [InlineData("20261015T214605Z-3878845")]
  [InlineData("20261015T214605Z-ABCDEF")]
  [InlineData("20261015t214605z-abcdef")]
  [InlineData("20261015T214605Z-abcdeg")]
  [InlineData("20261015T214605Z-abcde\n")]
  [InlineData("20261015T214605Z-abcdef\n")]
  [InlineData("20261015T214605Z-../..")]
  [InlineData("٢٠261015T214605Z-abcdef")]
  public void RejectsOtherIds(string id) {
    Assert.False(LinkFiles.IsId(id));
  }

  [Theory]
  [InlineData("request_20261015T214605Z-abcdef.json", "20261015T214605Z-abcdef")]
  [InlineData("Request_20261015T214605Z-abcdef.json", null)]
  [InlineData("request_20261015T214605Z-abcdef.JSON", null)]
  [InlineData("request_20261015T214605Z-abcdef.json.tmp", null)]
  [InlineData("request_20261015T214605Z-abcdef (1).json", null)]
  [InlineData("result_20261015T214605Z-abcdef.json", null)]
  [InlineData("request_..json", null)]
  [InlineData("request_.json", null)]
  [InlineData("request_", null)]
  [InlineData("", null)]
  public void FindsIdsInNames(string name, string expected) {
    Assert.Equal(expected, LinkFiles.IdOf(LinkFiles.Request, name));
  }
}

public sealed class LinkPlansTest : IDisposable {
  private readonly LinkFolder folder_ = new LinkFolder();

  public void Dispose() => folder_.Dispose();

  private static string[] Keys(LinkPlans plans) =>
      plans.Plans.Select(p => p.CorrectionId ?? "plan").ToArray();

  [Fact]
  public void ListsTheCorrectionsOfTheVesselNewestFirst() {
    string first = folder_.Correction(1);
    string third = folder_.Correction(3);
    string second = folder_.Correction(2);
    folder_.Correction(4, LinkFolder.OtherVessel);
    LinkPlans plans = folder_.Plans();
    Assert.Equal(new[] {third, second, first}, Keys(plans));
    Assert.Equal(third, plans.Newest.Key);
    Assert.Equal(1000 + 3 * 60, plans.Newest.StateTime);
    // KSP's Guid.ToString() is lower case, but the case does not matter.
    Assert.False(plans.Refresh(LinkFolder.Vessel.ToUpperInvariant()));
    Assert.True(plans.Refresh(LinkFolder.OtherVessel));
    Assert.Equal(new[] {LinkFolder.Id(4)}, Keys(plans));
    Assert.True(plans.Refresh(null));
    Assert.Empty(plans.Plans);
  }

  [Fact]
  public void ListsOnlyWholePairs() {
    folder_.Request(LinkFolder.Id(1));
    folder_.Result(LinkFolder.Id(2), "correction_1969-10-26_18-20-11.json");
    folder_.Request(LinkFolder.Id(3), kind: "state");
    folder_.Result(LinkFolder.Id(3), "correction_1969-10-26_18-20-12.json");
    // A result for another request, as TcmSession refuses it.
    folder_.Request(LinkFolder.Id(4));
    folder_.Write($"result_{LinkFolder.Id(4)}.json", LinkFolder.Plan(
        "correction_1969-10-26_18-20-13.json",
        Json.Field("request_id", LinkFolder.Id(1)) + ", "));
    Assert.Empty(folder_.Plans().Plans);
  }

  [Fact]
  public void SkipsNamesThatOnlyLookLikeRequests() {
    string id = folder_.Correction(1);
    string upper = id.ToUpperInvariant();
    foreach (string bad in new[] {".", upper, id + " (1)", "x" + id}) {
      folder_.Request(bad);
      folder_.Result(bad, "correction_1969-10-26_18-20-11.json");
    }
    // The upper case names are the files of `id` on Windows.
    folder_.Correction(1);
    Directory.CreateDirectory(folder_.File("old"));
    foreach (string name in folder_.NamesOf(id)) {
      File.Copy(folder_.File(name),
                folder_.File("old\\" + name.Replace(id, LinkFolder.Id(2))));
    }
    Directory.CreateDirectory(folder_.File($"request_{LinkFolder.Id(3)}.json"));
    folder_.Result(LinkFolder.Id(3), "correction_1969-10-26_18-20-11.json");
    Assert.Equal(new[] {id}, Keys(folder_.Plans()));
  }

  [Theory]
  [InlineData("")]
  [InlineData("{\"format\": \"talaria.")]
  [InlineData("[]")]
  [InlineData("{\"format\": \"talaria.plan\", \"version\": 2}")]
  public void ABadFileHidesNoOther(string bad) {
    string good = folder_.Correction(1);
    folder_.Correction(2);
    folder_.Correction(3);
    folder_.Write($"request_{LinkFolder.Id(2)}.json", bad);
    folder_.Write($"result_{LinkFolder.Id(3)}.json", bad);
    folder_.Write("plan.json", bad);
    LinkPlans plans = folder_.Plans();
    Assert.Equal(new[] {good}, Keys(plans));
    Assert.Null(plans.PlanFileKey);
    Assert.NotNull(plans.PlanFileProblem);

    // The rest of the file arrives.
    folder_.Correction(3);
    folder_.Write("plan.json", LinkFolder.Plan("nbody.json"));
    Assert.True(ScanNow(plans));
    Assert.Equal(3, plans.Plans.Count);
    Assert.Null(plans.PlanFileProblem);
  }

  [Fact]
  public void TriesALockedFileAgain() {
    string id = folder_.Correction(1);
    folder_.Correction(2);
    LinkPlans plans;
    using (new FileStream(folder_.File($"result_{id}.json"), FileMode.Open,
                          FileAccess.Read, FileShare.None)) {
      plans = folder_.Plans();
      Assert.Equal(new[] {LinkFolder.Id(2)}, Keys(plans));
    }
    Assert.True(plans.Refresh(LinkFolder.Vessel));
    Assert.Equal(new[] {LinkFolder.Id(2), id}, Keys(plans));
  }

  [Fact]
  public void KeepsThePlanWhileItsFileIsLocked() {
    folder_.Write("plan.json", LinkFolder.Plan("nbody.json"));
    LinkPlans plans = folder_.Plans();
    LinkPlan before = plans.Newest;
    folder_.Write("plan.json", LinkFolder.Plan(
        "nbody.json", created: "2026-10-15T13:00:00Z"));
    folder_.Correction(1);
    using (new FileStream(folder_.File("plan.json"), FileMode.Open,
                          FileAccess.Read, FileShare.None)) {
      plans.Refresh(LinkFolder.Vessel);
      Assert.Same(before, plans.Find(before.Key));
    }
    Assert.True(plans.Refresh(LinkFolder.Vessel));
    Assert.Null(plans.Find(before.Key));
    Assert.Equal(2, plans.Plans.Count);
  }

  [Fact]
  public void AMissingFolderIsEmpty() {
    var plans = new LinkPlans(folder_.File("nowhere"));
    Assert.False(plans.Refresh(LinkFolder.Vessel));
    Assert.Empty(plans.Plans);
    Assert.Null(plans.Newest);
    Assert.Equal(0, plans.Delete(LinkFolder.Id(1), null).Deleted);
  }

  [Fact]
  public void ThePlanFileIsAmongTheCorrectionsByItsTime() {
    folder_.Correction(1);
    folder_.Correction(3);
    folder_.Write("plan.json", LinkFolder.Plan(
        "nbody.json", created: "2026-10-15T12:02:00Z"));
    LinkPlans plans = folder_.Plans();
    Assert.Equal(new[] {LinkFolder.Id(3), "plan", LinkFolder.Id(1)},
                 Keys(plans));
    string old_key = plans.PlanFileKey;
    Assert.Null(plans.Find(old_key).Scope);

    // Sent again: another plan, now the newest.
    folder_.Write("plan.json", LinkFolder.Plan(
        "nbody.json", created: "2026-10-15T12:04:00Z"));
    Assert.True(ScanNow(plans));
    Assert.Equal(new[] {"plan", LinkFolder.Id(3), LinkFolder.Id(1)},
                 Keys(plans));
    Assert.NotEqual(old_key, plans.PlanFileKey);
    Assert.Same(plans.Newest, plans.Find(plans.PlanFileKey));
    Assert.Null(plans.Find(old_key));
  }

  // The same result sent with "Send to KSP".
  [Fact]
  public void APlanInBothFilesIsTheCorrection() {
    folder_.Correction(1);
    folder_.Correction(2);
    LinkPlans plans = folder_.Plans();
    folder_.Write("plan.json", LinkFolder.Plan(
        "correction_1969-10-26_18-01-11.json",
        created: "2026-10-15T13:00:00Z"));
    Assert.True(plans.Refresh(LinkFolder.Vessel));
    Assert.Equal(new[] {LinkFolder.Id(2), LinkFolder.Id(1)}, Keys(plans));
    Assert.Equal(LinkFolder.Id(1), plans.Find(plans.PlanFileKey).Key);
    // Not for a vessel without that correction.
    plans.Refresh(LinkFolder.OtherVessel);
    Assert.Equal(new[] {"plan"}, Keys(plans));
    Assert.Equal(CorrectionScope.WholePlan, plans.Newest.Scope);
  }

  [Fact]
  public void PlansWithoutASourceAreNotTheSame() {
    folder_.Request(LinkFolder.Id(1));
    folder_.Result(LinkFolder.Id(1), null);
    folder_.Write("plan.json", LinkFolder.Plan(null));
    Assert.Equal(2, folder_.Plans().Plans.Count);
  }

  [Fact]
  public void ReadsOnlyWhatChanged() {
    for (int i = 1; i <= 5; ++i) {
      folder_.Correction(i);
    }
    folder_.Correction(6, LinkFolder.OtherVessel);
    folder_.Request(LinkFolder.Id(7), kind: "state");
    folder_.Write("plan.json", LinkFolder.Plan("nbody.json"));
    folder_.Write($"result_{LinkFolder.Id(3)}.json", "{");
    LinkPlans plans = folder_.Plans();
    // The request without a result and the other vessel's result are not read.
    Assert.Equal(5 * 2 + 1 + 1, plans.FilesRead);
    LinkPlan[] before = plans.Plans.ToArray();
    for (int i = 0; i < 3 * LinkPlans.CallsPerScan; ++i) {
      Assert.False(plans.Refresh(LinkFolder.Vessel));
    }
    Assert.Equal(12, plans.FilesRead);

    // Another file in the folder: a scan, but nothing to read.
    folder_.Write($"status_{LinkFolder.Id(7)}.json", "{}");
    Assert.False(plans.Refresh(LinkFolder.Vessel));
    Assert.Equal(12, plans.FilesRead);

    folder_.Correction(8);
    Assert.True(plans.Refresh(LinkFolder.Vessel));
    Assert.Equal(14, plans.FilesRead);
    Assert.Equal(before, plans.Plans.Skip(1));
    Assert.Same(before[0], plans.Plans[1]);
  }

  // Writing in place changes neither the folder nor its time.
  [Fact]
  public void FindsAFileChangedInPlace() {
    string id = folder_.Correction(1);
    LinkPlans plans = folder_.Plans();
    LinkPlan before = plans.Newest;
    folder_.Result(id, "correction_1969-10-26_18-20-59_next.json");
    Assert.True(ScanNow(plans));
    Assert.NotSame(before, plans.Newest);
    Assert.Equal(before.Key, plans.Newest.Key);
    Assert.False(ScanNow(plans));
  }

  private static bool ScanNow(LinkPlans plans) {
    bool changed = false;
    for (int i = 0; i < LinkPlans.CallsPerScan; ++i) {
      changed |= plans.Refresh(plans.VesselGuid);
    }
    return changed;
  }
}

public sealed class CorrectionDeletionTest : IDisposable {
  private readonly LinkFolder folder_ = new LinkFolder();

  public void Dispose() => folder_.Dispose();

  private string[] Left(string id) =>
      folder_.NamesOf(id).Select(n => n.Substring(0, n.IndexOf('_')))
             .ToArray();

  [Fact]
  public void DeletesOneCorrection() {
    string id = folder_.Correction(1);
    folder_.Correction(2);
    folder_.Write("plan.json", LinkFolder.Plan("nbody.json"));
    folder_.Write($"query_{id}.json", "{}");
    folder_.Write($"reply_{id}.json", "{}");
    folder_.Write($"request_{id}.json.tmp", "{}");
    LinkPlans plans = folder_.Plans();
    string[] before = folder_.Names();
    DeletionResult result = plans.Delete(id, null);
    Assert.Equal(1, result.Deleted);
    Assert.Empty(result.Stopped);
    Assert.Equal(before.Except(new[] {
                     $"request_{id}.json", $"status_{id}.json",
                     $"cancel_{id}.json", $"result_{id}.json"}),
                 folder_.Names());
    Assert.Null(plans.Find(id));
    Assert.Equal(0, plans.Delete(id, null).Deleted);
  }

  // Hermes reads the vessel's last state from the newest request.
  [Fact]
  public void KeepsTheNewestRequestAndItsStatus() {
    folder_.Correction(1);
    string id = folder_.Correction(2);
    LinkPlans plans = folder_.Plans();
    Assert.Equal(1, plans.Delete(id, null).Deleted);
    Assert.Equal(new[] {"request", "status"}, Left(id));
    Assert.Equal(LinkFolder.Id(1), plans.Newest.Key);
    // The one before it is not the newest request.
    Assert.Equal(1, plans.Delete(LinkFolder.Id(1), null).Deleted);
    Assert.Empty(Left(LinkFolder.Id(1)));
    Assert.Equal(new[] {"request", "status"}, Left(id));
  }

  [Theory]
  [InlineData(LinkFolder.Vessel, "state")]
  [InlineData(LinkFolder.OtherVessel, "tcm")]
  public void TheNewestRequestIsOfAnyVesselAndKind(string vessel,
                                                   string kind) {
    string id = folder_.Correction(1);
    folder_.Request(LinkFolder.Id(2), vessel, kind);
    Assert.Equal(1, folder_.Plans().Delete(id, null).Deleted);
    Assert.Equal(new[] {$"request_{LinkFolder.Id(2)}.json"}, folder_.Names());
  }

  // Also one that cannot be read, or that Hermes would not take.
  [Fact]
  public void TheNewestRequestMayBeUnreadable() {
    string id = folder_.Correction(1);
    folder_.Write($"request_{LinkFolder.Id(2)}.json", "{");
    folder_.Write("request_zzz.json", "{");
    folder_.Plans().Delete(id, null);
    Assert.Equal(new[] {$"request_{LinkFolder.Id(2)}.json",
                        "request_zzz.json"},
                 folder_.Names());
  }

  [Fact]
  public void KeepsEveryFileOfTheRequestInProgress() {
    string id = folder_.Correction(1);
    folder_.Correction(2);
    folder_.Correction(3);
    LinkPlans plans = folder_.Plans();
    DeletionResult result = plans.Delete(id, in_progress: id);
    Assert.Equal(0, result.Deleted);
    Assert.Equal(1, result.InProgress);
    Assert.Equal(1, plans.OldCount(in_progress: id));
    Assert.Equal(
        1, plans.DeleteOld(LinkFolder.Vessel, in_progress: id).Deleted);
    Assert.Equal(4, Left(id).Length);
    Assert.Empty(Left(LinkFolder.Id(2)));
  }

  [Fact]
  public void DeletesInOrderAndStopsAtALockedFile() {
    string[] order = {"request", "status", "cancel", "result"};
    for (int step = 0; step < order.Length; ++step) {
      string id = folder_.Correction(1);
      folder_.Correction(2);
      LinkPlans plans = folder_.Plans();
      using (folder_.Lock($"{order[step]}_{id}.json")) {
        DeletionResult result = plans.Delete(id, null);
        Assert.Equal(0, result.Deleted);
        StoppedDeletion stopped = Assert.Single(result.Stopped);
        Assert.Equal(id, stopped.Id);
        Assert.Equal($"{order[step]}_{id}.json", stopped.FileName);
        Assert.NotEmpty(stopped.Message);
        Assert.Equal(order.Skip(step).OrderBy(n => n), Left(id));
        // What Hermes would compute again is a request without a status.
        Assert.False(Left(id).Contains("request") &&
                     !Left(id).Contains("status"));
        // Still listed only if nothing was deleted.
        Assert.Equal(step == 0, plans.Find(id) != null);
      }
      Assert.Equal(1, plans.Delete(id, null).Deleted);
      Assert.Empty(Left(id));
      Assert.Equal(4, Left(LinkFolder.Id(2)).Length);
    }
  }

  [Fact]
  public void TheNewestCorrectionStopsAtALockedFile() {
    foreach (string prefix in new[] {"cancel", "result"}) {
      string id = folder_.Correction(1);
      LinkPlans plans = folder_.Plans();
      using (folder_.Lock($"{prefix}_{id}.json")) {
        Assert.Single(plans.Delete(id, null).Stopped);
        Assert.NotNull(plans.Find(id));
      }
      Assert.Equal(1, plans.Delete(id, null).Deleted);
      Assert.Equal(new[] {"request", "status"}, Left(id));
    }
  }

  // Its request is kept, so it is still in the list: only its own click, the
  // limit or "Delete old" deletes it then.
  [Theory]
  [InlineData("cancel")]
  [InlineData("result")]
  public void AStoppedDeletionOfAListedCorrectionIsNotFinishedByItself(
      string prefix) {
    string id = folder_.Correction(1);
    LinkPlans plans = folder_.Plans();
    using (folder_.Lock($"{prefix}_{id}.json")) {
      Assert.Single(plans.Delete(id, null).Stopped);
    }
    folder_.Correction(2);
    folder_.Correction(3);
    plans.Refresh(LinkFolder.Vessel, every_file: true);
    Assert.Equal(1, plans.Delete(LinkFolder.Id(2), null).Deleted);
    plans.ApplyLimit(10, LinkFolder.Vessel, null, null);
    Assert.NotNull(plans.Find(id));
    Assert.Contains("result", Left(id));
    Assert.Equal(1, plans.DeleteOld(LinkFolder.Vessel, null).Deleted);
    Assert.Empty(Left(id));
  }

  // One locked correction does not keep the others, and the next deletion
  // finishes it without counting it.
  [Fact]
  public void GoesOnWithTheOtherCorrections() {
    for (int i = 1; i <= 4; ++i) {
      folder_.Correction(i);
    }
    LinkPlans plans = folder_.Plans();
    using (folder_.Lock($"status_{LinkFolder.Id(2)}.json")) {
      DeletionResult result =
          plans.DeleteOld(LinkFolder.Vessel, null);
      Assert.Equal(2, result.Deleted);
      Assert.Equal(LinkFolder.Id(2), Assert.Single(result.Stopped).Id);
      Assert.Equal(new[] {"cancel", "result", "status"},
                   Left(LinkFolder.Id(2)));
      Assert.Equal(0, plans.OldCount(null));
    }
    Assert.Equal(0, plans.DeleteOld(LinkFolder.Vessel, null).Deleted);
    Assert.Empty(Left(LinkFolder.Id(2)));
    Assert.Equal(4, folder_.Names().Length);
  }

  [Fact]
  public void DeletesOldCorrectionsOfTheVesselOnly() {
    string other = folder_.Correction(1, LinkFolder.OtherVessel);
    for (int i = 2; i <= 5; ++i) {
      folder_.Correction(i);
    }
    // Neither a correction request nor a correction.
    folder_.Request(LinkFolder.Id(0), kind: "state");
    folder_.Request(LinkFolder.Id(6));
    folder_.Result(LinkFolder.Id(7), "correction_1969-10-26_18-20-11.json");
    folder_.Write("plan.json", LinkFolder.Plan("nbody.json"));
    LinkPlans plans = folder_.Plans();
    Assert.Equal(0, plans.DeleteOld(LinkFolder.OtherVessel, null)
                         .Deleted);
    Assert.Equal(0, plans.DeleteOld(null, null).Deleted);
    Assert.Equal(3, plans.OldCount(null));
    Assert.Equal(3, plans.DeleteOld(LinkFolder.Vessel, null).Deleted);
    Assert.Equal(0, plans.OldCount(null));
    Assert.Equal(4, Left(other).Length);
    Assert.Equal(4, Left(LinkFolder.Id(5)).Length);
    Assert.Equal(4 + 4 + 4, folder_.Names().Length);
    Assert.Equal(2, plans.Plans.Count);
  }

  [Fact]
  public void DeleteOldKeepsOnlyTheNewest() {
    for (int i = 1; i <= 3; ++i) {
      folder_.Correction(i);
    }
    // The plan of plan.json, which is a correction in the list, stays as the
    // plan of plan.json.
    folder_.Write("plan.json",
                  LinkFolder.Plan("correction_1969-10-26_18-01-11.json"));
    LinkPlans plans = folder_.Plans();
    Assert.Equal(2, plans.OldCount(null));
    Assert.Equal(2, plans.DeleteOld(LinkFolder.Vessel, null).Deleted);
    Assert.Equal(new[] {LinkFolder.Id(3), plans.PlanFileKey},
                 plans.Plans.Select(p => p.Key));
    Assert.Equal(0, plans.OldCount(null));
  }

  [Fact]
  public void TheLimitAlsoKeepsThePlanShownBefore() {
    for (int i = 1; i <= 13; ++i) {
      folder_.Correction(i);
    }
    LinkPlans plans = folder_.Plans();
    Assert.Equal(2, plans.ApplyLimit(10, LinkFolder.Vessel, LinkFolder.Id(13),
                                     null, LinkFolder.Id(1)).Deleted);
    Assert.Equal(11, plans.Plans.Count);
    Assert.NotNull(plans.Find(LinkFolder.Id(1)));
  }

  // The key of plan.json deletes nothing, whatever it is listed as.
  [Fact]
  public void DeletesNoPlanFile() {
    folder_.Correction(1);
    folder_.Write("plan.json",
                  LinkFolder.Plan("correction_1969-10-26_18-01-11.json"));
    LinkPlans plans = folder_.Plans();
    foreach (string key in new[] {plans.PlanFileKey, "plan.json", null, "*",
                                  "", "..\\plan"}) {
      Assert.Equal(0, plans.Delete(key, null).Deleted);
    }
    Assert.Equal(5, folder_.Names().Length);
    // The plan stays in plan.json without the correction.
    Assert.Equal(1, plans.Delete(LinkFolder.Id(1), null).Deleted);
    Assert.Null(Assert.Single(plans.Plans).CorrectionId);
    Assert.Contains("plan.json", folder_.Names());
  }

  [Theory]
  [InlineData(9, 0)]
  [InlineData(10, 0)]
  [InlineData(11, 0)]  // The oldest one is shown.
  [InlineData(12, 1)]
  public void TheLimitKeepsThePlanShown(int count, int deleted) {
    for (int i = 1; i <= count; ++i) {
      folder_.Correction(i);
    }
    LinkPlans plans = folder_.Plans();
    Assert.Equal(deleted, plans.ApplyLimit(10, LinkFolder.Vessel,
                                           LinkFolder.Id(1), null).Deleted);
    Assert.Equal(count - deleted, plans.Plans.Count);
    Assert.Equal(4, Left(LinkFolder.Id(1)).Length);
  }

  [Theory]
  [InlineData(9, 9)]
  [InlineData(10, 10)]
  [InlineData(11, 10)]
  public void TheLimitDeletesTheOldest(int count, int left) {
    for (int i = 1; i <= count; ++i) {
      folder_.Correction(i);
    }
    LinkPlans plans = folder_.Plans();
    plans.ApplyLimit(10, LinkFolder.Vessel, LinkFolder.Id(count), null);
    Assert.Equal(Enumerable.Range(0, left).Select(
                     i => LinkFolder.Id(count - i)),
                 plans.Plans.Select(p => p.Key));
    Assert.Equal(4 * left, folder_.Names().Length);
  }

  [Theory]
  [InlineData(0)]
  [InlineData(-1)]
  public void NoLimitDeletesNothing(int keep) {
    folder_.Correction(1);
    folder_.Correction(2);
    Assert.Equal(0, folder_.Plans().ApplyLimit(keep, LinkFolder.Vessel, null,
                                               null).Deleted);
    Assert.Equal(8, folder_.Names().Length);
  }

  // A correction that arrived after the list was shown was not meant.
  [Fact]
  public void DeletesOnlyWhatTheListShows() {
    folder_.Correction(1);
    folder_.Correction(3);
    LinkPlans plans = folder_.Plans();
    folder_.Correction(2);
    Assert.Equal(1, plans.DeleteOld(LinkFolder.Vessel, null).Deleted);
    Assert.Equal(new[] {LinkFolder.Id(3), LinkFolder.Id(2)},
                 plans.Plans.Select(p => p.Key));
  }

  // Windows would delete the file under any case of its name.
  [Fact]
  public void DeletesNoFileWithASimilarName() {
    string id = LinkFolder.Id(1);
    folder_.Write($"REQUEST_{id.ToUpperInvariant()}.json", "{}");
    folder_.Write($"Result_{id}.json", "{}");
    folder_.Request(LinkFolder.Id(2));
    Assert.Equal(0, CorrectionDeletion.Run(folder_.Path, new[] {id}, null)
                        .Deleted);
    Assert.Equal(3, folder_.Names().Length);
  }

  [Fact]
  public void AMissingFolderIsReported() {
    DeletionResult result = CorrectionDeletion.Run(
        folder_.File("nowhere"), new[] {LinkFolder.Id(1)}, null);
    Assert.Null(Assert.Single(result.Stopped).FileName);
  }
}

}  // namespace Talaria.Tests

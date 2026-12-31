using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace Talaria {

// A plan Hermes left in the link folder: a correction (the pair
// `request_<id>.json` and `result_<id>.json`) or the plan of `plan.json`.
public sealed class LinkPlan {
  // Hermes' name of the mission's n-body computation.
  public const string MissionSource = "nbody.json";

  // The same as long as the plan is there, also after a restart of the game:
  // the id of a correction; for plan.json, different for every plan sent.
  public string Key { get; private set; }
  // The id of a correction, which can be deleted; null for plan.json.
  public string CorrectionId { get; private set; }
  // The same object until its file changes, so that the frames chosen in it
  // (PlannedManoeuvre.UseFrame) stay.
  public HermesPlan Plan { get; private set; }

  // What was recomputed; null for a plan that is no correction. plan.json may
  // hold a correction too.
  public CorrectionScope? Scope { get; private set; }
  // The game time of the vessel's state, from the request; null for
  // plan.json, or if the request is not known.
  public double? StateTime { get; private set; }
  // The same as a date of the game's clock, from the name of Hermes' file
  // (`Plan.Source`); null if the name has another form.
  public DateTime? SourceDate { get; private set; }
  // The first manoeuvre: its name, and its ignition [game s], after which it
  // is past. Null for a plan without manoeuvres.
  public string FirstName { get; private set; }
  public double? FirstStart { get; private set; }
  // When the file was written, which is when the plan arrived.
  public DateTime ReceivedUtc { get; private set; }
  // When Hermes made the file; orders plan.json among the corrections.
  public DateTime CreatedUtc { get; private set; }

  // Hermes' file the plan comes from, or the file in the link folder if the
  // plan does not say.
  public string FileName =>
      !string.IsNullOrEmpty(Plan.Source) ? Plan.Source
      : CorrectionId != null
          ? LinkFiles.Name(LinkFiles.Result, CorrectionId)
          : LinkFiles.PlanFile;

  internal static LinkPlan Correction(string id, double? state_time,
                                      HermesPlan plan, DateTime written_utc) {
    LinkPlan result = Of(plan, written_utc, is_correction: true);
    result.Key = id;
    result.CorrectionId = id;
    result.StateTime = state_time;
    return result;
  }

  internal static LinkPlan PlanFile(HermesPlan plan, DateTime written_utc) {
    LinkPlan result = Of(
        plan, written_utc,
        plan.IsCorrection ||
            plan.Source?.StartsWith("correction_",
                                    StringComparison.Ordinal) == true);
    result.Key = LinkFiles.PlanFile + " " +
                 Format.UtcTimestamp(result.CreatedUtc) + " " + plan.Source;
    return result;
  }

  // Whether both are the same result of Hermes. The mission as well: the
  // name of the file is only a date in the game.
  internal static bool SameResult(HermesPlan a, HermesPlan b) =>
      !string.IsNullOrEmpty(a.Source) && a.Source == b.Source &&
      a.Mission == b.Mission;

  // The date in the name of Hermes' correction file,
  // "correction_<date>_<time>[_<n>][_next].json" (<n> tells apart files of
  // the same second); null for another form.
  public static DateTime? DateOf(string file_name, out bool next_only) {
    next_only = false;
    Match match = correction_name_.Match(file_name ?? "");
    if (!match.Success ||
        !DateTime.TryParseExact(match.Groups[1].Value, "yyyy-MM-dd_HH-mm-ss",
                                CultureInfo.InvariantCulture,
                                DateTimeStyles.None, out DateTime date)) {
      return null;
    }
    next_only = match.Groups[2].Success;
    return date;
  }

  private static LinkPlan Of(HermesPlan plan, DateTime written_utc,
                             bool is_correction) {
    DateTime? source_date = DateOf(plan.Source, out bool next_only);
    PlannedManoeuvre first =
        plan.Manoeuvres.Count > 0 ? plan.Manoeuvres[0] : null;
    string first_name = plan.Summary?.FirstName;
    return new LinkPlan {
        Plan = plan,
        Scope = !is_correction
            ? (CorrectionScope?)null
            : plan.RestNeedsRecompute
                ? CorrectionScope.NextManoeuvreAndPlan
                : plan.Summary?.Scope == TcmSummary.ScopeNext ||
                  plan.Summary?.Scope == null && next_only
                    ? CorrectionScope.NextManoeuvre
                    : CorrectionScope.WholePlan,
        SourceDate = source_date,
        FirstName = string.IsNullOrEmpty(first_name) ? first?.Label
                                                     : first_name,
        FirstStart = first?.EarliestStart,
        ReceivedUtc = written_utc,
        CreatedUtc = DateTime.TryParse(
            plan.CreatedUtc, CultureInfo.InvariantCulture,
            DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal,
            out DateTime created)
            ? created
            : written_utc,
    };
  }

  private static readonly Regex correction_name_ = new Regex(
      @"\Acorrection_([0-9]{4}-[0-9]{2}-[0-9]{2}_[0-9]{2}-[0-9]{2}-[0-9]{2})" +
      @"(?:_[0-9]+)?(_next)?\.json\z",
      RegexOptions.CultureInvariant);
}

// The plans in the link folder for one vessel: its corrections and the plan of
// plan.json, newest first. Main thread only.
public sealed class LinkPlans {
  // An idle Refresh only looks at the folder's write time, which changes when
  // a file is created, renamed or deleted (both sides write that way). Every
  // so many calls it looks at the files anyway, for a file changed in place.
  public const int CallsPerScan = 10;

  public LinkPlans(string directory) {
    directory_ = directory;
  }

  // The vessel of the last Refresh.
  public string VesselGuid { get; private set; }
  // Newest first. A plan both in a result and in plan.json is there once, as
  // the correction.
  public IReadOnlyList<LinkPlan> Plans => plans_;
  public LinkPlan Newest => plans_.Count > 0 ? plans_[0] : null;
  // The key of the plan in plan.json, null without one. It changes with every
  // plan sent. `Find` also finds the correction this plan is listed as.
  public string PlanFileKey => plan_file_.Entry?.Key;
  // Why plan.json could not be used; null if it was, or if there is none.
  public string PlanFileProblem => plan_file_.Problem;
  // For tests: the files read so far.
  internal int FilesRead { get; private set; }

  // Looks for changes in the folder; returns whether `Plans` or `PlanFileKey`
  // changed. `vessel_guid` may be null: only plan.json then. Files that cannot
  // be used are left out; one that cannot be opened is tried again at the next
  // call. `every_file`: looks at the files also if the folder seems idle.
  // Throws nothing.
  public bool Refresh(string vessel_guid, bool every_file = false) {
    scan_due_ |= every_file;
    bool other_vessel = !SameGuid(vessel_guid, VesselGuid);
    VesselGuid = vessel_guid;
    if (!Scan() && !other_vessel) {
      return false;
    }
    string plan_file_key = PlanFileKey;
    List<LinkPlan> plans = Build();
    bool changed = PlanFileKey != plan_file_key ||
                   plans.Count != plans_.Count;
    for (int i = 0; !changed && i < plans.Count; ++i) {
      changed = plans[i] != plans_[i];
    }
    plans_ = plans;
    return changed;
  }

  // The plan with this key, or null.
  public LinkPlan Find(string key) {
    if (key == null) {
      return null;
    }
    if (key == PlanFileKey) {
      return plan_file_listed_as_;
    }
    foreach (LinkPlan plan in plans_) {
      if (plan.Key == key) {
        return plan;
      }
    }
    return null;
  }

  // The ids with both files in the folder, of any vessel, also those that
  // cannot be read.
  internal IEnumerable<string> CompleteIds() {
    foreach (KeyValuePair<string, Correction> pair in corrections_) {
      if (pair.Value.Request.Seen != null && pair.Value.Result.Seen != null) {
        yield return pair.Key;
      }
    }
  }

  // How many corrections DeleteOld would delete, for "Delete old (N)".
  public int OldCount(string in_progress) {
    int count = 0;
    int corrections = 0;
    foreach (LinkPlan plan in plans_) {
      if (plan.CorrectionId != null && corrections++ >= 1 &&
          plan.CorrectionId != in_progress) {
        ++count;
      }
    }
    return count;
  }

  // The deletions below take the id of the request in progress, or null, and
  // refresh the list themselves: look at `Plans` again after them, whatever
  // they return.

  // Deletes the correction with this key, also the one shown.
  public DeletionResult Delete(string key, string in_progress) {
    var ids = new List<string>();
    if (key != null && (plans_.Exists(p => p.CorrectionId == key) ||
                        unfinished_.Contains(key))) {
      ids.Add(key);
    }
    return Delete(ids, in_progress);
  }

  // Deletes the vessel's corrections except the newest, also the one shown.
  // Nothing if the list is for another vessel. With `listed`, those that came
  // into the list since are kept as well.
  public DeletionResult DeleteOld(string vessel_guid, string in_progress,
                                  ListedCorrections listed = null) {
    var later = new List<string>();
    foreach (LinkPlan plan in plans_) {
      if (listed != null && plan.CorrectionId != null &&
          !listed.Has(plan.CorrectionId)) {
        later.Add(plan.Key);
      }
    }
    return DeleteBeyond(1, vessel_guid, in_progress, later.ToArray());
  }

  // Keeps the last `keep` corrections of the vessel (0: all) and the plan
  // shown (TalariaSettings.KeepCorrections), also the one shown before it.
  public DeletionResult ApplyLimit(int keep, string vessel_guid,
                                   string shown_key, string in_progress,
                                   string shown_before = null) =>
      keep > 0 ? DeleteBeyond(keep, vessel_guid, in_progress, shown_key,
                              shown_before)
               : new DeletionResult();

  // Only what the list shows is deleted, so never a correction that arrived
  // since, or one that cannot be read.
  // `keep_keys` are kept as well.
  private DeletionResult DeleteBeyond(int keep, string vessel_guid,
                                      string in_progress,
                                      params string[] keep_keys) {
    var ids = new List<string>();
    if (vessel_guid != null && SameGuid(vessel_guid, VesselGuid)) {
      int corrections = 0;
      foreach (LinkPlan plan in plans_) {
        if (plan.CorrectionId != null && corrections++ >= keep &&
            plan.CorrectionId != in_progress &&
            !Array.Exists(keep_keys, key => Find(key) == plan)) {
          ids.Add(plan.CorrectionId);
        }
      }
    }
    return Delete(ids, in_progress);
  }

  private DeletionResult Delete(List<string> ids, string in_progress) {
    // The rest of corrections deleted in part before. Their problem was
    // reported then, and they are not in the list, so they are not counted.
    var rest = new List<string>(unfinished_);
    // One whose request is there again is a correction like any other.
    rest.RemoveAll(id => ids.Contains(id) || HasRequest(id));
    if (rest.Count > 0) {
      Run(rest, in_progress);
    }
    DeletionResult result = Run(ids, in_progress);
    scan_due_ = true;
    Refresh(VesselGuid);
    return result;
  }

  private DeletionResult Run(List<string> ids, string in_progress) {
    DeletionResult result =
        CorrectionDeletion.Run(directory_, ids, in_progress);
    if (result.Stopped.Count > 0 && result.Stopped[0].Id == null) {
      return result;  // The folder could not be read: nothing was tried.
    }
    // Without its request a correction is not in the list any more, so nobody
    // can click it to finish the deletion: the next one does.
    unfinished_.ExceptWith(ids);
    // One that is still in the list (its request is locked, or the newest one,
    // which is kept) is left to the next click on it.
    foreach (StoppedDeletion stopped in result.Stopped) {
      if (!HasRequest(stopped.Id)) {
        unfinished_.Add(stopped.Id);
      }
    }
    return result;
  }

  private bool HasRequest(string id) => File.Exists(
      Path.Combine(directory_, LinkFiles.Name(LinkFiles.Request, id)));

  // Finds the files that changed since the last scan; returns false if the
  // folder has not changed.
  private bool Scan() {
    try {
      // Before the files: a change during the scan is found by the next one.
      DateTime written = Directory.GetLastWriteTimeUtc(directory_);
      if (!scan_due_ && written == scanned_written_ &&
          ++calls_since_scan_ < CallsPerScan) {
        return false;
      }
      plan_file_.Seen = null;
      foreach (Correction correction in corrections_.Values) {
        correction.Request.Seen = null;
        correction.Result.Seen = null;
      }
      // The clock of write times ticks slowly: a file written right after this
      // scan could leave the folder's time as it is.
      scan_due_ = DateTime.UtcNow - written < clock_margin_;
      var folder = new DirectoryInfo(directory_);
      if (folder.Exists) {
        foreach (FileInfo file in folder.EnumerateFiles("*.json")) {
          try {
            See(file);
          } catch (Exception e) when (FileError.Is(e)) {
            scan_due_ = true;  // Deleted or replaced during the scan.
          }
        }
      }
      scanned_written_ = written;
      calls_since_scan_ = 0;
      return true;
    } catch (Exception) {
      // The plans found before stay until the folder can be read.
      foreach (Correction correction in corrections_.Values) {
        correction.Request.Seen ??= correction.Request.Read;
        correction.Result.Seen ??= correction.Result.Read;
      }
      plan_file_.Seen ??= plan_file_.Read;
      scan_due_ = true;
      return false;
    }
  }

  private void See(FileInfo file) {
    string name = file.Name;
    if (string.Equals(name, LinkFiles.PlanFile,
                      StringComparison.OrdinalIgnoreCase)) {
      plan_file_.Seen = new Stamp(file);
    } else if (LinkFiles.IdOf(LinkFiles.Request, name) is string request) {
      Of(request).Request.Seen = new Stamp(file);
    } else if (LinkFiles.IdOf(LinkFiles.Result, name) is string result) {
      Of(result).Result.Seen = new Stamp(file);
    }
  }

  private Correction Of(string id) {
    if (!corrections_.TryGetValue(id, out Correction correction)) {
      correction = new Correction();
      corrections_.Add(id, correction);
    }
    return correction;
  }

  // The list from the files seen, reading the new and changed ones.
  private List<LinkPlan> Build() {
    var plans = new List<LinkPlan>();
    List<string> gone = null;
    foreach (KeyValuePair<string, Correction> pair in corrections_) {
      Correction correction = pair.Value;
      if (correction.Request.Seen == null || correction.Result.Seen == null) {
        if (correction.Request.Seen == null &&
            correction.Result.Seen == null) {
          (gone ??= new List<string>()).Add(pair.Key);
        }
        continue;
      }
      if (EntryOf(pair.Key, correction) is LinkPlan plan) {
        plans.Add(plan);
      }
    }
    gone?.ForEach(id => corrections_.Remove(id));
    // By the time of the request, which the id starts with.
    plans.Sort((a, b) => string.CompareOrdinal(b.Key, a.Key));

    plan_file_.Update(this, LinkFiles.PlanFile, (json, written) =>
        LinkPlan.PlanFile(HermesPlan.Parse(json), written));
    LinkPlan plan_file = plan_file_.Entry;
    plan_file_listed_as_ = plan_file;
    if (plan_file != null) {
      LinkPlan same = plans.Find(
          p => LinkPlan.SameResult(p.Plan, plan_file.Plan));
      if (same != null) {
        plan_file_listed_as_ = same;
      } else {
        int index = plans.FindIndex(p => p.CreatedUtc <= plan_file.CreatedUtc);
        plans.Insert(index < 0 ? plans.Count : index, plan_file);
      }
    }
    return plans;
  }

  // The entry of a request and its result, or null if they are not a
  // correction of the vessel or cannot be used.
  private LinkPlan EntryOf(string id, Correction correction) {
    if (correction.Request.Update(
            this, LinkFiles.Name(LinkFiles.Request, id),
            (json, _) => ReadRequest(json, id))) {
      correction.Entry = null;
    }
    RequestInfo request = correction.Request.Entry;
    if (request == null || VesselGuid == null ||
        !SameGuid(request.VesselGuid, VesselGuid)) {
      return null;
    }
    if (correction.Result.Update(this, LinkFiles.Name(LinkFiles.Result, id),
                                 (json, _) => ReadResult(json, id))) {
      correction.Entry = null;
    }
    if (correction.Result.Entry == null) {
      return null;
    }
    return correction.Entry ??= LinkPlan.Correction(
        id, request.Time, correction.Result.Entry,
        correction.Result.Read.Value.WrittenUtc);
  }

  private static RequestInfo ReadRequest(string json, string id) {
    var reader = Reader.Root(json, "request", StateRequest.FormatName,
                             StateRequest.FormatVersion);
    if (reader.String("kind") != StateRequest.KindTcm) {
      return null;
    }
    CheckId(reader.String("id"), id);
    return new RequestInfo {
        VesselGuid = reader.Object("vessel").String("guid"),
        Time = reader.Time("time"),
    };
  }

  private static HermesPlan ReadResult(string json, string id) {
    HermesPlan plan = HermesPlan.Parse(json);
    CheckId(plan.RequestId, id);
    return plan;
  }

  private static void CheckId(string id, string expected) {
    if (id != expected) {
      throw new FormatException($"the file is for request {id}");
    }
  }

  private static bool SameGuid(string a, string b) =>
      string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

  private struct Stamp {
    public Stamp(FileInfo file) {
      Size = file.Length;
      WrittenUtc = file.LastWriteTimeUtc;
    }

    public bool Equals(Stamp other) =>
        Size == other.Size && WrittenUtc == other.WrittenUtc;

    public readonly long Size;
    public readonly DateTime WrittenUtc;
  }

  // A file and what was read from it.
  private sealed class CachedFile<T> where T : class {
    // The file as the last scan found it; null if it is not there.
    public Stamp? Seen;
    // The file as it was when `Entry` was read; null if never.
    public Stamp? Read;
    // Null if the file is not there or cannot be used.
    public T Entry;
    public string Problem;

    // Reads the file if it changed; returns whether it was read (or is gone).
    // A file that cannot be opened (locked for a moment) keeps what was read
    // before and is tried again at the next Refresh.
    public bool Update(LinkPlans plans, string name,
                       Func<string, DateTime, T> parse) {
      if (!(Seen is Stamp seen)) {
        bool gone = Read != null || Problem != null;
        Read = null;
        Entry = null;
        Problem = null;
        return gone;
      }
      if (Read is Stamp read && read.Equals(seen)) {
        return false;
      }
      string json;
      try {
        ++plans.FilesRead;
        json = File.ReadAllText(Path.Combine(plans.directory_, name),
                                Encoding.UTF8);
      } catch (Exception e) {
        Problem = e.Message;
        plans.scan_due_ = true;
        return false;
      }
      Read = seen;
      Problem = null;
      try {
        Entry = parse(json, seen.WrittenUtc);
      } catch (Exception e) {
        Entry = null;
        Problem = e.Message;
      }
      return true;
    }
  }

  // Of a request of kind "tcm".
  private sealed class RequestInfo {
    public string VesselGuid;
    public double Time;
  }

  private sealed class Correction {
    public readonly CachedFile<RequestInfo> Request =
        new CachedFile<RequestInfo>();
    public readonly CachedFile<HermesPlan> Result =
        new CachedFile<HermesPlan>();
    public LinkPlan Entry;
  }

  private static readonly TimeSpan clock_margin_ = TimeSpan.FromSeconds(1);

  private readonly string directory_;
  // Every request and result in the folder, by id, of all vessels.
  private readonly Dictionary<string, Correction> corrections_ =
      new Dictionary<string, Correction>(StringComparer.Ordinal);
  private readonly CachedFile<LinkPlan> plan_file_ =
      new CachedFile<LinkPlan>();
  private List<LinkPlan> plans_ = new List<LinkPlan>();
  // The entry of `plans_` with the plan of plan.json.
  private LinkPlan plan_file_listed_as_;
  // Corrections whose deletion stopped after their request was deleted.
  private readonly HashSet<string> unfinished_ =
      new HashSet<string>(StringComparer.Ordinal);
  private bool scan_due_ = true;
  private DateTime scanned_written_;
  private int calls_since_scan_;
}

}  // namespace Talaria

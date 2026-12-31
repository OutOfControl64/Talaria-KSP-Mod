using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace Talaria {

// Hermes' progress on a request, from `status_<id>.json`.
public sealed class LinkStatus {
  public const string FormatName = "talaria.status";
  public const int FormatVersion = 1;

  public const string Queued = "queued";
  public const string Running = "running";
  public const string Done = "done";
  public const string Error = "error";
  public const string Cancelled = "cancelled";

  public string Id;
  public string State;
  public string Message;
  public double? Progress;  // 0 to 1, when Hermes can tell.
  public string Result;     // File name of the result, when done.
  public string UpdatedUtc;

  public bool Finished =>
      State == Done || State == Error || State == Cancelled;

  public static LinkStatus Parse(string json) {
    var reader = Reader.Root(json, "status", FormatName, FormatVersion);
    var status = new LinkStatus {
        Id = reader.String("id"),
        State = reader.String("state"),
        Message = reader.OptionalString("message") ?? "",
        Progress = reader.OptionalNumber("progress"),
        Result = reader.OptionalString("result"),
        UpdatedUtc = reader.OptionalString("updated_utc"),
    };
    if (status.State != Queued && status.State != Running &&
        status.State != Done && status.State != Error &&
        status.State != Cancelled) {
      throw reader.Error("state", $"unknown state '{status.State}'");
    }
    if (status.State == Done && string.IsNullOrEmpty(status.Result)) {
      throw reader.Error("result", "missing for a done request");
    }
    return status;
  }
}

// The delay of a requested correction after the vessel's state is read,
// entered in the window as days, hours and minutes.
public static class CorrectionDelay {
  // Whether a field can be read: a non-negative number, or empty (0).
  public static bool IsReadable(string text) => Read(text) != null;

  private static double? Read(string text) {
    string trimmed = (text ?? "").Trim();
    if (trimmed.Length == 0) {
      return 0;
    }
    return double.TryParse(trimmed, NumberStyles.Float,
                           CultureInfo.InvariantCulture, out double value) &&
                   !double.IsNaN(value) && !double.IsInfinity(value) &&
                   value >= 0
               ? value
               : (double?)null;
  }

  // The total in hours (`tcm.delay_h`), or null with a message for the user
  // if a field is not a non-negative number or the total is not positive.
  // Empty fields count as 0; the numbers may have a fraction ("1.5" h).
  public static double? Hours(string days, string hours, string minutes,
                              out string error) {
    error = null;
    double total = 0;
    foreach (var (text, unit, in_hours) in new[] {(days, "days", 24.0),
                                                  (hours, "hours", 1.0),
                                                  (minutes, "minutes",
                                                   1 / 60.0)}) {
      if (!(Read(text) is double value)) {
        error = $"Correction delay: {unit} must be a non-negative number, " +
                $"not '{text.Trim()}'.";
        return null;
      }
      total += value * in_hours;
    }
    if (!(total > 0)) {
      error = "Correction delay: enter a time after now, e.g. 0 d 1 h 30 min.";
      return null;
    }
    // Such a delay is not a plan, and Format.Duration cannot show it.
    if (total * 3600 > HermesPlan.MaxTimeSeconds) {
      error = "Correction delay: too long.";
      return null;
    }
    return total;
  }
}

// One "Recompute in Hermes" request: the mod wrote `request_<id>.json` and
// follows Hermes' answer by polling the link folder. Game-independent; the
// window calls Poll about once a second from the main thread.
public sealed class TcmSession {
  // Hermes watches the folder; if it has not written any status by then, it
  // is probably not running (or has no mission loaded).
  public static readonly TimeSpan PickupTimeout = TimeSpan.FromSeconds(15);
  // The `Problem` when it has not.
  public const string NotPickedUp =
      "Hermes has not picked up the request. Is Hermes running with " +
      "the mission's result open? A new request can be sent.";

  public TcmSession(string id, DateTime sent_utc, string vessel_guid = null,
                    bool exact = false) {
    Id = id;
    SentUtc = sent_utc;
    VesselGuid = vessel_guid;
    Exact = exact;
  }

  public string Id { get; }
  public DateTime SentUtc { get; }
  // The vessel the request was sent for; the user may fly another by now.
  public string VesselGuid { get; }
  // The TCM was asked for exactly at its time (`tcm.exact`).
  public bool Exact { get; }
  public LinkStatus Status { get; private set; }
  public HermesPlan Result { get; private set; }
  // A problem reading Hermes' files (or no answer yet), for the user.
  public string Problem { get; private set; }
  public bool CancelRequested { get; private set; }

  // Hermes is done but its result cannot be used (it does not parse, is for
  // another request, or its file name is not a file name). The result is
  // written once, so this is final: the session is over and a new request may
  // be sent.
  public bool ResultFailed => ResultFailure != null;
  // Why; null as long as it has not failed.
  public string ResultFailure { get; private set; }

  // Waiting for Hermes, Hermes still working, or its result not read yet.
  public bool Active =>
      Result == null && !ResultFailed && Status?.State != LinkStatus.Error &&
      Status?.State != LinkStatus.Cancelled;

  // Hermes does not answer: no status PickupTimeout after the request, or no
  // final one PickupTimeout after Cancel (e.g. Hermes was closed). Set by
  // Poll; the session stays active in case Hermes answers late.
  public bool Unanswered { get; private set; }

  // A new request may take this one's place: it is over, or Hermes does not
  // answer it.
  public bool Replaceable => !Active || Unanswered;

  public static string StatusFileName(string id) => $"status_{id}.json";
  public static string CancelFileName(string id) => $"cancel_{id}.json";

  // Reads Hermes' status and, once done, its result. A status file that
  // cannot be read and IO errors are reported in `Problem` and retried on the
  // next call (Hermes writes atomically, so this should only happen with a
  // broken file). A result that cannot be used ends the session
  // (`ResultFailed`).
  public void Poll(string directory, DateTime utc_now) {
    if (!Active) {
      return;
    }
    Read(directory, utc_now);
    UpdateUnanswered(utc_now);
  }

  private void Read(string directory, DateTime utc_now) {
    string status_path = Path.Combine(directory, StatusFileName(Id));
    if (!File.Exists(status_path)) {
      Problem = utc_now - SentUtc > PickupTimeout
          ? NotPickedUp
          : null;
      return;
    }
    LinkStatus status;
    try {
      status = LinkStatus.Parse(File.ReadAllText(status_path, Encoding.UTF8));
    } catch (Exception e) when (FileError.Is(e) || e is FormatException) {
      Problem = "Cannot read Hermes' status: " + e.Message;
      return;
    }
    if (status.Id != Id) {
      Problem = $"Hermes' status is for request {status.Id}, not {Id}.";
      return;
    }
    Status = status;
    Problem = null;
    if (status.State != LinkStatus.Done) {
      return;
    }
    try {
      string result_path = Path.Combine(directory,
                                        Path.GetFileName(status.Result));
      HermesPlan result =
          HermesPlan.Parse(File.ReadAllText(result_path, Encoding.UTF8));
      if (result.RequestId != Id) {
        Problem = $"Hermes' result is for request {result.RequestId}, " +
                  $"not {Id}.";
        ResultFailure = Problem;
        return;
      }
      Result = result;
    } catch (Exception e) when (e is FormatException ||
                                e is ArgumentException ||
                                e is NotSupportedException) {
      // The result will not get any better: it is written once.
      Problem = "Cannot read Hermes' result: " + e.Message;
      ResultFailure = e.Message;
    } catch (Exception e) when (FileError.Is(e)) {
      // The file may simply not be there yet.
      Problem = "Cannot read Hermes' result: " + e.Message;
    }
  }

  // Asks Hermes to stop (it answers with the "cancelled" state). Before
  // Hermes picked up the request, the session can be replaced at once.
  public void Cancel(string directory, DateTime utc_now) {
    AtomicFile.WriteAllText(Path.Combine(directory, CancelFileName(Id)),
                            "{" + Json.Field("id", Id) + "}\n");
    CancelRequested = true;
    cancelled_utc_ = utc_now;
    UpdateUnanswered(utc_now);
  }

  private void UpdateUnanswered(DateTime utc_now) {
    Unanswered = Active &&
                 (Status == null
                      ? CancelRequested || utc_now - SentUtc > PickupTimeout
                      : CancelRequested &&
                            utc_now - cancelled_utc_ > PickupTimeout);
  }

  private DateTime cancelled_utc_;
}

}  // namespace Talaria

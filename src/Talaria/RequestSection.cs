using System;
using System.Collections.Generic;
using static System.FormattableString;

namespace Talaria {

public enum RequestTone {
  Dim,
  // Orange.
  Caution,
  // Red.
  Bad,
}

// A row of the correction received: "TCM → flyby 1", "Δv 1.85 m/s, in 3 h
// 10 min".
public struct RequestRow {
  public string Label;
  public NotedText Value;
  // The manoeuvre is past: the value is orange.
  public bool IsPast;
}

// The section "Recompute in Hermes" below its delay: where the correction
// request is and what came of it. Made anew when something in it changes,
// never changed. What is not there is null.
public sealed class RequestSection {
  // The most `Rows` there are: the manoeuvre and the miss.
  public const int MaxRows = 2;

  public static readonly RequestSection Empty =
      Of(CorrectionRequest.None, new ActionState(), new ActionState());

  // Another one for another request; null without one.
  public string RequestId { get; private set; }
  // Beside the title of the section; empty without a request.
  public string Header { get; private set; } = "";
  public RequestTone HeaderTone { get; private set; }
  // The line under the button.
  public string Text { get; private set; }
  // 0 to 1: a bar after `Text`, then `ProgressText`.
  public double? Progress { get; private set; }
  public string ProgressText { get; private set; }
  public IReadOnlyList<RequestRow> Rows { get; private set; } =
      new RequestRow[0];
  public string Warning { get; private set; }
  // What Hermes itself says, dim.
  public string Message { get; private set; }
  // The button "Recompute".
  public ActionState Recompute { get; private set; }
  public ActionState Cancel { get; private set; }
  // "Cancel" is there, if only blocked: Hermes may still be at the request.
  public bool HasCancel { get; private set; }

  // `recompute`, `cancel`: ActionStates.ForRecompute and ForCancel.
  public static RequestSection Of(CorrectionRequest request,
                                  ActionState recompute, ActionState cancel) {
    var section = new RequestSection {
        RequestId = request.Id,
        Message = request.Message.Length > 0 ? request.Message : null,
        Recompute = recompute,
        Cancel = cancel,
    };
    switch (request.Phase) {
      case RequestPhase.None:
        break;
      case RequestPhase.Done:
        section.SetSummary(request.Summary);
        break;
      case RequestPhase.Failed:
        section.Set("failed", RequestTexts.Failed, RequestTone.Bad);
        break;
      case RequestPhase.Cancelled:
        section.Set("cancelled", RequestTexts.Cancelled);
        break;
      case RequestPhase.ResultUnusable:
        section.Set("failed", RequestTexts.Unusable(request.ResultFailure),
                    RequestTone.Bad);
        break;
      default:
        section.SetActive(request);
        // Not picked up: the text says it.
        if (request.Problem != TcmSession.NotPickedUp) {
          section.Warning = request.Problem;
        }
        break;
    }
    return section;
  }

  // This one if it says the same as `next`, so that the window has a new
  // object only after a change.
  public RequestSection Updated(RequestSection next) =>
      SaysTheSameAs(next) ? this : next;

  private void Set(string header, string text,
                   RequestTone tone = RequestTone.Dim) {
    Header = header;
    HeaderTone = tone;
    Text = text;
  }

  // Hermes has not finished with it.
  private void SetActive(CorrectionRequest request) {
    bool waiting = request.Phase == RequestPhase.WaitingForPickup;
    HasCancel = !request.Cancelling || !(waiting || request.Unanswered);
    if (waiting && request.Cancelling) {
      Set("cancelled", "Cancelled before Hermes picked up the request.");
    } else if (request.Unanswered) {
      Set("no answer",
          waiting
              ? "Hermes has not picked up the request. Is Hermes running " +
                "with the mission's result open?"
              : "Hermes has not confirmed the cancellation. A new request " +
                "can be sent.",
          RequestTone.Caution);
    } else if (request.Cancelling) {
      Set("cancelling", "Cancelling…");
    } else if (waiting) {
      Set("waiting", "Waiting for Hermes to pick up the request…");
    } else if (request.Phase == RequestPhase.Queued) {
      Set("queued", "Hermes: queued");
    } else if (request.Phase == RequestPhase.ReadingResult) {
      Set("reading result", "Hermes: done, reading the result…");
    } else if (request.Progress is double progress) {
      Set("computing", "Hermes: computing");
      Progress = Math.Max(0, Math.Min(1, progress));
      ProgressText = Invariant($"{Progress * 100:F0} %");
    } else {
      Set("computing", "Hermes: computing…");
    }
  }

  private void SetSummary(CorrectionSummary summary) {
    Header = "correction ready";
    var rows = new List<RequestRow>();
    if (Burn(summary) is string burn) {
      rows.Add(new RequestRow {
          Label = summary.FirstName,
          Value = new NotedText(burn),
          IsPast = summary.TimeLeft <= 0,
      });
    }
    if (summary.MissAfterMetres is double after) {
      rows.Add(new RequestRow {
          Label = string.IsNullOrEmpty(summary.Target)
              ? "Miss"
              : $"Miss at {summary.Target}",
          Value = new NotedText(
              Format.LongDistance(after),
              summary.MissBeforeMetres is double before
                  ? $"(without it {Format.LongDistance(before)})"
                  : null),
      });
    }
    Rows = rows;
    if (rows.Count == 0) {
      Text = HermesPlan.ManoeuvreCount(summary.ManoeuvreCount);
    }
    if (summary.ExactIgnored) {
      Warning = "Hermes may have moved the TCM (update Hermes).";
    }
  }

  // "Δv 1.85 m/s, in 3 h 10 min", or as much of it as Hermes says. In whole
  // minutes, so that it changes rarely.
  private static string Burn(CorrectionSummary summary) {
    string delta_v = summary.DeltaV is double dv
        ? Invariant($"Δv {dv:F2} m/s")
        : null;
    string when = !(summary.TimeLeft is double left) ? null
                  : left > 0 ? "in " + Format.ShortDuration(left)
                             : "already past";
    return delta_v != null && when != null ? $"{delta_v}, {when}"
                                           : delta_v ?? when;
  }

  private bool SaysTheSameAs(RequestSection other) {
    if (RequestId != other.RequestId ||
        Header != other.Header || HeaderTone != other.HeaderTone ||
        Text != other.Text || Progress != other.Progress ||
        ProgressText != other.ProgressText || Warning != other.Warning ||
        Message != other.Message ||
        Recompute.Reason != other.Recompute.Reason ||
        Cancel.Reason != other.Cancel.Reason ||
        HasCancel != other.HasCancel ||
        Rows.Count != other.Rows.Count) {
      return false;
    }
    for (int i = 0; i < Rows.Count; ++i) {
      RequestRow a = Rows[i];
      RequestRow b = other.Rows[i];
      if (a.Label != b.Label || a.Value.Text != b.Value.Text ||
          a.Value.Note != b.Value.Note || a.IsPast != b.IsPast) {
        return false;
      }
    }
    return true;
  }
}

// The messages about a correction request.
public static class RequestTexts {
  public const string Failed = "Hermes: failed.";
  public const string Cancelled = "Hermes: cancelled.";

  public static string Requested(double delay_seconds) =>
      $"Correction requested (in {Format.Duration(delay_seconds)}).";

  // A result of the next manoeuvre only can still come in from a request of
  // Talaria before 0.26.
  public static string Ready(HermesPlan result) =>
      result.IsNextOnly ? "Hermes: next manoeuvre ready."
                        : "Hermes: correction ready.";

  // `reason`: TcmSession.ResultFailure.
  public static string Unusable(string reason) =>
      $"Hermes' result cannot be used: {reason.TrimEnd('.')}. A new request " +
      "can be sent.";
}

}  // namespace Talaria

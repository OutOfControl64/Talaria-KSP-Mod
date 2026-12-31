namespace Talaria {

public enum RequestPhase {
  // No correction was requested.
  None,
  // Hermes has not written any status yet.
  WaitingForPickup,
  Queued,
  Computing,
  // Hermes is done, but its result could not be read yet.
  ReadingResult,
  Done,
  Failed,
  Cancelled,
  // Hermes is done, but its result cannot be used.
  ResultUnusable,
}

// Where the correction request is, for the window: TcmSession taken apart.
public sealed class CorrectionRequest {
  public static readonly CorrectionRequest None = new CorrectionRequest();

  // TcmSession.Id; null without a request.
  public string Id;
  public RequestPhase Phase;
  // The user cancelled it and Hermes has not confirmed.
  public bool Cancelling;
  // Hermes does not answer (TcmSession.Unanswered): neither the request nor,
  // if Cancelling, the cancellation. A new request can be sent.
  public bool Unanswered;
  // 0 to 1, or null when Hermes cannot tell.
  public double? Progress;
  // What Hermes says about its state; may be empty.
  public string Message = "";
  // A problem reading Hermes' files, or no answer yet; or null.
  public string Problem;
  // Why the result cannot be used (TcmSession.ResultFailure), or null.
  public string ResultFailure;
  // Only when Done.
  public CorrectionSummary Summary;

  // `session` is null if no correction was requested.
  public static CorrectionRequest From(TcmSession session, double game_now) {
    if (session == null) {
      return None;
    }
    return new CorrectionRequest {
        Id = session.Id,
        Phase = PhaseOf(session),
        Cancelling = session.CancelRequested && session.Active,
        Unanswered = session.Unanswered,
        Progress = session.Status?.Progress,
        Message = session.Status?.Message ?? "",
        Problem = session.Problem,
        ResultFailure = session.ResultFailure,
        Summary = session.Result == null
            ? null
            : CorrectionSummary.Of(session.Result, session.Exact, game_now),
    };
  }

  private static RequestPhase PhaseOf(TcmSession session) =>
      session.Result != null ? RequestPhase.Done
      : session.Status == null
          ? RequestPhase.WaitingForPickup
          : session.Status.State switch {
              LinkStatus.Queued => RequestPhase.Queued,
              LinkStatus.Running => RequestPhase.Computing,
              LinkStatus.Error => RequestPhase.Failed,
              LinkStatus.Cancelled => RequestPhase.Cancelled,
              _ when session.ResultFailed => RequestPhase.ResultUnusable,
              _ => RequestPhase.ReadingResult,
          };
}

// What a correction received achieves. What Hermes did not report is null.
public sealed class CorrectionSummary {
  // Without a summary from Hermes, only ExactIgnored and ManoeuvreCount are
  // known.
  // The TCM was asked for exactly at its time, but Hermes does not say that it
  // kept it there: it is too old to know `exact`.
  public bool ExactIgnored;
  public int ManoeuvreCount;
  // The first manoeuvre and its Δv [m/s].
  public string FirstName;
  public double? DeltaV;
  // The time from now to it [s], not positive once it is past.
  public double? TimeLeft;
  // The miss at `Target` with the correction and without it [m].
  public double? MissAfterMetres;
  public double? MissBeforeMetres;
  public string Target;

  public static CorrectionSummary Of(HermesPlan result, bool exact_requested,
                                     double game_now) {
    TcmSummary s = result.Summary;
    var summary = new CorrectionSummary {
        ExactIgnored = exact_requested && s?.Exact != true,
        ManoeuvreCount = result.Manoeuvres.Count,
    };
    if (s != null) {
      // An older Hermes does not name the first manoeuvre.
      summary.FirstName = string.IsNullOrEmpty(s.FirstName) ? "TCM"
                                                            : s.FirstName;
      summary.DeltaV = s.TcmDeltaV;
      if (s.TcmTime is double t) {
        summary.TimeLeft = t - game_now;
      }
      summary.MissAfterMetres = s.MissAfterMetres;
      summary.MissBeforeMetres = s.MissBeforeMetres;
      summary.Target = s.Target;
    }
    return summary;
  }
}

}  // namespace Talaria

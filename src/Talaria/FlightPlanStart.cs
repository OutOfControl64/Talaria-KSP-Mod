using System;

namespace Talaria {

// The start of the active vessel's selected flight plan, for the details
// panel (BurnEditorFields). Read from Update rather than at every OnGUI: at
// once for another vessel or after MarkStale (another manoeuvre clicked, a
// new flight plan), otherwise once a Period. The first failed automatic read
// stops them until Read succeeds (the panel's "Read" button), so that a
// failing call is not repeated every second. Game-independent: the controller
// passes the clock, the vessel and the reader.
public sealed class FlightPlanStart {
  // Real time between two automatic reads [s].
  public const float Period = 1;

  // The start [game s], or null if the vessel has no flight plan. Only
  // meaningful when IsCurrent.
  public double? Value { get; private set; }
  // Local time of the last read.
  public DateTime ReadAt { get; private set; }
  // Why the last automatic read failed, or null.
  public string Error { get; private set; }

  // Whether Value was read for `vessel`.
  public bool IsCurrent(Guid? vessel) => read_ && vessel_ == vessel;

  public void MarkStale() => stale_ = true;

  public bool Due(float now, Guid? vessel) =>
      Error == null && (stale_ || !IsCurrent(vessel) || now >= next_read_);

  // Reads at once (`read` returns the start, or null without a flight
  // plan) and clears Error; throws what `read` throws.
  public void Read(float now, Guid? vessel, DateTime local_now,
                   Func<double?> read) {
    stale_ = false;
    next_read_ = now + Period;
    read_ = false;
    Value = read();
    vessel_ = vessel;
    read_ = true;
    ReadAt = local_now;
    Error = null;
  }

  // Reads when Due. A failure is kept in Error and returned, for the log.
  public Exception ReadIfDue(float now, Guid? vessel, DateTime local_now,
                             Func<double?> read) {
    if (!Due(now, vessel)) {
      return null;
    }
    try {
      Read(now, vessel, local_now, read);
      return null;
    } catch (Exception e) {
      Error = e.Message;
      return e;
    }
  }

  private bool read_;
  private bool stale_;
  private Guid? vessel_;
  private float next_read_;
}

}  // namespace Talaria

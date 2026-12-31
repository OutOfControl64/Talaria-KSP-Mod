using System;
using System.Collections.Generic;

namespace Talaria {

// What the window shows, as plain data: filled by the controller, once per
// Update while the window is shown and at once for a click that changes it
// (TalariaController.Model). The window only reads it. Game-independent.
public sealed class PresentationModel {
  // In the order they are shown.
  public List<Banner> Banners = new List<Banner>();
  // A plan is shown, and how many manoeuvres it has (0 without one). Not the
  // same as `Plans.ShownKey`: the list outlives a change of scene, the plan
  // shown comes only with the first look at the folder.
  public bool HasPlan;
  public int ManoeuvreCount;
  // The list of Hermes' plans and what is said about the plan shown. Another
  // object after every change.
  public PlanSection Plans = PlanSection.Empty;
  // The manoeuvre list; empty without a plan.
  public List<ManoeuvreRow> Rows = new List<ManoeuvreRow>();
  // The index in the plan of the manoeuvre with RcsRotationWarning, or -1.
  public int RcsWarningIndex = -1;
  // The manoeuvres "Add selected" is for.
  public int ChosenCount;
  public ActionStates Actions;
  // The section "Recompute in Hermes": the correction request. Another object
  // after every change.
  public RequestSection Recompute = RequestSection.Empty;
  // Null while the details panel is closed.
  public ManoeuvreDetails Details;
  public readonly MessageHistory History = new MessageHistory();
}

public enum BannerKind {
  // The mod cannot work with Principia at all.
  Error,
  Warning,
  SafeMode,
}

// A lasting state of the mod the user must know about, shown at the top of
// the window.
public sealed class Banner {
  // The warning (TalariaController) that says no more than the banner of the
  // safe mode does.
  public const string UntestedVersionWarning =
      ReadOnlyPrefix + SelfTestReport.UntestedVersionReason;
  public const string ReadOnlyPrefix = "Read-only: ";

  public BannerKind Kind;
  public string Text;

  // `warning`: why the mod cannot (fully) work with Principia, or null;
  // `principia_bound`: it can at least read it; `safe_mode_version`: the
  // Principia version in safe mode, or null; `queries_stopped_because`:
  // QueryResponder.StoppedBecause. In safe mode the warning about the untested
  // version is left out; one with another reason stays.
  public static List<Banner> All(string warning, bool principia_bound,
                                 string safe_mode_version,
                                 string queries_stopped_because) {
    var banners = new List<Banner>();
    if (warning != null && !(safe_mode_version != null &&
                             warning == UntestedVersionWarning)) {
      banners.Add(new Banner {
          Kind = principia_bound ? BannerKind.Warning : BannerKind.Error,
          Text = warning,
      });
    }
    if (safe_mode_version != null) {
      banners.Add(new Banner {
          Kind = BannerKind.SafeMode,
          Text = $"Principia {safe_mode_version} is not tested with " +
                 "Talaria. Safe mode: automatic reads and writes are off.",
      });
    }
    if (queries_stopped_because != null) {
      banners.Add(new Banner {
          Kind = BannerKind.Warning,
          Text = "Answers to Hermes' queries are off until the next flight " +
                 $"scene after an error: {queries_stopped_because} (see " +
                 "KSP.log).",
      });
    }
    return banners;
  }
}

// What Hermes computed for a correction.
public enum CorrectionScope {
  WholePlan,
  // This and the next one only for a request of Talaria before 0.26.
  NextManoeuvre,
  // The next manoeuvre, followed by the rest of the plan from before it.
  NextManoeuvreAndPlan,
}

// Whether a button can be clicked: enabled unless there is a reason against
// it.
public struct ActionState {
  public ActionState(string reason) {
    Reason = reason;
  }

  // Why it is disabled, for the user; null if enabled.
  public string Reason { get; }
  public bool Enabled => Reason == null;
}

// The state of the window's buttons that are not always enabled; the request's
// are in RequestSection (ForRecompute, ForCancel).
public struct ActionStates {
  public const string SafeModeReason =
      "Safe mode: writes to Principia are off for this version.";
  public const string NoPlanReason = "No plan loaded.";
  public const string NothingSelectedReason = "Nothing selected.";
  public const string RequestRunningReason =
      "A correction request is running.";
  public const string NoRequestReason = "No correction request is running.";
  public const string CancellingReason =
      "The correction request is already being cancelled.";
  // Of the list of frames in the details panel.
  public const string NoOtherFrameReason =
      "Hermes sent no other frame for this manoeuvre.";

  public ActionState AddSelected;
  // The buttons under "Diagnostics".
  public ActionState Diagnostics;

  // `no_principia`: why Principia is not bound, or null; `no_writes`: why it
  // is not written to, or null. The reason given is the one the user can do
  // least about.
  public static ActionStates From(string no_principia, string no_writes,
                                  bool has_plan, int chosen_count) {
    return new ActionStates {
        AddSelected = new ActionState(
            no_writes ?? (!has_plan          ? NoPlanReason
                          : chosen_count > 0 ? null
                                             : NothingSelectedReason)),
        Diagnostics = new ActionState(no_principia),
    };
  }

  // A request that is over, or that Hermes does not answer, may be replaced.
  public static ActionState ForRecompute(string no_principia,
                                         TcmSession request) =>
      new ActionState(no_principia ?? (request?.Replaceable ?? true
                                           ? null
                                           : RequestRunningReason));

  public static ActionState ForCancel(TcmSession request) =>
      new ActionState(request == null || !request.Active ? NoRequestReason
                      : request.CancelRequested          ? CancellingReason
                                                         : null);
}

// What the details panel shows of its manoeuvre: the texts as drawn and the
// values the copy buttons copy.
public sealed class ManoeuvreDetails {
  public string Label;
  // "in …" or "past", with two units at most.
  public string ShortTime;
  // The names of the frames Hermes computed the manoeuvre's Δv components in
  // and the index of the one in use, for a drop-down. Another manoeuvre has an
  // array of its own.
  public string[] FrameNames;
  public int FrameIndex;
  public string ShortEngine;
  // The Δv components as typed into Principia's burn editor, without unit.
  public string Tangent;
  public string Normal;
  public string Binormal;
  // The time in the chosen TimeDisplay, or null (nothing to copy).
  public string Time;
  // The line below the time row, or null.
  public string TimeNote;
  // When the flight plan start is not read automatically (safe mode, or the
  // last read failed): the text of the row with the "Read" button, below the
  // time; else null.
  public string ShortReadRow;
}

}  // namespace Talaria

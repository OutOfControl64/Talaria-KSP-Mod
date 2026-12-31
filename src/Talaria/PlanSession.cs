using System;
using System.Collections.Generic;

namespace Talaria {

// The game at a call of PlanSession.
public struct PlanContext {
  // The active vessel; null without one.
  public string VesselGuid;
  // The id of the correction request in progress, until its result has been
  // read; null without one.
  public string InProgress;
  // TalariaSettings.KeepCorrections.
  public int KeepCorrections;
  // The game time.
  public double Now;
  public GameCalendar Calendar;
}

public struct PlanMessage {
  public MessageSeverity Severity;
  public string Text;
}

// Hermes' plans in the link folder as the window works with them: which one is
// shown, its check boxes, choosing and deleting. Lives as long as the game,
// across scenes. Throws nothing; what the user is to be told is in `Messages`.
public sealed class PlanSession {
  public PlanSession(string directory) {
    Plans = new LinkPlans(directory);
  }

  public LinkPlans Plans { get; }
  // Null without a plan. The same object until the plan changes.
  public LinkPlan Shown => choice_.Shown;
  // Of the plan shown; null without one.
  public ManoeuvreTicks Ticks { get; private set; }
  // To be taken out by the caller.
  public Queue<PlanMessage> Messages { get; } = new Queue<PlanMessage>();

  // Nothing in the link folder can be shown, and there is no plan.json with a
  // problem to tell: a plan from elsewhere may be (ShowOutside).
  public bool TakesOutsidePlan =>
      Plans.PlanFileKey == null && Plans.PlanFileProblem == null &&
      (Shown == null || Shown == choice_.Outside &&
                            Shown.CorrectionId == null);

  // About once a second. Without a vessel, the list of the last one stays.
  public void Refresh(PlanContext context, bool every_file = false) {
    bool changed =
        Plans.Refresh(context.VesselGuid ?? Plans.VesselGuid, every_file);
    if (changed || !choice_.IsFor(Plans.VesselGuid)) {
      Follow(context);
    }
    string problem = Plans.PlanFileProblem;
    // Only at the second time: a file locked for a moment is read by then.
    if (problem != null && problem == last_problem_ &&
        problem != reported_problem_) {
      Tell(LinkPlanTexts.CannotRead(problem), MessageSeverity.Error);
      reported_problem_ = problem;
    } else if (problem == null) {
      reported_problem_ = null;
    }
    last_problem_ = problem;
  }

  // Shows the plan with this key, which was clicked in the list of the vessel
  // `clicked_vessel` (Plans.VesselGuid at the click). Returns whether it did.
  public bool Choose(PlanContext context, string clicked_vessel, string key) {
    LinkPlan before = Shown;
    if (!IsCurrent(context, clicked_vessel) || !choice_.Choose(Plans, key)) {
      return false;
    }
    UpdateTicks(before, context.Now);
    ++revision_;
    return true;
  }

  // Shows a plan from outside the link folder.
  public void ShowOutside(PlanContext context, LinkPlan plan) {
    LinkPlan before = Shown;
    choice_.ShowOutside(plan);
    UpdateTicks(before, context.Now);
    ++revision_;
  }

  // The correction request `session` has just ended (TcmSession.Active).
  public void EndRequest(PlanContext context, TcmSession session,
                         DateTime utc_now) {
    if (session.Result != null) {
      ShowResult(context, session.Id, session.VesselGuid, session.Result,
                 utc_now);
    } else if (session.ResultFailed) {
      Tell(RequestTexts.Unusable(session.ResultFailure),
           MessageSeverity.Error);
    } else if (session.Status.State == LinkStatus.Error) {
      Tell(RequestTexts.Failed, MessageSeverity.Error);
    } else {
      Tell(RequestTexts.Cancelled, MessageSeverity.Info);
    }
  }

  // The result of request `id` has been read. It normally comes in with the
  // list, as any new correction. It is shown by itself only if the list does
  // not have it (its request was deleted, its file is locked), and only for
  // the vessel it is for.
  public void ShowResult(PlanContext context, string id, string vessel_guid,
                         HermesPlan result, DateTime utc_now) {
    Refresh(context, every_file: true);
    if (Plans.Find(id) == null && IsCurrent(context, vessel_guid)) {
      ShowOutside(context, LinkPlan.Correction(id, null, result, utc_now));
    }
    TellReady(id, result);
  }

  // The red X. Returns false if nothing was tried, since the vessel is no
  // longer the one it was clicked for.
  public bool Delete(PlanContext context, string clicked_vessel, string key) {
    if (!IsCurrent(context, clicked_vessel)) {
      return false;
    }
    string date = Plans.Find(key) is LinkPlan plan
        ? LinkPlanTexts.Date(plan, context.Calendar)
        : null;
    DeletionResult result = Plans.Delete(key, context.InProgress);
    Tell(result, LinkPlanTexts.Deleted(date));
    Follow(context);
    return true;
  }

  // "Delete old (N)". `clicked`: PlanSection.Corrections when the button went
  // down. If a newer one came in since, the one the user saw as the newest would
  // go too: nothing is deleted and false returned, as for another vessel.
  public bool DeleteOld(PlanContext context, ListedCorrections clicked) {
    if (!IsCurrent(context, clicked.VesselGuid) ||
        clicked.Newest != ListedCorrections.Of(Plans).Newest) {
      return false;
    }
    DeletionResult result =
        Plans.DeleteOld(clicked.VesselGuid, context.InProgress, clicked);
    Tell(result, LinkPlanTexts.DeletedOld(result.Deleted));
    Follow(context);
    return true;
  }

  // What the window shows of all this. The same object until something in it
  // changes: "… ago" and "past" after a minute of the game, but not more often
  // than once a second (time warp). `real_now` [s] is any clock.
  public PlanSection Section(PlanContext context, double real_now) {
    if (section_ == null || section_revision_ != revision_ ||
        section_in_progress_ != context.InProgress ||
        section_problem_ != Plans.PlanFileProblem ||
        section_calendar_ != context.Calendar ||
        real_now >= section_due_ &&
            Math.Abs(context.Now - section_now_) >= 60) {
      section_revision_ = revision_;
      section_in_progress_ = context.InProgress;
      section_problem_ = Plans.PlanFileProblem;
      section_calendar_ = context.Calendar;
      section_now_ = context.Now;
      section_due_ = real_now + 1;
      section_ = PlanSection.Of(Plans, Shown, choice_.Outside,
                                context.Calendar, context.Now,
                                context.InProgress);
    }
    return section_;
  }

  // The list, or the vessel, changed.
  private void Follow(PlanContext context) {
    LinkPlan before = Shown;
    if (FollowList()) {
      // The plan shown until now is kept as well: the user may have been
      // looking at it.
      DeletionResult result = Plans.ApplyLimit(
          context.KeepCorrections, context.VesselGuid, Shown?.Key,
          context.InProgress, shown_before: before?.Key);
      if (result.Stopped.Count > 0) {
        Tell(LinkPlanTexts.NotDeleted(result.Stopped), MessageSeverity.Error);
      }
      FollowList();
    }
    UpdateTicks(before, context.Now);
    ++revision_;
  }

  // Returns whether a new correction came in.
  private bool FollowList() {
    PlanArrivals arrivals = choice_.Follow(Plans);
    // Usually before its status is read (EndRequest), and the only news of it
    // if the game was restarted since the request.
    if (arrivals.Correction != null) {
      TellReady(arrivals.Correction.CorrectionId, arrivals.Correction.Plan);
    }
    if (arrivals.PlanFile != null &&
        arrivals.PlanFile != arrivals.Correction) {
      Tell(LinkPlanTexts.NewPlan(arrivals.PlanFile), MessageSeverity.Info);
    }
    return arrivals.Correction != null;
  }

  // Once for a correction.
  private void TellReady(string id, HermesPlan result) {
    if (told_ready_.Add(id)) {
      Tell(RequestTexts.Ready(result), MessageSeverity.Info);
    }
  }

  private void UpdateTicks(LinkPlan before, double game_now) {
    if (Shown == null) {
      Ticks = null;
      return;
    }
    if (!ticks_.TryGetValue(Shown.Key, out ManoeuvreTicks ticks) ||
        !ticks.IsFor(Shown.Plan)) {
      // The same plan may go on under another key: in plan.json and as a
      // correction.
      ticks = before != null && Ticks != null &&
              LinkPlan.SameResult(before.Plan, Shown.Plan) &&
              Ticks.IsFor(Shown.Plan)
          ? Ticks
          : new ManoeuvreTicks(Shown.Plan, game_now);
      ticks_[Shown.Key] = ticks;
    }
    Ticks = ticks;
  }

  // Whether what was clicked for this vessel may be carried out now.
  private bool IsCurrent(PlanContext context, string clicked_vessel) =>
      clicked_vessel != null &&
      PlanChoice.SameVessel(clicked_vessel, context.VesselGuid) &&
      PlanChoice.SameVessel(clicked_vessel, Plans.VesselGuid);

  private void Tell(DeletionResult result, string deleted) {
    if (result.Stopped.Count > 0) {
      string stopped = LinkPlanTexts.NotDeleted(result.Stopped);
      Tell(result.Deleted > 0 ? $"{deleted} {stopped}" : stopped,
           MessageSeverity.Error);
    } else if (result.Deleted > 0) {
      Tell(deleted, MessageSeverity.Info);
    } else if (result.InProgress > 0) {
      Tell(ActionStates.RequestRunningReason, MessageSeverity.Warning);
    }
  }

  private void Tell(string text, MessageSeverity severity) =>
      Messages.Enqueue(new PlanMessage {Severity = severity, Text = text});

  private readonly PlanChoice choice_ = new PlanChoice();
  // By the key of the plan.
  private readonly Dictionary<string, ManoeuvreTicks> ticks_ =
      new Dictionary<string, ManoeuvreTicks>(StringComparer.Ordinal);
  // The ids of the corrections TellReady was called for.
  private readonly HashSet<string> told_ready_ =
      new HashSet<string>(StringComparer.Ordinal);
  private string last_problem_;
  private string reported_problem_;

  // Grows with every change of what `Section` shows.
  private int revision_;
  private PlanSection section_;
  // What `section_` was made for.
  private int section_revision_;
  private string section_in_progress_;
  private string section_problem_;
  private GameCalendar section_calendar_;
  private double section_now_;
  private double section_due_;
}

}  // namespace Talaria

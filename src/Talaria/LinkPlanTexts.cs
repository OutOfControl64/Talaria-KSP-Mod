using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Talaria {

// A text of the window and a dimmer note after it, or null.
public struct NotedText {
  public NotedText(string text, string note = null) {
    Text = text;
    Note = note;
  }

  public string Text { get; }
  public string Note { get; }
}

// What the plan section says about the plan shown.
public sealed class LinkPlanHeader {
  // The mission, or that there is no plan; then only `Hint` is set.
  public string Title;
  public string Hint;

  // The name of the plan shown, on the closed list.
  public string Name;
  public bool IsNewest;
  public string Newest;
  public NotedText VesselState;
  public NotedText Recomputed;
  // Null if there is nothing to say.
  public NotedText? NotRecomputed;
  public string Warning;
  // The corrections "Delete old" would delete: all but the newest. The button
  // is disabled at 0.
  public int OldCount;
  public string DeleteOld;

  // `shown` is one of `plans`, a plan from elsewhere, or null. `now` is the game time, null if it is
  // not known; `in_progress` the id of the request in progress, or null.
  public static LinkPlanHeader Of(LinkPlans plans, LinkPlan shown,
                                  GameCalendar calendar, double? now,
                                  string in_progress) {
    if (shown == null) {
      return new LinkPlanHeader {
          Title = LinkPlanTexts.NoPlan,
          Hint = plans.PlanFileProblem is string problem
              ? LinkPlanTexts.CannotRead(problem)
              : LinkPlanTexts.NoPlanHint,
      };
    }
    bool newest = plans.Newest == null || shown.Key == plans.Newest.Key;
    int old = plans.OldCount(in_progress);
    return new LinkPlanHeader {
        Title = LinkPlanTexts.Mission(shown),
        Name = LinkPlanTexts.Name(shown, calendar),
        IsNewest = newest,
        Newest = newest ? LinkPlanTexts.IsNewest : LinkPlanTexts.NotNewest,
        VesselState = LinkPlanTexts.VesselState(shown, calendar, now),
        Recomputed = LinkPlanTexts.Recomputed(shown, now),
        NotRecomputed = LinkPlanTexts.NotRecomputed(shown),
        Warning = LinkPlanTexts.Warning(shown, now),
        OldCount = old,
        DeleteOld = LinkPlanTexts.DeleteOld(old),
    };
  }
}

// A plan in the window's list of plans.
public sealed class LinkPlanItem {
  // What the controller's methods take.
  public string Key;
  // The heading above the plans of the same mission.
  public string Mission;
  public string Name;
  // A correction that comes too late: greyed.
  public bool IsPast;
  // The card over the item, line by line.
  public List<string> Card;
  // It has the red X.
  public bool CanDelete;
}

// The plan section of the window: the list, newest first, and the plan shown.
// Made anew when something in it changes, never changed.
public sealed class PlanSection {
  public static readonly PlanSection Empty = new PlanSection {
      Items = new LinkPlanItem[0],
      Corrections = new ListedCorrections(),
      Header = new LinkPlanHeader {
          Title = LinkPlanTexts.NoPlan, Hint = LinkPlanTexts.NoPlanHint},
  };

  public IReadOnlyList<LinkPlanItem> Items { get; private set; }
  // The `Key` of the item shown; null without one.
  public string ShownKey { get; private set; }
  public LinkPlanHeader Header { get; private set; }
  // What a click on "Delete old" is for.
  public ListedCorrections Corrections { get; private set; }

  // `outside`: a plan from elsewhere, or null; last in the list. The rest as
  // for LinkPlanHeader.Of.
  public static PlanSection Of(LinkPlans plans, LinkPlan shown,
                               LinkPlan outside, GameCalendar calendar,
                               double? now, string in_progress) {
    var items = new List<LinkPlanItem>();
    foreach (LinkPlan plan in plans.Plans) {
      items.Add(Item(plan, calendar, now,
                     can_delete: plan.CorrectionId != null &&
                                 plan.CorrectionId != in_progress));
    }
    if (outside != null) {
      items.Add(Item(outside, calendar, now, can_delete: false));
    }
    return new PlanSection {
        Items = items,
        ShownKey = shown?.Key,
        Header = LinkPlanHeader.Of(plans, shown, calendar, now, in_progress),
        Corrections = ListedCorrections.Of(plans),
    };
  }

  private static LinkPlanItem Item(LinkPlan plan, GameCalendar calendar,
                                   double? now, bool can_delete) =>
      new LinkPlanItem {
          Key = plan.Key,
          Mission = LinkPlanTexts.Mission(plan),
          Name = LinkPlanTexts.ListName(plan, calendar, now),
          IsPast = LinkPlanTexts.IsPastCorrection(plan, now),
          Card = LinkPlanTexts.Card(plan),
          CanDelete = can_delete,
      };
}

// The window's texts about the plans in the link folder.
public static class LinkPlanTexts {
  public const string NoPlan = "No plan";
  public const string NoPlanHint =
      "Use \"Send to KSP\" in Hermes. The plan shows up here by itself.";
  public const string MissionPlan = "Mission plan";
  public const string IsNewest = "newest";
  public const string NotNewest = "not the newest";

  // The heading above the plans of a mission.
  public static string Mission(LinkPlan plan) =>
      string.IsNullOrEmpty(plan.Plan.Mission) ? plan.FileName
                                              : plan.Plan.Mission;

  // The plan's name, e.g. "1969-11-02 03:57 · TCM → flyby 1". New corrections
  // are all of the whole plan, so only an old one of the next manoeuvre is
  // marked.
  public static string Name(LinkPlan plan, GameCalendar calendar) {
    if (plan.Scope == null) {
      return string.IsNullOrEmpty(plan.Plan.Source) ||
             plan.Plan.Source == LinkPlan.MissionSource
          ? MissionPlan
          : plan.Plan.Source;
    }
    string name = Date(plan, calendar);
    if (plan.Scope != CorrectionScope.WholePlan) {
      name += " · next manoeuvre";
    }
    return plan.FirstName == null ? name : $"{name} · {plan.FirstName}";
  }

  // The name in the list of plans, where a correction that comes too late is
  // marked.
  public static string ListName(LinkPlan plan, GameCalendar calendar,
                                double? now) =>
      IsPastCorrection(plan, now)
          ? Name(plan, calendar) + " · past"
          : Name(plan, calendar);

  public static bool IsPastCorrection(LinkPlan plan, double? now) =>
      plan.Scope != null && IsPast(plan, now);

  // Whether the first manoeuvre is past.
  public static bool IsPast(LinkPlan plan, double? now) =>
      plan.FirstStart <= now;

  // The date of the vessel's state on the game's clock, "1969-11-02 03:57", or
  // Hermes' file name if it is not known.
  public static string Date(LinkPlan plan, GameCalendar calendar) {
    DateTime? date = plan.StateTime is double time
        ? calendar?.ClockDate(time)
        : null;
    return (date ?? plan.SourceDate) is DateTime d ? Minutes(d)
                                                   : plan.FileName;
  }

  public static NotedText VesselState(LinkPlan plan, GameCalendar calendar,
                                      double? now) {
    if (plan.Scope == null) {
      return new NotedText("not used: the flight as planned in Hermes");
    }
    double? time = plan.StateTime;
    if (time == null && plan.SourceDate is DateTime date) {
      time = calendar?.GameTime(date);
    }
    // After a quickload the state may be ahead of the game.
    return new NotedText(
        Date(plan, calendar),
        now - time is double age && age >= 0
            ? $"({Format.ShortDuration(age)} ago)"
            : null);
  }

  public static NotedText Recomputed(LinkPlan plan, double? now) {
    List<string> names = Labels(plan, ManoeuvreOrigin.Recomputed);
    if (plan.Scope == null || names.Count == 0) {
      return new NotedText("nothing");
    }
    return plan.Scope == CorrectionScope.WholePlan && names.Count > 1
        ? new NotedText($"all {names.Count} manoeuvres")
        : new NotedText(string.Join(", ", names),
                        IsPast(plan, now) ? "(past)" : null);
  }

  // The manoeuvres taken over from the plan before the correction, and which
  // plan that was; null if there are none.
  public static NotedText? NotRecomputed(LinkPlan plan) {
    if (plan.Scope != CorrectionScope.NextManoeuvreAndPlan) {
      return null;
    }
    string plan_base = plan.Plan.PlanBase;
    string note =
        string.IsNullOrEmpty(plan_base) ? null
        : plan_base == LinkPlan.MissionSource ? "(from the mission plan)"
        : LinkPlan.DateOf(plan_base, out _) is DateTime date
            ? $"(from the correction of {Minutes(date)})"
            : $"(from {plan_base})";
    return new NotedText(
        string.Join(", ", Labels(plan, ManoeuvreOrigin.Plan)), note);
  }

  public static string Warning(LinkPlan plan, double? now) =>
      plan.Scope != CorrectionScope.NextManoeuvreAndPlan ? null
      : IsPast(plan, now)
          ? $"{plan.FirstName} is past: recompute the whole plan."
          : $"Recompute the whole plan after {plan.FirstName}.";

  public static string DeleteOld(int count) => $"Delete old ({count})";

  // For KSP.log, when another plan is shown.
  public static string LogLine(LinkPlan plan, GameCalendar calendar) =>
      $"{Mission(plan)}, {Name(plan, calendar)}: " +
      HermesPlan.ManoeuvreCount(plan.Plan.Manoeuvres.Count);

  // Messages.
  public static string NewPlan(LinkPlan plan) =>
      $"New plan from Hermes: {Mission(plan)}.";

  public static string CannotRead(string problem) =>
      "Cannot read the plan: " + problem;

  // `date`: `Date` of the correction.
  public static string Deleted(string date) =>
      $"Deleted the correction of {date}.";

  public static string DeletedOld(int count) =>
      count == 1 ? "Deleted 1 old correction."
                 : $"Deleted {count} old corrections.";

  // The files that stopped the deletion, and why.
  public static string NotDeleted(List<StoppedDeletion> stopped) =>
      string.Join(" ", stopped.Select(
          s => $"Cannot delete {s.FileName ?? "corrections"}: {s.Message}"));

  // The card shown over a plan in the list, line by line.
  public static List<string> Card(LinkPlan plan) {
    var lines = new List<string> {
        plan.Scope == null ? MissionPlan
        : plan.Scope == CorrectionScope.WholePlan
            ? "Correction of the whole plan"
            : "Correction of the next manoeuvre",
    };
    if (Miss(plan.Plan.Summary) is string miss) {
      lines.Add(miss);
    }
    lines.Add(plan.FileName);
    lines.Add("Received " + Minutes(plan.ReceivedUtc.ToLocalTime()));
    return lines;
  }

  // "Miss at Venus 12 km (without it 4 310 km)"; null if Hermes does not say
  // (`miss_after_m` is optional).
  public static string Miss(TcmSummary summary) =>
      !(summary?.MissAfterMetres is double after) ? null
      : (string.IsNullOrEmpty(summary.Target) ? "Miss "
                                              : $"Miss at {summary.Target} ") +
        Format.LongDistance(after) +
        (summary.MissBeforeMetres is double before
             ? $" (without it {Format.LongDistance(before)})"
             : "");

  private static List<string> Labels(LinkPlan plan, ManoeuvreOrigin origin) =>
      plan.Plan.Manoeuvres.Where(m => m.Origin == origin)
                          .Select(m => m.Label).ToList();

  private static string Minutes(DateTime date) =>
      date.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
}

}  // namespace Talaria

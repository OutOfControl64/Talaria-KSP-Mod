using System;
using System.Collections.Generic;

namespace Talaria {

// What came in since the list was looked at last, for the same vessel; null
// for nothing.
public struct PlanArrivals {
  // The newest of the new corrections.
  public LinkPlan Correction;
  // The plan of a new plan.json, as it is listed: maybe as a correction.
  public LinkPlan PlanFile;
}

// Which of the plans in the link folder is shown: the newest one, until the
// user chooses another, and each new one that comes in while the vessel flies.
// Lives as long as the game, so that a plan that was there before a change of
// scene is not new after it.
public sealed class PlanChoice {
  // Null without a plan. An entry of the list, or `Outside`.
  public LinkPlan Shown { get; private set; }
  // A plan that is not in the list (ShowOutside), or null.
  public LinkPlan Outside { get; private set; }

  // Whether the last Follow was for this vessel.
  public bool IsFor(string vessel_guid) =>
      started_ && SameVessel(vessel_guid, vessel_guid_);

  // Brings `Shown` up to date with the list; to be called after every change
  // of it, and when the vessel changed.
  public PlanArrivals Follow(LinkPlans plans) {
    var arrivals = new PlanArrivals();
    bool same_vessel = IsFor(plans.VesselGuid);
    if (!same_vessel) {
      started_ = true;
      vessel_guid_ = plans.VesselGuid;
      seen_.Clear();
      if (Outside?.CorrectionId != null) {
        Outside = null;  // Of the vessel before.
      }
      // Also one locked at the moment: it was there before, and is not new once
      // it can be read.
      seen_.UnionWith(plans.CompleteIds());
    }
    foreach (LinkPlan plan in plans.Plans) {
      if (plan.CorrectionId != null && seen_.Add(plan.Key) && same_vessel) {
        arrivals.Correction ??= plan;
      }
    }
    if (plans.PlanFileKey != null && seen_.Add(plans.PlanFileKey) &&
        same_vessel) {
      arrivals.PlanFile = plans.Find(plans.PlanFileKey);
    }

    if (!same_vessel) {
      chosen_.TryGetValue(VesselKey, out string chosen);
      Show(Find(plans, chosen) ?? plans.Newest ?? Outside);
    } else if (arrivals.Correction != null || arrivals.PlanFile != null) {
      chosen_.Remove(VesselKey);
      Show(FirstOf(plans, arrivals));
    } else if (Find(plans, Shown?.Key) is LinkPlan shown) {
      // The plan of plan.json may be listed as a correction now, with its key.
      if (chosen_.ContainsKey(VesselKey)) {
        chosen_[VesselKey] = shown.Key;
      }
      Show(shown);
    } else {
      chosen_.Remove(VesselKey);
      Show(plans.Newest ?? Outside);
    }
    return arrivals;
  }

  // The user chooses the plan with this key, for this vessel until the game
  // ends or a new plan comes in. False if there is none.
  public bool Choose(LinkPlans plans, string key) {
    if (!(Find(plans, key) is LinkPlan plan)) {
      return false;
    }
    chosen_[VesselKey] = plan.Key;
    Show(plan);
    return true;
  }

  // Shows a plan that is not in the list; the next one that comes in replaces
  // it. The object of the same plan shown before stays, with its frames.
  public void ShowOutside(LinkPlan plan) {
    if (Outside?.Key != plan.Key) {
      Outside = plan;
    }
    chosen_.Remove(VesselKey);
    Shown = Outside;
  }

  private LinkPlan Find(LinkPlans plans, string key) =>
      plans.Find(key) ??
      (key != null && key == Outside?.Key ? Outside : null);

  private void Show(LinkPlan plan) {
    Shown = plan;
    if (plan != Outside && plan?.Key == Outside?.Key) {
      Outside = null;  // It is in the list now.
    }
  }

  // The newer of the two.
  private static LinkPlan FirstOf(LinkPlans plans, PlanArrivals arrivals) {
    foreach (LinkPlan plan in plans.Plans) {
      if (plan == arrivals.Correction || plan == arrivals.PlanFile) {
        return plan;
      }
    }
    return null;
  }

  private string VesselKey => vessel_guid_ ?? "";

  internal static bool SameVessel(string a, string b) =>
      string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

  private bool started_;
  private string vessel_guid_;
  // The keys that are no longer new, since the vessel's list was first looked
  // at. One that disappears and comes back is not new either.
  private readonly HashSet<string> seen_ =
      new HashSet<string>(StringComparer.Ordinal);
  // The key of the plan the user chose, by vessel.
  private readonly Dictionary<string, string> chosen_ =
      new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
}

}  // namespace Talaria

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using static System.FormattableString;

namespace Talaria {

// Writes the chosen manoeuvres of a Hermes plan into a new Principia flight
// plan of the active vessel. The user's existing flight plans are never modified.
// Must be called from the Unity main thread.
internal static class PlanWriter {
  // `created` tells whether a flight plan was added (even if not all of its
  // manoeuvres were): Principia's planner must then be refreshed
  // (PrincipiaBridge.RefreshPlanner).
  public static ActionResult Write(PrincipiaBridge bridge,
                                   Vessel vessel,
                                   HermesPlan plan,
                                   IList<int> indices,
                                   long max_steps,
                                   double tolerance,
                                   out bool created) {
    created = false;
    if (!bridge.CanWrite) {
      return ActionResult.Refused(
          $"Writes to Principia are disabled ({bridge.ReadOnlyReason}).");
    }
    string guid = vessel.id.ToString();
    if (!bridge.Ready || !bridge.HasVessel(guid)) {
      return ActionResult.Refused(
          $"{vessel.vesselName} is not known to Principia.");
    }
    if (bridge.FlightPlanExists(guid) &&
        bridge.FlightPlanOptimizationDriverInProgress(guid) >= 0) {
      return ActionResult.Refused(
          "Principia's optimizer is running; not touching the plan.");
    }
    // FlightPlanCount only needs the vessel; it also tells afterwards whether
    // a plan was really created (FlightPlanExists is true for an old one).
    int plans_before = bridge.FlightPlanCount(guid);
    if (plans_before >= bridge.MaxFlightPlans) {
      return ActionResult.Refused(
          $"{vessel.vesselName} already has " +
          $"{bridge.MaxFlightPlans} flight plans; delete one " +
          "in Principia's flight planner first.");
    }

    double now = bridge.CurrentTime();
    List<PlannedManoeuvre> selected = plan.Select(
        indices, now, out double? horizon, out int skipped_past);
    double initial_mass = vessel.GetTotalMass();
    // Before the write: if a part's module throws here, no flight plan was made.
    (double, double)? engines = PrincipiaActions.ActiveEngines(vessel);
    PlanConverter.Result converted;
    try {
      converted = PlanConverter.Convert(
          selected, horizon, now, initial_mass, name =>
              Bodies.Find(name) is CelestialBody body ? bridge.KeyOf(body)
                                                      : (ulong?)null);
    } catch (InvalidOperationException e) {
      return ActionResult.Refused(e.Message);
    }

    // Everything is checked: from here on we write.
    bridge.FlightPlanCreate(guid, converted.FinalTime, initial_mass);
    // The count implies that the flight plan exists, which
    // FlightPlanSelected needs.
    if (bridge.FlightPlanCount(guid) != plans_before + 1) {
      return ActionResult.Failed("Principia did not create the flight plan.");
    }
    created = true;
    int plan_index = bridge.FlightPlanSelected(guid);
    var log = new StringBuilder();
    PrincipiaStatus? incomplete = null;
    try {
      log.Append($"Hermes plan '{plan.Mission}' ({plan.Source}) -> flight plan " +
                 $"{plan_index} of {vessel.vesselName}, " +
                 Invariant($"t={now:R}, m0={initial_mass:R} t, final_time={converted.FinalTime:R}"));
      // A new plan starts with Principia's default step limit and tolerance;
      // use the ones chosen in the window before the burns make the plan long
      // to integrate.
      PrincipiaStatus steps_status =
          bridge.FlightPlanSetStepParameters(guid, max_steps, tolerance);
      log.Append(Invariant($"\n  max_steps={max_steps}, tolerance={tolerance:R} m -> ") +
                 $"{steps_status}");
      // `FlightPlan::Insert` refuses a burn (singular, does not fit) without
      // inserting it, but a burn it did insert still comes with the status of
      // the integration that follows (e.g. the maximum step count was
      // reached). Only the number of manoeuvres tells the two apart. An
      // incomplete integration is fine: the user raises the step count in the
      // planner.
      for (int i = 0; i < converted.Burns.Count; ++i) {
        int index = bridge.FlightPlanNumberOfManoeuvres(guid);
        PrincipiaStatus status =
            bridge.FlightPlanInsert(guid, converted.Burns[i], index);
        bool inserted = bridge.FlightPlanNumberOfManoeuvres(guid) == index + 1;
        log.Append($"\n  {converted.Names[i]}: {converted.Burns[i].ToJson()} " +
                   $"-> {status}{(inserted ? "" : ", not inserted")}");
        if (!inserted) {
          Log.Warning(log.ToString());
          return ActionResult.Failed(
              $"Flight plan {PlanLetter(plan_index)}: " +
              $"{converted.Names[i]} rejected by Principia ({status}). " +
              $"{i} of {converted.Burns.Count} manoeuvre(s) added.");
        }
        if (!status.Ok && incomplete == null) {
          incomplete = status;
        }
      }
      Log.Info(log.ToString());
    } catch {
      // Keep what was collected: it says how far the plan got.
      Log.Warning(log + "\n  interrupted by an exception");
      throw;
    }
    // The flight plan is written whatever they say. First in the message: the
    // status line shows only its beginning.
    List<string> warnings =
        BurnWarnings.For(selected[0], initial_mass, engines);
    string mismatch = string.Concat(warnings.Select(w => w + " "));
    string skipped = skipped_past > 0
        ? $" Skipped {skipped_past} past manoeuvre(s)."
        : "";
    string integration = incomplete == null
        ? ""
        : " Principia has not integrated the whole plan yet " +
          $"({incomplete.Value.Message}); raise \"Max. steps per segment\" " +
          $"(now {max_steps}) in the flight planner to see the rest.";
    int from_plan = plan.RestNeedsRecompute
        ? selected.Count(m => m.Origin == ManoeuvreOrigin.Plan)
        : 0;
    string rest = from_plan > 0
        ? $" From the plan, not recomputed: " +
          $"{HermesPlan.ManoeuvreCount(from_plan)}; recompute the whole " +
          "plan after the first burn."
        : "";
    return new ActionResult(
        warnings.Count > 0 ? MessageSeverity.Warning : MessageSeverity.Info,
        $"{mismatch}Added {converted.Burns.Count} manoeuvre(s) " +
        $"({string.Join(", ", converted.Names)}) to new flight plan " +
        $"{PlanLetter(plan_index)}.{skipped}{rest}{integration}");
  }

  // Principia names flight plans A, B, C...
  private static string PlanLetter(int index) =>
      index >= 0 && index < 26 ? ((char)('A' + index)).ToString()
                               : index.ToString();
}

}  // namespace Talaria

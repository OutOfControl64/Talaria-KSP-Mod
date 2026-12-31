using System;
using System.Collections.Generic;

namespace Talaria {

// Turns selected Hermes manoeuvres into Principia burns. Game-independent:
// bodies are resolved through `body_key`, so that everything can be checked
// before anything is written.
public static class PlanConverter {
  public const double Day = 86400;

  public sealed class Result {
    public List<BurnSpec> Burns = new List<BurnSpec>();
    public List<string> Names = new List<string>();
    // Desired final time of the new flight plan [game s].
    public double FinalTime;
    public double FinalMassTonnes;
  }

  // `horizon`: what comes next in the Hermes plan (HermesPlan.Select), or null.
  // `body_key` maps a body name to its BodyKey, or null if the game has no
  // such body. Throws
  // InvalidOperationException with a user-facing message if the plan cannot be
  // written.
  public static Result Convert(IList<PlannedManoeuvre> manoeuvres,
                               double? horizon,
                               double now,
                               double initial_mass_tonnes,
                               Func<string, ulong?> body_key) {
    if (manoeuvres.Count == 0) {
      throw new InvalidOperationException("No upcoming manoeuvres to add.");
    }
    var result = new Result();
    double mass = initial_mass_tonnes;
    double previous_end = now;
    foreach (PlannedManoeuvre m in manoeuvres) {
      string label = m.Label;
      var burn = new BurnSpec {
          Tnb = m.Tnb,
          IsInertiallyFixed = m.InertiallyFixed,
      };
      switch (m.Frame) {
        case PlannedFrameType.BodyCentredNonRotating:
          burn.Frame = FrameType.BodyCentredNonRotating;
          burn.CentreBody = Resolve(body_key, m.Centre, label);
          break;
        case PlannedFrameType.BodyCentredBodyDirection:
          burn.Frame = FrameType.BodyCentredBodyDirection;
          burn.PrimaryBody = Resolve(body_key, m.Primary, label);
          burn.SecondaryBody = Resolve(body_key, m.Secondary, label);
          // Two names of one body: the frame has no direction.
          if (burn.PrimaryBody == burn.SecondaryBody) {
            throw new InvalidOperationException(
                $"{label}: the frame's primary and secondary are the same " +
                $"body ('{m.Primary}', '{m.Secondary}').");
          }
          break;
        default:
          throw new InvalidOperationException(
              $"{label}: unsupported frame {m.Frame}.");
      }

      if (m.Finite != null) {
        // Hermes computed this burn for a given engine: keep it as is. Only
        // the actuator mark depends on which one it was.
        burn.Actuator = m.Finite.OnRcs ? Actuator.ActiveRcs
                                       : Actuator.ActiveEngines;
        burn.ThrustKilonewtons = m.Finite.ThrustNewtons / 1000;
        burn.SpecificImpulseSecondsG0 = m.Finite.SpecificImpulseSeconds;
      } else {
        burn.Actuator = Actuator.InstantImpulse;
        (burn.ThrustKilonewtons, burn.SpecificImpulseSecondsG0) =
            BurnMath.InstantImpulse(mass);
      }
      burn.InitialTime = InitialTime(m);
      BurnMath.Profile profile = BurnMath.Burn(mass, m.DeltaV,
                                               burn.ThrustKilonewtons,
                                               burn.SpecificImpulseSecondsG0);
      if (burn.InitialTime <= previous_end) {
        throw new InvalidOperationException(
            burn.InitialTime <= now
                ? $"{label} would start in the past."
                : $"{label} would start before the previous burn ends.");
      }
      previous_end = burn.InitialTime + profile.Duration;
      mass = profile.FinalMassTonnes;
      result.Burns.Add(burn);
      result.Names.Add(label);
    }
    result.FinalMassTonnes = mass;
    // A day past the next flyby or manoeuvre, and no more: a long flight plan
    // is heavy for the computer. In any case a day past the last burn.
    result.FinalTime = Math.Max(previous_end, horizon ?? previous_end) + Day;
    return result;
  }

  // The ignition time of the burn written for `m` [game s]: the start of a
  // finite burn, or for an impulse the start of Principia's "Instant Impulse"
  // centred so that half of the Δv is reached at the impulse time. The
  // Instant Impulse's acceleration is proportional to the mass, so this does
  // not depend on it.
  public static double InitialTime(PlannedManoeuvre m) {
    if (m.Finite != null) {
      return m.Finite.StartTime;
    }
    var (thrust, isp) = BurnMath.InstantImpulse(1);
    return m.Time - BurnMath.Burn(1, m.DeltaV, thrust, isp).TimeOfHalfDeltaV;
  }

  private static ulong Resolve(Func<string, ulong?> body_key,
                               string name,
                               string label) =>
      body_key(name) ??
      throw new InvalidOperationException(
          $"{label}: no body named '{name}' in this game.");
}

}  // namespace Talaria

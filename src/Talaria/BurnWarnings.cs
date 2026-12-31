using System;
using System.Collections.Generic;
using System.Globalization;
using static System.FormattableString;

namespace Talaria {

// What of the vessel differs from what Hermes computed the first burn of a new
// flight plan for. Game-independent.
public static class BurnWarnings {
  // Relative differences above this are reported.
  public const double Tolerance = 0.02;

  // One sentence for each, for the user; none for an instant impulse, which
  // does not depend on the vessel. `active_engines`: the thrust [kN] and Isp
  // [s] of the ignited engines, or null without one: they are usually ignited
  // later. They say nothing about a burn on RCS.
  public static List<string> For(
      PlannedManoeuvre first,
      double vessel_mass_tonnes,
      (double thrust, double isp)? active_engines) {
    var warnings = new List<string>();
    if (first.Finite == null) {
      return warnings;
    }
    double hermes_mass = HermesInitialMassTonnes(first);
    if (Differs(vessel_mass_tonnes, hermes_mass)) {
      // The burn is written with Hermes' engine: its duration is proportional
      // to the mass.
      string duration = vessel_mass_tonnes > hermes_mass ? "longer"
                                                         : "shorter";
      warnings.Add(
          Invariant($"Vessel mass {vessel_mass_tonnes:F3} t, Hermes assumed ") +
          Invariant($"{hermes_mass:F3} t: {first.Label} will be {duration} ") +
          "than planned.");
    }
    double hermes_thrust = first.Finite.ThrustNewtons / 1000;
    double hermes_isp = first.Finite.SpecificImpulseSeconds;
    if (!first.Finite.OnRcs &&
        active_engines is var (thrust, isp) &&
        (Differs(thrust, hermes_thrust) || Differs(isp, hermes_isp))) {
      warnings.Add($"Active engines {Engine(thrust, isp)}; Hermes planned " +
                   $"{first.Label} with {Engine(hermes_thrust, hermes_isp)}.");
    }
    return warnings;
  }

  // The mass Hermes assumed at the start of a finite burn, from its duration
  // (constant thrust: Δm = ṁ·t and the rocket equation) [t]; NaN without a Δv.
  public static double HermesInitialMassTonnes(PlannedManoeuvre m) {
    double exhaust_velocity =
        m.Finite.SpecificImpulseSeconds * BurnMath.StandardGravity;
    double mass_flow = m.Finite.ThrustNewtons / exhaust_velocity;  // kg/s
    double fraction = 1 - Math.Exp(-m.DeltaV / exhaust_velocity);
    return fraction > 0
        ? mass_flow * m.Finite.DurationSeconds / fraction / 1000
        : double.NaN;
  }

  // False if one is NaN.
  private static bool Differs(double a, double b) =>
      Math.Abs(a - b) > Tolerance * Math.Max(Math.Abs(a), Math.Abs(b));

  // "146.8 kN, Isp 451 s", "0.445 kN, Isp 220 s": a difference above the
  // tolerance shows.
  private static string Engine(double thrust, double isp) =>
      thrust.ToString(thrust < 10 ? "F3" : "F1",
                      CultureInfo.InvariantCulture) +
      Invariant($" kN, Isp {isp:F0} s");
}

}  // namespace Talaria

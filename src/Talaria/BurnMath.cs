using System;

namespace Talaria {

// Rocket equation helpers for turning Hermes manoeuvres into Principia burns.
// Units follow Principia's `Burn`: kN, tonnes, seconds, Isp in s·g₀ (so that
// kN / t = m/s²).
public static class BurnMath {
  public const double StandardGravity = 9.80665;  // m/s², Principia's g₀.

  public struct Profile {
    public double Duration;          // s
    public double TimeOfHalfDeltaV;  // s after ignition
    public double FinalMassTonnes;
  }

  // Constant-thrust burn of `delta_v` from `initial_mass_tonnes`.
  public static Profile Burn(double initial_mass_tonnes,
                             double delta_v,
                             double thrust_kilonewtons,
                             double specific_impulse_seconds_g0) {
    if (!(initial_mass_tonnes > 0) || !(thrust_kilonewtons > 0) ||
        !(specific_impulse_seconds_g0 > 0) || !(delta_v >= 0)) {
      throw new ArgumentOutOfRangeException(
          nameof(delta_v),
          $"bad burn: m0={initial_mass_tonnes} t, Δv={delta_v} m/s, " +
          $"F={thrust_kilonewtons} kN, Isp={specific_impulse_seconds_g0} s");
    }
    double exhaust_velocity = specific_impulse_seconds_g0 * StandardGravity;
    double mass_flow = thrust_kilonewtons / exhaust_velocity;  // t/s
    double final_mass =
        initial_mass_tonnes * Math.Exp(-delta_v / exhaust_velocity);
    double half_mass =
        initial_mass_tonnes * Math.Exp(-delta_v / (2 * exhaust_velocity));
    return new Profile {
        Duration = (initial_mass_tonnes - final_mass) / mass_flow,
        TimeOfHalfDeltaV = (initial_mass_tonnes - half_mass) / mass_flow,
        FinalMassTonnes = final_mass,
    };
  }

  // Principia's "Instant Impulse" (`BurnEditor.UseTheForceLuke`): an engine
  // giving 1000 m/s² at the start of the burn with an Isp of 1000 s, so that
  // the burn lasts at most ~9.8 s whatever its Δv.
  public const double InstantImpulseRange = 1000;

  public static (double thrust_kilonewtons, double specific_impulse_seconds_g0)
      InstantImpulse(double initial_mass_tonnes) =>
      (initial_mass_tonnes * InstantImpulseRange, InstantImpulseRange);
}

}  // namespace Talaria

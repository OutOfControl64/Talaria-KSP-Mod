using System;
using System.Globalization;

namespace Talaria {

// A Hermes manoeuvre as typed into the fields of Principia's burn editor
// (`BurnEditor`): the Δv components in m/s and the ignition time as the
// duration of the coast from the start of the flight plan. The texts are
// what Principia's parsers accept (`TryParseDouble`,
// `PrincipiaTimeSpan.TryParse`), in the invariant culture.
public sealed class BurnEditorFields {
  public string Tangent;
  public string Normal;
  public string Binormal;
  // Null if the manoeuvre starts before the flight plan, which Principia's
  // field cannot express.
  public string Time;
  // Ignition time minus the start of the flight plan [s].
  public double CoastSeconds;

  public static BurnEditorFields From(PlannedManoeuvre m,
                                      double flight_plan_initial_time) {
    double coast = PlanConverter.InitialTime(m) - flight_plan_initial_time;
    return new BurnEditorFields {
        Tangent = Speed(m.Tnb.X),
        Normal = Speed(m.Tnb.Y),
        Binormal = Speed(m.Tnb.Z),
        Time = coast > 0 ? Duration(coast) : null,
        CoastSeconds = coast,
    };
  }

  // Principia shows the components to the mm/s or finer; more digits than
  // that change nothing in the burn.
  public static string Speed(double metres_per_second) =>
      metres_per_second.ToString("0.000", CultureInfo.InvariantCulture);

  // Seconds only: accepted whatever the length of the day, unlike the "d"
  // field whose symbol depends on it (e.g. "d6" on Kerbin).
  public static string Duration(double seconds) =>
      seconds.ToString("0.000", CultureInfo.InvariantCulture) + " s";
}

}  // namespace Talaria

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace Talaria {

// Position and velocity of a body or vessel relative to `Centre`, in metres
// and metres per second.
public sealed class RelativeState {
  public string Name;
  public string Centre;
  public Vec3 Q;
  public Vec3 P;
}

// The vessel's state read from Principia, handed to Hermes as
// `request_<id>.json` in the link folder.
// Hermes uses it instead of a kRPC reading: the vectors are already in ICRS,
// so no calibration is needed. With `Kind` "tcm" it also asks Hermes to
// recompute the correction from that state.
public sealed class StateRequest {
  public const string FormatName = "talaria.request";
  public const int FormatVersion = 1;
  public const string KindState = "state";
  public const string KindTcm = "tcm";
  // For "tcm": recompute the whole rest of the plan. Talaria before 0.26 could
  // also ask for the next manoeuvre only (TcmSummary.ScopeNext).
  public const string ScopeAll = "all";

  public string Kind = KindState;
  // For "tcm": the TCM is planned this long after `Time` [h].
  public double TcmDelayHours;
  // For "tcm": Hermes neither moves nor merges the TCM, however small.
  public bool TcmExact;

  public string Id;
  public string CreatedUtc;
  public string TalariaVersion;
  public string PrincipiaVersion;
  // Game time: TT seconds since Principia's game epoch.
  public double Time;
  public string VesselName;
  public string VesselGuid;
  public double VesselMassTonnes;
  // Mission elapsed time, as KSP's MET clock [s]; Hermes derives the launch
  // time from it (`time - met_s`).
  public double VesselMetSeconds;
  // Thrust [kN] and Isp [s] of the ignited engines and of the enabled RCS, as
  // Principia's burn editor computes them; null without thrust.
  public (double Thrust, double Isp)? VesselEngines;
  public (double Thrust, double Isp)? VesselRcs;
  // The vessel cut at its decouplers; null if it could not be read.
  public VesselSections VesselSections;
  // Vessel relative to its main body, ICRS axes.
  public RelativeState Vessel;
  // Every body except the Sun relative to its parent, ICRS axes.
  public List<RelativeState> Bodies = new List<RelativeState>();
  // What Principia returned, for checking the conversion: the vessel in
  // `AliceSun` axes and `CelestialSphereRotation()`.
  public Vec3 RawQ;
  public Vec3 RawP;
  public Quat CelestialSphereRotation;

  public static string NewId(DateTime utc) =>
      utc.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture) +
      "-" + Guid.NewGuid().ToString("N").Substring(0, 6);

  public string FileName => $"request_{Id}.json";

  public string ToJson() {
    var json = new StringBuilder();
    json.Append("{\n");
    json.Append("  ").Append(Json.Field("format", FormatName)).Append(",\n");
    json.Append("  ").Append(Json.Field("version", FormatVersion))
        .Append(",\n");
    json.Append("  ").Append(Json.Field("kind", Kind)).Append(",\n");
    json.Append("  ").Append(Json.Field("id", Id)).Append(",\n");
    json.Append("  ").Append(Json.Field("created_utc", CreatedUtc))
        .Append(",\n");
    json.Append("  ").Append(Json.Field("talaria_version", TalariaVersion))
        .Append(",\n");
    json.Append("  ").Append(Json.Field("principia_version", PrincipiaVersion))
        .Append(",\n");
    json.Append("  ").Append(Json.Field("time", Time)).Append(",\n");
    if (Kind == KindTcm) {
      json.Append("  \"tcm\": {").Append(Json.Field("delay_h", TcmDelayHours))
          .Append(", ").Append(Json.Field("scope", ScopeAll))
          .Append(", ").Append(Json.Field("exact", TcmExact)).Append("},\n");
    }
    json.Append("  \"vessel\": {")
        .Append(Json.Field("name", VesselName)).Append(", ")
        .Append(Json.Field("guid", VesselGuid)).Append(", ")
        .Append(Json.Field("mass_t", VesselMassTonnes)).Append(", ")
        .Append(Json.Field("met_s", VesselMetSeconds))
        .Append(PropulsionJson("engines", VesselEngines))
        .Append(PropulsionJson("rcs", VesselRcs))
        .Append(SectionsJson(VesselSections)).Append("},\n");
    json.Append("  \"state\": ").Append(StateJson(Vessel, name: false))
        .Append(",\n");
    json.Append("  \"bodies\": [");
    for (int i = 0; i < Bodies.Count; ++i) {
      json.Append(i == 0 ? "\n    " : ",\n    ")
          .Append(StateJson(Bodies[i], name: true));
    }
    json.Append(Bodies.Count > 0 ? "\n  ],\n" : "],\n");
    json.Append("  \"raw\": {\"vessel_from_parent\": {\"q\": ").Append(RawQ)
        .Append(", \"p\": ").Append(RawP)
        .Append("}, \"celestial_sphere_rotation_wxyz\": ")
        .Append(CelestialSphereRotation).Append("}\n");
    json.Append("}\n");
    return json.ToString();
  }

  // Writes the request atomically (temporary file, then rename) so that
  // Hermes never reads half a file; returns the final path.
  public string Write(string directory) {
    string path = Path.Combine(directory, FileName);
    AtomicFile.WriteAllText(path, ToJson());
    return path;
  }

  // `, "<name>": {"thrust_n": …, "isp_s": …}`, or nothing without thrust.
  private static string PropulsionJson(string name,
                                       (double Thrust, double Isp)? p) =>
      p is var (thrust, isp)
          ? $", \"{name}\": {{" + Json.Field("thrust_n", thrust * 1000) +
            ", " + Json.Field("isp_s", isp) + "}"
          : "";

  // `, "sections": […], "joints": […]`, or nothing without sections.
  private static string SectionsJson(VesselSections vessel) {
    if (vessel == null) {
      return "";
    }
    var sections = vessel.Sections.Select(
        s => "\n    {" + Json.Field("mass_t", s.MassTonnes) +
             ", \"engines\": [" +
             string.Join(", ", s.Engines.Select(EnginesJson)) + "]" +
             PropulsionJson("rcs", s.Rcs) + "}");
    var joints = vessel.Joints.Select(
        j => "{\"sections\": " + Json.Array(j.Inner, j.Outer) + ", " +
             Json.Field("stage", j.Stage) + "}");
    return ",\n   \"sections\": [" + string.Join(",", sections) + "],\n" +
           "   \"joints\": [" + string.Join(", ", joints) + "]";
  }

  private static string EnginesJson(SectionEngines engines) =>
      "{" + Json.Field("title", engines.Title) + ", " +
      Json.Field("count", engines.Count) + ", " +
      Json.Field("ignited", engines.Ignited) + ", " +
      Json.Field("stage", engines.Stage) + ", " +
      Json.Field("thrust_n", engines.Thrust * 1000) + ", " +
      Json.Field("isp_s", engines.Isp) + "}";

  private static string StateJson(RelativeState state, bool name) =>
      "{" + (name ? Json.Field("name", state.Name) + ", " : "") +
      Json.Field("centre", state.Centre) + ", " +
      "\"q\": " + state.Q + ", \"p\": " + state.P + "}";
}

}  // namespace Talaria

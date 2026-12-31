using System;
using System.IO;
using System.Linq;
using System.Text;
using static System.FormattableString;

namespace Talaria {

// What the controller reads from Principia for the active vessel: its state for
// Hermes, the diagnostic dumps, the start of its flight plan.
// Every call establishes Principia's preconditions first (see
// PrincipiaBridge). Main thread only.
internal sealed class PrincipiaActions {
  public PrincipiaActions(PrincipiaBridge bridge) {
    bridge_ = bridge;
  }

  // The active vessel's guid if Principia manages it, else null.
  public string VesselGuid(out Vessel vessel) {
    vessel = FlightGlobals.ActiveVessel;
    if (vessel == null || !bridge_.Ready) {
      return null;
    }
    string guid = vessel.id.ToString();
    return bridge_.HasVessel(guid) ? guid : null;
  }

  // The active vessel's guid if Principia manages it and it has a flight
  // plan (the precondition of every flight plan call), else null and why.
  public string FlightPlanGuid(out Vessel vessel, out string error) {
    string guid = VesselGuid(out vessel);
    error = guid == null ? Messages.NoVessel
            : !bridge_.FlightPlanExists(guid)
                ? $"{vessel.vesselName} has no flight plan."
                : null;
    return error == null ? guid : null;
  }

  // The start of the active vessel's selected flight plan, or null if it has
  // none.
  public double? FlightPlanInitialTime() {
    string guid = FlightPlanGuid(out _, out _);
    return guid == null ? (double?)null
                        : bridge_.FlightPlanGetInitialTime(guid);
  }

  // Mission time as KSP's MET clock shows it (zero before the launch); not
  // vessel.missionTime, which Vessel.Update may set only after our Update.
  internal static double MissionTime(Vessel vessel) =>
      vessel.situation == Vessel.Situations.PRELAUNCH
          ? 0
          : Planetarium.GetUniversalTime() - vessel.launchTime;

  // The active vessel's state and all bodies' states, in ICRS axes, with a
  // new id; null if Principia does not know the vessel.
  public StateRequest ReadState() {
    if (!(ReadVessel() is VesselReading r)) {
      return null;
    }
    DateTime now = DateTime.UtcNow;
    var request = new StateRequest {
        Id = StateRequest.NewId(now),
        CreatedUtc = Format.UtcTimestamp(now),
        TalariaVersion = TalariaController.TalariaVersion,
        PrincipiaVersion = bridge_.Version,
        Time = r.Time,
        VesselName = r.Vessel.vesselName,
        VesselGuid = r.Guid,
        VesselMassTonnes = r.Vessel.GetTotalMass(),
        VesselMetSeconds = MissionTime(r.Vessel),
        VesselEngines = ActiveEngines(r.Vessel),
        VesselRcs = ActiveRcs(r.Vessel),
        VesselSections = VesselPartsReader.ReadSections(r.Vessel),
        Vessel = new RelativeState {
            Centre = r.Parent.bodyName,
            Q = Frames.AliceSunToIcrs(r.Rotation, r.Q),
            P = Frames.AliceSunToIcrs(r.Rotation, r.P),
        },
        RawQ = r.Q,
        RawP = r.P,
        CelestialSphereRotation = r.Rotation,
    };
    foreach (CelestialBody body in FlightGlobals.Bodies) {
      if (Bodies.IsSun(body)) {
        continue;  // CelestialFromParent CHECKs on the Sun.
      }
      var (q, p) = bridge_.CelestialFromParent(body);
      request.Bodies.Add(new RelativeState {
          Name = body.bodyName,
          Centre = body.referenceBody.bodyName,
          Q = Frames.AliceSunToIcrs(r.Rotation, q),
          P = Frames.AliceSunToIcrs(r.Rotation, p),
      });
    }
    return request;
  }

  // Diagnostic dump: the vessel's state as Principia and KSP see it.
  public ActionResult DumpState() {
    if (!(ReadVessel() is VesselReading r)) {
      return ActionResult.Refused(Messages.NoVessel);
    }
    double ut = Planetarium.GetUniversalTime();
    Vector3d ksp_q = r.Vessel.orbit.getRelativePositionAtUT(ut);
    Vector3d ksp_p = r.Vessel.orbit.getOrbitalVelocityAtUT(ut);

    var json = new StringBuilder();
    json.Append("{");
    json.Append(Json.Field("vessel", r.Vessel.vesselName)).Append(",");
    json.Append(Json.Field("guid", r.Guid)).Append(",");
    json.Append(Json.Field("principia_version", bridge_.Version)).Append(",");
    json.Append(Json.Field("ksp_ut", ut)).Append(",");
    json.Append(Json.Field("principia_time", r.Time)).Append(",");
    json.Append(Json.Field("parent", r.Parent.bodyName)).Append(",");
    json.Append(Json.Field("parent_index", r.Parent.flightGlobalsIndex))
        .Append(",");
    json.Append("\"vessel_from_parent\":{\"q\":").Append(r.Q)
        .Append(",\"p\":").Append(r.P).Append("},");
    json.Append("\"ksp_orbit_relative\":{\"q\":")
        .Append(Json.Array(ksp_q.x, ksp_q.y, ksp_q.z))
        .Append(",\"p\":").Append(Json.Array(ksp_p.x, ksp_p.y, ksp_p.z))
        .Append("},");
    if (!Bodies.IsSun(r.Parent)) {
      var (body_q, body_p) =
          bridge_.CelestialFromParent(r.Parent);
      json.Append("\"parent_from_its_parent\":{")
          .Append(Json.Field("grandparent", r.Parent.referenceBody.bodyName))
          .Append(",\"q\":").Append(body_q)
          .Append(",\"p\":").Append(body_p).Append("},");
    }
    json.Append("\"celestial_sphere_rotation_wxyz\":").Append(r.Rotation);
    json.Append("}");

    string path = WriteDump("state", json.ToString());
    return ActionResult.Done(
        $"State of {r.Vessel.vesselName} around {r.Parent.bodyName} " +
        Invariant($"at t={r.Time:F3} written to {path}"));
  }

  // Diagnostic dump: the selected flight plan's manoeuvres as Principia
  // returns them.
  public ActionResult ReadFlightPlan() {
    string guid = FlightPlanGuid(out Vessel vessel, out string error);
    if (guid == null) {
      return ActionResult.Refused(error);
    }
    int selected = bridge_.FlightPlanSelected(guid);
    int count = bridge_.FlightPlanNumberOfManoeuvres(guid);
    var json = new StringBuilder();
    json.Append("{");
    json.Append(Json.Field("vessel", vessel.vesselName)).Append(",");
    json.Append(Json.Field("principia_version", bridge_.Version)).Append(",");
    json.Append(Json.Field("principia_time", bridge_.CurrentTime()))
        .Append(",");
    json.Append(Json.Field("flight_plans", bridge_.FlightPlanCount(guid)))
        .Append(",");
    json.Append(Json.Field("selected", selected)).Append(",");
    json.Append("\"manoeuvres\":[");
    for (int i = 0; i < count; ++i) {
      if (i > 0) {
        json.Append(",");
      }
      json.Append(bridge_.FlightPlanGetManoeuvre(guid, i).ToJson());
    }
    json.Append("]}");

    string path = WriteDump("flight_plan", json.ToString());
    return ActionResult.Done(
        $"Flight plan {selected} of {vessel.vesselName}: {count} " +
        $"manoeuvre(s) written to {path}");
  }

  // The active vessel relative to its main body as Principia returns it.
  private struct VesselReading {
    public string Guid;
    public Vessel Vessel;
    public CelestialBody Parent;
    public double Time;
    public Vec3 Q, P;
    public Quat Rotation;
  }

  private VesselReading? ReadVessel() {
    string guid = VesselGuid(out Vessel vessel);
    if (guid == null) {
      return null;
    }
    CelestialBody parent = vessel.mainBody;
    // Principia re-parents the vessel if this is not its current main body.
    var (q, p) = bridge_.VesselFromParent(parent, guid);
    return new VesselReading {
        Guid = guid,
        Vessel = vessel,
        Parent = parent,
        Time = bridge_.CurrentTime(),
        Q = q,
        P = p,
        Rotation = bridge_.CelestialSphereRotation(),
    };
  }

  // Thrust and Isp of the ignited engines, as Principia's burn editor
  // computes them (`BurnEditor.ComputeEngineCharacteristics`), or null.
  internal static (double, double)? ActiveEngines(Vessel vessel) {
    Vector3d reference_direction = vessel.ReferenceTransform.up;
    double thrust = 0, thrust_over_isp = 0;
    foreach (Part part in vessel.parts) {
      foreach (PartModule module in part.Modules) {
        if (module is ModuleEngines engine && engine.EngineIgnited &&
            EngineOutput(engine, reference_direction) is var (f, isp)) {
          thrust += f;
          thrust_over_isp += f / isp;
        }
      }
    }
    return thrust > 0 ? (thrust, thrust / thrust_over_isp)
                      : ((double, double)?)null;
  }

  // Thrust and Isp of the enabled RCS, as Principia's burn editor computes
  // them (`BurnEditor.ComputeRCSCharacteristics`), or null.
  private static (double, double)? ActiveRcs(Vessel vessel) {
    Vector3d reference_direction = vessel.ReferenceTransform.up;
    double thrust = 0, thrust_over_isp = 0;
    foreach (Part part in vessel.parts) {
      foreach (PartModule module in part.Modules) {
        if (module is ModuleRCS rcs && rcs.rcsEnabled &&
            RcsOutput(rcs, reference_direction) is var (f, isp)) {
          thrust += f;
          thrust_over_isp += f / isp;
        }
      }
    }
    return thrust > 0 ? (thrust, thrust / thrust_over_isp)
                      : ((double, double)?)null;
  }

  // Vacuum thrust [kN] along the vessel's axis and Isp [s] of one engine,
  // ignited or not; null without thrust.
  internal static (double, double)? EngineOutput(ModuleEngines engine,
                                                 Vector3d axis) {
    if (engine.thrustTransforms == null ||
        engine.thrustTransforms.Count == 0) {
      return null;
    }
    double alignment = engine.thrustTransforms.Average(
        t => Math.Max(0, Vector3d.Dot(axis, -t.forward)));
    double f = engine.MaxThrustOutputVac(useThrustLimiter: true) * alignment;
    double isp = engine.atmosphereCurve.Evaluate(0);
    return f > 0 && isp > 0 ? (f, isp) : ((double, double)?)null;
  }

  // The same for one RCS module.
  internal static (double, double)? RcsOutput(ModuleRCS rcs, Vector3d axis) {
    if (rcs.thrusterTransforms == null) {
      return null;
    }
    double alignment =
        rcs.thrusterTransforms
            .Where(t => t.gameObject.activeInHierarchy)
            .Sum(t => Math.Max(
                     0,
                     Vector3d.Dot(axis,
                                  rcs.useZaxis ? -t.forward : -t.up)));
    double f = rcs.thrusterPower * alignment;
    double isp = rcs.atmosphereCurve.Evaluate(0);
    return f > 0 && isp > 0 ? (f, isp) : ((double, double)?)null;
  }

  // Dumps go to GameData/Talaria/PluginData/stage0/<kind>_<timestamp>.json.
  private static string WriteDump(string kind, string json) {
    string directory = Path.Combine(KSPUtil.ApplicationRootPath,
                                    "GameData", "Talaria", "PluginData",
                                    "stage0");
    Directory.CreateDirectory(directory);
    string path = Path.Combine(
        directory, $"{kind}_{DateTime.Now:yyyyMMdd_HHmmss}.json");
    File.WriteAllText(path, json + "\n", new UTF8Encoding(false));
    Log.Info($"{kind}: {json}");
    return path;
  }

  private readonly PrincipiaBridge bridge_;
}

// The game's celestial bodies.
internal static class Bodies {
  // The body named `name` (case-insensitive), or null.
  public static CelestialBody Find(string name) =>
      FlightGlobals.Bodies.FirstOrDefault(
          b => string.Equals(b.bodyName, name,
                             StringComparison.OrdinalIgnoreCase));

  public static bool IsSun(CelestialBody body) =>
      body.referenceBody == null || body.referenceBody == body;
}

}  // namespace Talaria

using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.ExceptionServices;

namespace Talaria {

// Late-bound access to `principia.ksp_plugin_adapter.Interface`, the internal
// interface used by Principia's own flight planner. Principia has had no API for
// other mods since Laurent (Dec 2025), so everything goes through reflection.
//
// A bad call does not throw: Principia CHECKs and takes KSP down. Every method
// here therefore documents the precondition Principia CHECKs, and callers must
// establish it first (HasVessel before any vessel call, FlightPlanExists before
// any call on the selected flight plan, 0 <= index < count for manoeuvres).
internal sealed class PrincipiaBridge {
  // The assembly name (`<AssemblyName>` in ksp_plugin_adapter.csproj), not the
  // file name: KSP loads GameData/Principia/ksp_plugin_adapter.dll as
  // `principia.ksp_plugin_adapter`.
  public const string AdapterAssemblyName = "principia.ksp_plugin_adapter";
  private const string ns = "principia.ksp_plugin_adapter.";

  // Principia versions this mod has been checked against. Anything else
  // starts in safe mode: reads are guarded by the same preconditions,
  // Principia is only read on a click and writes are refused, until the user
  // turns safe mode off for that exact version (SafeMode, CanWrite). The
  // write members are bound on every version, so the gate may change at
  // runtime; RequireWrite checks it at every write.
  // Check each new Principia release before adding it here.
  private static readonly string[] tested_versions = {
      // GetVersion returns the full `git describe` string.
      "2026091103-Lévy-0-gc6db14e961191ce8fd931d3302bfa7f7e80d0ecd",
      "2026101016-Lichnerowicz-0-g759238feafbefab3c5382215ed19322048cf8467",
      "2026110907-Lie-0-g242a88d95867b9d39557ed1a40269f51d979cdea",
      "2026120901-Lindelöf-0-gefa6ded93dd2453b3b08bccdef79af947648f0b7",
  };

  public string BuildDate => self_test_.BuildDate;
  public string Version => self_test_.Version;
  public string Platform => self_test_.Platform;
  public bool CanWrite => self_test_.CanWrite;
  // Why writes are disabled, or null.
  public string ReadOnlyReason => self_test_.ReadOnlyReason;
  public SelfTestReport SelfTest => self_test_;
  // Untested version without the user's consent: callers only call Principia
  // on a click, and writes are refused.
  public bool SafeMode => self_test_.SafeMode;
  // Untested version for which the user turned safe mode off.
  public bool SafeModeTurnedOff => self_test_.SafeModeTurnedOff;

  // The version the user turned safe mode off for (from the settings), or
  // null; ends the safe mode if it is this one (SafeModeOff.Matches).
  public void SetSafeModeOffFor(string version) {
    self_test_.SafeModeOffFor = version;
  }

  // The startup self-test: binds everything up front and checks every type,
  // field and signature the mod uses. Returns null (and a reason) if anything
  // needed to read is missing or changed; if only something needed to write
  // is, the bridge is read-only (see SelfTest).
  public static PrincipiaBridge TryCreate(out string error) {
    var bridge = new PrincipiaBridge();
    try {
      if (!bridge.Bind(out error)) {
        return null;
      }
    } catch (Exception e) {
      error = "Binding failed: " + e;
      return null;
    }
    return bridge;
  }

  // Principia's plugin handle, or IntPtr.Zero when the plugin is not running
  // (e.g. before the scenario is loaded).
  public IntPtr Plugin() {
    if (adapter_ == null) {  // Unity null: also true once destroyed.
      // FindObjectOfType walks all objects: while the adapter is missing,
      // look for it at most once a second.
      float now = UnityEngine.Time.realtimeSinceStartup;
      if (now < next_adapter_search_) {
        return IntPtr.Zero;
      }
      next_adapter_search_ = now + 1;
      adapter_ = UnityEngine.Object.FindObjectOfType(adapter_type_) as
                     UnityEngine.Object;
      if (adapter_ == null) {
        return IntPtr.Zero;
      }
    }
    return (IntPtr)Invoke(adapter_plugin_, adapter_);
  }

  public bool Ready => Plugin() != IntPtr.Zero;

  public double CurrentTime() => (double)Call(current_time_, Plugin());

  public bool HasVessel(string vessel_guid) =>
      (bool)Call(has_vessel_, Plugin(), vessel_guid);

  // Principia's key of `body` (see BodyKey): the CityHash64 of its `name`, as
  // Principia's adapter computes it, since Lie; its flightGlobalsIndex before.
  public ulong KeyOf(CelestialBody body) {
    if (city_hash_ == null) {
      return (ulong)body.flightGlobalsIndex;
    }
    if (!cities_.TryGetValue(body.name, out ulong city)) {
      city = (ulong)Call(city_hash_, body.name);
      cities_.Add(body.name, city);
    }
    return city;
  }

  // Precondition: HasVessel(vessel_guid). `parent` must be the vessel's
  // current main body: Principia re-parents the vessel otherwise.
  // Returns position and velocity relative to the parent, in the axes Principia
  // hands to `Orbit.UpdateFromStateVectors`.
  public (Vec3 q, Vec3 p) VesselFromParent(CelestialBody parent,
                                           string vessel_guid) =>
      ReadQP(Call(vessel_from_parent_, Plugin(), ToPrincipiaKey(KeyOf(parent)),
                  vessel_guid));

  // Precondition: `celestial` is not the Sun (Principia CHECKs).
  public (Vec3 q, Vec3 p) CelestialFromParent(CelestialBody celestial) =>
      ReadQP(Call(celestial_from_parent_, Plugin(),
                  ToPrincipiaKey(KeyOf(celestial))));

  // Rotation between the celestial sphere (ICRS) and the game world.
  public Quat CelestialSphereRotation() {
    object wxyz = Call(celestial_sphere_rotation_, Plugin());
    return new Quat {
        W = (double)wxyz_w_.GetValue(wxyz),
        X = (double)wxyz_x_.GetValue(wxyz),
        Y = (double)wxyz_y_.GetValue(wxyz),
        Z = (double)wxyz_z_.GetValue(wxyz),
    };
  }

  // Precondition for all flight plan calls: HasVessel(vessel_guid).
  public bool FlightPlanExists(string vessel_guid) =>
      (bool)Call(flight_plan_exists_, Plugin(), vessel_guid);

  public int FlightPlanCount(string vessel_guid) =>
      (int)Call(flight_plan_count_, Plugin(), vessel_guid);

  // Precondition: FlightPlanExists(vessel_guid).
  public int FlightPlanSelected(string vessel_guid) =>
      (int)Call(flight_plan_selected_, Plugin(), vessel_guid);

  // Precondition: FlightPlanExists(vessel_guid). Index of the manoeuvre
  // being optimized, or -1. Leave the plan alone while it is >= 0. Bound with
  // the writes it guards, so only available with CanWrite.
  public int FlightPlanOptimizationDriverInProgress(string vessel_guid) {
    RequireWrite();
    // Principia keeps a loaded flight plan serialized until it is first used,
    // and `Vessel::FlightPlanOptimizationDriverInProgress` does not
    // deserialize it (a `std::get` of the wrong alternative); the calls that
    // go through `GetFlightPlan` do. The adapter makes one for the active
    // vessel at every LateUpdate, but that is not ours to rely on.
    Call(flight_plan_number_of_manoeuvres_, Plugin(), vessel_guid);
    return (int)Call(flight_plan_optimization_driver_in_progress_,
                     Plugin(), vessel_guid);
  }

  // Adds a new flight plan and selects it; existing plans are left untouched.
  // Principia's planner allows at most `MaxFlightPlans` (its
  // `max_flight_plans`, or 10 if that cannot be read). Principia itself does
  // not CHECK it, only its window enforces it.
  public int MaxFlightPlans => self_test_.MaxFlightPlans;

  public void FlightPlanCreate(string vessel_guid,
                               double final_time,
                               double mass_in_tonnes) {
    RequireWrite();
    Call(flight_plan_create_, Plugin(), vessel_guid, final_time,
         mass_in_tonnes);
  }

  // Precondition: FlightPlanExists(vessel_guid).
  public int FlightPlanNumberOfManoeuvres(string vessel_guid) =>
      (int)Call(flight_plan_number_of_manoeuvres_, Plugin(), vessel_guid);

  // Precondition: FlightPlanExists, 0 <= index < FlightPlanNumberOfManoeuvres.
  public ManoeuvreInfo FlightPlanGetManoeuvre(string vessel_guid, int index) {
    object m = Call(flight_plan_get_manoeuvre_, Plugin(), vessel_guid, index);
    return new ManoeuvreInfo {
        Burn = ReadBurn(nm_burn_.GetValue(m)),
        InitialMassTonnes = (double)nm_initial_mass_.GetValue(m),
        FinalMassTonnes = (double)nm_final_mass_.GetValue(m),
        MassFlow = (double)nm_mass_flow_.GetValue(m),
        Duration = (double)nm_duration_.GetValue(m),
        FinalTime = (double)nm_final_time_.GetValue(m),
        TimeOfHalfDeltaV = (double)nm_time_of_half_delta_v_.GetValue(m),
    };
  }

  // Precondition: FlightPlanExists, 0 <= index <= FlightPlanNumberOfManoeuvres,
  // no optimization in progress. Operates on the selected flight plan.
  public PrincipiaStatus FlightPlanInsert(string vessel_guid,
                                          BurnSpec burn,
                                          int index) {
    RequireWrite();
    return ReadStatus(Call(flight_plan_insert_, Plugin(), vessel_guid,
                           MakeBurn(burn), index));
  }

  // Precondition: FlightPlanExists(vessel_guid). Game time.
  public double FlightPlanGetInitialTime(string vessel_guid) =>
      (double)Call(flight_plan_get_initial_time_, Plugin(), vessel_guid);

  // Access to the state of Principia's flight planner, through private members
  // of its adapter. Optional: if they changed, only the refresh of the planner
  // after an import (RefreshPlanner) is unavailable.
  public bool PlannerRefreshAccess => self_test_.PlannerProblem == null;
  public string PlannerRefreshAccessError => self_test_.PlannerProblem;

  // Makes Principia's flight planner take the selected flight plan as it is
  // now, after the mod changed it behind the planner's back (PlanWriter).
  // Returns false if the planner's private members are not bound or
  // Principia is not running. Managed code only, no call into the plugin:
  // - The planner rebuilds its burn editors only when the number of
  //   manoeuvres changes (`UpdateVesselAndBurnEditors`). A new plan with as
  //   many manoeuvres as the one it showed would keep the old editors, and a
  //   change in one of them would write the old burn into the new plan.
  //   Dropping the editors makes the planner build them again.
  // - A new flight plan has no optimization driver, and the planner makes
  //   one only when the plan is edited in it or its optimizer parameters
  //   change; "Optimize" without a driver is a CHECK failure
  //   (`Vessel::StartFlightPlanOptimizationDriver`). Forgetting the frame of
  //   the last driver makes the planner build one the next time it draws the
  //   optimizer, before its "Optimize" buttons.
  // Must be called outside OnGUI (from Update): the planner's window may not
  // change between its Layout and the event that follows.
  public bool RefreshPlanner() {
    if (!PlannerRefreshAccess || !Ready) {
      return false;
    }
    object planner = adapter_flight_planner_.GetValue(adapter_);
    if (planner == null) {
      return false;
    }
    Invoke(planner_clear_burn_editors_, planner);
    planner_optimization_frame_.SetValue(planner, null);
    return true;
  }

  // Precondition: FlightPlanExists(vessel_guid). Only available with
  // CanWrite.
  public long FlightPlanGetMaxSteps(string vessel_guid) {
    RequireWrite();
    return (long)fpasp_max_steps_.GetValue(
        Call(flight_plan_get_adaptive_step_parameters_, Plugin(),
             vessel_guid));
  }

  // Precondition: FlightPlanExists, no optimization in progress. Changes the
  // step limit and the tolerances of the selected flight plan and recomputes
  // it; the integrators are kept. As with the planner's tolerance buttons,
  // the length tolerance (m) and the speed tolerance (m/s) get the same
  // value.
  public PrincipiaStatus FlightPlanSetStepParameters(string vessel_guid,
                                                     long max_steps,
                                                     double tolerance) {
    RequireWrite();
    object parameters = Call(flight_plan_get_adaptive_step_parameters_,
                             Plugin(), vessel_guid);
    // Mutates the box.
    fpasp_max_steps_.SetValue(parameters, max_steps);
    fpasp_length_tolerance_.SetValue(parameters, tolerance);
    fpasp_speed_tolerance_.SetValue(parameters, tolerance);
    return ReadStatus(Call(flight_plan_set_adaptive_step_parameters_,
                           Plugin(), vessel_guid, parameters));
  }

  private PrincipiaBridge() {}

  private void RequireWrite() {
    if (!CanWrite) {
      throw new InvalidOperationException(
          $"Writes to Principia are disabled ({ReadOnlyReason}).");
    }
  }

  private bool Bind(out string error) {
    // Needed to read anything; without them the mod is disabled.
    List<string> missing = self_test_.ReadProblems;
    // Needed to write (FlightPlanCreate, FlightPlanInsert and what guards
    // them); without them the mod is read-only.
    List<string> write = self_test_.WriteProblems;
    Assembly adapter = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(
        a => a.GetName().Name == AdapterAssemblyName);
    if (adapter == null) {
      error = "Principia (" + AdapterAssemblyName + ") is not loaded.";
      return false;
    }

    Type T(string name) {
      Type t = adapter.GetType(ns + name);
      if (t == null) {
        missing.Add("type " + name);
      }
      return t;
    }
    FieldInfo F(Type t, string name, Type expected,
                List<string> problems = null) {
      FieldInfo f = t?.GetField(name, instance_flags);
      if (f == null || (expected != null && f.FieldType != expected)) {
        (problems ?? missing).Add($"field {t?.Name}.{name}");
        return null;
      }
      return f;
    }

    adapter_type_ = T("PrincipiaPluginAdapter");
    iface_ = T("Interface");
    Type qp = T("QP");
    Type xyz = T("XYZ");
    Type wxyz = T("WXYZ");
    Type burn = T("Burn");
    Type intensity = T("Intensity");
    Type frame_parameters = T("NavigationFrameParameters");
    Type manoeuvre = T("NavigationManoeuvre");
    Type status = T("Status");
    Type spherical = T("SphericalCoordinates");
    Type step_parameters = T("FlightPlanAdaptiveStepParameters");
    coordinate_system_type_ = T("CoordinateSystem");
    if (missing.Count > 0) {
      error = "Missing in Principia: " + string.Join(", ", missing);
      return false;
    }

    adapter_plugin_ = adapter_type_.GetMethod(
        "Plugin", instance_flags, null, Type.EmptyTypes, null);
    if (adapter_plugin_ == null || adapter_plugin_.ReturnType != typeof(IntPtr)) {
      missing.Add("PrincipiaPluginAdapter.Plugin()");
    }

    Type ptr = typeof(IntPtr);
    Type str = typeof(string);
    Type out_str = typeof(string).MakeByRefType();
    // Since Lie Principia keys celestials by the CityHash64 of their name
    // (`ulong ..._city`), before by their flightGlobalsIndex (`int ..._index`).
    city_hash_ = iface_.GetMethod("CityHash64", static_flags, null,
                                  new[] {str}, null);
    if (city_hash_ != null && city_hash_.ReturnType != typeof(ulong)) {
      missing.Add("Interface.CityHash64(String) -> UInt64");
    }
    Type key = city_hash_ != null ? typeof(ulong) : typeof(int);
    string key_suffix = city_hash_ != null ? "_city" : "_index";
    get_version_ = M("GetVersion", typeof(void), missing,
                     out_str, out_str, out_str);
    current_time_ = M("CurrentTime", typeof(double), missing, ptr);
    has_vessel_ = M("HasVessel", typeof(bool), missing, ptr, str);
    vessel_from_parent_ = M("VesselFromParent", qp, missing, ptr, key, str);
    celestial_from_parent_ = M("CelestialFromParent", qp, missing, ptr, key);
    celestial_sphere_rotation_ = M("CelestialSphereRotation", wxyz, missing,
                                   ptr);
    flight_plan_exists_ = M("FlightPlanExists", typeof(bool), missing,
                            ptr, str);
    flight_plan_count_ = M("FlightPlanCount", typeof(int), missing, ptr, str);
    flight_plan_selected_ = M("FlightPlanSelected", typeof(int), missing,
                              ptr, str);
    flight_plan_optimization_driver_in_progress_ =
        M("FlightPlanOptimizationDriverInProgress", typeof(int), write,
          ptr, str);
    flight_plan_create_ = M("FlightPlanCreate", typeof(void), write,
                            ptr, str, typeof(double), typeof(double));
    flight_plan_number_of_manoeuvres_ =
        M("FlightPlanNumberOfManoeuvres", typeof(int), missing, ptr, str);
    flight_plan_get_manoeuvre_ = M("FlightPlanGetManoeuvre", manoeuvre,
                                   missing, ptr, str, typeof(int));
    flight_plan_insert_ = M("FlightPlanInsert", status, write,
                            ptr, str, burn, typeof(int));
    flight_plan_get_adaptive_step_parameters_ =
        M("FlightPlanGetAdaptiveStepParameters", step_parameters, write,
          ptr, str);
    flight_plan_set_adaptive_step_parameters_ =
        M("FlightPlanSetAdaptiveStepParameters", status, write,
          ptr, str, step_parameters);
    fpasp_max_steps_ = F(step_parameters, "max_steps", typeof(long), write);
    fpasp_length_tolerance_ = F(step_parameters, "length_integration_tolerance",
                                typeof(double), write);
    fpasp_speed_tolerance_ = F(step_parameters, "speed_integration_tolerance",
                               typeof(double), write);
    if (!step_parameters.IsValueType) {
      // FlightPlanSetStepParameters relies on a boxed copy.
      write.Add("FlightPlanAdaptiveStepParameters as a struct");
    }
    flight_plan_get_initial_time_ =
        M("FlightPlanGetInitialTime", typeof(double), missing, ptr, str);

    qp_q_ = F(qp, "q", xyz);
    qp_p_ = F(qp, "p", xyz);
    xyz_x_ = F(xyz, "x", typeof(double));
    xyz_y_ = F(xyz, "y", typeof(double));
    xyz_z_ = F(xyz, "z", typeof(double));
    wxyz_w_ = F(wxyz, "w", typeof(double));
    wxyz_x_ = F(wxyz, "x", typeof(double));
    wxyz_y_ = F(wxyz, "y", typeof(double));
    wxyz_z_ = F(wxyz, "z", typeof(double));

    burn_type_ = burn;
    burn_thrust_ = F(burn, "thrust_in_kilonewtons", typeof(double));
    burn_isp_ = F(burn, "specific_impulse_in_seconds_g0", typeof(double));
    burn_frame_ = F(burn, "frame", frame_parameters);
    burn_initial_time_ = F(burn, "initial_time", typeof(double));
    burn_intensity_ = F(burn, "intensity", intensity);
    burn_inertially_fixed_ = F(burn, "is_inertially_fixed", typeof(bool));
    // Since Lichnerowicz; without it (Lévy) burns are written as before.
    burn_actuator_ = burn.GetField("actuator", instance_flags);
    if (burn_actuator_ != null) {
      actuator_type_ = T("Actuator");
      if (actuator_type_ != null && burn_actuator_.FieldType != actuator_type_) {
        missing.Add("field Burn.actuator");
      }
    }

    frame_parameters_type_ = frame_parameters;
    fp_extension_ = F(frame_parameters, "extension", typeof(int));
    fp_centre_ = F(frame_parameters, "centre" + key_suffix, key);
    fp_primary_ = F(frame_parameters, "primary" + key_suffix, key);
    fp_secondary_ = F(frame_parameters, "secondary" + key_suffix, key);

    intensity_type_ = intensity;
    xyz_type_ = xyz;
    intensity_xyz_ = F(intensity, "xyz", xyz);
    intensity_spherical_ = F(intensity, "spherical_coordinates", spherical);
    intensity_coordinate_system_ =
        intensity.GetProperty("coordinate_system", instance_flags);
    if (intensity_coordinate_system_?.PropertyType != coordinate_system_type_ ||
        !intensity_coordinate_system_.CanRead) {
      missing.Add("property Intensity.coordinate_system");
    } else if (!intensity_coordinate_system_.CanWrite) {
      write.Add("setter Intensity.coordinate_system");
    }

    nm_burn_ = F(manoeuvre, "burn", burn);
    nm_initial_mass_ = F(manoeuvre, "initial_mass_in_tonnes", typeof(double));
    nm_final_mass_ = F(manoeuvre, "final_mass_in_tonnes", typeof(double));
    nm_mass_flow_ = F(manoeuvre, "mass_flow", typeof(double));
    nm_duration_ = F(manoeuvre, "duration", typeof(double));
    nm_final_time_ = F(manoeuvre, "final_time", typeof(double));
    nm_time_of_half_delta_v_ =
        F(manoeuvre, "time_of_half_delta_v", typeof(double));

    status_error_ = F(status, "error", typeof(int));
    status_message_ = F(status, "message", typeof(string));

    // The mod builds these field by field (MakeBurn), so they must have
    // exactly the fields of journal.proto: one Principia added would be sent
    // as zero. NavigationManoeuvre, QP etc. are only read, extra fields there
    // are harmless.
    CheckShape(burn, write, ShapeCheck.BurnFields(burn_actuator_ != null));
    CheckShape(frame_parameters, write, "extension", "centre" + key_suffix,
               "primary" + key_suffix, "secondary" + key_suffix);
    CheckShape(intensity, write, "coordinate_system", "xyz",
               "spherical_coordinates");
    CheckShape(xyz, write, "x", "y", "z");
    foreach (Type t in new[] {burn, frame_parameters}) {
      if (!t.IsValueType && t.GetConstructor(instance_flags, null,
                                             Type.EmptyTypes, null) == null) {
        write.Add($"{t.Name}()");
      }
    }
    // Values the mod writes into Burn; read back they are only displayed.
    CheckEnum(coordinate_system_type_, typeof(CoordinateSystem), write);
    CheckEnum(actuator_type_, typeof(Actuator), write);
    CheckEnum(T("FrameType"), typeof(FrameType), write);

    if (missing.Count > 0) {
      error = "Missing or changed in Principia: " + string.Join(", ", missing);
      return false;
    }

    var version_args = new object[3];
    Call(get_version_, version_args);
    self_test_.BuildDate = (string)version_args[0];
    self_test_.Version = (string)version_args[1];
    self_test_.Platform = (string)version_args[2];
    self_test_.VersionTested = tested_versions.Contains(Version);
    self_test_.PrincipiaMaxFlightPlans = ReadMaxFlightPlans();
    self_test_.PlannerProblem = BindPlannerRefresh();
    error = null;
    return true;
  }

  // Private members of Principia's flight planner (flight_planner.cs) used
  // by RefreshPlanner. Returns why they are unavailable, or null.
  private string BindPlannerRefresh() {
    adapter_flight_planner_ =
        adapter_type_.GetField("flight_planner_", instance_flags);
    Type planner = adapter_flight_planner_?.FieldType;
    planner_clear_burn_editors_ = planner?.GetMethod(
        "ClearBurnEditors", instance_flags, null, Type.EmptyTypes, null);
    planner_optimization_frame_ = planner?.GetField(
        "optimization_reference_frame_parameters_", instance_flags);
    // RefreshPlanner sets the frame to null: it must be a reference.
    if (planner_clear_burn_editors_?.ReturnType != typeof(void) ||
        planner_optimization_frame_?.FieldType != frame_parameters_type_ ||
        frame_parameters_type_.IsValueType) {
      return "FlightPlanner.ClearBurnEditors() / " +
             "optimization_reference_frame_parameters_";
    }
    return null;
  }

  // `FlightPlanner.max_flight_plans` (flight_planner.cs, a private const
  // int), or null if it is missing or changed.
  private int? ReadMaxFlightPlans() {
    FieldInfo field = adapter_type_.Assembly.GetType(ns + "FlightPlanner")
        ?.GetField("max_flight_plans",
                   BindingFlags.Static | BindingFlags.NonPublic);
    if (field == null || !field.IsLiteral || field.FieldType != typeof(int)) {
      return null;
    }
    return field.GetRawConstantValue() is int max && max > 0 ? max
                                                             : (int?)null;
  }

  private MethodInfo M(string name,
                       Type return_type,
                       List<string> missing,
                       params Type[] parameters) {
    MethodInfo m = iface_.GetMethod(name, static_flags, null, parameters, null);
    if (m == null || m.ReturnType != return_type) {
      missing.Add($"Interface.{name}(" +
                  string.Join(", ", parameters.Select(p => p.Name)) +
                  ") -> " + return_type.Name);
      return null;
    }
    return m;
  }

  private static void CheckShape(Type type, List<string> problems,
                                 params string[] expected) {
    string difference = ShapeCheck.Difference(
        type.Name, expected,
        type.GetFields(instance_flags).Select(f => f.Name));
    if (difference != null) {
      problems.Add(difference);
    }
  }

  // Every mod-side enum member must exist in Principia with the same value.
  private static void CheckEnum(Type principia, Type ours,
                                List<string> missing) {
    if (principia == null) {
      return;
    }
    foreach (object value in Enum.GetValues(ours)) {
      long v = Convert.ToInt64(value);
      bool found = Enum.GetValues(principia).Cast<object>().Any(
          p => Convert.ToInt64(p) == v);
      if (!found) {
        missing.Add($"{principia.Name} value {v}");
      }
    }
  }

  private static object Call(MethodInfo method, params object[] args) =>
      Invoke(method, null, args);

  private static object Invoke(MethodInfo method, object target,
                               params object[] args) {
    try {
      return method.Invoke(target, args);
    } catch (TargetInvocationException e) when (e.InnerException != null) {
      // Rethrown with its own stack, so that the log shows where in the
      // adapter it was thrown.
      ExceptionDispatchInfo.Capture(e.InnerException).Throw();
      throw;  // Not reached.
    }
  }

  private Vec3 ReadXYZ(object xyz) =>
      new Vec3((double)xyz_x_.GetValue(xyz),
               (double)xyz_y_.GetValue(xyz),
               (double)xyz_z_.GetValue(xyz));

  private (Vec3, Vec3) ReadQP(object qp) =>
      (ReadXYZ(qp_q_.GetValue(qp)), ReadXYZ(qp_p_.GetValue(qp)));

  private PrincipiaStatus ReadStatus(object status) =>
      new PrincipiaStatus {
          Error = (int)status_error_.GetValue(status),
          Message = (string)status_message_.GetValue(status),
      };

  private BurnSpec ReadBurn(object burn) {
    object frame = burn_frame_.GetValue(burn);
    object intensity = burn_intensity_.GetValue(burn);
    return new BurnSpec {
        Actuator = burn_actuator_ == null
            ? (Actuator?)null
            : (Actuator)Convert.ToByte(burn_actuator_.GetValue(burn)),
        ThrustKilonewtons = (double)burn_thrust_.GetValue(burn),
        SpecificImpulseSecondsG0 = (double)burn_isp_.GetValue(burn),
        Frame = (FrameType)(int)fp_extension_.GetValue(frame),
        CentreBody = FromPrincipiaKey(fp_centre_.GetValue(frame)),
        PrimaryBody = FromPrincipiaKey(fp_primary_.GetValue(frame)),
        SecondaryBody = FromPrincipiaKey(fp_secondary_.GetValue(frame)),
        InitialTime = (double)burn_initial_time_.GetValue(burn),
        CoordinateSystem = (CoordinateSystem)Convert.ToByte(
            intensity_coordinate_system_.GetValue(intensity)),
        Tnb = ReadXYZ(intensity_xyz_.GetValue(intensity)),
        IsInertiallyFixed = (bool)burn_inertially_fixed_.GetValue(burn),
    };
  }

  // A BodyKey as Principia's interface takes it, and back. As an index,
  // BodyKey.None is -1, as Principia writes unused frame bodies.
  private object ToPrincipiaKey(ulong key) =>
      city_hash_ != null ? (object)key : unchecked((int)key);

  private ulong FromPrincipiaKey(object key) =>
      city_hash_ != null ? (ulong)key : unchecked((ulong)(int)key);

  private object MakeXYZ(Vec3 v) {
    // Value types are mutated through their boxes.
    object xyz = Activator.CreateInstance(xyz_type_);
    xyz_x_.SetValue(xyz, v.X);
    xyz_y_.SetValue(xyz, v.Y);
    xyz_z_.SetValue(xyz, v.Z);
    return xyz;
  }

  private object MakeBurn(BurnSpec spec) {
    if (spec.CoordinateSystem != CoordinateSystem.CartesianTnb) {
      throw new NotSupportedException("Only Cartesian TNB burns are written.");
    }
    object frame = Activator.CreateInstance(frame_parameters_type_,
                                            nonPublic: true);
    fp_extension_.SetValue(frame, (int)spec.Frame);
    fp_centre_.SetValue(frame, ToPrincipiaKey(spec.CentreBody));
    fp_primary_.SetValue(frame, ToPrincipiaKey(spec.PrimaryBody));
    fp_secondary_.SetValue(frame, ToPrincipiaKey(spec.SecondaryBody));

    // Value types are mutated through their boxes.
    object xyz = MakeXYZ(spec.Tnb);
    object intensity = Activator.CreateInstance(intensity_type_);
    intensity_coordinate_system_.SetValue(
        intensity,
        Enum.ToObject(coordinate_system_type_, (byte)spec.CoordinateSystem));
    intensity_xyz_.SetValue(intensity, xyz);

    object burn = Activator.CreateInstance(burn_type_, nonPublic: true);
    if (burn_actuator_ != null) {
      // Principia stores whatever it gets, and 0 is not an Actuator.
      Actuator actuator = spec.Actuator ??
          throw new ArgumentException("Burn without an actuator.");
      burn_actuator_.SetValue(burn,
                              Enum.ToObject(actuator_type_, (byte)actuator));
    }
    burn_thrust_.SetValue(burn, spec.ThrustKilonewtons);
    burn_isp_.SetValue(burn, spec.SpecificImpulseSecondsG0);
    burn_frame_.SetValue(burn, frame);
    burn_initial_time_.SetValue(burn, spec.InitialTime);
    burn_intensity_.SetValue(burn, intensity);
    burn_inertially_fixed_.SetValue(burn, spec.IsInertiallyFixed);
    return burn;
  }

  private const BindingFlags static_flags =
      BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
  private const BindingFlags instance_flags =
      BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

  private UnityEngine.Object adapter_;
  private float next_adapter_search_;
  private Type adapter_type_;
  private MethodInfo adapter_plugin_;
  private Type iface_;

  private MethodInfo get_version_;
  private MethodInfo current_time_;
  private MethodInfo has_vessel_;
  // Null before Lie (celestials keyed by index).
  private MethodInfo city_hash_;
  private readonly Dictionary<string, ulong> cities_ =
      new Dictionary<string, ulong>();
  private MethodInfo vessel_from_parent_;
  private MethodInfo celestial_from_parent_;
  private MethodInfo celestial_sphere_rotation_;
  private MethodInfo flight_plan_exists_;
  private MethodInfo flight_plan_count_;
  private MethodInfo flight_plan_selected_;
  private MethodInfo flight_plan_optimization_driver_in_progress_;
  private MethodInfo flight_plan_create_;
  private MethodInfo flight_plan_number_of_manoeuvres_;
  private MethodInfo flight_plan_get_manoeuvre_;
  private MethodInfo flight_plan_insert_;
  private MethodInfo flight_plan_get_adaptive_step_parameters_;
  private MethodInfo flight_plan_set_adaptive_step_parameters_;
  private FieldInfo fpasp_max_steps_, fpasp_length_tolerance_,
                    fpasp_speed_tolerance_;
  private MethodInfo flight_plan_get_initial_time_;

  private readonly SelfTestReport self_test_ = new SelfTestReport();

  // Optional, see BindPlannerRefresh.
  private FieldInfo adapter_flight_planner_;
  private MethodInfo planner_clear_burn_editors_;
  private FieldInfo planner_optimization_frame_;

  private FieldInfo qp_q_, qp_p_;
  private Type xyz_type_;
  private FieldInfo xyz_x_, xyz_y_, xyz_z_;
  private FieldInfo wxyz_w_, wxyz_x_, wxyz_y_, wxyz_z_;

  private Type burn_type_;
  private FieldInfo burn_thrust_, burn_isp_, burn_frame_, burn_initial_time_,
                    burn_intensity_, burn_inertially_fixed_;
  // Null before Lichnerowicz.
  private FieldInfo burn_actuator_;
  private Type actuator_type_;
  private Type frame_parameters_type_;
  private FieldInfo fp_extension_, fp_centre_, fp_primary_, fp_secondary_;
  private Type intensity_type_;
  private Type coordinate_system_type_;
  private FieldInfo intensity_xyz_, intensity_spherical_;
  private PropertyInfo intensity_coordinate_system_;

  private FieldInfo nm_burn_, nm_initial_mass_, nm_final_mass_, nm_mass_flow_,
                    nm_duration_, nm_final_time_, nm_time_of_half_delta_v_;
  private FieldInfo status_error_, status_message_;
}

}  // namespace Talaria

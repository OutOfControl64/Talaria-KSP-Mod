using System;
using System.Reflection;
using UnityEngine;

namespace Talaria {

// What turns a loaded vessel, for RcsRotationWarning. MechJeb is optional and
// read by reflection only: without it, or with one that has no such setting,
// there is nothing to warn of.
internal sealed class AttitudeControl {
  // "Use RCS for rotation" of the MechJeb that controls the vessel; false
  // without one.
  public bool MechJebTurnsWithRcs(Vessel vessel) {
    if (!bound_) {
      bound_ = true;
      Bind();
    }
    if (rcs_for_rotation_ == null) {
      return false;
    }
    try {
      var core = (PartModule)master_mechjeb_.Invoke(null, new[] { vessel });
      // Unity's `==`: a destroyed part counts as none.
      object rcs = core == null ? null : rcs_controller_.GetValue(core);
      return rcs != null && (bool)rcs_for_rotation_.GetValue(rcs);
    } catch (Exception e) {
      rcs_for_rotation_ = null;
      Log.Warning("MechJeb's \"Use RCS for rotation\" cannot be read, no " +
                  "warnings about it until the next flight scene: " + e);
      return false;
    }
  }

  // Whether a reaction wheel works. One set to "Pilot only" does not follow an
  // autopilot: its potential torque is zero, as is that of one switched off.
  public static bool HasReactionWheels(Vessel vessel) {
    foreach (ModuleReactionWheel wheel in
             vessel.FindPartModulesImplementing<ModuleReactionWheel>()) {
      wheel.GetPotentialTorque(out Vector3 torque, out Vector3 _);
      if (torque.sqrMagnitude > 0 && wheel.authorityLimiter > 0) {
        return true;
      }
    }
    return false;
  }

  private void Bind() {
    Assembly mechjeb = null;
    foreach (AssemblyLoader.LoadedAssembly loaded in
             AssemblyLoader.loadedAssemblies) {
      if (loaded.assembly.GetName().Name == "MechJeb2") {
        mechjeb = loaded.assembly;
        break;
      }
    }
    if (mechjeb == null) {
      return;
    }
    master_mechjeb_ = mechjeb.GetType("MuMech.VesselExtensions")?.GetMethod(
        "GetMasterMechJeb", BindingFlags.Public | BindingFlags.Static, null,
        new[] { typeof(Vessel) }, null);
    rcs_controller_ = master_mechjeb_?.ReturnType.GetField("RCS");
    FieldInfo setting =
        rcs_controller_?.FieldType.GetField("rcsForRotation");
    if (setting?.FieldType == typeof(bool) &&
        typeof(PartModule).IsAssignableFrom(master_mechjeb_.ReturnType)) {
      rcs_for_rotation_ = setting;
    } else {
      Log.Warning("This MechJeb has no \"Use RCS for rotation\" Talaria " +
                  "knows: no warnings about it.");
    }
  }

  private bool bound_;
  // VesselExtensions.GetMasterMechJeb(Vessel), MechJebCore.RCS and
  // MechJebModuleRCSController.rcsForRotation; the last is null if they cannot
  // be read.
  private MethodInfo master_mechjeb_;
  private FieldInfo rcs_controller_;
  private FieldInfo rcs_for_rotation_;
}

}  // namespace Talaria

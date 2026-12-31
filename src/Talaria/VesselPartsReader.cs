using System;
using System.Collections.Generic;
using System.Linq;

namespace Talaria {

// Reads the parts of a loaded vessel for `VesselSections`.
internal static class VesselPartsReader {
  // The vessel's sections, or null (and a line in the log) if they cannot be
  // read: the request goes out without them.
  public static VesselSections ReadSections(Vessel vessel) {
    try {
      return VesselSections.Build(ReadParts(vessel));
    } catch (Exception e) {
      Log.Warning("Vessel sections not read, the request goes out without " +
                  $"them: {e.GetType().Name}: {e.Message}");
      return null;
    }
  }

  private static List<VesselPart> ReadParts(Vessel vessel) {
    Vector3d reference_direction = vessel.ReferenceTransform.up;
    var index = new Dictionary<Part, int>();
    foreach (Part part in vessel.parts) {
      index.Add(part, index.Count);
    }
    // Unity's `==`: a destroyed part counts as none.
    int IndexOf(Part part) =>
        part != null && index.TryGetValue(part, out int i) ? i : -1;

    var parts = new List<VesselPart>();
    foreach (Part part in vessel.parts) {
      var result = new VesselPart {
          Parent = part.parent == null ? -1 : index[part.parent],
          Name = part.partInfo.name,
          Title = part.partInfo.title,
          Stage = part.inverseStage,
          // As `Vessel.GetTotalMass` sums it.
          MassTonnes = part.mass + part.GetResourceMass(),
      };
      foreach (PartModule module in part.Modules) {
        switch (module) {
          case ModuleDecouplerBase decoupler:
            result.Decouplers.Add(new Decoupler {
                Stage = part.inverseStage,
                Staged = decoupler.StagingEnabled(),
                Fired = decoupler.isDecoupled,
                // `ModuleAnchoredDecoupler` ignores the field.
                Omni = decoupler is ModuleDecouple &&
                       decoupler.isOmniDecoupler,
                AttachedPart =
                    IndexOf(decoupler.ExplosiveNode?.attachedPart),
            });
            break;
          case ModuleDockingNode port:
            // Staging it is `ModuleDockingNode.Decouple`: only for a port
            // attached by its node, never for a pair docked in flight. It
            // turns its staging off once fired.
            result.Decouplers.Add(new Decoupler {
                Stage = part.inverseStage,
                Staged = port.StagingEnabled(),
                AttachedPart = IndexOf(port.referenceNode?.attachedPart),
            });
            break;
          case ModuleEngines engine:
            // An engine that is off may be the disabled mode of a multi-mode
            // engine or disabled by a part variant.
            if ((engine.EngineIgnited ||
                 (engine.isEnabled && engine.moduleIsEnabled)) &&
                PrincipiaActions.EngineOutput(engine, reference_direction)
                    is var (thrust, isp) &&
                // Not the rounding error of an engine that points sideways.
                thrust > 1e-3 * engine.MaxThrustOutputVac(
                                    useThrustLimiter: true)) {
              result.Engines.Add(new PartEngine {
                  Ignited = engine.EngineIgnited,
                  Thrust = thrust,
                  Isp = isp,
              });
            }
            break;
          case ModuleRCS rcs:
            if (rcs.rcsEnabled &&
                PrincipiaActions.RcsOutput(rcs, reference_direction)
                    is var (rcs_thrust, rcs_isp)) {
              result.Rcs.Add((rcs_thrust, rcs_isp));
            }
            break;
        }
      }
      parts.Add(result);
    }
    return parts;
  }
}

}  // namespace Talaria

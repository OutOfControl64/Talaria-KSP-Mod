using System;
using System.Collections.Generic;
using System.Linq;

namespace Talaria {

// A decoupler as KSP fires it, whatever its module (a staged docking port is
// one too).
public sealed class Decoupler {
  // `Part.inverseStage`: -1 for a part no stage of the vessel holds.
  public int Stage;
  // Fired by staging. A decoupler that can only be fired by hand or by an
  // action group does not cut the vessel, like an ordinary docked pair.
  public bool Staged = true;
  public bool Fired;
  // Lets go of its parent and of all its children, not of one part.
  public bool Omni;
  // The part at the explosive node (its parent or a child), -1 if none.
  public int AttachedPart = -1;
}

// An engine with thrust along the vessel's axis: thrust [kN], Isp [s].
public sealed class PartEngine {
  public bool Ignited;
  public double Thrust;
  public double Isp;
}

// A part as `VesselSections` needs it, free of KSP types.
public sealed class VesselPart {
  // Index in the list of parts, -1 for the root.
  public int Parent = -1;
  public string Name;
  public string Title;
  public int Stage;
  public double MassTonnes;
  public List<Decoupler> Decouplers = new List<Decoupler>();
  public List<PartEngine> Engines = new List<PartEngine>();
  // Thrust [kN] and Isp [s] of its enabled RCS modules.
  public List<(double Thrust, double Isp)> Rcs =
      new List<(double Thrust, double Isp)>();
}

// Identical engines of a section; `Thrust` [kN] is their sum.
public sealed class SectionEngines {
  public string Title;
  public int Count;
  public bool Ignited;
  public int Stage;
  public double Thrust;
  public double Isp;
}

// Parts that stay together until a decoupler fires.
public sealed class VesselSection {
  public double MassTonnes;
  public List<SectionEngines> Engines = new List<SectionEngines>();
  public (double Thrust, double Isp)? Rcs;
}

// Where a decoupler separates two sections, and its activation stage.
public sealed class SectionJoint {
  // The section on the root's side, then the one that hangs on it.
  public int Inner;
  public int Outer;
  public int Stage;
}

// The vessel cut at every decoupler that staging can still fire: a tree of
// sections and joints, section 0 holds the root part.
public sealed class VesselSections {
  public List<VesselSection> Sections = new List<VesselSection>();
  public List<SectionJoint> Joints = new List<SectionJoint>();

  // Throws if `parts` are not one tree with finite masses and thrusts.
  public static VesselSections Build(IReadOnlyList<VesselPart> parts) {
    var children = parts.Select(_ => new List<int>()).ToArray();
    int root = -1;
    for (int i = 0; i < parts.Count; ++i) {
      int parent = parts[i].Parent;
      if (parent >= 0) {
        children[parent].Add(i);
      } else if (root < 0) {
        root = i;
      } else {
        throw new InvalidOperationException("the vessel has two root parts");
      }
    }
    if (root < 0) {
      throw new InvalidOperationException("the vessel has no root part");
    }

    int?[] cuts = CutStages(parts, children);
    var result = new VesselSections();
    var section_parts = new List<List<VesselPart>>();
    var section_of = new int[parts.Count];
    int visited = 0;
    var queue = new Queue<int>();
    queue.Enqueue(root);
    while (queue.Count > 0) {
      int i = queue.Dequeue();
      ++visited;
      if (i == root || cuts[i] != null) {
        section_of[i] = section_parts.Count;
        section_parts.Add(new List<VesselPart>());
        if (cuts[i] is int stage) {
          result.Joints.Add(new SectionJoint {
              Inner = section_of[parts[i].Parent],
              Outer = section_of[i],
              Stage = stage,
          });
        }
      } else {
        section_of[i] = section_of[parts[i].Parent];
      }
      section_parts[section_of[i]].Add(parts[i]);
      foreach (int child in children[i]) {
        queue.Enqueue(child);
      }
    }
    if (visited != parts.Count) {
      throw new InvalidOperationException(
          "some parts are not connected to the root part");
    }
    result.Sections.AddRange(section_parts.Select(Summary));
    return result;
  }

  // For every part the stage in which it separates from its parent, null if
  // it does not. Follows `ModuleDecouple.OnDecouple`,
  // `ModuleAnchoredDecoupler.OnDecouple` and `ModuleDockingNode.Decouple`.
  private static int?[] CutStages(IReadOnlyList<VesselPart> parts,
                                  List<int>[] children) {
    var cuts = new int?[parts.Count];
    void Cut(int part, int stage) {
      // Of two decouplers on the same edge the one with the higher stage
      // fires first.
      if (parts[part].Parent >= 0 && !(cuts[part] >= stage)) {
        cuts[part] = stage;
      }
    }
    for (int i = 0; i < parts.Count; ++i) {
      foreach (Decoupler decoupler in parts[i].Decouplers) {
        if (decoupler.Fired || !decoupler.Staged) {
          continue;
        }
        if (decoupler.Omni) {
          Cut(i, decoupler.Stage);
          foreach (int child in children[i]) {
            Cut(child, decoupler.Stage);
          }
        } else if (decoupler.AttachedPart >= 0) {
          Cut(decoupler.AttachedPart == parts[i].Parent
                  ? i
                  : decoupler.AttachedPart,
              decoupler.Stage);
        }
      }
    }
    return cuts;
  }

  private static VesselSection Summary(List<VesselPart> parts) {
    var section = new VesselSection {
        MassTonnes = Finite(parts.Sum(p => p.MassTonnes)),
        Rcs = Combine(parts.SelectMany(p => p.Rcs)),
    };
    // The Isp of identical engines may differ by rounding.
    var groups =
        from part in parts
        from engine in part.Engines
        group engine by (part.Name, part.Title, part.Stage, engine.Ignited,
                         Math.Round(engine.Isp, 2));
    foreach (var group in groups) {
      if (Combine(group.Select(e => (e.Thrust, e.Isp))) is var (thrust, isp)) {
        section.Engines.Add(new SectionEngines {
            Title = group.Key.Title,
            Count = group.Count(),
            Ignited = group.Key.Ignited,
            Stage = group.Key.Stage,
            Thrust = thrust,
            Isp = isp,
        });
      }
    }
    return section;
  }

  // Thrust and Isp of thrusters firing together; null without thrust.
  private static (double Thrust, double Isp)? Combine(
      IEnumerable<(double Thrust, double Isp)> thrusters) {
    double thrust = 0, thrust_over_isp = 0;
    foreach (var (f, isp) in thrusters) {
      thrust += f;
      thrust_over_isp += f / isp;
    }
    return thrust > 0 ? (Finite(thrust), Finite(thrust / thrust_over_isp))
                      : ((double, double)?)null;
  }

  private static double Finite(double value) =>
      double.IsNaN(value) || double.IsInfinity(value)
          ? throw new InvalidOperationException(
                "a mass or a thrust is not a finite number")
          : value;
}

}  // namespace Talaria

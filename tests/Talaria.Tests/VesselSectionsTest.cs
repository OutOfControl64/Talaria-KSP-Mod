using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace Talaria.Tests {

public class VesselSectionsTest {
  private static VesselPart Part(int parent, double mass, int stage = 0,
                                 string name = "tank") =>
      new VesselPart {
          Parent = parent,
          MassTonnes = mass,
          Stage = stage,
          Name = name,
          Title = name,
      };

  private static VesselPart Engine(int parent, double mass, string name,
                                   double thrust, double isp, int stage,
                                   bool ignited = false) {
    VesselPart part = Part(parent, mass, stage, name);
    part.Engines.Add(new PartEngine {
        Ignited = ignited, Thrust = thrust, Isp = isp,
    });
    return part;
  }

  // A decoupler part whose explosive node holds the part `attached`.
  private static VesselPart DecouplerPart(int parent, double mass, int stage,
                                          int attached, bool staged = true,
                                          bool fired = false,
                                          bool omni = false) {
    VesselPart part = Part(parent, mass, stage, "decoupler");
    part.Decouplers.Add(new Decoupler {
        Stage = stage, Staged = staged, Fired = fired, Omni = omni,
        AttachedPart = attached,
    });
    return part;
  }

  private static void AssertMasses(VesselSections vessel,
                                   params double[] masses) {
    Assert.Equal(masses.Length, vessel.Sections.Count);
    for (int i = 0; i < masses.Length; ++i) {
      Assert.Equal(masses[i], vessel.Sections[i].MassTonnes, precision: 9);
    }
  }

  private static void AssertJoints(
      VesselSections vessel,
      params (int Inner, int Outer, int Stage)[] joints) {
    Assert.Equal(joints,
                 vessel.Joints.Select(j => (j.Inner, j.Outer, j.Stage)));
  }

  // Probe (root) and its engine; a decoupler that lets go of the probe; the
  // stage's tank and engine.
  private static List<VesselPart> StageAndProbe(bool staged = true,
                                                bool fired = false) {
    var probe = Part(-1, 0.4);
    probe.Rcs.Add((0.1, 300));
    probe.Rcs.Add((0.3, 300));
    var tank = Part(2, 2.5);
    tank.Rcs.Add((0.8, 312));
    return new List<VesselPart> {
        probe,
        Engine(0, 0.1, "R-4D", 0.4, 311.75, stage: 0),
        DecouplerPart(0, 0.05, stage: 2, attached: 0, staged, fired),
        tank,
        Engine(3, 0.3, "RL10", 73.4, 444.4, stage: 3, ignited: true),
    };
  }

  [Fact]
  public void CutsTheStageFromTheProbe() {
    var vessel = VesselSections.Build(StageAndProbe());
    // The decoupler stays with the stage.
    AssertMasses(vessel, 0.5, 2.85);
    AssertJoints(vessel, (0, 1, 2));

    VesselSection probe = vessel.Sections[0], stage = vessel.Sections[1];
    SectionEngines r4d = Assert.Single(probe.Engines);
    Assert.Equal(("R-4D", 1, false, 0, 0.4),
                 (r4d.Title, r4d.Count, r4d.Ignited, r4d.Stage, r4d.Thrust));
    Assert.Equal(311.75, r4d.Isp, precision: 9);
    SectionEngines rl10 = Assert.Single(stage.Engines);
    Assert.Equal(("RL10", 1, true, 3, 73.4),
                 (rl10.Title, rl10.Count, rl10.Ignited, rl10.Stage,
                  rl10.Thrust));
    Assert.Equal(0.4, probe.Rcs.Value.Thrust, precision: 9);
    Assert.Equal(300, probe.Rcs.Value.Isp, precision: 9);
    Assert.Equal(0.8, stage.Rcs.Value.Thrust, precision: 9);
  }

  [Fact]
  public void AFiredDecouplerDoesNotCut() {
    var vessel = VesselSections.Build(StageAndProbe(fired: true));
    AssertMasses(vessel, 3.35);
    Assert.Empty(vessel.Joints);
  }

  [Fact]
  public void ADecouplerWithStagingOffBetweenTheEnginesDoesNotCut() {
    var vessel = VesselSections.Build(StageAndProbe(staged: false));
    AssertMasses(vessel, 3.35);
    Assert.Empty(vessel.Joints);
    Assert.Equal(new[] {"R-4D", "RL10"},
                 vessel.Sections[0].Engines.Select(e => e.Title));
  }

  [Fact]
  public void AStagedDecouplerOutsideTheStagesCutsWithMinusOne() {
    var parts = StageAndProbe();
    parts[2].Decouplers[0].Stage = -1;
    AssertJoints(VesselSections.Build(parts), (0, 1, -1));
  }

  [Fact]
  public void CutsWithTheRootInTheLowerStage() {
    // The same stack built from the engine up: the decoupler lets go of its
    // child, the probe.
    var vessel = VesselSections.Build(new List<VesselPart> {
        Engine(-1, 0.3, "RL10", 73.4, 444.4, stage: 3),
        Part(0, 2.5),
        DecouplerPart(1, 0.05, stage: 2, attached: 3),
        Part(2, 0.4),
        Engine(3, 0.1, "R-4D", 0.4, 311.75, stage: 0),
    });
    AssertMasses(vessel, 2.85, 0.5);
    AssertJoints(vessel, (0, 1, 2));
    Assert.Equal("RL10", vessel.Sections[0].Engines.Single().Title);
    Assert.Equal("R-4D", vessel.Sections[1].Engines.Single().Title);
  }

  [Fact]
  public void CutsBothEndsOfAnInterstage() {
    var vessel = VesselSections.Build(new List<VesselPart> {
        Part(-1, 0.5),
        DecouplerPart(0, 0.1, stage: 2, attached: 0),
        DecouplerPart(1, 0.2, stage: 3, attached: 3),
        Part(2, 4),
    });
    AssertMasses(vessel, 0.5, 0.3, 4);
    AssertJoints(vessel, (0, 1, 2), (1, 2, 3));
  }

  [Fact]
  public void CutsRadialBoostersOneByOne() {
    var parts = new List<VesselPart> {Part(-1, 10)};
    for (int i = 0; i < 2; ++i) {
      // The radial decoupler stays with the booster: it is let go of by its
      // surface attachment, i.e. its parent.
      parts.Add(DecouplerPart(0, 0.1, stage: 4, attached: 0));
      parts.Add(Engine(parts.Count - 1, 3, "SRB", 500, 270, stage: 5));
    }
    var vessel = VesselSections.Build(parts);
    AssertMasses(vessel, 10, 3.1, 3.1);
    AssertJoints(vessel, (0, 1, 4), (0, 2, 4));
  }

  [Fact]
  public void CutsALanderOffTheProbe() {
    var parts = StageAndProbe();
    parts.Add(DecouplerPart(0, 0.01, stage: 1, attached: 6));
    parts.Add(Part(5, 0.2));
    parts.Add(Engine(6, 0.05, "Lander", 1, 220, stage: 0));
    var vessel = VesselSections.Build(parts);
    AssertMasses(vessel, 0.51, 2.85, 0.25);
    AssertJoints(vessel, (0, 1, 2), (0, 2, 1));
    Assert.Equal("Lander", vessel.Sections[2].Engines.Single().Title);
  }

  [Fact]
  public void AnOmniDecouplerLetsGoOfItsParentAndEveryChild() {
    var vessel = VesselSections.Build(new List<VesselPart> {
        Part(-1, 1),
        // Whatever is at the node does not matter.
        DecouplerPart(0, 0.1, stage: 2, attached: -1, omni: true),
        Part(1, 2),
        Part(1, 3),
        Part(3, 4),
    });
    AssertMasses(vessel, 1, 0.1, 2, 7);
    AssertJoints(vessel, (0, 1, 2), (1, 2, 2), (1, 3, 2));
  }

  [Fact]
  public void OnlyTheExplosiveNodeIsCut() {
    // An engine plate: the parts it carries on other nodes stay with it.
    var vessel = VesselSections.Build(new List<VesselPart> {
        Part(-1, 1),
        DecouplerPart(0, 0.1, stage: 3, attached: 3),
        Engine(1, 0.5, "RL10", 73.4, 444.4, stage: 2),
        Part(1, 6),
    });
    AssertMasses(vessel, 1.6, 6);
    AssertJoints(vessel, (0, 1, 3));
  }

  [Fact]
  public void ADecouplerWithNothingAtItsNodeDoesNotCut() {
    var vessel = VesselSections.Build(new List<VesselPart> {
        DecouplerPart(-1, 0.1, stage: 1, attached: -1),
        Part(0, 1),
    });
    AssertMasses(vessel, 1.1);
  }

  [Fact]
  public void TwoDecouplersOnOneEdgeMakeOneJointInTheEarlierStage() {
    var vessel = VesselSections.Build(new List<VesselPart> {
        DecouplerPart(-1, 1, stage: 1, attached: 1),
        DecouplerPart(0, 2, stage: 4, attached: 0),
    });
    AssertMasses(vessel, 1, 2);
    AssertJoints(vessel, (0, 1, 4));
  }

  [Fact]
  public void GroupsIdenticalEnginesOfASection() {
    var vessel = VesselSections.Build(new List<VesselPart> {
        Part(-1, 1),
        Engine(0, 0.1, "R-4D", 0.4, 311.75, stage: 1),
        Engine(0, 0.1, "R-4D", 0.4, 311.75, stage: 1),
        Engine(0, 0.1, "R-4D", 0.4, 311.75, stage: 1, ignited: true),
        Engine(0, 0.1, "R-4D", 0.4, 311.75, stage: 2),
        Engine(0, 0.1, "R-4D", 0.4, 290, stage: 1),
        Engine(0, 0.1, "AJ10", 0.4, 311.75, stage: 1),
        // Identical, but in another section.
        DecouplerPart(0, 0.1, stage: 3, attached: 0),
        Engine(7, 0.1, "R-4D", 0.4, 311.75, stage: 1),
    });
    var engines = vessel.Sections[0].Engines;
    Assert.Equal(new[] {2, 1, 1, 1, 1}, engines.Select(e => e.Count));
    Assert.Equal(0.8, engines[0].Thrust, precision: 9);
    Assert.Equal(311.75, engines[0].Isp, precision: 9);
    Assert.Equal(1, vessel.Sections[1].Engines.Single().Count);
  }

  [Fact]
  public void TheOrderOfThePartsDoesNotMatter() {
    // After docking or changing the root a child can precede its parent.
    var vessel = VesselSections.Build(new List<VesselPart> {
        Part(1, 4),
        DecouplerPart(2, 0.1, stage: 2, attached: 2),
        Part(-1, 1),
    });
    AssertMasses(vessel, 1, 4.1);
    AssertJoints(vessel, (0, 1, 2));
  }

  [Fact]
  public void RejectsPartsThatAreNotOneTree() {
    void Rejects(params VesselPart[] parts) =>
        Assert.Throws<InvalidOperationException>(
            () => VesselSections.Build(parts));
    Rejects();
    Rejects(Part(-1, 1), Part(-1, 1));
    Rejects(Part(-1, 1), Part(2, 1), Part(1, 1));
    Rejects(Part(-1, double.NaN));
  }
}

}  // namespace Talaria.Tests

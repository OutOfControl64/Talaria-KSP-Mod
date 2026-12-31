using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using Xunit;

namespace Talaria.Tests {

public class StateRequestTest {
  private static StateRequest Example() {
    var request = new StateRequest {
        Id = "20260930T131500Z-abc123",
        CreatedUtc = "2026-09-30T13:15:00Z",
        TalariaVersion = "0.3.0",
        PrincipiaVersion = "2026091103-Lévy",
        Time = -946684800.25,
        VesselName = "Mercury \"1\"",
        VesselGuid = "0f1e2d3c-0000-0000-0000-000000000001",
        VesselMassTonnes = 12.5,
        VesselMetSeconds = 12345678.9,
        Vessel = new RelativeState {
            Centre = "Earth",
            Q = new Vec3(6.5e6, 0.1, -2),
            P = new Vec3(0, 7800.5, 3),
        },
        RawQ = new Vec3(1, 2, 3),
        RawP = new Vec3(4, 5, 6),
        CelestialSphereRotation = new Quat {W = 1},
    };
    request.Bodies.Add(new RelativeState {
        Name = "Earth", Centre = "Sun",
        Q = new Vec3(1.5e11, 0, 0), P = new Vec3(0, 29780, 0),
    });
    request.Bodies.Add(new RelativeState {
        Name = "Moon", Centre = "Earth",
        Q = new Vec3(3.84e8, 0, 0), P = new Vec3(0, 1022, 0),
    });
    return request;
  }

  [Fact]
  public void WritesTheDocumentedFields() {
    var root = (Dictionary<string, object>)JsonReader.Parse(
        Example().ToJson());
    Assert.Equal("talaria.request", root["format"]);
    Assert.Equal(1.0, root["version"]);
    Assert.Equal("state", root["kind"]);
    Assert.Equal("20260930T131500Z-abc123", root["id"]);
    Assert.Equal("2026091103-Lévy", root["principia_version"]);
    Assert.Equal(-946684800.25, root["time"]);

    var vessel = (Dictionary<string, object>)root["vessel"];
    Assert.Equal("Mercury \"1\"", vessel["name"]);
    Assert.Equal(12.5, vessel["mass_t"]);
    Assert.Equal(12345678.9, vessel["met_s"]);

    var state = (Dictionary<string, object>)root["state"];
    Assert.Equal("Earth", state["centre"]);
    Assert.Equal(new object[] {6.5e6, 0.1, -2.0}, (List<object>)state["q"]);
    Assert.Equal(new object[] {0.0, 7800.5, 3.0}, (List<object>)state["p"]);

    var bodies = (List<object>)root["bodies"];
    Assert.Equal(2, bodies.Count);
    var moon = (Dictionary<string, object>)bodies[1];
    Assert.Equal("Moon", moon["name"]);
    Assert.Equal("Earth", moon["centre"]);

    var raw = (Dictionary<string, object>)root["raw"];
    Assert.Equal(new object[] {1.0, 0.0, 0.0, 0.0},
                 (List<object>)raw["celestial_sphere_rotation_wxyz"]);
  }

  [Fact]
  public void WritesThePropulsionInNewtons() {
    StateRequest request = Example();
    var root = (Dictionary<string, object>)JsonReader.Parse(request.ToJson());
    var vessel = (Dictionary<string, object>)root["vessel"];
    Assert.False(vessel.ContainsKey("engines"));
    Assert.False(vessel.ContainsKey("rcs"));

    request.VesselEngines = (0.5, 321.5);
    request.VesselRcs = (0.25, 240);
    root = (Dictionary<string, object>)JsonReader.Parse(request.ToJson());
    vessel = (Dictionary<string, object>)root["vessel"];
    var engines = (Dictionary<string, object>)vessel["engines"];
    Assert.Equal(500.0, engines["thrust_n"]);
    Assert.Equal(321.5, engines["isp_s"]);
    var rcs = (Dictionary<string, object>)vessel["rcs"];
    Assert.Equal(250.0, rcs["thrust_n"]);
    Assert.Equal(240.0, rcs["isp_s"]);
  }

  [Fact]
  public void WritesTheSectionsAndJoints() {
    StateRequest request = Example();
    var root = (Dictionary<string, object>)JsonReader.Parse(request.ToJson());
    var vessel = (Dictionary<string, object>)root["vessel"];
    Assert.False(vessel.ContainsKey("sections"));
    Assert.False(vessel.ContainsKey("joints"));

    var stage = new VesselSection {MassTonnes = 12, Rcs = (0.25, 240)};
    stage.Engines.Add(new SectionEngines {
        Title = "RL10 \"A\"", Count = 2, Ignited = true, Stage = 3,
        Thrust = 0.5, Isp = 444.5,
    });
    request.VesselSections = new VesselSections {
        Sections = {stage, new VesselSection {MassTonnes = 0.5}},
        Joints = {new SectionJoint {Inner = 0, Outer = 1, Stage = -1}},
    };
    root = (Dictionary<string, object>)JsonReader.Parse(request.ToJson());
    vessel = (Dictionary<string, object>)root["vessel"];
    Assert.Equal(12.5, vessel["mass_t"]);
    var sections = (List<object>)vessel["sections"];
    Assert.Equal(2, sections.Count);

    var first = (Dictionary<string, object>)sections[0];
    Assert.Equal(12.0, first["mass_t"]);
    var engine = (Dictionary<string, object>)Assert.Single(
        (List<object>)first["engines"]);
    Assert.Equal(new Dictionary<string, object> {
        ["title"] = "RL10 \"A\"", ["count"] = 2.0, ["ignited"] = true,
        ["stage"] = 3.0, ["thrust_n"] = 500.0, ["isp_s"] = 444.5,
    }, engine);
    var rcs = (Dictionary<string, object>)first["rcs"];
    Assert.Equal(250.0, rcs["thrust_n"]);
    Assert.Equal(240.0, rcs["isp_s"]);

    var second = (Dictionary<string, object>)sections[1];
    Assert.Empty((List<object>)second["engines"]);
    Assert.False(second.ContainsKey("rcs"));

    var joint = (Dictionary<string, object>)Assert.Single(
        (List<object>)vessel["joints"]);
    Assert.Equal(new object[] {0.0, 1.0}, (List<object>)joint["sections"]);
    Assert.Equal(-1.0, joint["stage"]);
  }

  [Fact]
  public void WritesTheMetWithADecimalPointInAnyCulture() {
    CultureInfo previous = CultureInfo.CurrentCulture;
    try {
      CultureInfo.CurrentCulture = new CultureInfo("pl-PL");
      Assert.Contains("\"met_s\":12345678.9}", Example().ToJson());
    } finally {
      CultureInfo.CurrentCulture = previous;
    }
  }

  [Fact]
  public void StateRequestsHaveNoTcmBlock() {
    var root = (Dictionary<string, object>)JsonReader.Parse(
        Example().ToJson());
    Assert.False(root.ContainsKey("tcm"));
  }

  [Fact]
  public void TcmRequestsCarryTheDelay() {
    StateRequest request = Example();
    request.Kind = StateRequest.KindTcm;
    request.TcmDelayHours = 1.5;
    var root = (Dictionary<string, object>)JsonReader.Parse(request.ToJson());
    Assert.Equal("tcm", root["kind"]);
    var tcm = (Dictionary<string, object>)root["tcm"];
    Assert.Equal(1.5, tcm["delay_h"]);
    Assert.Equal("all", tcm["scope"]);
    // Everything else is the same as for a state request.
    Assert.Equal("Earth",
                 ((Dictionary<string, object>)root["state"])["centre"]);
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void TcmRequestsSayWhetherTheTimeIsExact(bool exact) {
    StateRequest request = Example();
    request.Kind = StateRequest.KindTcm;
    request.TcmExact = exact;
    var root = (Dictionary<string, object>)JsonReader.Parse(request.ToJson());
    Assert.Equal(exact, ((Dictionary<string, object>)root["tcm"])["exact"]);
  }

  [Fact]
  public void WritesAnEmptyBodyList() {
    StateRequest request = Example();
    request.Bodies.Clear();
    var root = (Dictionary<string, object>)JsonReader.Parse(request.ToJson());
    Assert.Empty((List<object>)root["bodies"]);
  }

  [Fact]
  public void WritesAtomicallyIntoTheDirectory() {
    string directory = Path.Combine(Path.GetTempPath(),
                                    "talaria_test_" + Guid.NewGuid());
    try {
      StateRequest request = Example();
      string path = request.Write(directory);
      Assert.Equal(Path.Combine(directory,
                                "request_20260930T131500Z-abc123.json"),
                   path);
      Assert.Equal(new[] {path}, Directory.GetFiles(directory));
      Assert.Equal(request.ToJson(), File.ReadAllText(path));
    } finally {
      Directory.Delete(directory, recursive: true);
    }
  }

  [Fact]
  public void MakesSortableUniqueIds() {
    var utc = new DateTime(2026, 9, 30, 13, 15, 0, DateTimeKind.Utc);
    string a = StateRequest.NewId(utc);
    string b = StateRequest.NewId(utc);
    Assert.Matches(new Regex("^20260930T131500Z-[0-9a-f]{6}$"), a);
    Assert.NotEqual(a, b);
  }
}

}  // namespace Talaria.Tests

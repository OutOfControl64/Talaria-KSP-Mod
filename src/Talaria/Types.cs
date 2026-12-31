using System.Globalization;
using System.Text;

namespace Talaria {

// Mod-side copies of Principia's interchange structs, so that nothing outside
// PrincipiaBridge touches reflected types.

public struct Vec3 {
  public double X, Y, Z;

  public Vec3(double x, double y, double z) {
    X = x;
    Y = y;
    Z = z;
  }

  public static readonly Vec3 Zero = new Vec3(0, 0, 0);

  public static Vec3 operator +(Vec3 a, Vec3 b) =>
      new Vec3(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
  public static Vec3 operator -(Vec3 a, Vec3 b) =>
      new Vec3(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
  public static Vec3 operator -(Vec3 a) => new Vec3(-a.X, -a.Y, -a.Z);
  public static Vec3 operator *(double s, Vec3 a) =>
      new Vec3(s * a.X, s * a.Y, s * a.Z);

  public static double Dot(Vec3 a, Vec3 b) =>
      a.X * b.X + a.Y * b.Y + a.Z * b.Z;
  public static Vec3 Cross(Vec3 a, Vec3 b) =>
      new Vec3(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z,
               a.X * b.Y - a.Y * b.X);
  public double Norm => System.Math.Sqrt(Dot(this, this));

  public override string ToString() => Json.Array(X, Y, Z);
}

// Principia's WXYZ quaternion.
public struct Quat {
  public double W, X, Y, Z;

  public override string ToString() => Json.Array(W, X, Y, Z);
}

// Principia's `FrameType` (serialization/journal.proto extensions).
public enum FrameType {
  BodyCentredNonRotating = 6000,
  BarycentricRotating = 6001,
  BodyCentredBodyDirection = 6002,
  BodySurface = 6003,
  RotatingPulsating = 6004,
}

// Principia's `CoordinateSystem` for `Intensity`.
public enum CoordinateSystem : byte {
  CartesianTnb = 1,
  SphericalTnb = 2,
  SphericalNbt = 3,
  SphericalBtn = 4,
}

// Principia's `Actuator` for `Burn` (since Lichnerowicz): the button of the
// planner's burn editor the thrust comes from. Principia only stores it.
public enum Actuator : byte {
  ActiveEngines = 1,
  ActiveRcs = 2,
  InstantImpulse = 3,
}

// Principia's key of a celestial body: KSP's `flightGlobalsIndex` before
// Lie, the CityHash64 of the body's name (a "city") since. Opaque to the
// mod: only PrincipiaBridge.BodyKey makes them.
public static class BodyKey {
  // The unused bodies of a frame: Principia's `no_city`, and -1 as an index.
  public const ulong None = ulong.MaxValue;

  public static string ToJson(ulong key) =>
      key == None ? "-1" : key.ToString(CultureInfo.InvariantCulture);
}

// Mirror of Principia's `Burn`. Only Cartesian TNB intensities are written.
public sealed class BurnSpec {
  // Null if Principia has no actuator (before Lichnerowicz).
  public Actuator? Actuator;
  public double ThrustKilonewtons;
  public double SpecificImpulseSecondsG0;
  public FrameType Frame;
  // BodyKey values.
  public ulong CentreBody = BodyKey.None;
  public ulong PrimaryBody = BodyKey.None;
  public ulong SecondaryBody = BodyKey.None;
  // Game time: TT seconds since Principia's game epoch.
  public double InitialTime;
  public CoordinateSystem CoordinateSystem = CoordinateSystem.CartesianTnb;
  // Δv in m/s along tangent, normal, binormal.
  public Vec3 Tnb;
  public bool IsInertiallyFixed;

  public string ToJson() =>
      "{" +
      (Actuator == null ? "" : Json.Field("actuator", (int)Actuator) + ",") +
      Json.Field("thrust_kN", ThrustKilonewtons) + "," +
      Json.Field("isp_s", SpecificImpulseSecondsG0) + "," +
      Json.Field("frame", (int)Frame) + "," +
      "\"centre_body\":" + BodyKey.ToJson(CentreBody) + "," +
      "\"primary_body\":" + BodyKey.ToJson(PrimaryBody) + "," +
      "\"secondary_body\":" + BodyKey.ToJson(SecondaryBody) + "," +
      Json.Field("initial_time", InitialTime) + "," +
      Json.Field("coordinate_system", (int)CoordinateSystem) + "," +
      "\"tnb\":" + Tnb + "," +
      "\"inertially_fixed\":" + (IsInertiallyFixed ? "true" : "false") +
      "}";
}

// Mirror of Principia's `NavigationManoeuvre`.
public sealed class ManoeuvreInfo {
  public BurnSpec Burn;
  public double InitialMassTonnes;
  public double FinalMassTonnes;
  public double MassFlow;
  public double Duration;
  public double FinalTime;
  public double TimeOfHalfDeltaV;

  public string ToJson() =>
      "{" +
      "\"burn\":" + Burn.ToJson() + "," +
      Json.Field("initial_mass_t", InitialMassTonnes) + "," +
      Json.Field("final_mass_t", FinalMassTonnes) + "," +
      Json.Field("mass_flow", MassFlow) + "," +
      Json.Field("duration", Duration) + "," +
      Json.Field("final_time", FinalTime) + "," +
      Json.Field("time_of_half_dv", TimeOfHalfDeltaV) +
      "}";
}

public struct PrincipiaStatus {
  public int Error;
  public string Message;

  public bool Ok => Error == 0;

  public override string ToString() => Ok ? "OK" : $"error {Error}: {Message}";
}

// User-visible messages used in several places.
internal static class Messages {
  public const string NoVessel = "No active vessel known to Principia.";
}

// Minimal JSON writing helpers; round-trip doubles, invariant culture.
internal static class Json {
  // JSON has no NaN or infinity: they are written as null.
  public static string Number(double value) =>
      double.IsNaN(value) || double.IsInfinity(value)
          ? "null"
          : value.ToString("R", CultureInfo.InvariantCulture);

  public static string String(string value) {
    var json = new StringBuilder("\"");
    foreach (char c in value ?? "") {
      switch (c) {
        case '"': json.Append("\\\""); break;
        case '\\': json.Append("\\\\"); break;
        case '\n': json.Append("\\n"); break;
        case '\r': json.Append("\\r"); break;
        case '\t': json.Append("\\t"); break;
        default:
          // Other control characters, e.g. in an exception's message.
          if (c < 0x20) {
            json.Append("\\u").Append(((int)c).ToString(
                "x4", CultureInfo.InvariantCulture));
          } else {
            json.Append(c);
          }
          break;
      }
    }
    return json.Append('"').ToString();
  }

  public static string Field(string name, double value) =>
      String(name) + ":" + Number(value);

  public static string Field(string name, string value) =>
      String(name) + ":" + String(value);

  public static string Field(string name, bool value) =>
      String(name) + ":" + (value ? "true" : "false");

  public static string Array(params double[] values) {
    var parts = new string[values.Length];
    for (int i = 0; i < values.Length; ++i) {
      parts[i] = Number(values[i]);
    }
    return "[" + string.Join(",", parts) + "]";
  }
}

}  // namespace Talaria

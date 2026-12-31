using System;
using Xunit;

namespace Talaria.Tests {

public class FramesTest {
  [Fact]
  public void RotatesAQuarterTurnAboutZ() {
    var q = new Quat {W = Math.Sqrt(0.5), Z = Math.Sqrt(0.5)};
    AssertClose(new Vec3(0, 1, 0), Frames.Rotate(q, new Vec3(1, 0, 0)));
    AssertClose(new Vec3(-1, 0, 5), Frames.Rotate(q, new Vec3(0, 1, 5)));
  }

  [Fact]
  public void IdentityRotationKeepsVectors() {
    var v = new Vec3(6.5e6, -1.2e5, 3.3e4);
    AssertClose(v, Frames.AliceSunToIcrs(new Quat {W = 1}, v));
  }

  [Fact]
  public void NormalizesTheRotation() {
    var v = new Vec3(1, 2, 3);
    AssertClose(v, Frames.AliceSunToIcrs(new Quat {W = 2}, v));
  }

  // Builds `CelestialSphereRotation` the way Principia does (S ∘ P ∘ S, with
  // matrices, independently of the quaternion code) for an arbitrary
  // planetarium rotation P, and checks that the conversion undoes P.
  [Theory]
  [InlineData(0.3, -0.5, 0.8, 1.1)]
  [InlineData(0, 0, 1, -2.5)]
  [InlineData(1, 1, 1, 3.0)]
  public void UndoesThePlanetariumRotation(double ax, double ay, double az,
                                           double angle) {
    double[,] p = AxisAngle(ax, ay, az, angle);
    double[,] s = {{1, 0, 0}, {0, 0, 1}, {0, 1, 0}};
    Quat r = FromMatrix(Multiply(s, Multiply(p, s)));
    var icrs = new Vec3(-2.7e10, 1.3e11, 5.6e10);
    Vec3 alice = Apply(p, icrs);
    AssertClose(icrs, Frames.AliceSunToIcrs(r, alice), 1e-4);
  }

  private static double[,] AxisAngle(double x, double y, double z,
                                     double angle) {
    double n = Math.Sqrt(x * x + y * y + z * z);
    x /= n;
    y /= n;
    z /= n;
    double c = Math.Cos(angle), s = Math.Sin(angle), t = 1 - c;
    return new[,] {
        {t * x * x + c, t * x * y - s * z, t * x * z + s * y},
        {t * x * y + s * z, t * y * y + c, t * y * z - s * x},
        {t * x * z - s * y, t * y * z + s * x, t * z * z + c},
    };
  }

  private static double[,] Multiply(double[,] a, double[,] b) {
    var m = new double[3, 3];
    for (int i = 0; i < 3; ++i) {
      for (int j = 0; j < 3; ++j) {
        for (int k = 0; k < 3; ++k) {
          m[i, j] += a[i, k] * b[k, j];
        }
      }
    }
    return m;
  }

  private static Vec3 Apply(double[,] m, Vec3 v) =>
      new Vec3(m[0, 0] * v.X + m[0, 1] * v.Y + m[0, 2] * v.Z,
               m[1, 0] * v.X + m[1, 1] * v.Y + m[1, 2] * v.Z,
               m[2, 0] * v.X + m[2, 1] * v.Y + m[2, 2] * v.Z);

  // Shepperd's method, for a proper rotation matrix.
  private static Quat FromMatrix(double[,] m) {
    double trace = m[0, 0] + m[1, 1] + m[2, 2];
    if (trace > 0) {
      double s = 2 * Math.Sqrt(1 + trace);
      return new Quat {W = s / 4, X = (m[2, 1] - m[1, 2]) / s,
                       Y = (m[0, 2] - m[2, 0]) / s,
                       Z = (m[1, 0] - m[0, 1]) / s};
    }
    if (m[0, 0] > m[1, 1] && m[0, 0] > m[2, 2]) {
      double s = 2 * Math.Sqrt(1 + m[0, 0] - m[1, 1] - m[2, 2]);
      return new Quat {W = (m[2, 1] - m[1, 2]) / s, X = s / 4,
                       Y = (m[0, 1] + m[1, 0]) / s,
                       Z = (m[0, 2] + m[2, 0]) / s};
    }
    if (m[1, 1] > m[2, 2]) {
      double s = 2 * Math.Sqrt(1 + m[1, 1] - m[0, 0] - m[2, 2]);
      return new Quat {W = (m[0, 2] - m[2, 0]) / s,
                       X = (m[0, 1] + m[1, 0]) / s, Y = s / 4,
                       Z = (m[1, 2] + m[2, 1]) / s};
    }
    double s3 = 2 * Math.Sqrt(1 + m[2, 2] - m[0, 0] - m[1, 1]);
    return new Quat {W = (m[1, 0] - m[0, 1]) / s3,
                     X = (m[0, 2] + m[2, 0]) / s3,
                     Y = (m[1, 2] + m[2, 1]) / s3, Z = s3 / 4};
  }

  private static void AssertClose(Vec3 expected, Vec3 actual,
                                  double tolerance = 1e-12) {
    Assert.InRange(actual.X, expected.X - tolerance, expected.X + tolerance);
    Assert.InRange(actual.Y, expected.Y - tolerance, expected.Y + tolerance);
    Assert.InRange(actual.Z, expected.Z - tolerance, expected.Z + tolerance);
  }
}

}  // namespace Talaria.Tests

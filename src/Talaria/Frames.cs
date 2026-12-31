using System;

namespace Talaria {

// Axis conversions between what Principia's interface returns and ICRS.
//
// Principia's `Barycentric` frame has ICRS axes (RSS configures Principia with
// ICRS/J2000 equatorial data). `VesselFromParent` and `CelestialFromParent`
// return vectors in `AliceSun`, i.e. `PlanetariumRotation()` applied to
// `Barycentric`. `CelestialSphereRotation()` (ksp_plugin/plugin.cpp:355) is
//   R = sun_looking_glass⁻¹ ∘ PlanetariumRotation ∘ celestial_mirror,
// where both permutations swap y and z (XZY). Hence
//   PlanetariumRotation⁻¹ = S ∘ R⁻¹ ∘ S   with S = swap of y and z,
// which takes an `AliceSun` vector to ICRS without any calibration.
public static class Frames {
  public static Vec3 AliceSunToIcrs(Quat celestial_sphere_rotation, Vec3 v) =>
      SwapYZ(Rotate(Conjugate(Normalize(celestial_sphere_rotation)),
                    SwapYZ(v)));

  public static Vec3 SwapYZ(Vec3 v) => new Vec3(v.X, v.Z, v.Y);

  // Applies the rotation q·v·q̄ (Hamilton convention, as Principia's
  // `Rotation` and Unity's `QuaternionD * Vector3d`).
  public static Vec3 Rotate(Quat q, Vec3 v) {
    // t = 2 u × v; v' = v + w t + u × t.
    double tx = 2 * (q.Y * v.Z - q.Z * v.Y);
    double ty = 2 * (q.Z * v.X - q.X * v.Z);
    double tz = 2 * (q.X * v.Y - q.Y * v.X);
    return new Vec3(v.X + q.W * tx + (q.Y * tz - q.Z * ty),
                    v.Y + q.W * ty + (q.Z * tx - q.X * tz),
                    v.Z + q.W * tz + (q.X * ty - q.Y * tx));
  }

  public static Quat Conjugate(Quat q) =>
      new Quat {W = q.W, X = -q.X, Y = -q.Y, Z = -q.Z};

  public static Quat Normalize(Quat q) {
    double norm = Math.Sqrt(q.W * q.W + q.X * q.X + q.Y * q.Y + q.Z * q.Z);
    if (!(norm > 0)) {
      throw new ArgumentException("zero or NaN quaternion");
    }
    return new Quat {W = q.W / norm, X = q.X / norm, Y = q.Y / norm,
                     Z = q.Z / norm};
  }
}

}  // namespace Talaria

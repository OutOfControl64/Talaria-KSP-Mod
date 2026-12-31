using System;
using UnityEngine;

namespace Talaria.UI {

// The icons KodeUI's `Sprites` has not: white, to be tinted, drawn from a
// signed distance to the shape in the unit square, y up.
internal static class UiIcons {
  private const int side = 32;

  private static Sprite gear_;
  private static Sprite warning_;
  private static Sprite copy_;

  public static Sprite Gear =>
      gear_ != null ? gear_ : gear_ = Draw("TalariaGear", GearDistance);

  // A triangle with an exclamation mark.
  public static Sprite Warning =>
      warning_ != null ? warning_
                       : warning_ = Draw("TalariaWarning", WarningDistance);

  // Two sheets, one over the other.
  public static Sprite Copy =>
      copy_ != null ? copy_ : copy_ = Draw("TalariaCopy", CopyDistance);

  private static float CopyDistance(Vector2 p) {
    const float half = 0.045f;
    // The sheet in front, and of the other what it leaves in view.
    var a = new Vector2(0.38f, 0.08f);
    var b = new Vector2(0.92f, 0.62f);
    float front = Mathf.Min(
        Mathf.Min(Stroke(p, a, new Vector2(b.x, a.y), half),
                  Stroke(p, new Vector2(b.x, a.y), b, half)),
        Mathf.Min(Stroke(p, b, new Vector2(a.x, b.y), half),
                  Stroke(p, new Vector2(a.x, b.y), a, half)));
    var c = new Vector2(0.08f, 0.38f);
    var d = new Vector2(0.62f, 0.92f);
    float back = Mathf.Min(
        Mathf.Min(Stroke(p, c, new Vector2(c.x, d.y), half),
                  Stroke(p, new Vector2(c.x, d.y), d, half)),
        Mathf.Min(Stroke(p, d, new Vector2(d.x, b.y), half),
                  Stroke(p, c, new Vector2(a.x, c.y), half)));
    return Mathf.Min(front, back);
  }

  private static float GearDistance(Vector2 p) {
    const int teeth = 8;
    p -= new Vector2(0.5f, 0.5f);
    float radius = p.magnitude;
    // Every tooth is the one along the x axis, turned.
    const float pitch = 2 * Mathf.PI / teeth;
    float angle = Mathf.Atan2(p.y, p.x);
    angle -= pitch * Mathf.Round(angle / pitch);
    float tooth = Mathf.Max(radius * Mathf.Cos(angle) - 0.46f,
                            Mathf.Abs(radius * Mathf.Sin(angle)) - 0.08f);
    return Mathf.Max(Mathf.Min(radius - 0.34f, tooth), 0.17f - radius);
  }

  private static float WarningDistance(Vector2 p) {
    var left = new Vector2(0.08f, 0.12f);
    var right = new Vector2(0.92f, 0.12f);
    var top = new Vector2(0.5f, 0.88f);
    float frame = Mathf.Min(
        Stroke(p, left, right, 0.05f),
        Mathf.Min(Stroke(p, right, top, 0.05f), Stroke(p, top, left, 0.05f)));
    var middle = new Vector2(0.5f, 0.26f);
    float mark = Mathf.Min(
        Stroke(p, new Vector2(0.5f, 0.62f), new Vector2(0.5f, 0.42f), 0.05f),
        Stroke(p, middle, middle, 0.055f));
    return Mathf.Min(frame, mark);
  }

  // A line with round ends, 2 * `half` wide.
  private static float Stroke(Vector2 p, Vector2 from, Vector2 to,
                              float half) {
    Vector2 along = to - from;
    float length2 = along.sqrMagnitude;
    float t = length2 > 0
        ? Mathf.Clamp01(Vector2.Dot(p - from, along) / length2)
        : 0;
    return (p - from - t * along).magnitude - half;
  }

  private static Sprite Draw(string name, Func<Vector2, float> distance) {
    var texture = new Texture2D(side, side, TextureFormat.RGBA32, false) {
        name = name,
        wrapMode = TextureWrapMode.Clamp,
        hideFlags = HideFlags.HideAndDontSave,
    };
    var pixels = new Color32[side * side];
    for (int y = 0; y < side; ++y) {
      for (int x = 0; x < side; ++x) {
        float d = distance(new Vector2((x + 0.5f) / side, (y + 0.5f) / side));
        pixels[y * side + x] =
            new Color(1, 1, 1, Mathf.Clamp01(0.5f - d * side));
      }
    }
    texture.SetPixels32(pixels);
    texture.Apply(false, true);
    var sprite = Sprite.Create(texture, new Rect(0, 0, side, side),
                               new Vector2(0.5f, 0.5f));
    sprite.hideFlags = HideFlags.HideAndDontSave;
    return sprite;
  }
}

}  // namespace Talaria.UI

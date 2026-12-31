using System;

namespace Talaria {

// The toolbar button: the wings of Hermes, as on top of his caduceus, drawn
// from a few shapes so that the mod ships no image file. A pair of raised white
// wings with hanging feathers around a gold orb. Game-independent: returns
// RGBA bytes, rows from the bottom as Unity's Texture2D expects.
public static class ButtonIcon {
  public const int Size = 38;

  public static byte[] Rgba() {
    var pixels = new byte[Size * Size * 4];
    for (int row = 0; row < Size; ++row) {
      for (int x = 0; x < Size; ++x) {
        // Shapes are drawn with y pointing down, like the design sketch.
        double gold = Coverage(orb_, x, row);
        double white = Math.Max(0, Coverage(wing_, x, row) -
                                       Coverage(feather_gaps_, x, row)) *
                       (1 - gold);
        double alpha = gold + white;
        int i = ((Size - 1 - row) * Size + x) * 4;
        if (alpha > 0) {
          pixels[i] = Channel(212, 245, gold, white, alpha);
          pixels[i + 1] = Channel(175, 245, gold, white, alpha);
          pixels[i + 2] = Channel(55, 240, gold, white, alpha);
          pixels[i + 3] = (byte)Math.Round(255 * Math.Min(1, alpha));
        }
      }
    }
    return pixels;
  }

  private static byte Channel(double gold_value, double white_value,
                              double gold, double white, double alpha) =>
      (byte)Math.Round((gold_value * gold + white_value * white) / alpha);

  // Fraction of the pixel covered by any of the shapes (4×4 supersampling).
  private static double Coverage(Func<double, double, bool>[] shapes,
                                 int x, int y) {
    const int samples = 4;
    int covered = 0;
    for (int i = 0; i < samples; ++i) {
      for (int j = 0; j < samples; ++j) {
        double sx = x + (i + 0.5) / samples;
        double sy = y + (j + 0.5) / samples - offset_y_;
        // The wings are symmetric: the shapes describe the right one.
        double rx = sx >= centre_x_ ? sx : 2 * centre_x_ - sx;
        foreach (var shape in shapes) {
          if (shape(rx, sy)) {
            ++covered;
            break;
          }
        }
      }
    }
    return covered / (double)(samples * samples);
  }

  // A segment of width `w` with round ends.
  private static Func<double, double, bool> Capsule(
      double ax, double ay, double bx, double by, double w) =>
      (x, y) => {
        double dx = bx - ax, dy = by - ay;
        double t = Math.Max(0, Math.Min(1, ((x - ax) * dx + (y - ay) * dy) /
                                               (dx * dx + dy * dy)));
        double ex = x - ax - t * dx, ey = y - ay - t * dy;
        return ex * ex + ey * ey <= w * w / 4;
      };

  private static Func<double, double, bool> Ellipse(
      double cx, double cy, double rx, double ry) =>
      (x, y) => (x - cx) * (x - cx) / (rx * rx) +
                (y - cy) * (y - cy) / (ry * ry) <= 1;

  // Axis of symmetry, and the shift that centres the drawing vertically.
  private const double centre_x_ = 19;
  private const double offset_y_ = 2;

  private static readonly Func<double, double, bool>[] orb_ = {
      Ellipse(19, 23.5, 2.7, 2.7),
  };

  private static readonly Func<double, double, bool>[] wing_ = {
      Capsule(20.5, 22, 26, 14, 3.8),        // leading edge, rising outwards
      Capsule(26, 14, 35, 7.5, 3.8),
      Ellipse(28, 13.5, 6.5, 2.6),           // coverts along it
      Capsule(35, 8, 37, 18.5, 3.2),         // feathers, outer to inner
      Capsule(31.5, 10, 34, 22.5, 3.2),
      Capsule(28, 12.5, 30, 25.5, 3.1),
      Capsule(24.8, 16.5, 26, 27.5, 3.0),
      Capsule(22, 20.5, 22.6, 27, 2.8),
  };

  private static readonly Func<double, double, bool>[] feather_gaps_ = {
      Capsule(33.6, 13.5, 35.6, 21.5, 0.8),
      Capsule(30.3, 16.0, 32.1, 25.0, 0.8),
      Capsule(27.0, 19.0, 28.1, 28.0, 0.8),
      Capsule(23.9, 22.0, 24.3, 28.5, 0.8),
  };
}

}  // namespace Talaria

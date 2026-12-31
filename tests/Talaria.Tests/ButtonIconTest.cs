using Xunit;

namespace Talaria.Tests {

public class ButtonIconTest {
  private static readonly byte[] icon = ButtonIcon.Rgba();

  // RGBA of the pixel at column x, `row_from_top` rows below the top edge
  // (the texture stores rows from the bottom).
  private static (byte r, byte g, byte b, byte a) Pixel(int x,
                                                        int row_from_top) {
    int i = ((ButtonIcon.Size - 1 - row_from_top) * ButtonIcon.Size + x) * 4;
    return (icon[i], icon[i + 1], icon[i + 2], icon[i + 3]);
  }

  private static bool IsWhite((byte r, byte g, byte b, byte a) p) =>
      p.a == 255 && p.r > 240 && p.g > 240 && p.b > 230;

  [Fact]
  public void HasTheSizeOfAToolbarButton() {
    Assert.Equal(38 * 38 * 4, icon.Length);
  }

  [Fact]
  public void OrbIsGoldInTheMiddle() {
    Assert.Equal((212, 175, 55, 255), Pixel(18, 25));
  }

  [Fact]
  public void BothWingsAreWhite() {
    Assert.True(IsWhite(Pixel(30, 12)));  // right leading edge
    Assert.True(IsWhite(Pixel(7, 12)));   // its mirror image
  }

  [Fact]
  public void WingsAreSymmetric() {
    for (int row = 0; row < ButtonIcon.Size; ++row) {
      for (int x = 0; x < 19; ++x) {
        // Mirror of the pixel centre x + 0.5 about x = 19 is 37.5 - x.
        Assert.Equal(Pixel(x, row), Pixel(37 - x, row));
      }
    }
  }

  [Fact]
  public void BackgroundIsTransparent() {
    Assert.Equal(0, Pixel(0, 0).a);
    Assert.Equal(0, Pixel(37, 37).a);
    Assert.Equal(0, Pixel(0, 37).a);
    Assert.Equal(0, Pixel(19, 6).a);   // between the raised wings
    Assert.Equal(0, Pixel(19, 34).a);  // below the orb
  }

  [Fact]
  public void EdgesAreSmoothed() {
    bool partial = false;
    for (int i = 3; i < icon.Length; i += 4) {
      partial |= icon[i] > 0 && icon[i] < 255;
    }
    Assert.True(partial);
  }
}

}  // namespace Talaria.Tests

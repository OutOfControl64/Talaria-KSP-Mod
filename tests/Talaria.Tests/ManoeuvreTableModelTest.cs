using System.Collections.Generic;
using System.Linq;
using Talaria.UI;
using Xunit;

namespace Talaria.Tests {

// The table of manoeuvres of the uGUI window: which clicks count, its texts and
// where the wheel goes.
// WindowSession.current_ is static: the classes that call WindowSession.For must not run in parallel.
[Collection("WindowSession")]
public class ManoeuvreTableModelTest {
  private readonly ManoeuvreTableModel model_ = new ManoeuvreTableModel();
  private readonly List<ManoeuvreRow> rows_ = Rows();

  public ManoeuvreTableModelTest() {
    model_.Update(rows_);
  }

  // A past manoeuvre, two ahead and a target.
  private static List<ManoeuvreRow> Rows() => new List<ManoeuvreRow> {
      new ManoeuvreRow {Index = 0, Name = "Escape", Past = true},
      new ManoeuvreRow {Index = 1, Name = "TCM 1"},
      new ManoeuvreRow {Index = -1, Name = "Venus"},
      new ManoeuvreRow {Index = 2, Name = "DSM 1"},
  };

  private bool ClickRow(ManoeuvreRow row) {
    model_.Press(ManoeuvrePart.Row, row);
    return model_.Click(ManoeuvrePart.Row, row);
  }

  private bool ClickBox(ManoeuvreRow row) {
    model_.Press(ManoeuvrePart.Box, row);
    return model_.Click(ManoeuvrePart.Box, row);
  }

  [Fact]
  public void BoxAndRowAreTwoThings() {
    Assert.True(ClickRow(rows_[1]));
    Assert.True(ClickBox(rows_[1]));
    model_.Press(ManoeuvrePart.Box, rows_[1]);
    Assert.False(model_.Click(ManoeuvrePart.Row, rows_[1]));
    // A click counts once, and only after a press.
    Assert.False(model_.Click(ManoeuvrePart.Box, rows_[1]));
  }

  [Fact]
  public void APastManoeuvreIsShownButNotChecked() {
    Assert.True(ClickRow(rows_[0]));
    Assert.False(ClickBox(rows_[0]));
    // It became past while the button was held down.
    model_.Press(ManoeuvrePart.Box, rows_[1]);
    rows_[1].Past = true;
    Assert.False(model_.Click(ManoeuvrePart.Box, rows_[1]));
  }

  [Fact]
  public void ATargetTakesNoClick() {
    Assert.False(ClickRow(rows_[2]));
    Assert.False(ClickBox(rows_[2]));
  }

  [Fact]
  public void AScrollOrANewPlanBetweenPressAndReleaseTakesTheClickAway() {
    model_.Press(ManoeuvrePart.Row, rows_[1]);
    Assert.False(model_.Click(ManoeuvrePart.Row, rows_[3]));

    List<ManoeuvreRow> other = Rows();
    model_.Press(ManoeuvrePart.Box, rows_[1]);
    Assert.True(model_.Update(other));
    // The same place, name and index, but of another plan.
    Assert.False(model_.Click(ManoeuvrePart.Box, other[1]));
    model_.Press(ManoeuvrePart.Box, other[1]);
    Assert.False(model_.Update(other));
    Assert.True(model_.Click(ManoeuvrePart.Box, other[1]));
  }

  [Fact]
  public void ShowsTenRowsAndScrollsMoreToTheFirstAhead() {
    Assert.Equal(4, model_.VisibleRows);
    Assert.False(model_.Scrolls);
    Assert.Equal(1, model_.FirstAhead);
    model_.Update(Enumerable.Range(0, 11)
                      .Select(i => new ManoeuvreRow {Index = i, Past = true})
                      .ToList());
    Assert.Equal(10, model_.VisibleRows);
    Assert.True(model_.Scrolls);
    Assert.Equal(0, model_.FirstAhead);
  }

  [Theory]
  [InlineData(-1, 0, 310, true)]
  [InlineData(-1, 100, 310, false)]
  [InlineData(1, 100, 310, true)]
  [InlineData(1, 0, 310, false)]
  // All rows fit.
  [InlineData(-1, 0, 210, false)]
  [InlineData(1, 0, 210, false)]
  public void TheWheelGoesToTheListFirst(float delta, float offset,
                                         float content, bool moves) {
    Assert.Equal(moves, ManoeuvreTableModel.WheelMoves(delta, offset, content,
                                                       view: 210));
  }

  [Fact]
  public void Texts() {
    Assert.Equal("→ Venus PE", ManoeuvreTexts.Name(rows_[2]));
    rows_[2].ShortPeriapsis = "284.13 km";
    Assert.Equal("→ Venus PE 284.13 km", ManoeuvreTexts.Name(rows_[2]));
    Assert.Equal("3 612.40", Format.DeltaV(3612.4));
    Assert.Equal("Adds the 3 selected manoeuvres to a new flight plan, " +
                 "without past manoeuvres.",
                 ManoeuvreTexts.NewFlightPlanTooltip(3));
  }

  [Fact]
  public void TheFoldOutlivesAChangeOfSceneInTheSameSave() {
    WindowSession.For("one").ListOpen = false;
    Assert.False(WindowSession.For("one").ListOpen);
    WindowSession.For("one").RequestOpen = false;
    Assert.False(WindowSession.For("one").RequestOpen);
    Assert.True(WindowSession.For("two").ListOpen);
    Assert.True(WindowSession.For("two").RequestOpen);
  }
}

}  // namespace Talaria.Tests

using System.Collections.Generic;
using Talaria.UI;
using Xunit;

namespace Talaria.Tests {

// The side panel of the uGUI window: the window's width and place with it, and
// when it is there.
[Collection("WindowSession")]
public class SideColumnTest {
  private const float Least = 400;
  private const float Side = 260;

  [Fact]
  public void ThePanelIsAddedToTheWidth() {
    Assert.Equal(400, SideColumn.WindowWidth(0, 380, Least, 0));
    Assert.Equal(660, SideColumn.WindowWidth(0, 380, Least, Side));
    Assert.Equal(710, SideColumn.WindowWidth(0, 450, Least, Side));
    // The user's width counts, also a smaller one than the automatic.
    Assert.Equal(430, SideColumn.WindowWidth(430, 450, Least, 0));
    Assert.Equal(690, SideColumn.WindowWidth(430, 450, Least, Side));
  }

  [Fact]
  public void TheSavedWidthDoesNotGrowWithThePanel() {
    float own = 430;
    for (int i = 0; i < 5; ++i) {
      own = SideColumn.OwnWidth(
          SideColumn.WindowWidth(own, 0, Least, Side), Least, Side);
      own = SideColumn.OwnWidth(SideColumn.WindowWidth(own, 0, Least, 0),
                                Least, 0);
    }
    Assert.Equal(430, own);
    // Dragged narrower than the panel leaves room for.
    Assert.Equal(400, SideColumn.OwnWidth(500, Least, Side));
  }

  [Fact]
  public void TheWindowMovesLeftOnlyAsFarAsItMust() {
    // On a screen from -960 to 960.
    Assert.Equal(100, SideColumn.Left(100, 660, -960, 960));
    Assert.Equal(300, SideColumn.Left(300, 660, -960, 960));
    Assert.Equal(300, SideColumn.Left(500, 660, -960, 960));
    // Wider than the screen: its left edge stays in view.
    Assert.Equal(-960, SideColumn.Left(500, 2000, -960, 960));
    Assert.Equal(-1000, SideColumn.Left(-1000, 2000, -960, 960));
  }

  [Fact]
  public void ThePanelGoesAndComesWithTheList() {
    WindowSession session = WindowSession.For("details");
    Assert.False(session.DetailsShown);
    session.DetailsOpen = true;
    Assert.True(session.DetailsShown);
    session.ListOpen = false;
    Assert.False(session.DetailsShown);
    session.ListOpen = true;
    Assert.True(WindowSession.For("details").DetailsShown);
    Assert.False(WindowSession.For("another").DetailsOpen);
  }

  [Fact]
  public void TheRowInDetails() {
    var rows = new List<ManoeuvreRow> {
        new ManoeuvreRow {Index = 0},
        new ManoeuvreRow {Index = -1},
        new ManoeuvreRow {Index = 1},
    };
    var chosen = new bool[2];
    ManoeuvreList.Refresh(rows, 0, chosen, -1);
    Assert.Null(ManoeuvreList.RowInDetails(rows));
    ManoeuvreList.Refresh(rows, 0, chosen, 1);
    Assert.Same(rows[2], ManoeuvreList.RowInDetails(rows));
  }
}

}  // namespace Talaria.Tests

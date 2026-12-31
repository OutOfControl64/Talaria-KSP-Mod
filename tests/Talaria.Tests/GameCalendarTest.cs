using System;
using Xunit;

namespace Talaria.Tests {

public class GameCalendarTest {
  [Theory]
  [InlineData("JD2433647.5")]
  [InlineData("MJD33647")]
  [InlineData("1951-01-01T00:00:00")]
  public void ParsesTheRssEpoch(string epoch) {
    Assert.Equal(new DateTime(1951, 1, 1),
                 GameCalendar.Parse(epoch).EpochTt);
  }

  [Fact]
  public void ParsesTheDefaultEpoch() {
    Assert.Equal(new DateTime(2000, 1, 1, 12, 0, 0),
                 GameCalendar.Parse(GameCalendar.DefaultEpoch).EpochTt);
  }

  [Fact]
  public void ParsesUtcEpochs() {
    // TT − UTC = 32.184 s + 37 s since 2017.
    Assert.Equal(new DateTime(2020, 1, 1, 0, 1, 9, 184),
                 GameCalendar.Parse("2020-01-01T00:00:00Z").EpochTt);
  }

  [Theory]
  [InlineData(null)]
  [InlineData("")]
  [InlineData("JD")]
  [InlineData("JDabc")]
  [InlineData("JD1e300")]
  [InlineData("1951-01-01")]
  public void RejectsOtherTexts(string epoch) {
    Assert.Null(GameCalendar.Parse(epoch));
  }

  [Fact]
  public void ShowsUtcDates() {
    var rss = GameCalendar.Parse("JD2433647.5");
    // Hermes' Voyager 2 escape burn: TT 1977-09-21 23:33:59.78,
    // TT − UTC = 32.184 s + 16 s in 1977.
    Assert.Equal("1977-09-21 23:33:12", rss.UtcText(843348839.7755996));
    Assert.Equal("1951-01-01 00:00:00", rss.UtcText(32.184));
  }

  [Fact]
  public void HasNoTextOutsideTheCalendar() {
    var rss = GameCalendar.Parse("JD2433647.5");
    Assert.Null(rss.UtcText(-1e11));
    Assert.Null(rss.UtcText(double.NaN));
    Assert.Equal("1951-01-01 00:00:00", rss.UtcText(32.184));
  }

  [Fact]
  public void FollowsLeapSeconds() {
    // The leap second at the end of 2016: TAI − UTC goes from 36 to 37 s.
    var tt_before = new DateTime(2016, 12, 31, 23, 59, 59).AddSeconds(68.184);
    Assert.Equal(new DateTime(2016, 12, 31, 23, 59, 59),
                 GameCalendar.TtToUtc(tt_before));
    var utc_after = new DateTime(2017, 1, 1, 0, 0, 1);
    Assert.Equal(utc_after,
                 GameCalendar.TtToUtc(GameCalendar.UtcToTt(utc_after)));
    Assert.Equal(utc_after.AddSeconds(69.184),
                 GameCalendar.UtcToTt(utc_after));
  }

  [Fact]
  public void ApproximatesUtcBefore1972AsHermes() {
    // hermes/nbody/timescales.py: 1.4228 s in 1961, 10 s in 1972, linear in
    // between; 0 s before 1958.
    var utc = new DateTime(1965, 1, 1);
    double expected = 32.184 + 1.4228 + (10 - 1.4228) * 1461 / 4018.0;
    Assert.Equal(expected, (GameCalendar.UtcToTt(utc) - utc).TotalSeconds,
                 3);
    var early = new DateTime(1955, 6, 1);
    Assert.Equal(32.184, (GameCalendar.UtcToTt(early) - early).TotalSeconds,
                 3);
  }
}

}  // namespace Talaria.Tests

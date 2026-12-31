using System;
using System.IO;
using Xunit;

namespace Talaria.Tests {

public class FormatTest : IDisposable {
  private readonly string directory_ = Path.Combine(
      Path.GetTempPath(), "talaria_format_" + Guid.NewGuid().ToString("N"));

  public void Dispose() {
    if (Directory.Exists(directory_)) {
      Directory.Delete(directory_, recursive: true);
    }
  }

  [Theory]
  [InlineData(59, "0 min 59 s")]
  [InlineData(3725, "1 h 02 min")]
  [InlineData(90000, "1 d 1 h 00 min")]
  public void FormatsDurations(double seconds, string expected) {
    Assert.Equal(expected, Format.Duration(seconds));
  }

  [Theory]
  [InlineData(0, 86400, "T+ 00:00:00")]
  [InlineData(299.6, 86400, "T+ 00:05:00")]
  [InlineData(-3600, 86400, "T− 01:00:00")]
  [InlineData(-0.4, 86400, "T+ 00:00:00")]
  [InlineData(12 * 86400 + 3 * 3600 + 4 * 60 + 5, 86400, "T+ 12 d 03:04:05")]
  [InlineData(7 * 3600, 21600, "T+ 1 d 01:00:00")]
  [InlineData(90000, 0, "T+ 1 d 01:00:00")]
  public void FormatsMissionElapsedTimes(double seconds, double day,
                                         string expected) {
    Assert.Equal(expected, Format.Met(seconds, day));
  }

  [Theory]
  [InlineData(9999.4, "9999 m")]
  [InlineData(12345, "12 km")]
  public void FormatsDistances(double metres, string expected) {
    Assert.Equal(expected, Format.Distance(metres));
  }

  [Theory]
  [InlineData(284128, "284.13 km")]
  [InlineData(9723890123, "9 723 890.12 km")]
  [InlineData(9850, "9.85 km")]
  [InlineData(0, "0.00 km")]
  // Below the surface.
  [InlineData(-1234567, "-1 234.57 km")]
  public void FormatsPeriapsides(double metres, string expected) {
    Assert.Equal(expected, Format.Periapsis(metres));
  }

  [Fact]
  public void FormatsMetresAndTimestamps() {
    Assert.Equal("2026-10-05T10:15:00Z",
                 Format.UtcTimestamp(new DateTime(2026, 10, 5, 10, 15, 0,
                                                  DateTimeKind.Utc)));
  }

  [Fact]
  public void WritesAtomicallyAndReplaces() {
    string path = Path.Combine(directory_, "a.json");
    AtomicFile.WriteAllText(path, "1");
    AtomicFile.WriteAllText(path, "2");
    Assert.Equal("2", File.ReadAllText(path));
    Assert.Equal(new[] {path}, Directory.GetFiles(directory_));
  }
}

}  // namespace Talaria.Tests

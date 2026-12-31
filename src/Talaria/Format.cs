using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace Talaria {

// Lengths of time, distances and timestamps as the window, its reports and
// the link files show them, independent of the system locale.
public static class Format {
  public static string Duration(double seconds) {
    var span = TimeSpan.FromSeconds(Math.Round(seconds));
    return span.TotalDays >= 1
        ? $"{(int)span.TotalDays} d {span.Hours} h {span.Minutes:D2} min"
        : span.TotalHours >= 1
            ? $"{span.Hours} h {span.Minutes:D2} min"
            : $"{span.Minutes} min {span.Seconds:D2} s";
  }

  // The two largest units: "6 d 10 h", "3 h 10 min"; "25 min" below an hour.
  public static string ShortDuration(double seconds) {
    var span = TimeSpan.FromSeconds(Math.Round(seconds));
    return span.TotalDays >= 1
        ? $"{(int)span.TotalDays} d {span.Hours} h"
        : span.TotalHours >= 1 ? $"{span.Hours} h {span.Minutes:D2} min"
                               : $"{span.Minutes} min";
  }

  // Mission elapsed time as KSP's clock shows it, with days of `day_seconds`
  // (KSP's `dateTimeFormatter.Day`): "T+ 12 d 03:04:05", "T+ 00:05:00",
  // "T− 01:00:00" before the launch. Rounded to the second.
  public static string Met(double seconds, double day_seconds) {
    double total = Math.Round(Math.Abs(seconds));
    string sign = seconds < 0 && total > 0 ? "T− " : "T+ ";
    double day = day_seconds >= 3600 ? Math.Round(day_seconds) : 86400;
    double days = Math.Floor(total / day);
    double rest = total - days * day;
    int hours = (int)(rest / 3600);
    int minutes = (int)(rest % 3600 / 60);
    int secs = (int)(rest % 60);
    string clock = FormattableString.Invariant(
        $"{hours:D2}:{minutes:D2}:{secs:D2}");
    return days > 0
        ? FormattableString.Invariant($"{sign}{days:F0} d {clock}")
        : sign + clock;
  }

  public static string Distance(double metres) =>
      metres >= 1e4 ? FormattableString.Invariant($"{metres / 1e3:F0} km")
                    : FormattableString.Invariant($"{metres:F0} m");

  // As Distance, with the thousands of kilometres separated by spaces:
  // "4 310 km".
  public static string LongDistance(double metres) =>
      Math.Abs(metres) >= 1e4
          ? (metres / 1e3).ToString("N0", metres_format_) + " km"
          : Distance(metres);

  // The altitude or radius of a periapsis: always in kilometres, with two
  // decimals: "9 723 890.12 km".
  public static string Periapsis(double metres) =>
      (metres / 1e3).ToString("N2", metres_format_) + " km";

  // Without the unit [m/s], for a table: "3 612.40".
  public static string DeltaV(double metres_per_second) =>
      metres_per_second.ToString("N2", metres_format_);

  // ISO 8601 UTC to the second (`created_utc` in the link files).
  public static string UtcTimestamp(DateTime utc) =>
      utc.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);

  private static readonly NumberFormatInfo metres_format_ =
      new NumberFormatInfo { NumberGroupSeparator = " " };
}

// What reading or writing a file that is missing, locked or not accessible
// throws. Callers report it and carry on.
internal static class FileError {
  public static bool Is(Exception e) =>
      e is IOException || e is UnauthorizedAccessException;
}

internal static class AtomicFile {
  // Of the temporary file's name. Where the writing ended between the deletion
  // of the old file and the renaming, only this one is left, complete.
  public const string TemporarySuffix = ".tmp";

  // Writes `text` (UTF-8, no BOM) to a temporary file next to `path`, then
  // renames it, so that Hermes never reads half a file. Creates the
  // directory; replaces an existing file.
  public static void WriteAllText(string path, string text) {
    Directory.CreateDirectory(Path.GetDirectoryName(path));
    string temporary = path + TemporarySuffix;
    File.WriteAllText(temporary, text, new UTF8Encoding(false));
    if (File.Exists(path)) {
      File.Delete(path);
    }
    File.Move(temporary, path);
  }
}

}  // namespace Talaria

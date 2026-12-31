using System;
using System.Globalization;

namespace Talaria {

// Game times as calendar dates. A game time is TT seconds since Principia's
// `game_epoch`, the instant of KSP's UT 0 (`principia_initial_state` in the
// Principia configuration, e.g. "JD2433647.5" for RSS; "JD2451545" without
// one, as Principia's adapter does). Game-independent: the window reads the
// epoch from KSP's GameDatabase.
public sealed class GameCalendar {
  // Principia's game epoch when the configuration has no initial state.
  public const string DefaultEpoch = "JD2451545";

  // TT − TAI [s].
  private const double TtMinusTai = 32.184;

  // The epoch as a TT calendar date.
  public DateTime EpochTt { get; }
  public string EpochText { get; }

  private GameCalendar(DateTime epoch_tt, string epoch_text) {
    EpochTt = epoch_tt;
    EpochText = epoch_text;
  }

  // Parses a date as Principia's configuration writes it: "JD<days>",
  // "MJD<days>" (TT), or ISO 8601 "yyyy-MM-ddTHH:mm:ss[.fff]" (TT, UTC with a
  // final "Z"). Returns null if the text is none of these.
  public static GameCalendar Parse(string epoch) {
    string text = epoch?.Trim();
    if (string.IsNullOrEmpty(text)) {
      return null;
    }
    DateTime? tt = null;
    if (text.StartsWith("MJD", StringComparison.Ordinal)) {
      tt = FromJulianDay(Number(text.Substring(3)) + 2400000.5);
    } else if (text.StartsWith("JD", StringComparison.Ordinal)) {
      tt = FromJulianDay(Number(text.Substring(2)));
    } else {
      bool utc = text.EndsWith("Z", StringComparison.Ordinal);
      if (DateTime.TryParseExact(
              utc ? text.Substring(0, text.Length - 1) : text,
              new[] {"yyyy-MM-dd'T'HH:mm:ss", "yyyy-MM-dd'T'HH:mm:ss.FFFFFFF"},
              CultureInfo.InvariantCulture, DateTimeStyles.None,
              out DateTime date)) {
        tt = utc ? UtcToTt(date) : date;
      }
    }
    return tt is DateTime t ? new GameCalendar(t, text) : null;
  }

  // The UTC date and time at game time `seconds`, to the second:
  // "1977-08-20 14:29:45"; null if the date is outside DateTime's years 1 to
  // 9999 (plan times reach ±1e11 s, and the epoch may be far from 2000),
  // where Utc would throw.
  public string UtcText(double seconds) {
    // A day of margin for the conversion to UTC and the rounding.
    double ticks = EpochTt.Ticks + seconds * TimeSpan.TicksPerSecond;
    if (!(ticks >= DateTime.MinValue.Ticks + TimeSpan.TicksPerDay &&
          ticks <= DateTime.MaxValue.Ticks - TimeSpan.TicksPerDay)) {
      return null;
    }
    return Utc(seconds).ToString("yyyy-MM-dd HH:mm:ss",
                                 CultureInfo.InvariantCulture);
  }

  // The UTC date at game time `seconds`, rounded to the second.
  public DateTime Utc(double seconds) {
    DateTime utc = TtToUtc(EpochTt.AddTicks(
        (long)Math.Round(seconds * TimeSpan.TicksPerSecond)));
    return new DateTime((long)Math.Round(utc.Ticks /
                                         (double)TimeSpan.TicksPerSecond) *
                        TimeSpan.TicksPerSecond);
  }

  // The date at game time `seconds` as the game's clock counts it: from the
  // epoch, without leap seconds, so about a minute from UTC. Truncated to the
  // second. Hermes names its corrections so (`fmt_game_date`). Null as for
  // UtcText.
  public DateTime? ClockDate(double seconds) {
    // Hermes' margin of 1 ms for the rounding of a whole second.
    double ticks = Math.Floor(seconds + 1e-3) * TimeSpan.TicksPerSecond;
    return EpochTt.Ticks + ticks >= DateTime.MinValue.Ticks &&
           EpochTt.Ticks + ticks < DateTime.MaxValue.Ticks -
                                       TimeSpan.TicksPerDay
        ? EpochTt.AddTicks((long)ticks)
        : (DateTime?)null;
  }

  // The game time [s] at a date of the game's clock.
  public double GameTime(DateTime clock_date) =>
      (clock_date - EpochTt).TotalSeconds;

  public static DateTime TtToUtc(DateTime tt) {
    DateTime tai = tt.AddSeconds(-TtMinusTai);
    return tai.AddSeconds(-TaiMinusUtc(tai, is_tai: true));
  }

  public static DateTime UtcToTt(DateTime utc) =>
      utc.AddSeconds(TaiMinusUtc(utc, is_tai: false) + TtMinusTai);

  // TAI − UTC [s] at `date` (TAI or UTC). Leap seconds from 1972 on; before
  // that UTC had a variable second, approximated as Hermes does
  // (hermes/nbody/timescales.py): linear from 0 s at the start of 1958 to
  // 1.4228 s at the start of 1961, then to 10 s at the start of 1972.
  private static double TaiMinusUtc(DateTime date, bool is_tai) {
    for (int i = leap_seconds_.Length - 1; i >= 0; --i) {
      (DateTime start, int offset) = leap_seconds_[i];
      if (date >= (is_tai ? start.AddSeconds(offset) : start)) {
        return offset;
      }
    }
    if (date >= utc_1961_) {
      return 1.4228 + (10 - 1.4228) * (date - utc_1961_).TotalDays /
                          (leap_seconds_[0].start - utc_1961_).TotalDays;
    }
    if (date >= utc_1958_) {
      return 1.4228 * (date - utc_1958_).TotalDays /
             (utc_1961_ - utc_1958_).TotalDays;
    }
    return 0;
  }

  // Null if `julian_day` is null or outside DateTime's years 1 to 9999.
  private static DateTime? FromJulianDay(double? julian_day) {
    // JD 2451545.0 = 2000-01-01T12:00:00 TT.
    double? days = julian_day - 2451545;
    if (!(days is double d) || !(d > -730000 && d < 2900000)) {
      return null;
    }
    return j2000_.AddTicks((long)Math.Round(d * TimeSpan.TicksPerDay));
  }

  private static double? Number(string text) =>
      double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture,
                      out double value)
          ? value
          : (double?)null;

  private static readonly DateTime j2000_ = new DateTime(2000, 1, 1, 12, 0, 0);
  private static readonly DateTime utc_1958_ = new DateTime(1958, 1, 1);
  private static readonly DateTime utc_1961_ = new DateTime(1961, 1, 1);

  // The UTC dates from which TAI − UTC took each value [s] (IERS Bulletin C).
  private static readonly (DateTime start, int offset)[] leap_seconds_ = {
      (new DateTime(1972, 1, 1), 10), (new DateTime(1972, 7, 1), 11),
      (new DateTime(1973, 1, 1), 12), (new DateTime(1974, 1, 1), 13),
      (new DateTime(1975, 1, 1), 14), (new DateTime(1976, 1, 1), 15),
      (new DateTime(1977, 1, 1), 16), (new DateTime(1978, 1, 1), 17),
      (new DateTime(1979, 1, 1), 18), (new DateTime(1980, 1, 1), 19),
      (new DateTime(1981, 7, 1), 20), (new DateTime(1982, 7, 1), 21),
      (new DateTime(1983, 7, 1), 22), (new DateTime(1985, 7, 1), 23),
      (new DateTime(1988, 1, 1), 24), (new DateTime(1990, 1, 1), 25),
      (new DateTime(1991, 1, 1), 26), (new DateTime(1992, 7, 1), 27),
      (new DateTime(1993, 7, 1), 28), (new DateTime(1994, 7, 1), 29),
      (new DateTime(1996, 1, 1), 30), (new DateTime(1997, 7, 1), 31),
      (new DateTime(1999, 1, 1), 32), (new DateTime(2006, 1, 1), 33),
      (new DateTime(2009, 1, 1), 34), (new DateTime(2012, 7, 1), 35),
      (new DateTime(2015, 7, 1), 36), (new DateTime(2017, 1, 1), 37),
  };
}

}  // namespace Talaria

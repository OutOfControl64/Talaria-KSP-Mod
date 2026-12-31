using System;
using System.Collections.Generic;
using System.Linq;

namespace Talaria {

// A line of the manoeuvre list: a manoeuvre (`Index` in the plan) or the
// periapsis at a target (`Index` -1). Up to ShortPeriapsis fixed with the plan,
// the rest kept up to date by ManoeuvreList.RefreshTimes and Refresh.
public sealed class ManoeuvreRow {
  public double Time;
  public int Index;
  // Past from this time on: a finite burn once it has started.
  public double PastFrom;
  // The manoeuvre's label, or the target's body.
  public string Name;
  // Of a manoeuvre: its Δv [m/s], and whether Hermes computed it for the RCS
  // thrusters.
  public double DeltaV;
  public bool OnRcs;
  // Of a target: the altitude of the periapsis ("284.13 km"), or its radius
  // ("r 6 800.00 km") if the body is unknown; null if Hermes does not say.
  public string ShortPeriapsis;

  // "in …" with two units at most, or "past".
  public string ShortTime;
  // The same without "in", for the column "Ignition".
  public string ColumnTime;
  public bool Past;
  // The check box; a past manoeuvre is shown unchecked.
  public bool Checked;
  // The details are about this manoeuvre, whether their panel is open or not.
  public bool InDetails;

  public bool IsTarget => Index < 0;
}

// The lines of the window's manoeuvre list: the plan's manoeuvres and the
// periapsides at its targets. Game-independent: the controller passes the radii
// of the bodies.
public static class ManoeuvreList {
  // The rows of `plan`, in time order. A target's periapsis is shown if a
  // burn is near it (HermesPlan.HasManoeuvreAt), or every one with
  // `show_flybys`. `body_radius` gives the radius [m] of the body with the
  // given name, or null if the game has no such body.
  public static List<ManoeuvreRow> Rows(HermesPlan plan, bool show_flybys,
                                        Func<string, double?> body_radius) {
    var rows = new List<ManoeuvreRow>();
    for (int i = 0; i < plan.Manoeuvres.Count; ++i) {
      PlannedManoeuvre m = plan.Manoeuvres[i];
      rows.Add(new ManoeuvreRow {
          Time = m.Time,
          Index = i,
          PastFrom = m.EarliestStart,
          Name = m.Label,
          DeltaV = m.DeltaV,
          OnRcs = m.Finite?.OnRcs ?? false,
      });
    }
    foreach (PlannedTarget target in plan.Targets) {
      if (!show_flybys && !plan.HasManoeuvreAt(target)) {
        continue;
      }
      string short_periapsis = null;
      if (target.PeriapsisRadiusMetres is double r) {
        double? radius = body_radius(target.Body);
        // Altitude above the surface; the radius if the body is unknown.
        short_periapsis = radius is double known
            ? Format.Periapsis(r - known)
            : $"r {Format.Periapsis(r)}";
      }
      rows.Add(new ManoeuvreRow {
          Time = target.PeriapsisTime,
          Index = -1,
          PastFrom = target.PeriapsisTime,
          Name = target.Body,
          ShortPeriapsis = short_periapsis,
      });
    }
    // OrderBy is stable: a manoeuvre comes before a target at the same time.
    return rows.OrderBy(row => row.Time).ToList();
  }

  // The rows' times: apart from Refresh, since they need new texts.
  public static void RefreshTimes(List<ManoeuvreRow> rows, double game_now) {
    foreach (ManoeuvreRow row in rows) {
      if (row.PastFrom <= game_now) {
        row.ShortTime = row.ColumnTime = "past";
        continue;
      }
      double seconds = row.Time - game_now;
      // Below an hour Duration has two units, and with seconds.
      row.ColumnTime = Math.Round(seconds) < 3600
          ? Format.Duration(seconds)
          : Format.ShortDuration(seconds);
      row.ShortTime = "in " + row.ColumnTime;
    }
  }

  // The rest of what changes in the rows. `chosen`: the check boxes, by
  // manoeuvre; `details_index`: the one the details are about, or -1.
  public static void Refresh(List<ManoeuvreRow> rows, double game_now,
                             bool[] chosen, int details_index) {
    foreach (ManoeuvreRow row in rows) {
      row.Past = row.PastFrom <= game_now;
      row.Checked = !row.IsTarget && chosen[row.Index] && !row.Past;
      row.InDetails = !row.IsTarget && row.Index == details_index;
    }
  }

  // The row of the manoeuvre the details are about, as of the last Refresh, or
  // null.
  public static ManoeuvreRow RowInDetails(List<ManoeuvreRow> rows) {
    foreach (ManoeuvreRow row in rows) {
      if (row.InDetails) {
        return row;
      }
    }
    return null;
  }
}

}  // namespace Talaria

using System;
using System.Collections.Generic;
using System.Linq;

namespace Talaria {

// The result of the startup self-test: what PrincipiaBridge found
// missing or changed in Principia, split by what it costs. Problems in the
// members needed to read disable the mod; problems in the members needed to
// write make it read-only; the planner's private members only disable its
// refresh after an import. An untested version is in safe mode (read-only,
// Principia called only on a click) until the user turns safe mode off for
// it.
internal sealed class SelfTestReport {
  public string Version;
  public string BuildDate;
  public string Platform;
  public bool VersionTested;
  // The version the user turned safe mode off for (settings.cfg), or null.
  public string SafeModeOffFor;
  public readonly List<string> ReadProblems = new List<string>();
  public readonly List<string> WriteProblems = new List<string>();
  // Null when the planner's private members are bound.
  public string PlannerProblem = "not bound";
  // `FlightPlanner.max_flight_plans`, or null if it could not be read.
  public int? PrincipiaMaxFlightPlans;

  // The number of flight plans per vessel Principia's planner allows.
  public const int DefaultMaxFlightPlans = 10;
  public int MaxFlightPlans =>
      PrincipiaMaxFlightPlans ?? DefaultMaxFlightPlans;

  public bool CanRead => ReadProblems.Count == 0;
  // The version is untested and the user turned safe mode off for it.
  public bool SafeModeTurnedOff =>
      !VersionTested && SafeModeOff.Matches(Version, SafeModeOffFor);
  public bool CanWrite =>
      CanRead && (VersionTested || SafeModeTurnedOff) &&
      WriteProblems.Count == 0;
  // Safe mode: Principia is only called on a click (no answers to Hermes'
  // queries, no reads for the details panel) and never written to.
  public bool SafeMode => CanRead && !VersionTested && !SafeModeTurnedOff;

  public const string UntestedVersionReason = "untested version";

  // Why writes are disabled, or null.
  public string ReadOnlyReason {
    get {
      if (!CanRead) {
        return "Principia cannot be read";
      }
      var reasons = new List<string>();
      if (!VersionTested && !SafeModeTurnedOff) {
        reasons.Add(UntestedVersionReason);
      }
      if (WriteProblems.Count > 0) {
        reasons.Add("changed: " + string.Join(", ", WriteProblems));
      }
      return reasons.Count == 0 ? null : string.Join("; ", reasons);
    }
  }

  // One line per check, for KSP.log and the window.
  public List<string> Lines() {
    var lines = new List<string>();
    if (Version != null) {
      string commit = PrincipiaVersion.Commit(Version);
      lines.Add($"Principia {Version} ({BuildDate}, {Platform})" +
                (commit == null ? "" : $", commit {commit}") + ".");
      lines.Add(VersionTested ? "Version: tested."
                : SafeModeTurnedOff
                    ? "Version: not on the tested list, safe mode turned " +
                          "off by the user (reads and writes)."
                : SafeMode
                    ? "Version: not on the tested list, safe mode " +
                          "(automatic reads and writes off)."
                    : "Version: not on the tested list.");
    }
    lines.Add(CanRead
                  ? "Read access: OK."
                  : "Read access: missing or changed: " +
                        string.Join(", ", ReadProblems) + ".");
    lines.Add(WriteProblems.Count == 0
                  ? "Write access: OK."
                  : "Write access: missing or changed: " +
                        string.Join(", ", WriteProblems) + ".");
    lines.Add(PlannerProblem == null
                  ? "Flight planner refresh: OK."
                  : $"Flight planner refresh: {PlannerProblem}.");
    lines.Add(PrincipiaMaxFlightPlans != null
                  ? $"Max flight plans: {MaxFlightPlans} (Principia)."
                  : $"Max flight plans: {MaxFlightPlans} (default; " +
                        "FlightPlanner.max_flight_plans not found).");
    lines.Add(CanWrite ? "Result: read and write."
              : !CanRead ? "Result: disabled."
              : SafeMode ? $"Result: safe mode, read-only ({ReadOnlyReason})."
                         : $"Result: read-only ({ReadOnlyReason}).");
    return lines;
  }
}

// On a Principia version that is not on the tested list, a new CHECK in a
// function the mod calls would crash KSP; the mod then calls Principia only
// on a click and never writes, until the user turns safe mode off for that
// version.
internal static class SafeModeOff {
  // Whether the user's choice `off_for` (settings.cfg) applies to the
  // installed `version`: only the exact `GetVersion` string it was made for.
  public static bool Matches(string version, string off_for) =>
      version != null && off_for == version;
}

internal static class ShapeCheck {
  // Field names as declared in journal.proto: in structs, the C# generator
  // stores bool and enum fields in private backing fields with a trailing
  // underscore (`Intensity.coordinate_system_`) behind a property of the proto
  // name. Classes with a marshaler, like `Burn`, have plain fields.
  public static string ProtoName(string field_name) =>
      field_name.EndsWith("_")
          ? field_name.Substring(0, field_name.Length - 1)
          : field_name;

  // The fields of `Burn` that MakeBurn writes. `actuator` exists since
  // Lichnerowicz; older versions are written without it.
  public static string[] BurnFields(bool with_actuator) {
    var fields = new List<string> {
        "thrust_in_kilonewtons", "specific_impulse_in_seconds_g0", "frame",
        "initial_time", "intensity", "is_inertially_fixed",
    };
    if (with_actuator) {
      fields.Insert(0, "actuator");
    }
    return fields.ToArray();
  }

  // Null if `actual` has exactly the `expected` fields, else what differs.
  // The mod builds Burn and its parts field by field, so a field Principia
  // added would silently be sent as zero; that is why extra fields count too.
  public static string Difference(string type_name,
                                  IEnumerable<string> expected,
                                  IEnumerable<string> actual) {
    var expected_set = new HashSet<string>(expected);
    var actual_set = new HashSet<string>(actual.Select(ProtoName));
    var added = actual_set.Except(expected_set).OrderBy(n => n).ToList();
    var removed = expected_set.Except(actual_set).OrderBy(n => n).ToList();
    if (added.Count == 0 && removed.Count == 0) {
      return null;
    }
    var parts = new List<string>();
    if (added.Count > 0) {
      parts.Add("new " + string.Join(", ", added));
    }
    if (removed.Count > 0) {
      parts.Add("no " + string.Join(", ", removed));
    }
    return $"{type_name} fields ({string.Join("; ", parts)})";
  }
}

internal static class PrincipiaVersion {
  // The commit of a `git describe` version such as
  // `2026091103-Lévy-0-gc6db14e9…`, or null if the format is not recognized.
  // With it the sources of the installed version can be read with
  // `git show <commit>:<path>`.
  public static string Commit(string version) {
    if (version == null) {
      return null;
    }
    int g = version.LastIndexOf("-g", StringComparison.Ordinal);
    if (g < 0) {
      return null;
    }
    string commit = version.Substring(g + 2);
    bool hex = commit.Length >= 7 && commit.All(
        c => (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f'));
    return hex ? commit : null;
  }
}

}  // namespace Talaria

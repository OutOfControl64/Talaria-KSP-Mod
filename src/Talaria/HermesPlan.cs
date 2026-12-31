using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Talaria {

// A mission plan exported by Hermes for Talaria (`plan.json`). All times are
// game times: TT seconds since
// Principia's game epoch. Parsing validates everything that does not need the
// game; body names are resolved later by PlanWriter.
public sealed class HermesPlan {
  public const string FormatName = "talaria.plan";
  public const int FormatVersion = 1;
  // Times and durations further than this from the game epoch are refused
  // (about 3000 years) [s]: they are not a plan, and the calendar and the
  // durations shown cannot represent them.
  public const double MaxTimeSeconds = 1e11;

  public string HermesVersion;
  public string Mission;
  public string Source;
  public string CreatedUtc;
  public List<PlannedManoeuvre> Manoeuvres = new List<PlannedManoeuvre>();
  public List<PlannedTarget> Targets = new List<PlannedTarget>();
  // Set in a TCM result (result_<id>.json), null in a
  // plain plan.json.
  public string RequestId;
  public TcmSummary Summary;
  // The Hermes result the manoeuvres with `ManoeuvreOrigin.Plan` come from
  // (e.g. "nbody.json"), set when Hermes appended the rest of the plan to a
  // correction of the next manoeuvre only.
  public string PlanBase;

  // A TCM result or a plan with a base.
  public bool IsCorrection => RequestId != null || PlanBase != null;

  // Hermes says that it recomputed only the next manoeuvre, as Talaria before
  // 0.26 could ask for.
  public bool IsNextOnly => Summary?.Scope == TcmSummary.ScopeNext;

  // Some manoeuvres were not recomputed by the correction: they continue the
  // plan from before it (`PlanBase`) and may need recomputing. A plain plan
  // from Hermes' n-body computation is all `Plan` and recomputed by nobody,
  // so only a correction counts.
  public bool RestNeedsRecompute =>
      IsCorrection &&
      Manoeuvres.Any(m => m.Origin == ManoeuvreOrigin.Plan);

  public static HermesPlan Parse(string json) {
    var reader = Reader.Root(json, "plan", FormatName, FormatVersion);
    var plan = new HermesPlan {
        HermesVersion = reader.OptionalString("hermes_version"),
        Mission = reader.OptionalString("mission"),
        Source = reader.OptionalString("source"),
        CreatedUtc = reader.OptionalString("created_utc"),
        RequestId = reader.OptionalString("request_id"),
        PlanBase = reader.OptionalString("plan_base"),
    };
    Reader summary = reader.OptionalObject("summary");
    if (summary != null) {
      plan.Summary = TcmSummary.Read(summary);
    }
    List<Reader> manoeuvres = reader.Objects("maneuvers");
    for (int i = 0; i < manoeuvres.Count; ++i) {
      PlannedManoeuvre m = PlannedManoeuvre.Read(manoeuvres[i]);
      if (m.Name.Length == 0 && m.Kind.Length == 0) {
        // The label is the name or else the kind; without either, messages
        // about the manoeuvre would start with ": ".
        m.Name = "Manoeuvre " + (i + 1).ToString(CultureInfo.InvariantCulture);
      }
      plan.Manoeuvres.Add(m);
    }
    foreach (Reader target in reader.OptionalObjects("targets")) {
      plan.Targets.Add(PlannedTarget.Read(target));
    }
    for (int i = 1; i < plan.Manoeuvres.Count; ++i) {
      if (plan.Manoeuvres[i].Time <= plan.Manoeuvres[i - 1].Time) {
        throw new FormatException(
            $"plan: maneuvers[{i}] is not after maneuvers[{i - 1}]");
      }
    }
    return plan;
  }

  // "1 manoeuvre", "3 manoeuvres".
  public static string ManoeuvreCount(int count) =>
      count == 1 ? "1 manoeuvre" : $"{count} manoeuvres";

  // How close to a periapsis a burn must be for the target to have a
  // manoeuvre at it [s].
  public const double ManoeuvreAtTargetSeconds = 3600;

  // Whether a burn of the plan (from its start to its end) comes within
  // ManoeuvreAtTargetSeconds of the target's periapsis, e.g. a capture or a
  // burn at the periapsis of a flyby.
  public bool HasManoeuvreAt(PlannedTarget target) =>
      Manoeuvres.Any(m => m.EarliestStart - ManoeuvreAtTargetSeconds <=
                              target.PeriapsisTime &&
                          target.PeriapsisTime <=
                              m.End + ManoeuvreAtTargetSeconds);

  // The manoeuvres at `indices` (into `Manoeuvres`; null for all of them), in
  // plan order, to add when the current game time is `now`: past ones (whose
  // start is not after `now`) are skipped. `horizon` is the time of what the
  // plan has next after the last of them: the periapsis of a target or another
  // manoeuvre, chosen or not, whichever comes first; null if it has neither.
  public List<PlannedManoeuvre> Select(IEnumerable<int> indices,
                                       double now,
                                       out double? horizon,
                                       out int skipped_past) {
    List<int> chosen = (indices ?? Enumerable.Range(0, Manoeuvres.Count))
                           .Distinct().OrderBy(i => i).ToList();
    if (chosen.Any(i => i < 0 || i >= Manoeuvres.Count)) {
      throw new ArgumentOutOfRangeException(nameof(indices));
    }
    List<PlannedManoeuvre> upcoming = chosen.Select(i => Manoeuvres[i])
                                            .Where(m => m.EarliestStart > now)
                                            .ToList();
    skipped_past = chosen.Count - upcoming.Count;
    horizon = upcoming.Count == 0 ? null : NextAfter(upcoming.Last().End);
    return upcoming;
  }

  // When the first target's periapsis or manoeuvre after `time` is, or null.
  private double? NextAfter(double time) =>
      Targets.Select(target => (double?)target.PeriapsisTime)
             .Concat(Manoeuvres.Select(m => (double?)m.Time))
             .Where(next => next > time)
             .Min();
}

public enum PlannedFrameType {
  // Principia's body-centred non-rotating frame around `Centre`.
  BodyCentredNonRotating,
  // Principia's body-centred body-direction frame (`Primary` at the centre,
  // x axis towards `Secondary`).
  BodyCentredBodyDirection,
}

// Where a manoeuvre of a Hermes plan comes from (`origin` in plan.json).
public enum ManoeuvreOrigin {
  // Computed by the n-body computation or correction the plan comes from
  // (also when `origin` is missing, as from a Hermes before 0.23).
  Recomputed,
  // Taken over from an earlier plan (`HermesPlan.PlanBase`) after a
  // correction of the next manoeuvre only: not recomputed from the vessel's
  // current state.
  Plan,
}

public sealed class PlannedManoeuvre {
  public string Name;
  public string Kind;
  // Impulse time, or the middle of a finite burn [game s].
  public double Time;
  public PlannedFrameType Frame => CurrentFrame.Type;
  public string Centre => CurrentFrame.Centre;
  public string Primary => CurrentFrame.Primary;
  public string Secondary => CurrentFrame.Secondary;
  // Δv components along tangent, normal, binormal [m/s].
  public Vec3 Tnb => CurrentFrame.Tnb;
  public bool InertiallyFixed;
  // Set for finite burns computed by Hermes, null for impulses.
  public FiniteBurn Finite;
  public ManoeuvreOrigin Origin;
  // The frames Hermes computed the Δv in: its recommended one (`frame`,
  // `tnb_m_s`) first, then `alternative_frames`. `Frame`, `Centre`, `Primary`,
  // `Secondary` and `Tnb` are read from `Frames[FrameIndex]` (UseFrame).
  public List<ManoeuvreFrame> Frames = new List<ManoeuvreFrame>();
  public int FrameIndex { get; private set; }

  public double DeltaV =>
      Math.Sqrt(Tnb.X * Tnb.X + Tnb.Y * Tnb.Y + Tnb.Z * Tnb.Z);

  // The ignition time of the burn written for the manoeuvre: the start of a
  // finite burn; an impulse is centred on `Time`, so its burn starts a little
  // before it (PlanConverter.InitialTime). From then on the manoeuvre is past.
  public double EarliestStart => PlanConverter.InitialTime(this);

  // What the manoeuvre is called in the window and in messages.
  public string Label => Name.Length > 0 ? Name : Kind;

  // The end of the burn: the impulse time, or the end of a finite burn.
  public double End => Finite != null
      ? Finite.StartTime + Finite.DurationSeconds
      : Time;

  public ManoeuvreFrame CurrentFrame => Frames[FrameIndex];

  // Makes `Frames[index]` the frame the manoeuvre is shown and written in.
  public void UseFrame(int index) {
    if (index < 0 || index >= Frames.Count) {
      throw new ArgumentOutOfRangeException(nameof(index));
    }
    FrameIndex = index;
  }

  internal static PlannedManoeuvre Read(Reader reader) {
    var m = new PlannedManoeuvre {
        Name = reader.OptionalString("name") ?? "",
        Kind = reader.OptionalString("kind") ?? "",
        Time = reader.Time("time"),
        InertiallyFixed = reader.OptionalBool("inertially_fixed") ?? false,
    };
    string origin = reader.OptionalString("origin");
    switch (origin) {
      case null:
      case "recomputed":
        m.Origin = ManoeuvreOrigin.Recomputed;
        break;
      case "plan":
        m.Origin = ManoeuvreOrigin.Plan;
        break;
      default:
        throw reader.Error("origin", $"unknown origin '{origin}'");
    }
    m.Frames.Add(ManoeuvreFrame.Read(reader));
    foreach (Reader alternative in
             reader.OptionalObjects("alternative_frames")) {
      m.Frames.Add(ManoeuvreFrame.Read(alternative));
    }
    m.UseFrame(0);

    Reader finite = reader.OptionalObject("finite");
    if (finite != null) {
      m.Finite = new FiniteBurn {
          StartTime = finite.Time("start_time"),
          DurationSeconds = finite.Positive("duration_s"),
          ThrustNewtons = finite.Positive("thrust_n"),
          SpecificImpulseSeconds = finite.Positive("isp_s"),
          Engine = finite.OptionalString("engine"),
      };
      if (m.Finite.StartTime > m.Time) {
        throw finite.Error("start_time", "is after the burn time");
      }
      if (m.Finite.DurationSeconds > HermesPlan.MaxTimeSeconds) {
        throw finite.Error("duration_s", "is too long");
      }
    }
    return m;
  }
}

// A frame of a manoeuvre's Δv components (`frame` and `tnb_m_s` of a
// manoeuvre or of one of its `alternative_frames`).
public sealed class ManoeuvreFrame {
  public PlannedFrameType Type;
  public string Centre;
  public string Primary;
  public string Secondary;
  // Δv components along tangent, normal, binormal [m/s].
  public Vec3 Tnb;

  // "Earth-centred non-rotating", "Jupiter–Sun body direction".
  public string Name => Type == PlannedFrameType.BodyCentredNonRotating
      ? $"{Centre}-centred non-rotating"
      : $"{Primary}–{Secondary} body direction";

  // Reads `frame` and `tnb_m_s` of `reader`.
  internal static ManoeuvreFrame Read(Reader reader) {
    var result = new ManoeuvreFrame();
    List<double> tnb = reader.Numbers("tnb_m_s");
    if (tnb.Count != 3) {
      throw reader.Error("tnb_m_s", "must have 3 components");
    }
    result.Tnb = new Vec3(tnb[0], tnb[1], tnb[2]);

    Reader frame = reader.Object("frame");
    string type = frame.String("type");
    switch (type) {
      case "body_centred_non_rotating":
        result.Type = PlannedFrameType.BodyCentredNonRotating;
        result.Centre = frame.String("centre");
        break;
      case "body_centred_body_direction":
        result.Type = PlannedFrameType.BodyCentredBodyDirection;
        result.Primary = frame.String("primary");
        result.Secondary = frame.String("secondary");
        // Bodies are found by name whatever the case (Bodies.Find).
        if (string.Equals(result.Primary, result.Secondary,
                          StringComparison.OrdinalIgnoreCase)) {
          throw frame.Error("secondary", "must differ from primary");
        }
        break;
      default:
        throw frame.Error("type", $"unknown frame type '{type}'");
    }
    return result;
  }
}

public sealed class FiniteBurn {
  public double StartTime;
  public double DurationSeconds;
  public double ThrustNewtons;
  public double SpecificImpulseSeconds;
  // "main", "rcs" or "stage"; null from a Hermes before 0.31.1.
  public string Engine;
  // Else the burn is on the vessel's engines, also with a missing or unknown
  // `Engine`.
  public bool OnRcs => Engine == "rcs";
}

// What Hermes reports about a correction computed from the vessel's state; all
// fields are informative and optional.
public sealed class TcmSummary {
  public const string ScopeNext = "next";

  // "parking" (escape recomputed) or "cruise" (TCM after escape).
  public string Phase;
  // ScopeNext if only the next manoeuvre was recomputed, else "all" (or null
  // from a Hermes that does not know the scope).
  public string Scope;
  // The first manoeuvre of the correction [game s] and its Δv [m/s].
  public double? TcmTime;
  public double? TcmDeltaV;
  // The target the correction aims at and its miss without / with it [m].
  public string Target;
  public double? MissBeforeMetres;
  public double? MissAfterMetres;
  // The short name of the first manoeuvre (e.g. "Escape burn" or "TCM →
  // flyby 1"), null from a Hermes before 0.23.
  public string FirstName;
  // How many manoeuvres from the plan before the correction follow the
  // recomputed one (not recomputed), null from a Hermes before 0.23.
  public int? PlanRest;
  // Whether the TCM was kept at its time (`tcm.exact`), null from a Hermes
  // before 1.16.
  public bool? Exact;

  internal static TcmSummary Read(Reader reader) =>
      new TcmSummary {
          Phase = reader.OptionalString("phase"),
          Scope = reader.OptionalString("scope"),
          TcmTime = reader.OptionalTime("tcm_time"),
          TcmDeltaV = reader.OptionalNumber("tcm_dv_m_s"),
          Target = reader.OptionalString("target"),
          MissBeforeMetres = reader.OptionalNumber("miss_before_m"),
          MissAfterMetres = reader.OptionalNumber("miss_after_m"),
          FirstName = reader.OptionalString("first_name"),
          PlanRest = reader.OptionalCount("plan_rest"),
          Exact = reader.OptionalBool("exact"),
      };
}

public sealed class PlannedTarget {
  public string Body;
  public double PeriapsisTime;
  public double? PeriapsisRadiusMetres;
  public double? InclinationDegrees;

  internal static PlannedTarget Read(Reader reader) =>
      new PlannedTarget {
          Body = reader.String("body"),
          PeriapsisTime = reader.Time("periapsis_time"),
          PeriapsisRadiusMetres = reader.OptionalNumber("periapsis_radius_m"),
          InclinationDegrees = reader.OptionalNumber("inclination_deg"),
      };
}

// Typed access to a parsed JSON object, with error messages that name the
// offending member (e.g. "plan.maneuvers[2].frame.centre").
internal sealed class Reader {
  public Reader(string path, Dictionary<string, object> members) {
    path_ = path;
    members_ = members;
  }

  // Parses `json` as a link file whose top level is an object and checks its
  // `format` and `version`. `path` names the file in error messages ("plan",
  // "status", "query"). Throws FormatException otherwise.
  public static Reader Root(string json, string path, string format_name,
                            int format_version) {
    if (!(JsonReader.Parse(json) is Dictionary<string, object> root)) {
      throw new FormatException($"{path}: the top level is not an object");
    }
    var reader = new Reader(path, root);
    string format = reader.String("format");
    if (format != format_name) {
      throw new FormatException($"{path}: format is '{format}', " +
                                $"expected '{format_name}'");
    }
    double version = reader.Number("version");
    if (version != format_version) {
      throw new FormatException($"{path}: format version {version} is not " +
                                $"supported (this Talaria reads " +
                                $"{format_version})");
    }
    return reader;
  }

  public FormatException Error(string name, string message) =>
      new FormatException($"{path_}.{name}: {message}");

  public string String(string name) =>
      OptionalString(name) is string s && s.Length > 0
          ? s
          : throw Error(name, "missing or empty");

  public string OptionalString(string name) =>
      Get(name) switch {
          null => null,
          string s => s,
          _ => throw Error(name, "not a string"),
      };

  public double Number(string name) =>
      OptionalNumber(name) ?? throw Error(name, "missing");

  // A game time [s], within HermesPlan.MaxTimeSeconds of the game epoch.
  public double Time(string name) =>
      OptionalTime(name) ?? throw Error(name, "missing");

  public double? OptionalTime(string name) {
    double? value = OptionalNumber(name);
    if (value is double t && Math.Abs(t) > HermesPlan.MaxTimeSeconds) {
      throw Error(name, "is not a game time (too far from the game epoch)");
    }
    return value;
  }

  public double Positive(string name) {
    double value = Number(name);
    if (!(value > 0)) {
      throw Error(name, "must be positive");
    }
    return value;
  }

  public double? OptionalNumber(string name) =>
      Get(name) switch {
          null => null,
          double d when !double.IsNaN(d) && !double.IsInfinity(d) => d,
          _ => throw Error(name, "not a finite number"),
      };

  public int? OptionalCount(string name) {
    double? value = OptionalNumber(name);
    if (value is double d &&
        (d < 0 || d != Math.Floor(d) || d > int.MaxValue)) {
      throw Error(name, "must be a non-negative integer");
    }
    return (int?)value;
  }

  public bool? OptionalBool(string name) =>
      Get(name) switch {
          null => null,
          bool b => b,
          _ => throw Error(name, "not a boolean"),
      };

  public List<double> Numbers(string name) {
    if (!(Get(name) is List<object> list)) {
      throw Error(name, "missing or not an array");
    }
    var result = new List<double>();
    for (int i = 0; i < list.Count; ++i) {
      if (!(list[i] is double d) || double.IsNaN(d) || double.IsInfinity(d)) {
        throw Error($"{name}[{i}]", "not a finite number");
      }
      result.Add(d);
    }
    return result;
  }

  public Reader Object(string name) =>
      OptionalObject(name) ?? throw Error(name, "missing");

  public Reader OptionalObject(string name) =>
      Get(name) switch {
          null => null,
          Dictionary<string, object> d => new Reader($"{path_}.{name}", d),
          _ => throw Error(name, "not an object"),
      };

  public List<Reader> Objects(string name) =>
      Get(name) == null
          ? throw Error(name, "missing")
          : OptionalObjects(name);

  public List<Reader> OptionalObjects(string name) {
    object value = Get(name);
    if (value == null) {
      return new List<Reader>();
    }
    if (!(value is List<object> list)) {
      throw Error(name, "not an array");
    }
    var result = new List<Reader>();
    for (int i = 0; i < list.Count; ++i) {
      if (!(list[i] is Dictionary<string, object> d)) {
        throw Error($"{name}[{i}]", "not an object");
      }
      result.Add(new Reader(
          $"{path_}.{name}[{i.ToString(CultureInfo.InvariantCulture)}]", d));
    }
    return result;
  }

  private object Get(string name) =>
      members_.TryGetValue(name, out object value) ? value : null;

  private readonly string path_;
  private readonly Dictionary<string, object> members_;
}

}  // namespace Talaria

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace Talaria {

// A request of Hermes in the link folder (`query_<id>.json`):
// Hermes asks for the active vessel's state ("Load from
// Talaria"). The mod answers with `request_<id>.json` (the state, same id) or
// `reply_<id>.json` (an error); Hermes deletes the query and the reply.
public sealed class HermesQuery {
  public const string FormatName = "hermes.query";
  public const int FormatVersion = 1;
  public const string KindState = "state";
  // Older queries are leftovers (e.g. Hermes stopped while waiting).
  public static readonly TimeSpan MaxAge = TimeSpan.FromSeconds(60);

  public string Id;
  public string Kind;
  public DateTime CreatedUtc;

  public static string FileName(string id) => $"query_{id}.json";

  // Parses the query; throws FormatException for another format or version.
  // Without a readable `created_utc` the query dates from `file_time_utc`.
  public static HermesQuery Parse(string json, DateTime file_time_utc) {
    var reader = Reader.Root(json, "query", FormatName, FormatVersion);
    string created = reader.OptionalString("created_utc");
    return new HermesQuery {
        Id = reader.String("id"),
        Kind = reader.String("kind"),
        CreatedUtc = created != null &&
                     DateTime.TryParse(
                         created, CultureInfo.InvariantCulture,
                         DateTimeStyles.AdjustToUniversal |
                             DateTimeStyles.AssumeUniversal,
                         out DateTime utc)
            ? utc
            : file_time_utc,
    };
  }

  // Queries in `directory` still to answer, oldest first: skips `*.tmp`, ids
  // in `handled` (updated here), queries already answered (request_<id>.json
  // or reply_<id>.json exists) and queries older than MaxAge. An unreadable
  // file (locked right after the rename) is left for the next call. A file
  // with a bad format is returned with an error, to answer with
  // reply_<id>.json. The id is the one in the file name.
  public static List<(string id, HermesQuery query, string error)> Pending(
      string directory, HashSet<string> handled, DateTime utc_now) {
    var pending =
        new List<(DateTime created, string id, HermesQuery query,
                  string error)>();
    if (!Directory.Exists(directory)) {
      return new List<(string, HermesQuery, string)>();
    }
    foreach (string path in Directory.GetFiles(directory, "query_*.json")) {
      string name = Path.GetFileName(path);
      // GetFiles also matches longer extensions on some file systems.
      if (!name.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) {
        continue;
      }
      string id = name.Substring("query_".Length,
                                 name.Length - "query_".Length -
                                     ".json".Length);
      if (id.Length == 0 || handled.Contains(id)) {
        continue;
      }
      if (File.Exists(Path.Combine(directory, $"request_{id}.json")) ||
          File.Exists(Path.Combine(directory, QueryReply.FileName(id)))) {
        handled.Add(id);
        continue;
      }
      string json;
      DateTime file_time;
      try {
        file_time = File.GetLastWriteTimeUtc(path);
        json = File.ReadAllText(path, Encoding.UTF8);
      } catch (Exception e) when (FileError.Is(e)) {
        continue;
      }
      HermesQuery query = null;
      string error = null;
      try {
        query = Parse(json, file_time);
        if (query.Id != id) {
          error = $"Query id '{query.Id}' does not match its file name.";
          query = null;
        }
      } catch (FormatException e) {
        error = "Bad query: " + e.Message;
      }
      DateTime created = query?.CreatedUtc ?? file_time;
      handled.Add(id);
      if (utc_now - created > MaxAge) {
        continue;
      }
      pending.Add((created, id, query, error));
    }
    return pending.OrderBy(p => p.created)
                  .Select(p => (p.id, p.query, p.error))
                  .ToList();
  }
}

// The mod's answer to a query it cannot answer with the vessel's state
// (`reply_<id>.json`).
public sealed class QueryReply {
  public const string FormatName = "talaria.reply";
  public const int FormatVersion = 1;
  public const string StateError = "error";

  public string Id;
  public string State = StateError;
  public string Message;
  public string CreatedUtc;
  public string TalariaVersion;

  public static string FileName(string id) => $"reply_{id}.json";

  public string ToJson() {
    var json = new StringBuilder();
    json.Append("{\n");
    json.Append("  ").Append(Json.Field("format", FormatName)).Append(",\n");
    json.Append("  ").Append(Json.Field("version", FormatVersion))
        .Append(",\n");
    json.Append("  ").Append(Json.Field("id", Id)).Append(",\n");
    json.Append("  ").Append(Json.Field("state", State)).Append(",\n");
    json.Append("  ").Append(Json.Field("message", Message)).Append(",\n");
    json.Append("  ").Append(Json.Field("created_utc", CreatedUtc))
        .Append(",\n");
    json.Append("  ").Append(Json.Field("talaria_version", TalariaVersion))
        .Append("\n");
    json.Append("}\n");
    return json.ToString();
  }

  // Writes the reply atomically (temporary file, then rename), like
  // StateRequest.Write; returns the final path.
  public string Write(string directory) {
    string path = Path.Combine(directory, FileName(Id));
    AtomicFile.WriteAllText(path, ToJson());
    return path;
  }
}

}  // namespace Talaria

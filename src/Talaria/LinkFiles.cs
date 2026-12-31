using System;
using System.Collections.Generic;
using System.IO;

namespace Talaria {

// The names of the files of one request in the link folder: a prefix, the id
// (StateRequest.NewId) and ".json".
public static class LinkFiles {
  public const string Request = "request_";
  public const string Status = "status_";
  public const string Cancel = "cancel_";
  public const string Result = "result_";
  public const string Extension = ".json";
  public const string PlanFile = "plan.json";

  // The files of a correction in the order they are deleted. The request goes
  // first: Hermes takes a request without a status for a new one and would
  // compute it again. The result goes last, so that nothing is lost while a
  // file before it is locked.
  public static readonly string[] DeletionOrder = {
      Request, Status, Cancel, Result,
  };

  public static string Name(string prefix, string id) =>
      prefix + id + Extension;

  // Whether `id` has exactly the form StateRequest.NewId writes:
  // "yyyyMMddTHHmmssZ-xxxxxx", with lower case hexadecimal digits. An id is a
  // safe part of a file name.
  public static bool IsId(string id) => id != null && IsId(id, 0, id.Length);

  // The id in `name` if it is exactly `prefix`, an id and ".json"; null
  // otherwise.
  public static string IdOf(string prefix, string name) {
    int length = name.Length - prefix.Length - Extension.Length;
    return name.StartsWith(prefix, StringComparison.Ordinal) &&
           name.EndsWith(Extension, StringComparison.Ordinal) &&
           IsId(name, prefix.Length, length)
        ? name.Substring(prefix.Length, length)
        : null;
  }

  private static bool IsId(string text, int start, int length) {
    if (length != IdForm.Length) {
      return false;
    }
    for (int i = 0; i < length; ++i) {
      char c = text[start + i];
      bool digit = c >= '0' && c <= '9';
      bool matches = IdForm[i] switch {
          '0' => digit,
          'x' => digit || c >= 'a' && c <= 'f',
          char other => c == other,
      };
      if (!matches) {
        return false;
      }
    }
    return true;
  }

  private const string IdForm = "00000000T000000Z-xxxxxx";
}

// A file that could not be deleted; the files after it were left.
public struct StoppedDeletion {
  public string Id;
  // The file's name; null if the link folder could not be read.
  public string FileName;
  public string Message;
}

public sealed class DeletionResult {
  // The corrections deleted.
  public int Deleted;
  // The corrections left alone because their request is in progress.
  public int InProgress;
  public readonly List<StoppedDeletion> Stopped = new List<StoppedDeletion>();
}

// Deletes the files of corrections from the link folder. Hermes keeps its own
// copies in the mission's folder.
public static class CorrectionDeletion {
  // Deletes the files of the corrections `ids`, except all files of
  // `in_progress` (may be null) and, of the newest request in the folder, the
  // request and its status: Hermes reads the vessel's last state from there,
  // whatever the vessel and kind. Stops with a correction at the first file it
  // cannot delete and goes on with the next one; throws nothing. Can be called
  // again with the same ids.
  public static DeletionResult Run(string directory, IEnumerable<string> ids,
                                   string in_progress) {
    var result = new DeletionResult();
    // Only names seen in the folder are deleted: File.Delete ignores the
    // case, so it would also delete a file with a similar name.
    var names = new HashSet<string>(StringComparer.Ordinal);
    string newest_request = null;
    try {
      foreach (string path in Directory.EnumerateFiles(directory)) {
        string name = Path.GetFileName(path);
        names.Add(name);
        string id = LinkFiles.IdOf(LinkFiles.Request, name);
        // Ids sort by time; Hermes finds its newest request the same way.
        if (id != null && string.CompareOrdinal(id, newest_request) > 0) {
          newest_request = id;
        }
      }
    } catch (Exception e) {
      result.Stopped.Add(new StoppedDeletion {Message = e.Message});
      return result;
    }
    foreach (string id in ids) {
      if (!LinkFiles.IsId(id)) {
        continue;
      }
      if (id == in_progress) {
        ++result.InProgress;
        continue;
      }
      DeleteFiles(directory, id, id == newest_request, names, result);
    }
    return result;
  }

  private static void DeleteFiles(string directory, string id,
                                  bool keep_request, HashSet<string> names,
                                  DeletionResult result) {
    bool deleted = false;
    foreach (string prefix in LinkFiles.DeletionOrder) {
      string name = LinkFiles.Name(prefix, id);
      if (!names.Contains(name) ||
          keep_request &&
              (prefix == LinkFiles.Request || prefix == LinkFiles.Status)) {
        continue;
      }
      try {
        File.Delete(Path.Combine(directory, name));
        names.Remove(name);
        deleted = true;
      } catch (Exception e) {
        result.Stopped.Add(new StoppedDeletion {
            Id = id, FileName = name, Message = e.Message});
        return;
      }
    }
    if (deleted) {
      ++result.Deleted;
    }
  }
}

}  // namespace Talaria

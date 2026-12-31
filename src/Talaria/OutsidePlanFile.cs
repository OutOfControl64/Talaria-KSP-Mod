using System;
using System.IO;
using System.Text;

namespace Talaria {

// A plan file outside the link folder, read again whenever its write time
// changes. Lives as long as the game. Main thread only.
public sealed class OutsidePlanFile {
  public OutsidePlanFile(string path) {
    path_ = path;
  }

  // The plan of the file as last read; null if there is none. It stays while
  // the file cannot be read.
  public LinkPlan Plan { get; private set; }

  // Looks at the file, at most once a second. `now` [s] is a clock of real
  // time. Returns why it cannot be read, once for each write time; null
  // otherwise. Throws nothing.
  public string Look(double now) {
    if (now < due_) {
      return null;
    }
    due_ = now + 1;
    DateTime written = default;
    try {
      if (!File.Exists(path_)) {
        Plan = null;
        read_ = null;
        return null;
      }
      written = File.GetLastWriteTimeUtc(path_);
      if (written == read_) {
        return null;
      }
      string json = File.ReadAllText(path_, Encoding.UTF8);
      // Only now: a file locked for a moment is tried again.
      read_ = written;
      Plan = LinkPlan.PlanFile(HermesPlan.Parse(json), written);
      return null;
    } catch (Exception e) {
      if (written == reported_) {
        return null;
      }
      reported_ = written;
      return e.Message;
    }
  }

  private readonly string path_;
  private double due_ = double.NegativeInfinity;
  // The write times of the file read last, and of the one whose problem was
  // returned last.
  private DateTime? read_;
  private DateTime? reported_;
}

}  // namespace Talaria

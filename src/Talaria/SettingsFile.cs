using System;
using System.IO;
using System.Text;

namespace Talaria {

// TalariaSettings and their file. A file that is there but cannot be read
// (locked, no access) says something else than the defaults used meanwhile: no
// correction is deleted by a limit then, and the file is tried again before it
// is written. The methods return why the file could not be read or written, or
// null; they throw nothing.
internal sealed class SettingsFile {
  public SettingsFile(string path) {
    path_ = path;
  }

  // Another object once an unread file has been read.
  public TalariaSettings Settings { get; private set; } = new TalariaSettings();

  // How many corrections of a vessel to keep now; 0: all. After a failed Load
  // all of them, for as long as this object lives (a flight scene).
  public int KeepCorrections => load_failed_ ? 0 : Settings.KeepCorrections;

  public string Load() {
    string problem = Read();
    if (problem != null) {
      load_failed_ = true;
      // Should the file be written unread, it is not to set a limit.
      Settings.KeepCorrections = 0;
    }
    return problem;
  }

  // Makes the change and saves it. `only_place`: of the window's place or size,
  // which is not worth the settings in a file that could not be read.
  public string Change(Action<TalariaSettings> change,
                       bool only_place = false) {
    if (unread_) {
      Read();
    }
    change(Settings);
    if (unread_ && only_place) {
      return null;
    }
    try {
      AtomicFile.WriteAllText(path_, Settings.Format());
      unread_ = false;
      return null;
    } catch (Exception e) {
      return $"Cannot write {path_}: {e.Message}";
    }
  }

  private string Read() {
    string path = path_;
    try {
      if (!File.Exists(path)) {
        // All there is if the game ended while the file was being replaced.
        path += AtomicFile.TemporarySuffix;
      }
      if (File.Exists(path)) {
        Settings =
            TalariaSettings.Parse(File.ReadAllText(path, Encoding.UTF8));
      }
      unread_ = false;
      return null;
    } catch (Exception e) {
      unread_ = true;
      return $"Cannot read {path}: {e.Message}";
    }
  }

  private readonly string path_;
  private bool load_failed_;
  // The file (or its temporary one) is there, and what it says is not known.
  private bool unread_;
}

}  // namespace Talaria

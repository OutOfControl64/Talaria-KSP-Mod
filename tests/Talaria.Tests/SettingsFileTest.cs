using System;
using System.IO;
using Xunit;

namespace Talaria.Tests {

public sealed class SettingsFileTest : IDisposable {
  private const string Name = "settings.cfg";
  private const string Temporary = Name + AtomicFile.TemporarySuffix;

  private readonly LinkFolder folder_ = new LinkFolder();

  public void Dispose() => folder_.Dispose();

  private SettingsFile Open() => new SettingsFile(folder_.File(Name));

  private string Text => File.ReadAllText(folder_.File(Name));

  [Fact]
  public void WithoutAFile() {
    SettingsFile file = Open();
    Assert.Null(file.Load());
    Assert.Equal(TalariaSettings.DefaultKeepCorrections, file.KeepCorrections);
    Assert.Null(file.Change(s => s.WindowX = 7, only_place: true));
    file = Open();
    Assert.Null(file.Load());
    Assert.Equal(7f, file.Settings.WindowX);
    // Nothing is left of the way it is written.
    Assert.Equal(new[] {Name}, folder_.Names());
  }

  [Fact]
  public void AnUnreadFileSetsNoLimitAndIsNotLost() {
    folder_.Write(Name, "ui_scale = 1.5\nkeep_corrections = 10\n");
    string before = Text;
    SettingsFile file = Open();
    using (folder_.LockForAll(Name)) {
      Assert.Contains(Name, file.Load());
      Assert.Equal(0, file.KeepCorrections);
      Assert.Null(file.Change(s => s.WindowX = 7, only_place: true));
      Assert.Equal(7f, file.Settings.WindowX);
    }
    Assert.Equal(before, Text);
    // Readable again: the change goes into what the file says.
    Assert.Null(file.Change(s => s.WindowY = 8, only_place: true));
    Assert.Equal(1.5, file.Settings.UiScale);
    Assert.Equal(8f, file.Settings.WindowY);
    Assert.Contains("ui_scale = 1.5\n", Text);
    Assert.Contains("keep_corrections = 10\n", Text);
    // Still no limit in this scene, but in the next one.
    Assert.Equal(0, file.KeepCorrections);
    file = Open();
    file.Load();
    Assert.Equal(10, file.KeepCorrections);
  }

  [Fact]
  public void AFileThatCannotBeWrittenIsReported() {
    folder_.Write(Name, "ui_scale = 1.5\n");
    SettingsFile file = Open();
    Assert.Null(file.Load());
    using (folder_.LockForAll(Name)) {
      Assert.Contains(Name, file.Change(s => s.UiScale = 1.2));
    }
    Assert.Equal(1.2, file.Settings.UiScale);
    Assert.Contains("ui_scale = 1.5\n", Text);
  }

  // The game ended after the file was deleted, before the new one was renamed.
  [Fact]
  public void OnlyTheTemporaryFileIsLeft() {
    folder_.Write(Temporary, "ui_scale = 1.5\nkeep_corrections = 0\n");
    SettingsFile file = Open();
    Assert.Null(file.Load());
    Assert.Equal(1.5, file.Settings.UiScale);
    Assert.Equal(0, file.KeepCorrections);
    Assert.Null(file.Change(s => s.WindowX = 7, only_place: true));
    Assert.Equal(new[] {Name}, folder_.Names());
    Assert.Contains("ui_scale = 1.5\n", Text);
    Assert.Contains("keep_corrections = 0\n", Text);
    file = Open();
    Assert.Null(file.Load());
    Assert.Equal(7f, file.Settings.WindowX);
  }

  [Fact]
  public void ATemporaryFileBesideTheFileIsIgnored() {
    folder_.Write(Name, "ui_scale = 1.5\n");
    folder_.Write(Temporary, "ui_scale = 1.2\n");
    SettingsFile file = Open();
    Assert.Null(file.Load());
    Assert.Equal(1.5, file.Settings.UiScale);
  }

  [Fact]
  public void AnUnreadTemporaryFileSetsNoLimitAndIsNotLost() {
    folder_.Write(Temporary, "ui_scale = 1.5\nkeep_corrections = 10\n");
    SettingsFile file = Open();
    using (folder_.LockForAll(Temporary)) {
      Assert.Contains(Temporary, file.Load());
      Assert.Equal(0, file.KeepCorrections);
      Assert.Null(file.Change(s => s.WindowX = 7, only_place: true));
      Assert.Contains(Name, file.Change(s => s.UiScale = 1.2));
    }
    Assert.Equal(new[] {Temporary}, folder_.Names());
    // Readable again: the change goes into what the file says.
    Assert.Null(file.Change(s => s.WindowY = 8, only_place: true));
    Assert.Equal(new[] {Name}, folder_.Names());
    Assert.Contains("ui_scale = 1.5\n", Text);
    Assert.Contains("keep_corrections = 10\n", Text);
  }
}

}  // namespace Talaria.Tests

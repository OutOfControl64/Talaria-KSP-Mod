using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Time = UnityEngine.Time;

namespace Talaria {

// The mod's state and actions in the flight scene, free of UI code: shows the
// plans Hermes left in the link folder (GameData/Talaria/PluginData/link,
// PlanSession), imports one into a new flight plan, asks Hermes to recompute
// the plan from the vessel's state (request_<id>.json, answer polled in
// Update; the answer comes in as a new plan of the link folder), computes a
// manoeuvre's values as typed into Principia's burn editor, answers Hermes'
// queries for the vessel's state (query_<id>.json, polled in Update even with
// the window closed, QueryResponder), plus the diagnostic dumps (vessel state,
// flight plan). The reads of Principia are in PrincipiaActions, the
// writes in PlanWriter. All Principia calls happen from Update, i.e. the Unity
// main thread: what is clicked in the window's OnGUI waits in a CommandQueue for
// the next Update. What the window shows is in Model, refreshed at the end of
// Update. The addon (TalariaAddon) creates the controller, so that it too is
// created anew in every flight scene: what must outlive a change of scene is
// kept in `Session` and in the PlanSession.
internal sealed class TalariaController {
  // The folder Hermes and the mod exchange files in. Hermes writes here when
  // the KSP folder is set in its settings (0.27.0 and later); unlike
  // ~/Documents, it depends neither on the user profile nor on a redirected
  // "My Documents", and Hermes started from WSL reaches it through /mnt/c.
  public static readonly string LinkDirectory = Path.Combine(
      KSPUtil.ApplicationRootPath, "GameData", "Talaria", "PluginData", "link");
  public static readonly string PlanPath =
      Path.Combine(LinkDirectory, "plan.json");
  // Where Hermes before 0.27.0 (or without the KSP folder set) writes
  // plan.json. Only read when the link folder has no plan at all; the mod
  // never writes there.
  private static readonly string LegacyPlanPath = Path.Combine(
      Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
      "Documents", "Hermes", "link", "plan.json");

  public static readonly string SettingsPath = Path.Combine(
      KSPUtil.ApplicationRootPath, "GameData", "Talaria", "PluginData",
      "settings.cfg");

  internal static string TalariaVersion =>
      typeof(TalariaController).Assembly.GetName().Version.ToString(3);

  // From the addon's Start, first: the window and RestoreSession need the
  // settings.
  public void LoadSettings() {
    if (settings_file_.Load() is string problem) {
      Log.Warning(problem);
    }
    max_steps_index_ = Settings.MaxStepsIndex;
    tolerance_index_ = Settings.ToleranceIndex;
  }

  // From the addon's Start, after LoadSettings and RestoreSession.
  public void Start() {
    try {
      Directory.CreateDirectory(LinkDirectory);
    } catch (Exception e) when (FileError.Is(e)) {
      Log.Warning($"Cannot create {LinkDirectory}: {e.Message}");
    }
    queries_ = new QueryResponder(LinkDirectory, TalariaVersion, Log.Info,
                                  Log.Warning, Log.Error);
    calendar_ = ReadGameCalendar();
    bridge_ = PrincipiaBridge.TryCreate(out string error);
    if (bridge_ == null) {
      warning_ = "Principia unavailable: " + error;
      UpdateBanners();
      Log.Error(warning_);
    } else {
      actions_ = new PrincipiaActions(bridge_);
      read_plan_start_ = actions_.FlightPlanInitialTime;
      bridge_.SetSafeModeOffFor(Settings.PrincipiaSafeModeOff);
      UpdateSelfTestState();
      foreach (string line in bridge_.SelfTest.Lines()) {
        Log.Info("Self-test: " + line);
      }
      if (bridge_.SafeMode) {
        Log.Info($"Safe mode: Principia {bridge_.Version} is not tested " +
                 "with Talaria; Principia is only read on a click and " +
                 "never written to until safe mode is disabled in the " +
                 "Talaria window.");
      } else if (bridge_.SafeModeTurnedOff) {
        Log.Warning($"Safe mode turned off by the user for untested " +
                    $"Principia {bridge_.Version}: automatic reads and " +
                    "writes are on.");
      }
    }
  }

  // The self-test's text and the banners at the top of the window, after
  // the start or a change of the safe mode. The version is in the self-test
  // (Diagnostics); only a problem is shown at the top of the window.
  private void UpdateSelfTestState() {
    self_test_text_ = string.Join("\n", bridge_.SelfTest.Lines());
    warning_ = bridge_.CanWrite ? null
                                : Banner.ReadOnlyPrefix +
                                      bridge_.ReadOnlyReason;
    UpdateBanners();
  }

  // Built when something in them changes, not at every Update.
  private void UpdateBanners() {
    model_.Banners = Banner.All(warning_, principia_bound: bridge_ != null,
                                SafeMode ? bridge_.Version : null,
                                queries_.StoppedBecause);
  }

  // What outlives a change of scene (quickload, revert, a visit to the
  // tracking station), for the save it belongs to: the request Hermes is
  // working on (its answer would otherwise never be read), the delay typed and
  // "Exactly at this time".
  // The addon and the window keep their own (whether the window and its
  // sections are open).
  private sealed class Session {
    public string SaveFolder;
    public TcmSession Tcm;
    public string Days, Hours, Minutes;
    public bool Exact;
  }

  private static Session session_;

  // Hermes' plans: the list, the one shown and the check boxes of each. For
  // the whole game and any save, since it goes by the vessel's id.
  private static readonly PlanSession plans_ = new PlanSession(LinkDirectory);
  private static readonly OutsidePlanFile legacy_plan_ =
      new OutsidePlanFile(LegacyPlanPath);

  // From the addon's OnDestroy.
  public void SaveSession() {
    session_ = new Session {
        SaveFolder = HighLogic.SaveFolder,
        Tcm = tcm_,
        Days = tcm_days_text_,
        Hours = tcm_hours_text_,
        Minutes = tcm_minutes_text_,
        Exact = tcm_exact_,
    };
  }

  public void RestoreSession() {
    Session session = session_;
    if (session == null || session.SaveFolder != HighLogic.SaveFolder) {
      return;
    }
    tcm_ = session.Tcm;
    tcm_days_text_ = session.Days;
    tcm_hours_text_ = session.Hours;
    tcm_minutes_text_ = session.Minutes;
    tcm_exact_ = session.Exact;
  }

  // The settings, changed and saved only through the methods below. The
  // window needs them at once (a drag, the next event): they do not go
  // through the queue.
  public TalariaSettings Settings => settings_file_.Settings;

  private void ChangeSettings(Action<TalariaSettings> change,
                              bool only_place = false) {
    if (settings_file_.Change(change, only_place) is string problem) {
      Log.Warning(problem);
    }
  }

  // The window's top left corner, when it closes or was moved: kept for the
  // next flight scene and the next game.
  public void SaveWindowPosition(float x, float y) {
    if (x == Settings.WindowX && y == Settings.WindowY) {
      return;
    }
    ChangeSettings(s => {
      s.WindowX = x;
      s.WindowY = y;
    }, only_place: true);
  }

  // The window's size while its handle is dragged, in its own units; (0, 0)
  // is automatic. Saved at the end of the drag (SaveWindowSize).
  public void ResizeUiWindow(float width, float height) {
    Settings.UiWidth = width;
    Settings.UiHeight = height;
  }

  public void SaveWindowSize() {
    float width = Settings.UiWidth;
    float height = Settings.UiHeight;
    ChangeSettings(s => {
      s.UiWidth = width;
      s.UiHeight = height;
    }, only_place: true);
  }

  public void ResetUiWindowSize() {
    ResizeUiWindow(0, 0);
    SaveWindowSize();
  }

  public void SetUiScale(double scale) {
    ChangeSettings(s => s.UiScale = TalariaSettings.ClampUiScale(scale));
  }

  // How many corrections of a vessel are kept (one of
  // TalariaSettings.KeepCorrectionsChoices). Older ones are deleted when the
  // next correction comes in, not now.
  public void SetKeepCorrections(int count) {
    ChangeSettings(s => s.KeepCorrections =
                            TalariaSettings.ValidKeepCorrections(count));
  }

  public void SetWindowOpacity(double opacity) {
    ChangeSettings(s => s.WindowOpacity =
                            TalariaSettings.ClampWindowOpacity(opacity));
  }

  // The defaults for new flight plans, which also become the choices for
  // the next ones of this scene.
  public void SetDefaultMaxStepsIndex(int index) {
    max_steps_index_ = index;
    ChangeSettings(s => s.MaxStepsIndex = index);
  }

  public void SetDefaultToleranceIndex(int index) {
    tolerance_index_ = index;
    ChangeSettings(s => s.ToleranceIndex = index);
  }

  // "Show flybys without a manoeuvre": rebuilds the manoeuvre list.
  public void SetShowFlybys(bool flybys) {
    ChangeSettings(s => s.ShowFlybys = flybys);
    if (plan_ != null) {
      model_.Rows = ManoeuvreList.Rows(plan_, flybys, BodyRadius);
      double game_now = GameNow;
      RefreshRowTimes(game_now);
      RefreshSelection(game_now, DetailsShown);
    }
  }

  // The details panel's switch.
  public void ShowTimeDisplay(TimeDisplay display) {
    if (display != Settings.TimeDisplay) {
      ChangeSettings(s => s.TimeDisplay = display);
      RefreshDetails(DetailsShown);
    }
  }

  // What the window shows; null until an Update with the window shown has
  // filled it, for the plan shown now. It changes only in Update and at the
  // clicks that call the controller.
  public PresentationModel Model => model_ready_ ? model_ : null;

  // The installed Principia version is not tested with Talaria: Principia is
  // only read on a click and never written to until safe mode is disabled.
  private bool SafeMode => bridge_ != null && bridge_.SafeMode;
  // The installed Principia version is not tested with Talaria and the user
  // turned safe mode off for it (the Settings window can turn it back on).
  public bool SafeModeTurnedOff =>
      bridge_ != null && bridge_.SafeModeTurnedOff;
  // Null without Principia.
  public string PrincipiaVersion => bridge_?.Version;
  // The installed version is not in the tested ones, whatever the safe mode.
  public bool PrincipiaUntested => SafeMode || SafeModeTurnedOff;
  // The self-test's lines, for Diagnostics.
  public string SelfTestText => self_test_text_;
  // Why Principia is not bound, or null.
  private string NoPrincipia =>
      bridge_ == null ? warning_ ?? "Principia unavailable." : null;
  private ActionState RecomputeState =>
      ActionStates.ForRecompute(NoPrincipia, tcm_);
  private ActionState CancelState => ActionStates.ForCancel(tcm_);

  // Indices in PlannerChoices for the next new flight plans.
  public int MaxStepsIndex {
    get => max_steps_index_;
    set => max_steps_index_ = value;
  }

  public int ToleranceIndex {
    get => tolerance_index_;
    set => tolerance_index_ = value;
  }

  // The delay of the correction request as typed.
  public string TcmDaysText {
    get => tcm_days_text_;
    set => tcm_days_text_ = value;
  }

  public string TcmHoursText {
    get => tcm_hours_text_;
    set => tcm_hours_text_ = value;
  }

  public string TcmMinutesText {
    get => tcm_minutes_text_;
    set => tcm_minutes_text_ = value;
  }

  // The check box "Exactly at this time" of the correction request.
  public bool TcmExact {
    get => tcm_exact_;
    set => tcm_exact_ = value;
  }

  // The game time, only for display ("in …", past manoeuvres), so that an
  // open window does not call Principia at every Update. Principia's game
  // time is KSP's UT (`ToGameTime` in interface_body.hpp) and the adapter
  // advances it to `Planetarium.GetUniversalTime()` at every FixedUpdate, so
  // the two differ by at most a physics step. Times that go into data
  // (PlanWriter, PrincipiaActions) still come from CurrentTime.
  private double GameNow => Planetarium.GetUniversalTime();

  // What the plans are looked at with. The text of the vessel's id is made
  // only when the vessel changes.
  private PlanContext PlanContext() {
    Guid? vessel_id = ActiveVesselId();
    if (vessel_id != vessel_id_) {
      vessel_id_ = vessel_id;
      vessel_guid_ = vessel_id?.ToString();
    }
    return new PlanContext {
        VesselGuid = vessel_guid_,
        InProgress = tcm_ != null && tcm_.Active ? tcm_.Id : null,
        KeepCorrections = settings_file_.KeepCorrections,
        Now = GameNow,
        Calendar = calendar_,
    };
  }

  // Looks for new plans in the link folder about once a second, also with the
  // window closed, and at once for another vessel. Without a vessel (the scene
  // is still loading, or it was destroyed) what is shown stays.
  private void RefreshPlans() {
    Guid? vessel_id = ActiveVesselId();
    if (vessel_id == null ||
        vessel_id == plans_vessel_id_ &&
            Time.realtimeSinceStartup < plans_due_) {
      return;
    }
    plans_vessel_id_ = vessel_id;
    plans_due_ = Time.realtimeSinceStartup + 1;
    try {
      plans_.Refresh(PlanContext());
      ShowPlans();
    } catch (Exception e) {
      if (!plans_error_logged_) {
        plans_error_logged_ = true;
        Log.Error("Looking for new plans failed: " + e);
      }
    }
  }

  // After every call of `plans_` that may change something: its messages, and
  // the plan shown.
  private void ShowPlans() {
    ShowPlanMessages();
    LinkPlan shown = plans_.Shown;
    if (shown == null) {
      ShowNoPlan();
    } else if (shown != shown_) {
      SetPlan(shown);
      Log.Info("Plan shown: " + LinkPlanTexts.LogLine(shown, calendar_));
    }
  }

  private void ShowPlanMessages() {
    while (plans_.Messages.Count > 0) {
      PlanMessage message = plans_.Messages.Dequeue();
      AddMessage(MessageKind.Plans, message.Text, message.Severity);
      if (message.Severity == MessageSeverity.Error) {
        Log.Warning(message.Text);
      } else {
        Log.Info(message.Text);
      }
    }
  }

  // While the window is shown and the link folder has no plan: the plan of an
  // old Hermes, also each new one.
  private void ShowLegacyPlanIfNone() {
    if (plans_vessel_id_ == null || !plans_.TakesOutsidePlan) {
      return;
    }
    if (legacy_plan_.Look(Time.realtimeSinceStartup) is string problem) {
      Log.Warning(LinkPlanTexts.CannotRead(problem));
    }
    LinkPlan plan = legacy_plan_.Plan;
    if (plan == null || plan.Key == plans_.Shown?.Key) {
      return;
    }
    try {
      ShowLegacyPlan(plan);
    } catch (Exception e) {
      Log.Warning(LinkPlanTexts.CannotRead(e.Message));
    }
  }

  private void ShowLegacyPlan(LinkPlan plan) {
    Log.Warning($"{PlanPath} does not exist, reading {LegacyPlanPath} " +
                "instead: Hermes is older than 0.27.0 or has no KSP " +
                "folder set, and will not see the mod's requests.");
    plans_.ShowOutside(PlanContext(), plan);
    ShowPlans();
  }

  // The window's buttons. The actions that call Principia, read or write a
  // file or replace the plan wait for the next Update (Enqueue), with what the
  // window showed at the click. A command before it (two clicks in one long
  // frame) may have changed what allowed the click: where it matters, the
  // condition of the button is checked again.
  public void AddSelected() {
    // Each click makes a flight plan of its own: not two for a double click.
    if (!add_guard_.TryStart(Time.unscaledTime)) {
      Log.Info("A second click on the button that adds a flight plan was " +
               "ignored: it came right after the first.");
      return;
    }
    HermesPlan plan = plan_;
    // Past ones are unchecked while the window is shown, and skipped by
    // PlanWriter anyway.
    List<int> indices = ticks_?.Indices() ?? new List<int>();
    long max_steps = PlannerChoices.MaxSteps[max_steps_index_];
    double tolerance = PlannerChoices.Tolerances[tolerance_index_];
    Guid? vessel_id = ActiveVesselId();
    commands_.Add(() => {
      try {
        if (plan != plan_ || vessel_id != ActiveVesselId()) {
          ReportStaleClick("Not added: the plan or the vessel changed after " +
                           "the click.");
          return;
        }
        Run(() => ImportPlan(plan, indices, max_steps, tolerance));
      } finally {
        add_guard_.Finish();
      }
    }, writes: true);
  }

  // The plan with this key (LinkPlanItem.Key) was chosen in the list.
  public void ChoosePlan(string key) {
    string vessel = plans_.Plans.VesselGuid;
    commands_.Add(() => {
      if (!plans_.Choose(PlanContext(), vessel, key)) {
        Log.Info("The plan clicked is not shown: it is gone, or the vessel " +
                 "changed.");
      }
      ShowPlans();
    });
  }

  // The X of the correction with this key. The deletions carry the vessel
  // whose list was clicked: for another one, nothing is deleted.
  public void DeleteCorrection(string key) {
    string vessel = plans_.Plans.VesselGuid;
    commands_.Add(() => {
      if (!plans_.Delete(PlanContext(), vessel, key)) {
        ReportStaleClick("Not deleted: the vessel changed after the click.");
      }
      ShowPlans();
    });
  }

  // "Delete old (N)". `clicked`: PlanSection.Corrections of the section shown
  // when the button went down.
  public void DeleteOldCorrections(ListedCorrections clicked) {
    commands_.Add(() => {
      if (!plans_.DeleteOld(PlanContext(), clicked)) {
        ReportStaleClick("Not deleted: the vessel or the newest correction " +
                         "changed after the click.");
      }
      ShowPlans();
    });
  }

  public void RecomputePlan() {
    string days = tcm_days_text_;
    string hours = tcm_hours_text_;
    string minutes = tcm_minutes_text_;
    bool exact = tcm_exact_;
    commands_.Add(() => {
      if (RecomputeState.Enabled) {
        Run(() => Recompute(days, hours, minutes, exact));
        request_due_ = 0;
      }
    });
  }

  public void CancelCorrectionRequest() {
    commands_.Add(() => {
      if (CancelState.Enabled) {
        Run(() => {
          tcm_.Cancel(LinkDirectory, DateTime.UtcNow);
          return ActionResult.Done("Asked Hermes to cancel.");
        });
        request_due_ = 0;
      }
    });
  }

  public void SendVesselState() => Enqueue(SendState);

  public void DumpVesselState() => Enqueue(actions_.DumpState);

  public void ReadFlightPlan() => Enqueue(actions_.ReadFlightPlan);

  // The "Read" button of the details panel.
  public void ReadPlanStartNow() => Enqueue(ReadPlanStart);

  // "Disable safe mode for this version" (main window) and "Turn safe mode
  // on" (Settings window).
  public void DisableSafeModeForThisVersion() => Enqueue(DisableSafeMode);

  public void TurnSafeModeOn() => Enqueue(EnableSafeMode);

  private void Enqueue(Func<ActionResult> action) =>
      commands_.Add(() => Run(action));

  // What was clicked is not carried out, since it was for something else than
  // what is there now.
  private void ReportStaleClick(string text) {
    AddMessage(MessageKind.ActionResult, text, MessageSeverity.Warning);
    Log.Info(text);
  }

  // A message of the window's own (e.g. "Copied …") for the log section,
  // not logged.
  public void Report(string message) => AddMessage(MessageKind.Note, message);

  private void AddMessage(MessageKind kind, string text,
                          MessageSeverity severity = MessageSeverity.Info) =>
      model_.History.Add(DateTime.Now, severity, kind, text);

  // The check box of the manoeuvre at `index` was clicked.
  public void SetChosen(int index, bool chosen) {
    if (IsManoeuvre(index)) {
      double game_now = GameNow;
      ticks_.Set(index, chosen, game_now);
      RefreshSelection(game_now, DetailsShown);
    }
  }

  // The row of the manoeuvre at `index` was clicked: the details are about it
  // from now on. It may be past.
  public void ShowInDetails(int index) {
    if (IsManoeuvre(index)) {
      details_index_ = index;
      details_clicked_ = true;
      plan_start_.MarkStale();
      RefreshSelection(GameNow, DetailsShown);
    }
  }

  // "Select upcoming": checks the manoeuvres still ahead.
  public void SelectUpcoming() {
    if (ticks_ != null) {
      double game_now = GameNow;
      ticks_.CheckUpcoming(game_now);
      RefreshSelection(game_now, DetailsShown);
    }
  }

  public void ClearChosen() {
    if (ticks_ != null) {
      ticks_.Clear();
      RefreshSelection(GameNow, DetailsShown);
    }
  }

  // Until one is clicked, the details are about the next manoeuvre (the
  // last one shown once all are past), looked up once a second.
  private void FollowNextManoeuvre(double game_now) {
    if (!details_clicked_ && Time.realtimeSinceStartup >= details_due_) {
      details_due_ = Time.realtimeSinceStartup + 1;
      // Not FindIndex, which would allocate a closure at every Update.
      for (int i = 0; i < plan_.Manoeuvres.Count; ++i) {
        if (plan_.Manoeuvres[i].EarliestStart > game_now) {
          details_index_ = i;
          break;
        }
      }
    }
  }

  // The plan shown has a manoeuvre at `index`.
  private bool IsManoeuvre(int index) =>
      plan_ != null && index >= 0 && index < plan_.Manoeuvres.Count;

  // There is a manoeuvre for the details panel.
  private bool HasDetails => IsManoeuvre(details_index_);

  // The details panel is open, as of the last Update.
  private bool DetailsShown => model_.Details != null;

  // What the details panel shows (null if not `shown` or without
  // HasDetails): the manoeuvre's frame (switchable to another one Hermes
  // computed), its Δv and ignition time as typed into Principia's burn
  // editor, the ignition time also as mission elapsed time or as a date
  // (calendar button). Filled anew into the same object, but only when what
  // it is made of changed: an idle frame makes no texts.
  private void RefreshDetails(bool shown) {
    if (!shown || !HasDetails) {
      model_.Details = null;
      return;
    }
    PlannedManoeuvre m = plan_.Manoeuvres[details_index_];
    ManoeuvreDetails details = details_;
    // Read once a second (FlightPlanStart), not at every Update.
    bool time_read = plan_start_.IsCurrent(ActiveVesselId());
    double? initial_time = time_read ? plan_start_.Value : null;
    double? mission_time = Settings.TimeDisplay == TimeDisplay.Mission
        ? MissionTimeOf(m)
        : null;
    var inputs = (m, m.FrameIndex, Settings.TimeDisplay, SafeMode, time_read,
                  initial_time, plan_start_.Error, plan_start_.ReadAt,
                  mission_time);
    if (inputs == details_inputs_) {
      model_.Details = details;
      return;
    }
    if (m != details_inputs_.Manoeuvre) {
      details.FrameNames = FrameNames(m);
    }
    details.FrameIndex = m.FrameIndex;
    details.Label = m.Label;
    details.ShortEngine = m.Finite != null
        ? FormattableString.Invariant(
              $"{m.Finite.ThrustNewtons / 1000:0.###} kN, Isp {m.Finite.SpecificImpulseSeconds:0.#} s")
        : "Instant Impulse";
    var fields = BurnEditorFields.From(m, initial_time ?? 0);
    details.Tangent = fields.Tangent;
    details.Normal = fields.Normal;
    details.Binormal = fields.Binormal;
    DetailsTime(details, m, fields, time_read, initial_time, mission_time);
    details_inputs_ = inputs;
    model_.Details = details;
  }

  // Not a lambda in RefreshDetails: that would allocate at every call.
  private static string[] FrameNames(PlannedManoeuvre m) =>
      m.Frames.ConvertAll(
          frame => frame.Name +
                   (m.InertiallyFixed ? ", inertially fixed" : "")).ToArray();

  // The ignition in whole seconds since the active vessel's launch, or null
  // without a vessel.
  private static double? MissionTimeOf(PlannedManoeuvre m) {
    Vessel vessel = FlightGlobals.ActiveVessel;
    if (vessel == null) {
      return null;
    }
    // As KSP's MET clock.
    double launch = Planetarium.GetUniversalTime() -
                    PrincipiaActions.MissionTime(vessel);
    return Math.Round(PlanConverter.InitialTime(m) - launch);
  }

  // The details panel's list of frames. `names`: the list it was picked from
  // (ManoeuvreDetails.FrameNames); one of another manoeuvre than the details
  // are about now is dropped. Waits in the queue like the actions: a manoeuvre
  // is added in the frame shown when "Add selected" was clicked.
  public void UseFrame(string[] names, int index) {
    if (HasDetails && DetailsShown && names == details_.FrameNames) {
      PlannedManoeuvre m = plan_.Manoeuvres[details_index_];
      commands_.Add(() => UseFrame(m, index));
    }
  }

  private void UseFrame(PlannedManoeuvre m, int index) {
    if (index != m.FrameIndex) {
      m.UseFrame(index);
      AddMessage(MessageKind.ActionResult,
                 $"{m.Label}: Δv in the {m.CurrentFrame.Name} frame.");
    }
  }

  // From the addon's Update. `window_shown`: the window is open and not
  // hidden (F2); `list_open`: with its manoeuvre list; `details_open`: the
  // window is open, hidden or not, with its details panel
  // (ITalariaView.DetailsOpen).
  public void Update(bool window_shown, bool list_open, bool details_open) {
    add_guard_.Update(Time.unscaledTime);
    commands_.Run();
    PollQueries();
    ReadPlanStartIfDue(details_open);
    // The answer to a request is shown by the refresh of the plans.
    PollTcm();
    RefreshPlans();
    if (window_shown) {
      ShowLegacyPlanIfNone();
      if (plan_ != null) {
        double game_now = GameNow;
        if (list_open) {
          FollowNextManoeuvre(game_now);
        }
        // Also with the list folded: the button that adds a flight plan shows
        // how many are checked.
        ticks_.Follow(game_now);
      }
    }
    // After the commands, but before Principia's planner is drawn again: it
    // never draws the editors of the burns of another flight plan over the
    // new one.
    if (planner_refresh_pending_) {
      planner_refresh_pending_ = false;
      RefreshPlanner();
    }
    // Last: the model shows what this Update did.
    if (window_shown) {
      RefreshModel(GameNow, details_open);
    } else {
      model_ready_ = false;
    }
  }

  // "in …" changes with time: the texts with it are rebuilt once a second of
  // real time, not at every Update.
  private void RefreshModel(double game_now, bool details_open) {
    if (Time.realtimeSinceStartup >= row_times_due_) {
      RefreshRowTimes(game_now);
      RefreshRcsRotationWarning(game_now);
    }
    if (Time.realtimeSinceStartup >= request_due_) {
      request_due_ = Time.realtimeSinceStartup + 1;
      model_.Recompute = model_.Recompute.Updated(RequestSection.Of(
          CorrectionRequest.From(tcm_, game_now), RecomputeState,
          CancelState));
    }
    model_.Plans =
        plans_.Section(PlanContext(), Time.realtimeSinceStartup);
    RefreshSelection(game_now, details_open);
    model_ready_ = true;
  }

  private void RefreshRowTimes(double game_now) {
    row_times_due_ = Time.realtimeSinceStartup + 1;
    ManoeuvreList.RefreshTimes(model_.Rows, game_now);
  }

  private void RefreshRcsRotationWarning(double game_now) {
    Vessel vessel = FlightGlobals.ActiveVessel;
    model_.RcsWarningIndex =
        vessel == null
            ? -1
            : RcsRotationWarning.BurnIndex(
                  plan_, game_now,
                  () => attitude_control_.MechJebTurnsWithRcs(vessel),
                  () => AttitudeControl.HasReactionWheels(vessel));
  }

  // What a click in the manoeuvre list changes at once: the rows, the
  // details panel and which buttons are enabled.
  private void RefreshSelection(double game_now, bool details_shown) {
    try {
      RefreshDetails(details_shown);
    } catch (Exception e) {
      model_.Details = null;
      if (!details_error_logged_) {
        details_error_logged_ = true;
        Log.Error("Filling the details panel failed: " + e);
      }
    }
    ManoeuvreList.Refresh(model_.Rows, game_now, ticks_?.Values,
                          details_index_);
    if (model_.Details != null) {
      model_.Details.ShortTime =
          ManoeuvreList.RowInDetails(model_.Rows)?.ShortTime;
    }
    model_.ChosenCount = ticks_?.Count ?? 0;
    model_.Actions = ActionStates.From(
        NoPrincipia, SafeMode ? ActionStates.SafeModeReason : warning_,
        has_plan: plan_ != null, model_.ChosenCount);
  }

  // The time row in the chosen TimeDisplay and a line explaining the value.
  private void DetailsTime(ManoeuvreDetails details, PlannedManoeuvre m,
                           BurnEditorFields fields, bool time_read,
                           double? initial_time, double? mission_time) {
    string value = null;
    string note;
    string read_row = null;
    switch (Settings.TimeDisplay) {
      case TimeDisplay.Mission:
        if (mission_time is double seconds) {
          value = Format.Met(seconds, KSPUtil.dateTimeFormatter.Day);
          note = "Ignition in mission elapsed time (since the vessel's " +
                 "launch).";
        } else {
          note = "Mission time: no active vessel.";
        }
        break;
      case TimeDisplay.Date:
        if (calendar_ == null) {
          note = "Date: Principia's game epoch is unknown (see KSP.log).";
          break;
        }
        value = calendar_.UtcText(PlanConverter.InitialTime(m));
        note = value == null
            ? "Date: outside the calendar (years 1 to 9999)."
            : "Ignition date, UTC.";
        break;
      default:
        note = PrincipiaTimeNote(fields, time_read, initial_time,
                                 out read_row);
        if (time_read && initial_time != null) {
          value = fields.Time;
        }
        break;
    }
    details.Time = value;
    details.TimeNote = note;
    details.ShortReadRow = read_row == NotReadText
        ? "Not read: automatic reads are off."
        : read_row;
  }

  private const string NotReadText =
      "Time: not read, automatic reads are off.";

  // The line below the time for Principia's burn editor: how far the
  // ignition is from the start of the flight plan, or why there is no time.
  // When the flight plan start is not read automatically (safe mode, or the
  // last read failed), `read_row` is the text of the row with the "Read"
  // button; else null.
  private string PrincipiaTimeNote(BurnEditorFields fields, bool time_read,
                                   double? initial_time,
                                   out string read_row) {
    bool read_on_click = plan_start_.Error != null ||
                         (bridge_ != null && bridge_.SafeMode);
    read_row = null;
    if (read_on_click) {
      read_row =
          plan_start_.Error != null
              ? "Time: reading it failed (see KSP.log); not read again " +
                    "automatically."
          : time_read
              ? $"Time read at {plan_start_.ReadAt:HH:mm:ss}; " +
                    "automatic reads are off."
              : NotReadText;
    }
    if (!time_read) {
      return read_on_click ? null : "Time: not read yet.";
    }
    if (initial_time == null) {
      return "Time: the vessel has no flight plan.";
    }
    if (fields.Time == null) {
      return "Time: before the start of the flight plan.";
    }
    return $"= {Format.Duration(fields.CoastSeconds)} from the start of the " +
           "selected flight plan (time base \"start of flight plan\").";
  }

  // Reads the flight plan start for the details panel when it is due, from
  // Update; never in safe mode. The first exception is logged with its
  // stack and stops the automatic reads (FlightPlanStart); "Read" retries.
  private void ReadPlanStartIfDue(bool details_open) {
    if (!details_open || !HasDetails || actions_ == null ||
        bridge_.SafeMode) {
      return;
    }
    Exception e = plan_start_.ReadIfDue(Time.realtimeSinceStartup,
                                        ActiveVesselId(), DateTime.Now,
                                        read_plan_start_);
    if (e != null) {
      Log.Error("Reading the start of the flight plan failed; not reading " +
                "it again until \"Read\" is clicked:\n" + e);
    }
  }

  // The "Read" button of the details panel (safe mode, or after a failure).
  private ActionResult ReadPlanStart() {
    plan_start_.Read(Time.realtimeSinceStartup, ActiveVesselId(),
                     DateTime.Now, read_plan_start_);
    return plan_start_.Value is double t
        ? ActionResult.Done(FormattableString.Invariant(
              $"Start of the selected flight plan: t={t:F0}."))
        : ActionResult.Refused("The active vessel has no flight plan.");
  }

  // Ends the safe mode for the installed Principia version: automatic reads
  // and writes, unless the self-test found the write members changed. Saved
  // for this exact version only.
  private ActionResult DisableSafeMode() {
    if (bridge_ == null) {
      return ActionResult.Refused(warning_);
    }
    ChangeSettings(s => s.PrincipiaSafeModeOff = bridge_.Version);
    bridge_.SetSafeModeOffFor(bridge_.Version);
    UpdateSelfTestState();
    string writes =
        bridge_.CanWrite
            ? "Writes to Principia are now enabled on this untested " +
                  "version"
            : $"Writes to Principia stay disabled ({bridge_.ReadOnlyReason})";
    return ActionResult.Done(
        $"Safe mode off for untested Principia {bridge_.Version}: " +
        $"automatic reads are on. {writes}. Saved in {SettingsPath}; " +
        "Settings > Turn safe mode on undoes it.");
  }

  // Puts the installed untested Principia version back in safe mode.
  private ActionResult EnableSafeMode() {
    if (bridge_ == null) {
      return ActionResult.Refused(warning_);
    }
    ChangeSettings(s => s.PrincipiaSafeModeOff = null);
    bridge_.SetSafeModeOffFor(null);
    UpdateSelfTestState();
    return ActionResult.Done(
        $"Safe mode on for Principia {bridge_.Version}: Principia is " +
        "only read on a click and writes are disabled.");
  }

  // The id of the active vessel (Principia's guid for it), or null.
  private static Guid? ActiveVesselId() {
    Vessel vessel = FlightGlobals.ActiveVessel;
    return vessel == null ? (Guid?)null : vessel.id;
  }

  // The radius [m] of the body called `name`, or null if there is none.
  private static double? BodyRadius(string name) {
    CelestialBody body = Bodies.Find(name);
    return body != null ? body.Radius : (double?)null;
  }

  // Managed exceptions are reported; native CHECK failures cannot be caught,
  // which is why each action establishes Principia's preconditions first.
  private void Run(Func<ActionResult> action) {
    try {
      ActionResult result = action();
      AddMessage(MessageKind.ActionResult, result.Text, result.Severity);
      Log.Info(result.Text);
    } catch (Exception e) {
      string failure = "Failed: " + e.Message;
      AddMessage(MessageKind.ActionResult, failure, MessageSeverity.Error);
      Log.Error(failure + "\n" + e);
    }
  }

  // Writes request_<id>.json with the vessel's state and the states of all
  // bodies, in ICRS axes, for Hermes to compute a correction from.
  private ActionResult SendState() {
    StateRequest request = actions_.ReadState();
    if (request == null) {
      return ActionResult.Refused(Messages.NoVessel);
    }
    string path = request.Write(LinkDirectory);
    Log.Info("State request: " + request.ToJson());
    return ActionResult.Done(
        $"State of {request.VesselName} around {request.Vessel.Centre} " +
        FormattableString.Invariant(
            $"at t={request.Time:F3} written to {path}"));
  }

  // Sends the vessel's state with a "tcm" request and follows Hermes' answer
  // (Update polls it), which comes in as a new plan.
  private ActionResult Recompute(string days, string hours, string minutes,
                                 bool exact) {
    double? delay = CorrectionDelay.Hours(days, hours, minutes,
                                          out string error);
    if (!(delay is double delay_h)) {
      return ActionResult.Refused(error);
    }
    StateRequest request = actions_.ReadState();
    if (request == null) {
      return ActionResult.Refused(Messages.NoVessel);
    }
    CancelUnansweredRequest();
    request.Kind = StateRequest.KindTcm;
    request.TcmDelayHours = delay_h;
    request.TcmExact = exact;
    request.Write(LinkDirectory);
    Log.Info("TCM request: " + request.ToJson());
    tcm_ = new TcmSession(request.Id, DateTime.UtcNow,
                          request.VesselGuid, exact);
    return ActionResult.Done(RequestTexts.Requested(delay_h * 3600));
  }

  // A request Hermes has not answered (TcmSession.Unanswered) is replaced by
  // a new one: cancel it, so that a Hermes started late does not compute it
  // as well.
  private void CancelUnansweredRequest() {
    if (tcm_ == null || !tcm_.Active || tcm_.CancelRequested) {
      return;
    }
    try {
      tcm_.Cancel(LinkDirectory, DateTime.UtcNow);
      Log.Info($"TCM request {tcm_.Id} replaced, cancelled.");
    } catch (Exception e) when (FileError.Is(e)) {
      Log.Warning($"Cannot cancel TCM request {tcm_.Id}: {e.Message}");
    }
  }

  // Queries are answered even with the window closed.
  private void PollQueries() {
    if (Time.realtimeSinceStartup >= next_query_poll_) {
      next_query_poll_ = Time.realtimeSinceStartup + 1;
      string stopped_because = queries_.StoppedBecause;
      string sent = queries_.Poll(DateTime.UtcNow, QueryRefusal,
                                  ReadStateForQuery);
      if (sent != null) {
        AddMessage(MessageKind.QueryAnswer, sent);
      }
      if (queries_.StoppedBecause != stopped_because) {
        UpdateBanners();
      }
    }
  }

  // Follows Hermes' answer to the correction request, about once a second.
  private void PollTcm() {
    if (tcm_ == null || !tcm_.Active ||
        Time.realtimeSinceStartup < next_poll_) {
      return;
    }
    next_poll_ = Time.realtimeSinceStartup + 1;
    tcm_.Poll(LinkDirectory, DateTime.UtcNow);
    request_due_ = 0;
    if (tcm_.Active) {
      return;
    }
    plans_.EndRequest(PlanContext(), tcm_, DateTime.UtcNow);
    if (tcm_.Result != null) {
      Log.Info($"TCM result {tcm_.Id} for vessel {tcm_.VesselGuid}.");
      ShowPlans();
    } else {
      Log.Info($"TCM request {tcm_.Id} ended without a result: " +
               $"{tcm_.Status.State}. {tcm_.Status.Message}");
      ShowPlanMessages();
    }
  }

  // After an import, from Update: Principia's planner may not change in the
  // middle of an OnGUI (PrincipiaBridge.RefreshPlanner).
  private void RefreshPlanner() {
    try {
      if (!bridge_.RefreshPlanner()) {
        Log.Warning("Principia's flight planner was not refreshed after " +
                    "the import: " +
                    (bridge_.PlannerRefreshAccessError ??
                     "Principia is not running") + ".");
      }
    } catch (Exception e) {
      Log.Error("Refreshing Principia's flight planner failed: " + e);
    }
  }

  // Why Hermes' queries cannot be answered with the vessel's state without
  // a click now, or null (QueryResponder).
  private string QueryRefusal() {
    if (bridge_ == null) {
      return warning_;
    }
    if (bridge_.SafeMode) {
      // Answered without calling Principia, so that Hermes does not wait.
      return $"Talaria is in safe mode on untested Principia version " +
             $"{bridge_.Version}; disable safe mode in the Talaria window.";
    }
    return null;
  }

  // Only called when QueryRefusal is null, i.e. with Principia bound.
  private StateRequest ReadStateForQuery() => actions_.ReadState();

  // No plan to show, or not any more (the last one was deleted). Why is in
  // `Plans.Header`.
  private void ShowNoPlan() {
    if (shown_ != null) {
      shown_ = null;
      plan_ = null;
      ticks_ = null;
      model_.HasPlan = false;
      model_.ManoeuvreCount = 0;
      model_.Rows = new List<ManoeuvreRow>();
      ShowOtherManoeuvres();
    }
  }

  // Shows `shown`, with the manoeuvres checked as when it was shown last. What
  // does not change with time is built here, the rest of the model by the next
  // RefreshModel.
  private void SetPlan(LinkPlan shown) {
    shown_ = shown;
    plan_ = shown.Plan;
    ticks_ = plans_.Ticks;
    ticks_.Follow(GameNow);
    model_.HasPlan = true;
    model_.ManoeuvreCount = plan_.Manoeuvres.Count;
    model_.Rows = ManoeuvreList.Rows(plan_, Settings.ShowFlybys, BodyRadius);
    ShowOtherManoeuvres();
  }

  // The details follow the next manoeuvre again, and the model is not up to
  // date until RefreshModel.
  private void ShowOtherManoeuvres() {
    details_index_ = -1;
    details_clicked_ = false;
    details_due_ = 0;
    row_times_due_ = 0;
    model_ready_ = false;
  }

  // Adds the manoeuvres of `plan` at `indices` to a new flight plan. Whether
  // Principia may be written to now is checked by PlanWriter.
  private ActionResult ImportPlan(HermesPlan plan, IList<int> indices,
                                  long max_steps, double tolerance) {
    Vessel vessel = FlightGlobals.ActiveVessel;
    if (vessel == null) {
      return ActionResult.Refused("No active vessel.");
    }
    // The new flight plan is selected: the details panel reads its start.
    plan_start_.MarkStale();
    bool created = false;
    ActionResult result;
    try {
      result = PlanWriter.Write(bridge_, vessel, plan, indices, max_steps,
                                tolerance, out created);
    } finally {
      // Principia's planner does not know about the new plan, even one left
      // unfinished by an exception: refreshed at the end of this Update.
      planner_refresh_pending_ |= created;
    }
    return !created || bridge_.PlannerRefreshAccess
        ? result
        : new ActionResult(
              result.Severity,
              result.Text + " Principia's flight planner cannot be " +
                  $"refreshed ({bridge_.PlannerRefreshAccessError}): if it " +
                  "shows the burns of the previous flight plan, select " +
                  "another flight plan and this one again before changing " +
                  "or optimizing a burn.");
  }

  // Principia's game epoch from its configuration, for the dates of the
  // details panel; null (logged) if it cannot be parsed.
  private static GameCalendar ReadGameCalendar() {
    ConfigNode[] nodes =
        GameDatabase.Instance.GetConfigNodes("principia_initial_state");
    string epoch = nodes.Length > 0 ? nodes[0].GetValue("game_epoch")
                                    : GameCalendar.DefaultEpoch;
    GameCalendar calendar = GameCalendar.Parse(epoch);
    if (calendar == null) {
      Log.Warning($"Cannot parse Principia's game epoch '{epoch}'; the " +
                  "details panel shows no dates.");
    }
    return calendar;
  }

  // What was clicked, for the next Update.
  private readonly CommandQueue commands_ = new CommandQueue();
  private readonly RepeatGuard add_guard_ = new RepeatGuard(pause: 0.5);
  private PrincipiaBridge bridge_;
  // Null when Principia is unavailable (`bridge_` null).
  private PrincipiaActions actions_;
  // `actions_.FlightPlanInitialTime`, kept so that Update does not allocate
  // a delegate every frame.
  private Func<double?> read_plan_start_;
  // The self-test's lines, for Diagnostics.
  private string self_test_text_;
  // A flight plan was added: refresh Principia's planner (Update).
  private bool planner_refresh_pending_;
  private readonly SettingsFile settings_file_ =
      new SettingsFile(SettingsPath);
  // Principia's game epoch, for dates; null if unknown.
  private GameCalendar calendar_;
  // Why the mod cannot (fully) work with Principia, or null.
  private string warning_;

  // What the window shows (Model), and whether it is up to date.
  private readonly PresentationModel model_ = new PresentationModel();
  private bool model_ready_;
  // When the texts with "in …" of the manoeuvre list and of the correction
  // request are rebuilt next.
  private float row_times_due_;
  private readonly AttitudeControl attitude_control_ = new AttitudeControl();
  private float request_due_;

  // The plan shown (`plans_.Shown` as of the last ShowPlans), its manoeuvres
  // and their check boxes; null without one.
  private LinkPlan shown_;
  private HermesPlan plan_;
  private ManoeuvreTicks ticks_;
  // The vessel the plans were looked at for last in this scene, and when they
  // are next.
  private Guid? plans_vessel_id_;
  private float plans_due_;
  // The active vessel at the last PlanContext, and its id as text.
  private Guid? vessel_id_;
  private string vessel_guid_;
  // A failure of RefreshPlans is logged once in a scene.
  private bool plans_error_logged_;
  // The manoeuvre of the details panel (-1: the next one).
  private int details_index_ = -1;
  // A manoeuvre was clicked: the panel no longer follows the next one
  // (looked up when `details_due_` has passed).
  private bool details_clicked_;
  private float details_due_;
  // A failure of RefreshDetails is logged once in a scene.
  private bool details_error_logged_;
  // PresentationModel.Details while the panel is open, filled anew by
  // RefreshDetails.
  private readonly ManoeuvreDetails details_ = new ManoeuvreDetails();
  // What the texts of `details_` were made of; `MissionTime` only while it is
  // shown.
  private (PlannedManoeuvre Manoeuvre, int FrameIndex, TimeDisplay Display,
           bool SafeMode, bool TimeRead, double? InitialTime, string ReadError,
           DateTime ReadAt, double? MissionTime) details_inputs_;
  // The start of the selected flight plan, for the details panel.
  private readonly FlightPlanStart plan_start_ = new FlightPlanStart();
  // Indices in PlannerChoices for the next new flight plans, starting at the
  // defaults from the settings.
  private int max_steps_index_ = PlannerChoices.DefaultMaxStepsIndex;
  private int tolerance_index_ = PlannerChoices.DefaultToleranceIndex;
  private TcmSession tcm_;
  private float next_poll_;
  private QueryResponder queries_;
  private float next_query_poll_;
  // "Correction in … d … h … min after now".
  private string tcm_days_text_ = "0";
  private string tcm_hours_text_ = "1";
  private string tcm_minutes_text_ = "0";
  private bool tcm_exact_;
}

}  // namespace Talaria

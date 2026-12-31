using System;
using System.Collections.Generic;
using KodeKit;
using KodeUI;
using UnityEngine;
using UnityEngine.UI;

namespace Talaria.UI {

// The section "Principia flight plan" of the window: the parameters of the next
// flight plan and the button that makes it of the manoeuvres checked. Hidden
// without a plan.
internal sealed class FlightPlanView {
  private readonly KodeWindow kode_;
  private readonly TalariaController controller_;
  private UIButton new_plan_;
  // What the button's texts were made for.
  private int count_ = -1;
  private string new_plan_tooltip_;
  // On "New flight plan", by the manoeuvres shown.
  private readonly SettledPress<List<ManoeuvreRow>> press_ =
      new SettledPress<List<ManoeuvreRow>>();

  public FlightPlanView(UiWindow window, TalariaController controller) {
    kode_ = window.Kode;
    controller_ = controller;
    Layout box = UiParts.Section(kode_, window.Main, "FlightPlan",
                                 "Principia flight plan", null, null);
    UiParts.ShowWhen(kode_, box.gameObject,
                     () => controller_.Model?.HasPlan == true);
    BuildChoices(box);
    BuildButton(box);
    kode_.AddSync(Sync);
  }

  private void BuildChoices(Layout box) {
    Layout row = UiParts.Row(box, "RowPlannerChoices");
    AddChoice(row, "MaxSteps", "Max. steps", PlannerChoices.MaxStepsNames,
              () => controller_.MaxStepsIndex,
              index => controller_.MaxStepsIndex = index,
              "Max. steps per segment");
    KodeWindow.FlexibleSpace(row);
    AddChoice(row, "Tolerance", "Tolerance", PlannerChoices.ToleranceNames,
              () => controller_.ToleranceIndex,
              index => controller_.ToleranceIndex = index);
  }

  // `full_label`: the label's tooltip, where the row has no room for it.
  private void AddChoice(Layout row, string name, string label, string[] names,
                         Func<int> get, Action<int> set,
                         string full_label = null) {
    UIText text = KodeWindow.Label(row, label);
    text.name = name + "Label";
    Tooltips.Add(text.gameObject, full_label);
    UiParts.Choice(kode_, row, name, full_label ?? label, names, get, set);
  }

  private void BuildButton(Layout box) {
    Layout row = UiParts.Row(box, "RowNewFlightPlan");
    new_plan_ = UiParts.Button(row, "NewFlightPlan",
                               ManoeuvreTexts.NewFlightPlan(0), NewFlightPlan,
                               flexible: true);
    KodeWindow.Role(new_plan_, ButtonRole.Primary);
    new_plan_.gameObject.AddComponent<PressReport>().Pressed =
        () => press_.Press(Time.unscaledTime);
    UiParts.EnableWhen(
        kode_, new_plan_,
        () => controller_.Model?.Actions.AddSelected.Enabled ?? false,
        () => controller_.Model?.Actions.AddSelected.Reason ??
              new_plan_tooltip_);
  }

  // Per frame while the window is shown.
  private void Sync() {
    PresentationModel model = controller_.Model;
    press_.Update(model?.Rows, Time.unscaledTime);
    if (model == null || model.ChosenCount == count_) {
      return;
    }
    count_ = model.ChosenCount;
    new_plan_.Text(ManoeuvreTexts.NewFlightPlan(count_));
    new_plan_tooltip_ = ManoeuvreTexts.NewFlightPlanTooltip(count_);
  }

  // A new plan comes in by itself, also while the button is held down: what is
  // written is what was shown at the press.
  private void NewFlightPlan() {
    List<ManoeuvreRow> pressed = press_.Release();
    if (pressed == null) {
      return;
    }
    if (pressed == controller_.Model?.Rows) {
      controller_.AddSelected();
    } else {
      controller_.Report("Not added: the plan changed during the click.");
    }
  }
}

}  // namespace Talaria.UI

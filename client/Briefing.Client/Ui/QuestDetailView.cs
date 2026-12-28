using System;
using Briefing.Core.Screen;
using Briefing.Game;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Briefing.Ui;

// 펼친 줄 바로 아래에 DetailTemplate 을 복제해 목표 줄과 "임무 탭에서 보기" 버튼을 채운다.
// 건네주기 버튼이 있는 줄은 HandoverTemplate, 나머지는 ObjectiveTemplate 을 복제한다. 블록은 QuestListView 가 다른 줄과 함께 지운다.
// "완료 가능" 묶음에서는 "완료하러 가기" 버튼도 켠다. 처치 대상을 줄여 적은 목표 줄은 마우스를 올리면 오른쪽에 전체 목록 말풍선을 띄운다.
internal sealed class QuestDetailView
{
    // 게임 버튼 복제본의 크기. 프리팹 버튼에 맞추고 높이만 30 으로 낮춘다.
    private const float GiveWidth = 104, OpenTasksWidth = 150, TurnInWidth = 150, ButtonHeight = 30;
    private const int FontSize = 16;

    private readonly GameObject _template;
    private readonly Action<string> _onOpenTasks;
    private readonly Action<string> _onTurnIn;
    private readonly Action<DetailLine> _onHandover;
    private readonly Func<bool> _canAct;
    private readonly Action<string, string> _onTrack;
    private readonly ScreenTip _tip; // 없으면 말풍선 없이 줄만 그린다

    internal QuestDetailView(Transform screenRoot, ScreenTip tip, Action<string> onOpenTasks, Action<string> onTurnIn, Action<DetailLine> onHandover,
        Func<bool> canAct, Action<string, string> onTrack)
    {
        _tip = tip;
        _onTrack = onTrack;
        _onOpenTasks = onOpenTasks;
        _onTurnIn = onTurnIn;
        _onHandover = onHandover;
        _canAct = canAct;
        _template = UiKit.Child(screenRoot, UiPaths.DetailTemplate).gameObject;
        var d = _template.transform;
        var objective = UiKit.Child(d, UiPaths.ObjectiveTemplate);
        UiKit.Get<Image>(objective, UiPaths.ObjectiveMarker);
        UiKit.Get<Image>(objective, UiPaths.ObjectiveCheck);
        foreach (var p in new[] { UiPaths.ObjectiveText, UiPaths.ObjectiveItems, UiPaths.ObjectiveValue })
            UiKit.Get<TMP_Text>(objective, p);
        var handover = UiKit.Child(d, UiPaths.HandoverTemplate);
        UiKit.Get<Image>(handover, UiPaths.HandoverCheck);
        foreach (var p in new[] { UiPaths.HandoverText, UiPaths.HandoverItems, UiPaths.HandoverValue, UiPaths.HandoverGiveLabel })
            UiKit.Get<TMP_Text>(handover, p);
        UiKit.Get<Button>(handover, UiPaths.HandoverGive);
        UiKit.Get<Button>(d, UiPaths.OpenTasks);
        UiKit.Get<TMP_Text>(d, UiPaths.OpenTasksLabel);
        UiKit.Get<Button>(d, UiPaths.TurnIn).gameObject.SetActive(false);
        UiKit.Get<TMP_Text>(d, UiPaths.TurnInLabel);
        UiKit.Get<TMP_Text>(d, UiPaths.GoalKappaLabel);
        UiKit.Get<TMP_Text>(d, UiPaths.GoalLightkeeperLabel);
        UiKit.Child(d, UiPaths.DetailGoals).gameObject.SetActive(false);
        objective.gameObject.SetActive(false);
        handover.gameObject.SetActive(false);
        _template.SetActive(false);
    }

    // tracked 는 QuestTracker 를 못 쓰면 null 이고 그때는 우클릭과 표시를 붙이지 않는다.
    internal GameObject Create(Transform parent, QuestDetailModel model, TrackedSet tracked)
    {
        var go = UnityEngine.Object.Instantiate(_template, parent, false);
        go.name = "Detail_" + model.QuestId;
        try
        {
            var d = go.transform;
            // 게임 버튼은 켜진 계층에서 복제해야 Awake 가 처리기를 연결하므로 블록을 먼저 켠다. 같은 프레임이라 깜빡이지 않는다.
            go.SetActive(true);

            // 줄 배지의 뜻. 해당하는 것만 켠다.
            UiKit.Guard("goal legend", () =>
            {
                UiKit.Get<TMP_Text>(d, UiPaths.GoalKappaLabel).text = Texts.KappaGoal;
                UiKit.Get<TMP_Text>(d, UiPaths.GoalLightkeeperLabel).text = Texts.LightkeeperGoal;
                UiKit.Child(d, UiPaths.GoalKappa).gameObject.SetActive(model.Kappa);
                UiKit.Child(d, UiPaths.GoalLightkeeper).gameObject.SetActive(model.Lightkeeper);
                UiKit.Child(d, UiPaths.DetailGoals).gameObject.SetActive(model.Kappa || model.Lightkeeper);
            });

            // 한 줄이 실패해도 나머지 줄과 버튼은 그린다.
            var objectiveTemplate = UiKit.Child(d, UiPaths.ObjectiveTemplate).gameObject;
            var handoverTemplate = UiKit.Child(d, UiPaths.HandoverTemplate).gameObject;
            var canAct = _canAct();
            foreach (var line in model.Lines)
            {
                if (line.ShowButton) UiKit.Guard("handover line", () => AddHandover(handoverTemplate, line, canAct, tracked));
                else UiKit.Guard("objective line", () => AddObjective(objectiveTemplate, line, tracked));
            }
            UiKit.Child(d, UiPaths.DetailObjectives).gameObject.SetActive(model.Lines.Count > 0);

            var questId = model.QuestId;
            // "완료하러 가기"는 템플릿에서 꺼져 있어 "완료 가능" 묶음일 때만 켠다.
            if (model.CanTurnIn)
                UiKit.Guard("turn-in button", () =>
                {
                    var own = UiKit.Get<Button>(d, UiPaths.TurnIn);
                    own.gameObject.SetActive(true); // 켜 둔 자리를 Clone 이 넘겨받고 원본을 끈다
                    var button = GameButtons.Clone(own.transform.parent, own.gameObject, TurnInWidth, ButtonHeight, FontSize)
                        ?? DetailButton.Own(own, UiKit.Get<TMP_Text>(d, UiPaths.TurnInLabel));
                    button.SetText(Texts.TurnIn);
                    button.Interactable = canAct;
                    button.OnClick(() => UiKit.Guard("turn in", () => _onTurnIn(questId)));
                });
            UiKit.Guard("open-tasks button", () =>
            {
                var own = UiKit.Get<Button>(d, UiPaths.OpenTasks);
                var button = GameButtons.Clone(own.transform.parent, own.gameObject, OpenTasksWidth, ButtonHeight, FontSize)
                    ?? DetailButton.Own(own, UiKit.Get<TMP_Text>(d, UiPaths.OpenTasksLabel));
                button.SetText(Texts.OpenInTasks);
                button.OnClick(() => UiKit.Guard("open in tasks", () => _onOpenTasks(questId)));
            });
            return go;
        }
        catch
        {
            // 아직 _rows 에 들어가기 전이라 Clear 가 못 지우니 여기서 지운다.
            UnityEngine.Object.Destroy(go);
            throw;
        }
    }

    // 끝난 줄은 글과 수치를 아이템 이름 줄과 같은 흐린 색으로 하고 마커 자리에 체크를 켠다.
    private void AddObjective(GameObject template, DetailLine line, TrackedSet tracked)
    {
        var go = UnityEngine.Object.Instantiate(template, template.transform.parent, false);
        go.name = "Objective_" + line.ConditionId;
        var t = go.transform;
        var done = line.Kind == DetailLineKind.Done;
        var text = UiKit.Get<TMP_Text>(t, UiPaths.ObjectiveText);
        text.text = LineText(line, tracked);
        var items = UiKit.Get<TMP_Text>(t, UiPaths.ObjectiveItems);
        SetItems(items, line.Items);

        var value = UiKit.Get<TMP_Text>(t, UiPaths.ObjectiveValue);
        value.gameObject.SetActive(line.Progress != null);
        value.text = line.Progress ?? "";
        if (done)
        {
            text.color = items.color;
            value.color = items.color;
        }

        // 지도에 있는 목표만 핀을 보이고, 핀이 없는 줄도 자리는 남겨 글 시작 위치를 맞춘다.
        var pin = UiKit.Get<Image>(t, UiPaths.ObjectiveMarker);
        pin.gameObject.SetActive(true);
        pin.color = !done && line.Marker.HasValue ? MarkerTone.Ink : Color.clear;
        UiKit.Get<Image>(t, UiPaths.ObjectiveCheck).gameObject.SetActive(done);

        AddTracking(go, line, tracked);
        AddEnemyTip(go, line);
        go.SetActive(true);
    }

    // 블록을 지우거나 스크롤하면 마우스 내림 알림 없이 줄이 사라지거나 움직이므로 부른 쪽이 닫는다.
    internal void HideTip() => _tip?.Hide();

    // 목표 줄 전체에 마우스를 올리면 줄 오른쪽(지도 위)에 띄운다.
    private void AddEnemyTip(GameObject row, DetailLine line)
    {
        if (_tip == null || string.IsNullOrEmpty(line.TipBody)) return;
        UiKit.Guard("objective enemy tip", () =>
        {
            EnsureRaycast(row);
            var relay = row.AddComponent<HoverRelay>();
            relay.Enter = () =>
            {
                _tip.Title.text = line.TipTitle ?? "";
                ScreenTip.SetLine(_tip.Kind, null);
                ScreenTip.SetLine(_tip.Alt, line.TipBody);
                ScreenTip.SetLine(_tip.Count, null);
                ScreenTip.SetLine(_tip.Quests, null);
                _tip.Show((RectTransform)row.transform, true); // 작은 줄 끝은 수치 칸 앞이라 버튼을 가린다. 줄 끝 = 1열 오른쪽 끝
            };
            relay.Exit = _tip.Hide;
        });
    }

    // 줄의 글과 아이콘은 레이캐스트를 끄고 바탕도 없어서 마우스를 받도록 투명 Image 를 붙인다.
    private static void EnsureRaycast(GameObject row)
    {
        if (row.GetComponent<Graphic>() == null) row.AddComponent<Image>().color = Color.clear;
    }

    // 펼침 블록은 바탕이 어두워 QuestTracker 색을 그대로 쓴다. 글은 줄바꿈되므로 잘리지 않는다.
    private static string LineText(DetailLine line, TrackedSet tracked)
    {
        var text = line.Text ?? "";
        if (tracked == null || !tracked.HasCondition(line.QuestId, line.ConditionId)) return text;
        return $"{text} <color=#{ColorUtility.ToHtmlStringRGB(tracked.Color)}>{tracked.ConditionLabel}</color>";
    }

    // 우클릭을 받도록 투명 Image 를 붙인다. 건네주기 버튼 위 우클릭은 버튼이 받는다.
    private void AddTracking(GameObject row, DetailLine line, TrackedSet tracked)
    {
        if (tracked == null || string.IsNullOrEmpty(line.ConditionId)) return;
        UiKit.Guard("objective tracking", () =>
        {
            EnsureRaycast(row);
            row.AddComponent<RightClickRelay>().Click = _ => _onTrack(line.QuestId, line.ConditionId);
        });
    }

    // 값이 없으면 꺼서 자리를 접는다.
    private static void SetItems(TMP_Text items, string text)
    {
        items.gameObject.SetActive(!string.IsNullOrEmpty(text));
        items.text = text ?? "";
    }

    // 지금 낼 수 있을 때만 버튼을 누를 수 있다. 레이드 중이거나 다른 제출이 진행 중이면 보이기만 한다.
    private void AddHandover(GameObject template, DetailLine line, bool canAct, TrackedSet tracked)
    {
        var go = UnityEngine.Object.Instantiate(template, template.transform.parent, false);
        go.name = "Handover_" + line.ConditionId;
        var t = go.transform;
        UiKit.Get<TMP_Text>(t, UiPaths.HandoverText).text = LineText(line, tracked);
        SetItems(UiKit.Get<TMP_Text>(t, UiPaths.HandoverItems), line.Items);
        UiKit.Get<Image>(t, UiPaths.HandoverCheck).gameObject.SetActive(false);
        var value = UiKit.Get<TMP_Text>(t, UiPaths.HandoverValue);
        value.gameObject.SetActive(line.Progress != null);
        value.text = line.Progress ?? "";

        AddTracking(go, line, tracked);
        go.SetActive(true);

        // 게임 버튼은 게임이 글자를 채우니 우리 버튼일 때만 글자를 넣는다.
        var own = UiKit.Get<Button>(t, UiPaths.HandoverGive);
        var give = GameButtons.Clone(own.transform.parent, own.gameObject, GiveWidth, ButtonHeight, FontSize);
        if (give == null)
        {
            give = DetailButton.Own(own, UiKit.Get<TMP_Text>(t, UiPaths.HandoverGiveLabel));
            give.SetText(Texts.Handover);
        }
        give.Interactable = line.Ready && canAct;
        give.OnClick(() => UiKit.Guard("handover", () => _onHandover(line)));
    }
}

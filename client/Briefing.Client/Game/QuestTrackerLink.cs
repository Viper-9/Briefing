using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BepInEx.Unity.IL2CPP;
using EFT;
using EFT.Quests;
using EFT.UI;
using UnityEngine;

namespace Briefing.Game;

// DrakiaXYZ QuestTracker 와 트래킹 상태를 같이 쓴다. 공개 API 가 없고 QuestsTracker 가 internal 이라 리플렉션으로 부른다.
// 1.8.0 부터 퀘스트 트래킹은 게임의 핀 고정이고, 목표 선택만 QuestTracker 가 따로 저장한다.
// 사본을 두지 않고 QuestTracker 의 상태를 그대로 읽고 쓰므로 임무 탭, 상인 화면, 레이드 패널과 자동으로 맞는다.
// 없거나 구조가 달라 부를 수 없으면 Read 가 null 이고, 우클릭과 표시만 빠진다. 멤버 이름은 1.8.0 소스로 확인했다.
internal sealed class QuestTrackerLink
{
    private const string PluginGuid = "xyz.drakia.questtracker";

    // 플러그인은 게임 내내 살아 있으므로 해석은 한 번만 한다. 실패 로그도 그래서 한 번만 남는다.
    private static Members _members;
    private static bool _resolved;

    private readonly InventoryScreen _screen;

    internal QuestTrackerLink(InventoryScreen screen) => _screen = screen;

    // 그리기 한 번에 쓰는 표. 못 쓰면 null.
    internal TrackedSet Read()
    {
        var m = Resolve();
        if (m == null) return null;
        try
        {
            var quests = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
            var controller = GameRefs.QuestControllerOf(_screen);
            if (controller?.Quests == null) return new TrackedSet(quests, m.QuestLabel, m.ConditionLabel, m.Color);
            m.UsePinsOf(controller);
            foreach (var id in m.PinnedIds())
            {
                var quest = controller.Quests.GetConditional(id);
                if (quest == null || !m.IsTracked(quest)) continue;
                var shown = ShownId(quest);
                if (!quests.TryGetValue(shown, out var conditions)) quests.Add(shown, conditions = new HashSet<string>(StringComparer.Ordinal));
                var selected = m.ObjectivesOf(quest.Id); // 고른 목표가 없으면 null
                if (selected != null) conditions.UnionWith(selected);
            }
            return new TrackedSet(quests, m.QuestLabel, m.ConditionLabel, m.Color);
        }
        catch (Exception e)
        {
            Disable(e);
            return null;
        }
    }

    // conditionId 가 null 이면 퀘스트를, 아니면 그 목표를 켜고 끈다. 다시 그려야 하면 true.
    // 레이드 패널은 QuestTracker 가 그 안에서 내는 이벤트로 갱신된다. 스캐브 레이드처럼 퀘스트가 없으면 아무것도 하지 않는다.
    internal bool Toggle(string questId, string conditionId)
    {
        var m = Resolve();
        if (m == null) return false;
        try
        {
            var controller = GameRefs.QuestControllerOf(_screen);
            if (controller?.Quests == null) return false;
            if (conditionId == null)
            {
                var quest = controller.Quests.FirstOrDefault(q => q?.Id == questId && controller.IsQuestForCurrentProfile(q));
                // 챕터를 고정하면 아직 안 간 단계까지 패널에 나온다. QuestTracker 처럼 챕터는 목표로만 켠다.
                if (quest == null || TasksScreen.IsChapter(quest) || !m.IsTrackable(quest)) return false;
                m.UsePinsOf(controller);
                m.TogglePin(quest);
                return true;
            }
            foreach (var quest in controller.Quests)
            {
                if (quest?.Template == null || ShownId(quest) != questId || !controller.IsQuestForCurrentProfile(quest)) continue;
                var condition = quest.NecessaryConditions.FirstOrDefault(c => c != null && c.id.ToString() == conditionId);
                if (condition == null) continue;
                if (!m.IsTrackable(quest)) return false;
                m.UsePinsOf(controller);
                ToggleObjective(m, quest, condition);
                return true;
            }
            return false;
        }
        catch (Exception e)
        {
            Disable(e);
            return true; // 표시를 빼려고 다시 그린다
        }
    }

    // QuestClickComponent.HandleObjectiveClick 과 같은 규칙. 꺼 둔 퀘스트의 목표를 누르면 퀘스트도 켜고, 마지막 목표를 끄면 퀘스트도 끈다.
    private static void ToggleObjective(Members m, Quest quest, Condition condition)
    {
        if (!m.IsTracked(quest))
        {
            m.TogglePin(quest);
            if (!m.IsObjectiveSelected(quest, condition)) m.ToggleObjective(quest, condition);
        }
        else if (!m.ToggleObjective(quest, condition)) m.TogglePin(quest);
    }

    // 브리핑 목록에 나오는 퀘스트 ID. 스토리의 목표는 하위 퀘스트에 있고 목록에는 챕터로 나온다.
    private static string ShownId(Quest quest) => quest.TryCast<MainQuest>()?.Chapter?.Id ?? quest.Id;

    private static Members Resolve()
    {
        if (_resolved) return _members;
        _resolved = true;
        try
        {
            if (!IL2CPPChainloader.Instance.Plugins.TryGetValue(PluginGuid, out var info) || info?.Instance == null)
            {
                Log.Info("QuestTracker not loaded; tracking in the briefing is off");
                return null;
            }
            var members = new Members(info.Instance.GetType().Assembly);
            // 게임 버전 검사나 번들 읽기에 실패하면 플러그인이 로드된 채 동작만 멈춘다. 그때 마지막에 읽는 프리팹이 비어 있다.
            if (!members.Running)
            {
                Log.Warn($"QuestTracker {info.Metadata.Version} is loaded but not running; tracking in the briefing is off");
                return null;
            }
            _members = members;
            Log.Info($"QuestTracker {info.Metadata.Version} found; tracking in the briefing is on");
        }
        catch (Exception e)
        {
            Log.Warn($"QuestTracker could not be used; tracking in the briefing is off: {e.Message}");
        }
        return _members;
    }

    private static void Disable(Exception e)
    {
        _members = null;
        Log.Warn($"QuestTracker call failed; tracking in the briefing is off: {e.InnerException ?? e}");
    }

    // 쓰는 멤버를 처음에 모두 찾아 구조가 달라졌으면 그 자리에서 실패한다.
    private sealed class Members
    {
        private readonly FieldInfo _pinnedQuests;
        private readonly Action<QuestController, FavoriteQuestManager> _init;
        private readonly Func<List<string>> _pinnedIds;
        private readonly Func<string, HashSet<string>> _objectivesOf;

        internal readonly bool Running;
        internal readonly Func<Quest, bool> IsTrackable;
        internal readonly Func<Quest, bool> IsTracked;
        internal readonly Func<Quest, Condition, bool> IsObjectiveSelected;
        internal readonly Action<Quest> TogglePin;
        internal readonly Func<Quest, Condition, bool> ToggleObjective; // 고른 목표가 남아 있으면 true. 저장도 그 안에서 한다
        internal readonly string QuestLabel;
        internal readonly string ConditionLabel;
        internal readonly Color Color;

        internal Members(Assembly assembly)
        {
            var panel = assembly.GetType("DrakiaXYZ.QuestTracker.Components.QuestTrackerPanelComponent", true);
            Running = StaticField(panel, "QuestObjectivesPrefab").GetValue(null) is GameObject prefab && prefab != null;

            var tracker = assembly.GetType("DrakiaXYZ.QuestTracker.Helpers.QuestsTracker", true);
            _pinnedQuests = StaticField(tracker, "_pinnedQuests");
            _init = Bind<Action<QuestController, FavoriteQuestManager>>(tracker, "Init");
            _pinnedIds = Bind<Func<List<string>>>(tracker, "GetPinnedQuestIds");
            _objectivesOf = Bind<Func<string, HashSet<string>>>(tracker, "GetObjectives");
            IsTrackable = Bind<Func<Quest, bool>>(tracker, "IsTrackable");
            IsTracked = Bind<Func<Quest, bool>>(tracker, "IsTracked");
            IsObjectiveSelected = Bind<Func<Quest, Condition, bool>>(tracker, "IsObjectiveSelected");
            TogglePin = Bind<Action<Quest>>(tracker, "TogglePin");
            ToggleObjective = Bind<Func<Quest, Condition, bool>>(tracker, "ToggleObjective");

            var labels = assembly.GetType("DrakiaXYZ.QuestTracker.Helpers.QuestLabels", true);
            QuestLabel = (string)StaticField(labels, "TrackedStatus").GetValue(null);
            ConditionLabel = (string)StaticField(labels, "TrackedSuffix").GetValue(null);
            Color = (Color)StaticField(labels, "TrackedColor").GetValue(null);
        }

        internal List<string> PinnedIds() => _pinnedIds();
        internal HashSet<string> ObjectivesOf(string questId) => _objectivesOf(questId);

        // QuestTracker 는 임무 목록이나 상인 임무 화면이 열릴 때 핀 목록을 읽는다. 그 전이거나 레이드를 오가며 컨트롤러가 바뀌었으면 여기서 읽게 한다.
        // 같은 컨트롤러면 다시 읽지 않는다. 핀 목록은 켜고 끌 때 통째로 저장되므로 QuestTracker 가 쓰는 것을 같이 써야 덮어쓰지 않는다.
        internal void UsePinsOf(QuestController controller)
        {
            var pins = (FavoriteQuestManager)_pinnedQuests.GetValue(null);
            if (pins?._questController == null || pins._questController.Pointer != controller.Pointer) _init(controller, null);
        }

        private static FieldInfo StaticField(Type type, string name) =>
            type.GetField(name, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
            ?? throw new MissingMemberException($"QuestTracker member not found: {name}");

        // 델리게이트로 묶으면 인자나 반환 타입이 달라졌을 때도 처음에 실패한다.
        private static T Bind<T>(Type type, string name) where T : Delegate
        {
            var args = typeof(T).GetMethod("Invoke").GetParameters().Select(p => p.ParameterType).ToArray();
            var method = type.GetMethod(name, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic, null, args, null)
                ?? throw new MissingMemberException($"QuestTracker member not found: {name}");
            return (T)Delegate.CreateDelegate(typeof(T), method);
        }
    }
}

// 그리기 한 번 동안만 쓴다. 표시 문구와 색은 QuestTracker 값 그대로다.
internal sealed class TrackedSet
{
    private readonly Dictionary<string, HashSet<string>> _quests;

    internal TrackedSet(Dictionary<string, HashSet<string>> quests, string questLabel, string conditionLabel, Color color)
    {
        _quests = quests;
        QuestLabel = questLabel;
        ConditionLabel = conditionLabel;
        Color = color;
    }

    internal string QuestLabel { get; }
    internal string ConditionLabel { get; }
    internal Color Color { get; }

    internal bool HasQuest(string questId) => questId != null && _quests.ContainsKey(questId);

    internal bool HasCondition(string questId, string conditionId) =>
        questId != null && conditionId != null && _quests.TryGetValue(questId, out var conditions)
        && conditions.Contains(conditionId);
}

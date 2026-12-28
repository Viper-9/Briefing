using System;
using System.Collections;
using System.Linq;
using EFT.Quests;
using EFT.UI;
using UnityEngine.UI;

namespace Briefing.Game;

// "임무 탭에서 보기". 사용자가 임무 탭을 누른 것처럼 열고, 퀘스트 종류에 맞는 갈래(스토리, 활성화된 임무, 일일 임무)로 바꾼 뒤 그 퀘스트를 고른다.
// 임무 화면은 늘 스토리 갈래로 열리고 임무 목록은 다른 갈래를 골라야 만들어진다. 못 찾으면 그 갈래만 열어 두고 로그를 남긴다.
internal static class TasksJump
{
    private const int MaxFrames = 60; // 탭 전환(TryHide 는 비동기)과 목록 만들기를 기다리는 한도

    internal static void Open(InventoryScreen screen, string questId)
    {
        if (screen == null || screen._tabDictionary == null
            || !screen._tabDictionary.TryGetValue(EInventoryTab.Quests, out var notes) || notes == null)
        {
            Log.Warn("open in tasks: tasks tab not found");
            return;
        }
        notes.HandlePointerClick(false); // Tab.OnPointerClick 이 부르는 것과 같다
        screen.StartCoroutine(OpenWhenReady(screen, questId));
    }

    private static IEnumerator OpenWhenReady(InventoryScreen screen, string questId)
    {
        for (var frame = 0; frame < MaxFrames; frame++)
        {
            yield return null;
            bool opened;
            try
            {
                opened = TryOpen(screen, questId);
            }
            catch (Exception e)
            {
                Log.Error($"open in tasks failed: {e}");
                yield break;
            }
            if (opened) yield break;
        }
        Log.Warn($"open in tasks: quest {questId} was not found after {MaxFrames} frames (list not ready, filter or side)");
    }

    // 아직 준비되지 않았으면 false. 다음 프레임에 다시 부른다.
    private static bool TryOpen(InventoryScreen screen, string questId)
    {
        var tasks = screen._tasksScreen;
        if (tasks == null || !tasks.gameObject.activeInHierarchy) return false;
        var quest = GameRefs.QuestControllerOf(screen)?.Quests.FirstOrDefault(q => q.Id == questId);
        if (quest == null) return false;

        var chapter = TasksScreen.IsChapter(quest);
        var branch = chapter ? tasks._mainQuestToggleSpawner
            : TasksScreen.IsDailyQuest(quest) ? tasks._dailyQuestsToggleSpawner : tasks._defaultQuestsToggleSpawner;
        if (!branch.IsToggled)
        {
            branch.IsToggled = true; // 사용자가 누른 것과 같이 화면과 목록이 바뀐다. 다음 프레임에 찾는다
            return false;
        }
        return chapter ? SelectChapter(tasks._mainQuestView, quest as QuestChapter) : SelectTask(tasks._tasksPanel, questId);
    }

    private static bool SelectChapter(EFT.UI.Quests.MainQuestTabView view, QuestChapter chapter)
    {
        // 화면이 열리며 첫 챕터를 고른 뒤에 바꿔야 덮이지 않는다.
        if (chapter == null || view == null || !view.gameObject.activeInHierarchy || view._selectedChapter == null) return false;
        if (view._selectedChapter.Id != chapter.Id) view.SelectChapter(chapter);
        return true;
    }

    // 줄(NotesTask)의 Toggle 을 켜면 게임이 줄을 펼치고 그 줄까지 스크롤한다.
    private static bool SelectTask(TasksPanel panel, string questId)
    {
        // 꺼져 있는 동안의 목록은 지난번 것일 수 있다.
        if (panel == null || !panel.gameObject.activeInHierarchy || panel._questsViewList == null) return false;
        foreach (var pair in panel._questsViewList.Views)
        {
            if (pair.Key == null || pair.Key.Id != questId || pair.Value == null) continue;
            var toggle = pair.Value.GetComponent<Toggle>();
            if (toggle == null) return false;
            if (toggle.isOn) panel.TaskSelectedHandler(pair.Value.RectTransform); // 이미 펼쳐져 있으면 스크롤만
            else toggle.isOn = true;
            return true;
        }
        return false;
    }
}

using System;
using EFT.UI;
using EFT.UI.DragAndDrop;
using UnityEngine;

namespace Briefing.Game;

// 게임 내장 아이콘.
// 못 찾으면 아이콘만 빠진다.
internal static class GameIcons
{
    private static Sprite _handInReady;
    private static bool _handInWarned;
    private static float _nextHandInSearch;

    // "제출 가능" 아이콘. 상인 임무 목록 줄(QuestListItemView)이 낼 아이템이 있는 퀘스트에 띄우는 그림이다. 못 찾으면 5초 뒤 다시 찾는다.
    internal static Sprite HandInReady()
    {
        if (_handInReady != null || Time.realtimeSinceStartup < _nextHandInSearch) return _handInReady;
        _nextHandInSearch = Time.realtimeSinceStartup + 5f;
        try
        {
            foreach (var item in Resources.FindObjectsOfTypeAll<QuestListItemView>())
            {
                if (item == null || item._handoverStatusSprite == null) continue;
                _handInReady = item._handoverStatusSprite;
                Log.Info($"briefing hand-in icon: {_handInReady.name} {_handInReady.rect.width}x{_handInReady.rect.height}");
                return _handInReady;
            }
            if (!_handInWarned) Log.Warn("briefing hand-in icon not found (will retry)");
        }
        catch (Exception e)
        {
            if (!_handInWarned) Log.Warn($"briefing hand-in icon lookup failed: {e.Message}");
        }
        _handInWarned = true;
        return null;
    }

    // 칸 오른쪽 아래의 FIR 동그라미와 퀘스트 아이템 아이콘. 보관함 격자와 같은 그림을 QuestItemViewPanel 의
    // _foundInRaidSprite·_questItemSprite 에서 가져온다. 아이템 뷰가 아직 없을 수 있어서 못 찾으면 다음 그리기 때 다시 찾되,
    // 칸마다 FindObjectsOfTypeAll 을 부르지 않도록 그리기 한 번에 한 번만 찾는다.
    private static Sprite _foundInRaid;
    private static Sprite _questItem;
    private static bool _searchedThisRender;
    private static bool _warned;
    private static bool _loggedFound;
    // 하나가 끝내 없으면 그리기마다 FindObjectsOfTypeAll 이 돌기 때문에 20번에서 그만 찾는다. 못 찾은 쪽은 대체 표시를 쓴다.
    private const int MaxSearches = 20;
    private static int _searches;

    // 오른쪽 열을 그릴 때 칸을 만들기 전에 한 번 부른다.
    internal static void BeginRender() => _searchedThisRender = false;

    internal static Sprite FoundInRaid() => Marks(true);

    internal static Sprite QuestItem() => Marks(false);

    private static Sprite Marks(bool foundInRaid)
    {
        if (_foundInRaid == null || _questItem == null) Search();
        return foundInRaid ? _foundInRaid : _questItem;
    }

    private static void Search()
    {
        if (_searchedThisRender || _searches >= MaxSearches) return;
        _searchedThisRender = true;
        _searches++;
        try
        {
            foreach (var panel in Resources.FindObjectsOfTypeAll<QuestItemViewPanel>())
            {
                if (panel == null) continue;
                if (_foundInRaid == null) _foundInRaid = panel._foundInRaidSprite;
                if (_questItem == null) _questItem = panel._questItemSprite;
                if (_foundInRaid != null && _questItem != null) break;
            }
        }
        catch (Exception e)
        {
            Log.Warn($"briefing cell mark sprites lookup failed: {e.Message}");
        }
        if (_foundInRaid == null || _questItem == null)
        {
            if (!_warned)
            {
                _warned = true;
                Log.Warn($"briefing cell mark sprites not found yet (fir {_foundInRaid != null}, quest item {_questItem != null}) — falling back");
            }
            if (_searches >= MaxSearches) Log.Warn($"briefing cell mark sprites: giving up after {MaxSearches} lookups");
        }
        else if (!_loggedFound)
        {
            _loggedFound = true;
            Log.Info($"briefing cell mark sprites: fir {_foundInRaid.name} {_foundInRaid.rect.width}x{_foundInRaid.rect.height}, " +
                     $"quest item {_questItem.name} {_questItem.rect.width}x{_questItem.rect.height}");
        }
    }
}

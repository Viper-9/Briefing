using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using SPTushonka.Reflection.Patching;

namespace Briefing.Patches;

// 등록한 게임 탭이 화면을 열기 직전(Tab.Select, sendCallback=true)에 알린다. 브리핑 패널을 내리고 임무 탭 컨트롤러를 돌려주는 데 쓴다.
// 클릭뿐 아니라 다른 모드가 TabGroup.SelectionChangedHandler, TabGroup.Show/SelectTab, Tab.Select 를 바로 부르는 경우까지
// 모두 지나는 마지막 지점이다(여기서 Controller.Show 를 부른다).
// 인벤토리 탭은 Select 를 덮어쓰지 않는 Tab 이다. Select 가 인라인된 곳은 은신처 꾸미기 셀뿐이라 여기에는 영향이 없다.
internal sealed class TabSelectPatch : ModulePatch
{
    private static readonly Dictionary<global::Tab, Action> Handlers = new();

    internal static void Register(global::Tab tab, Action onShowing) => Handlers[tab] = onShowing;

    internal static void Unregister(global::Tab tab)
    {
        if (!ReferenceEquals(tab, null)) Handlers.Remove(tab);
    }

#pragma warning disable SPT0002 // 은신처 꾸미기 셀의 사본은 우리가 등록하는 탭이 아니다
    protected override MethodBase GetTargetMethod() => AccessTools.Method(typeof(global::Tab), nameof(global::Tab.Select));
#pragma warning restore SPT0002

    [PatchPrefix]
    private static void Prefix(global::Tab __instance, bool sendCallback)
    {
        try
        {
            FirstCall.Note(nameof(TabSelectPatch));
            if (sendCallback && Handlers.TryGetValue(__instance, out var onShowing)) onShowing();
        }
        catch (Exception e)
        {
            Log.Error($"tab select hook failed: {e}");
        }
    }
}

using System;
using System.Collections;
using System.IO;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Unity.IL2CPP;
using SPTushonka.Reflection.Patching;
using UnityEngine;

namespace Briefing;

// 버전은 Directory.Build.props 의 <Version> 에서 온다. 빌드 때 BuildInfo.g.cs 로 만들어진다.
// com.sptushonka.core 에 의존해야 메인 스레드에서 시작한 await 가 메인 스레드로 돌아온다.
[BepInPlugin("com.viper.briefing", "Briefing", BuildInfo.Version)]
[BepInDependency("com.sptushonka.core")]
public class Plugin : BasePlugin
{
    internal static ConfigEntry<float> SideMargin, TopMargin, BottomMargin;
    internal static ConfigEntry<float> LeftColumnWidth, RightColumnWidth;
    internal static ConfigEntry<bool> SmoothMapEdges;

    private static CoroutineRunner _runner;

    internal static string Folder => Path.GetDirectoryName(typeof(Plugin).Assembly.Location)!;
    internal static string BundlePath => Path.Combine(Folder, "briefing.bundle");

    public override void Load()
    {
        Briefing.Log.Source = Log;
        SideMargin = Config.Bind("Layout", "Side margin", 20f, "Left and right margin of the briefing panel, in reference resolution units. Applied when the tab is reopened.");
        TopMargin = Config.Bind("Layout", "Top margin", 8f, "Gap between the bottom of the tab bar and the top of the panel, in reference resolution units. Applied when the tab is reopened.");
        BottomMargin = Config.Bind("Layout", "Bottom margin", 40f, "Bottom margin that keeps the panel clear of the menu bar at the bottom of the screen, in reference resolution units. Applied when the tab is reopened.");
        LeftColumnWidth = Config.Bind("Layout", "Left column width", 0f, "Width of the left column (quest list), in reference resolution units. 0 = default (540). Saved when you drag the handle between the columns.");
        RightColumnWidth = Config.Bind("Layout", "Right column width", 0f, "Width of the right column, in reference resolution units. 0 = default (470). Saved when you drag the handle between the columns.");
        SmoothMapEdges = Config.Bind("Map", "Smooth edges", true, "Smooth the edges of the map. Turn it off if the map feels slow. Applied the next time a map is loaded.");
        _runner = AddComponent<CoroutineRunner>();
        // 하나가 실패해도 나머지는 걸리도록 따로 켠다.
        Enable(new Patches.InventoryScreenShowPatch());
        Enable(new Patches.RaidStartPatch());
        Enable(new Patches.TabReturnPatch());
        Enable(new Patches.TabClickPatch());
        Enable(new Patches.TabSelectPatch());
        Briefing.Log.Info($"Briefing {BuildInfo.Version} loaded, bundle: {BundlePath}");
    }

    // 화면이 꺼져도 이어져야 하는 코루틴에 쓴다.
    internal static void Run(IEnumerator routine) => _runner.StartCoroutine(routine);

    private static void Enable(ModulePatch patch)
    {
        try { patch.Enable(); }
        catch (Exception e) { Briefing.Log.Error($"patch {patch.GetType().Name} failed: {e}"); }
    }
}

// BasePlugin 은 컴포넌트가 아니라 코루틴을 돌릴 수 없어서 늘 켜져 있는 것을 하나 둔다.
internal sealed class CoroutineRunner : MonoBehaviour
{
    public CoroutineRunner(IntPtr pointer) : base(pointer) { }
}

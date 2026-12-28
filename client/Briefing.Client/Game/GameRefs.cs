using EFT;
using EFT.InventoryLogic;
using EFT.Quests;
using EFT.UI;

namespace Briefing.Game;

// InventoryScreen 이 들고 있는 게임 객체. 화면이 없거나 아직 채워지지 않았으면 null.
internal static class GameRefs
{
    internal static Profile ProfileOf(InventoryScreen screen) => screen != null ? screen._profile : null;

    // 메뉴에서는 QuestControllerClientBackend(제출이 서버로 간다), 레이드에서는 레이드용 컨트롤러다.
    internal static QuestController QuestControllerOf(InventoryScreen screen) => screen != null ? screen._questController : null;

    internal static InventoryController InventoryControllerOf(InventoryScreen screen) => screen != null ? screen._inventoryController : null;

    // 상인 화면을 열 때 필요한 세션·체력·업적 컨트롤러가 여기 있다.
    internal static InventoryScreen.InventoryScreenController InventoryScreenControllerOf(InventoryScreen screen) =>
        screen != null ? screen.ScreenController : null;
}

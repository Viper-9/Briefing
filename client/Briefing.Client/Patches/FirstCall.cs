using System.Collections.Generic;

namespace Briefing.Patches;

// IL2CPP 에서는 패치가 걸렸다는 로그가 나와도 게임이 인라인된 사본을 불러 패치가 안 돌 수 있다.
// 그래서 게임이 실제로 부른 첫 번째에 한 번 로그를 남긴다.
internal static class FirstCall
{
    private static readonly HashSet<string> Seen = new();

    internal static void Note(string patch)
    {
        if (Seen.Add(patch)) Log.Info($"{patch}: first call");
    }
}

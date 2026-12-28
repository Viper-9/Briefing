using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using Briefing.Core.Map.Svg;

namespace Briefing.Map;

// 층 SVG 를 그릴 수 있는 조각으로 바꿔 게임을 끌 때까지 메모리에 둔다. 메시는 화면에 올릴 때 Ui/SvgLayer 가 만든다.
// 같은 층을 이미 만드는 중이면 그 작업에 합류한다. 실패는 캐시하지 않고 그 층만 빠진다.
// 메인 스레드에서만 부른다. 변환은 순수 C# 이라 스레드 풀에서 돌린다.
internal static class MapDrawings
{
    private static readonly Dictionary<string, Task<SvgDrawing>> Cache = new Dictionary<string, Task<SvgDrawing>>();

    internal static bool TryGet(string folder, string svg, out SvgDrawing drawing)
    {
        drawing = Cache.TryGetValue(Key(folder, svg), out var task) && task.Status == TaskStatus.RanToCompletion ? task.Result : null;
        return drawing != null;
    }

    // 실패하면 null 이고 예외로 끝나지 않는다. 같은 키면 같은 파일이라 합류한 쪽의 text 는 버린다.
    internal static Task<SvgDrawing> BuildAsync(string folder, string svg, string text)
    {
        var key = Key(folder, svg);
        if (Cache.TryGetValue(key, out var running) && (!running.IsCompleted || TryGet(folder, svg, out _))) return running;
        return Cache[key] = BuildNewAsync(key, text);
    }

    private static async Task<SvgDrawing> BuildNewAsync(string key, string text)
    {
        try
        {
            var (drawing, ms) = await Task.Run(() =>
            {
                var sw = Stopwatch.StartNew();
                return (SvgDrawing.Parse(text), sw.ElapsedMilliseconds);
            });
            Log.Info($"map svg {key}: {text.Length} chars, {drawing.Quads.Count} quads in {ms} ms off the main thread");
            if (drawing.Skipped.Count > 0) Log.Warn($"map svg {key}: skipped {string.Join(" ", drawing.Skipped)}");
            if (drawing.Quads.Count > 0) return drawing;
            Log.Warn($"map svg {key}: nothing to draw, layer skipped");
        }
        catch (Exception e)
        {
            Log.Warn($"map svg {key} failed, layer skipped: {e.GetType().Name}: {e.Message}");
        }
        return null;
    }

    private static string Key(string folder, string svg) => folder + "/" + svg;
}

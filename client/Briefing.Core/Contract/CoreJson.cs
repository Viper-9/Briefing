using System;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Briefing.Core.Contract;

// 게임 폴더의 Newtonsoft.Json 은 IL2CPP 래퍼라 쓸 수 없어 .NET 에 든 System.Text.Json 을 쓴다.
internal static class CoreJson
{
    // 이름의 대소문자를 가리지 않고 모르는 필드는 무시한다.
    private static readonly JsonSerializerOptions Options = new JsonSerializerOptions(JsonSerializerDefaults.Web);

    // JSON 객체가 아니면 null. 예외를 던지지 않는다.
    // null 인 속성은 여기서 뺀다. 그래야 모델의 기본값(빈 목록, 0)이 남고, 값 타입에 null 이 와도 변환이 깨지지 않는다.
    internal static JsonObject ReadObject(string json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            if (!(JsonNode.Parse(json) is JsonObject root)) return null;
            DropNulls(root);
            return root;
        }
        catch (Exception)
        {
            return null;
        }
    }

    // 모양이 모델과 다르면 예외를 던진다.
    internal static T To<T>(JsonObject root) => root.Deserialize<T>(Options);

    private static void DropNulls(JsonNode node)
    {
        if (node is JsonObject obj)
        {
            foreach (var key in obj.Where(p => p.Value == null).Select(p => p.Key).ToList()) obj.Remove(key);
            foreach (var p in obj) DropNulls(p.Value);
        }
        else if (node is JsonArray array)
        {
            foreach (var item in array) DropNulls(item);
        }
    }
}

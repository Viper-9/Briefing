using System;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Briefing.Core.Contract;

public enum ParseOutcome
{
    Ok,
    NotBriefing,        // JSON 이 아니거나, 객체가 아니거나, schemaVersion 이 정수가 아니거나, 모양이 계약과 다름
    QuestCodexOutdated, // schemaVersion < 지원 버전
    BriefingOutdated,   // schemaVersion > 지원 버전
}

public sealed class ParseResult
{
    public ParseResult(ParseOutcome outcome, int? schemaVersion, BriefingResponse response)
    {
        Outcome = outcome;
        SchemaVersion = schemaVersion;
        Response = response;
    }

    public ParseOutcome Outcome { get; }
    public int? SchemaVersion { get; }
    public BriefingResponse Response { get; } // Ok 일 때만
}

// schemaVersion 을 먼저 보고 지원하는 버전일 때만 모델로 바꾼다. 어떤 입력에도 예외를 던지지 않는다.
public static class BriefingParser
{
    public const int SupportedSchemaVersion = 1;

    public static ParseResult Parse(string json)
    {
        var root = CoreJson.ReadObject(json);
        if (!(root?["schemaVersion"] is JsonValue version) || version.GetValueKind() != JsonValueKind.Number || !version.TryGetValue(out int v))
            return new ParseResult(ParseOutcome.NotBriefing, null, null);

        if (v < SupportedSchemaVersion) return new ParseResult(ParseOutcome.QuestCodexOutdated, v, null);
        if (v > SupportedSchemaVersion) return new ParseResult(ParseOutcome.BriefingOutdated, v, null);
        try
        {
            return new ParseResult(ParseOutcome.Ok, v, CoreJson.To<BriefingResponse>(root));
        }
        catch (Exception)
        {
            // maps 가 배열이 아닌 경우 등. 변환 예외 종류가 여럿이라 전부 받는다.
            return new ParseResult(ParseOutcome.NotBriefing, v, null);
        }
    }

    // 서버 오류 본문 {"error":"<코드>", …} 의 코드. 그런 모양이 아니면 null.
    public static string ErrorCode(string json)
    {
        var error = CoreJson.ReadObject(json)?["error"];
        return error != null && error.GetValueKind() == JsonValueKind.String ? error.GetValue<string>() : null;
    }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Briefing.Core.Map.Svg;

public readonly record struct SvgColor(byte R, byte G, byte B, byte A);

// 단색 사각형 조각. SVG 좌표(y 는 아래로)이고 목록 순서대로 겹쳐 그린다.
// Edge 면 A→B 만 쓴다. 도형의 바깥 경계이고 진행 방향의 왼쪽(화면에서)이 바깥이라, 그리는 쪽이 그리로 옅어지는 띠를 붙인다.
public readonly record struct SvgQuad(Vector2 A, Vector2 B, Vector2 C, Vector2 D, SvgColor Color, bool Edge);

// 층 SVG 하나를 그릴 수 있는 조각으로 바꾼 것. Unity 를 쓰지 않아 아무 스레드에서나 만들어도 된다.
// SPT-DynamicMaps 5.0 의 SvgMap 을 옮기고(MIT, THIRD_PARTY_NOTICES.md) 두 가지를 바꿨다.
// 그라디언트와 패턴은 평균색 하나로 칠하고, 읽지 못하는 도형은 그것만 빼고 이유를 Skipped 에 남긴다.
public sealed class SvgDrawing
{
    private const float Tolerance = 0.12f;       // 곡선을 꺾은선으로 바꿀 때 허용하는 어긋남(SVG 단위)
    private const float CircleTangent = 0.55228475f; // 사분원을 3차 곡선으로 그릴 때의 조절점 거리

    private static readonly XNamespace SvgNamespace = "http://www.w3.org/2000/svg";
    private static readonly Regex Comments = new(@"/\*.*?\*/", RegexOptions.Compiled | RegexOptions.Singleline);
    private static readonly Regex Rules = new(@"([^{}]+)\{([^{}]*)\}", RegexOptions.Compiled);
    private static readonly Regex ClassSelector = new(@"^\.[\w-]+$", RegexOptions.Compiled);
    private static readonly Regex Transforms = new(@"(\w+)\s*\(([^)]*)\)", RegexOptions.Compiled);
    private static readonly Regex PaintServer = new(@"^url\(\s*['""]?#([^)'""]+)['""]?\s*\)", RegexOptions.Compiled);
    private static readonly HashSet<string> PresentationProperties = new(StringComparer.Ordinal)
    {
        "fill", "fill-opacity", "fill-rule", "stroke", "stroke-width", "stroke-opacity", "stroke-linecap", "stroke-linejoin",
        "stroke-miterlimit", "stroke-dasharray", "stroke-dashoffset", "display", "opacity", "stop-color", "stop-opacity",
    };
    private static readonly HashSet<string> NotDrawn = new(StringComparer.Ordinal)
    {
        "defs", "style", "title", "desc", "metadata", "linearGradient", "radialGradient", "pattern", "clipPath", "mask", "marker", "symbol", "filter",
    };

    private readonly List<SvgQuad> _quads = new();
    private readonly List<string> _skipped = new();
    private readonly List<(string Name, string Declarations)> _styles = new();
    private readonly Dictionary<string, XElement> _byId = new(StringComparer.Ordinal);
    private readonly Dictionary<string, SvgColor?> _averages = new(StringComparer.Ordinal);

    public float X { get; }
    public float Y { get; }
    public float Width { get; }
    public float Height { get; }
    public IReadOnlyList<SvgQuad> Quads => _quads;

    // 그리지 못하고 뺀 것들. 같은 이유는 한 번만 들어간다.
    public IReadOnlyList<string> Skipped => _skipped;

    // XML 이 깨졌거나 쓸 수 있는 viewBox 가 없으면 예외.
    public static SvgDrawing Parse(string text) => new(XDocument.Parse(text.TrimStart('\uFEFF')).Root);

    private SvgDrawing(XElement root)
    {
        if (root.Name.LocalName != "svg") throw new InvalidDataException("Expected an SVG document.");
        var box = SvgPath.ReadNumbers((string)root.Attribute("viewBox"));
        if (box.Length != 4 || box[2] <= 0f || box[3] <= 0f) throw new InvalidDataException("Expected an SVG viewBox with positive dimensions.");
        (X, Y, Width, Height) = (box[0], box[1], box[2], box[3]);

        foreach (var element in root.Descendants())
        {
            if ((string)element.Attribute("id") is { } id) _byId.TryAdd(id, element);
            if (element.Name.LocalName == "style") ReadStyleSheet(element.Value);
        }
        Draw(root, new Dictionary<string, string>(), Matrix3x2.Identity, 1f);
        _quads.TrimExcess(); // 게임을 끌 때까지 들고 있는다
    }

    private void ReadStyleSheet(string css)
    {
        foreach (Match rule in Rules.Matches(Comments.Replace(css, "")))
            foreach (var selector in rule.Groups[1].Value.Split(','))
            {
                var name = selector.Trim();
                if (ClassSelector.IsMatch(name)) _styles.Add((name[1..], rule.Groups[2].Value));
                else Skip($"Unsupported SVG selector '{name}'.");
            }
    }

    private void Skip(string reason)
    {
        if (!_skipped.Contains(reason)) _skipped.Add(reason);
    }

    private void Draw(XElement element, Dictionary<string, string> inherited, Matrix3x2 parent, float parentOpacity)
    {
        if (element.Name.Namespace != XNamespace.None && element.Name.Namespace != SvgNamespace) return; // 편집기가 남긴 정보
        if (NotDrawn.Contains(element.Name.LocalName)) return;
        try
        {
            DrawElement(element, inherited, parent, parentOpacity);
        }
        catch (Exception e) when (e is NotSupportedException or InvalidDataException)
        {
            Skip(e.Message);
        }
    }

    private void DrawElement(XElement element, Dictionary<string, string> inherited, Matrix3x2 parent, float parentOpacity)
    {
        var name = element.Name.LocalName;
        var style = StyleOf(element, inherited);
        if (style.GetValueOrDefault("display") == "none") return;
        var opacity = parentOpacity * ReadOpacity(style, "opacity");
        if (opacity <= 0f) return;

        var transform = ReadTransform((string)element.Attribute("transform")) * parent;
        if (name is "svg" or "g")
        {
            foreach (var child in element.Elements()) Draw(child, style, transform, opacity);
            return;
        }

        var fill = ReadColor(style.GetValueOrDefault("fill", "black"), opacity * ReadOpacity(style, "fill-opacity"));
        var stroke = ReadColor(style.GetValueOrDefault("stroke", "none"), opacity * ReadOpacity(style, "stroke-opacity"));
        if (fill.A == 0 && stroke.A == 0) return;

        var path = ReadShape(element);
        if (fill.A != 0 && name != "line") AddPaint(path, style.GetValueOrDefault("fill-rule") == "evenodd", transform, fill);
        if (stroke.A == 0) return;

        var dash = SvgPath.ReadNumbers(style.GetValueOrDefault("stroke-dasharray"));
        if (dash.Length % 2 != 0) dash = dash.Concat(dash).ToArray(); // 홀수 개면 한 번 더 이어 붙이는 것이 SVG 규칙이다
        var outline = SvgStroke.Outline(path, ReadLength(style.GetValueOrDefault("stroke-width", "1")),
            dash, ReadLength(style.GetValueOrDefault("stroke-dashoffset", "0")),
            style.GetValueOrDefault("stroke-linejoin", "miter"), style.GetValueOrDefault("stroke-linecap", "butt"),
            ReadLength(style.GetValueOrDefault("stroke-miterlimit", "4")));
        AddPaint(outline, false, transform, stroke);
    }

    // 속성 < 클래스 < style 속성 순서로 덮어쓴다. opacity 는 물려받지 않고 부모 것과 곱한다.
    private Dictionary<string, string> StyleOf(XElement element, Dictionary<string, string> inherited)
    {
        var style = new Dictionary<string, string>(inherited);
        style.Remove("opacity");
        foreach (var attribute in element.Attributes())
            if (PresentationProperties.Contains(attribute.Name.LocalName)) style[attribute.Name.LocalName] = attribute.Value;

        var classes = ((string)element.Attribute("class") ?? "").Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
        if (classes.Length > 0)
            foreach (var (className, declarations) in _styles)
                if (classes.Contains(className)) ApplyStyle(style, declarations);
        ApplyStyle(style, (string)element.Attribute("style"));
        return style;
    }

    private static void ApplyStyle(Dictionary<string, string> style, string declarations)
    {
        foreach (var declaration in (declarations ?? "").Split(';'))
        {
            var colon = declaration.IndexOf(':');
            if (colon > 0) style[declaration[..colon].Trim()] = declaration[(colon + 1)..].Trim();
        }
    }

    private void AddPaint(IReadOnlyList<SvgPath.Contour> path, bool evenOdd, Matrix3x2 transform, SvgColor color)
    {
        var mirrored = transform.GetDeterminant() < 0f; // 뒤집히면 경계의 바깥쪽도 뒤바뀐다
        var edges = new List<(Vector2 Start, Vector2 End)>();
        Vector2 At(Vector2 p) => Vector2.Transform(p, transform);

        SvgTessellator.Fill(path, evenOdd,
            (a, b, c, d) => _quads.Add(new SvgQuad(At(a), At(b), At(c), At(d), color, false)),
            (a, b) =>
            {
                if (Vector2.DistanceSquared(a, b) > 0.00000001f) edges.Add(mirrored ? (At(b), At(a)) : (At(a), At(b)));
            });
        foreach (var (start, end) in edges) _quads.Add(new SvgQuad(start, end, end, start, color, true)); // 채움 위에 온다
    }

    private static List<SvgPath.Contour> ReadShape(XElement element)
    {
        float Length(string attribute) => ReadLength((string)element.Attribute(attribute) ?? "0");
        var name = element.Name.LocalName;
        switch (name)
        {
            case "path":
                return SvgPath.Parse((string)element.Attribute("d") ?? "", Tolerance);
            case "polygon":
            case "polyline":
                return new List<SvgPath.Contour> { new(ReadPoints((string)element.Attribute("points"), name == "polygon"), name == "polygon") };
            case "line":
                return new List<SvgPath.Contour> { new(new List<Vector2> { new(Length("x1"), Length("y1")), new(Length("x2"), Length("y2")) }, false) };
            case "rect":
                float x = Length("x"), y = Length("y"), right = x + Length("width"), bottom = y + Length("height");
                return new List<SvgPath.Contour> { new(new List<Vector2> { new(x, y), new(right, y), new(right, bottom), new(x, bottom) }, true) };
            case "circle":
                return Ellipse(new Vector2(Length("cx"), Length("cy")), Length("r"), Length("r"));
            case "ellipse":
                return Ellipse(new Vector2(Length("cx"), Length("cy")), Length("rx"), Length("ry"));
            default:
                throw new NotSupportedException($"Unsupported SVG element '{name}'.");
        }
    }

    private static List<Vector2> ReadPoints(string value, bool closed)
    {
        var numbers = SvgPath.ReadNumbers(value);
        if (numbers.Length < 2 || numbers.Length % 2 != 0) throw new InvalidDataException("Invalid SVG polygon or polyline coordinates.");
        var points = new List<Vector2>(numbers.Length / 2);
        for (var i = 0; i < numbers.Length; i += 2)
        {
            var point = new Vector2(numbers[i], numbers[i + 1]);
            if (points.Count == 0 || points[^1] != point) points.Add(point);
        }
        if (closed && points.Count > 1 && points[0] == points[^1]) points.RemoveAt(points.Count - 1);
        return points;
    }

    private static List<SvgPath.Contour> Ellipse(Vector2 center, float rx, float ry)
    {
        if (rx <= 0f || ry <= 0f) return new List<SvgPath.Contour>();
        Vector2 At(float dx, float dy) => center + new Vector2(dx * rx, dy * ry);
        const float t = CircleTangent;
        var points = new List<Vector2> { At(1f, 0f) };
        SvgPath.AddCurve(points, points[^1], At(1f, t), At(t, 1f), At(0f, 1f), Tolerance);
        SvgPath.AddCurve(points, points[^1], At(-t, 1f), At(-1f, t), At(-1f, 0f), Tolerance);
        SvgPath.AddCurve(points, points[^1], At(-1f, -t), At(-t, -1f), At(0f, -1f), Tolerance);
        SvgPath.AddCurve(points, points[^1], At(t, -1f), At(1f, -t), points[0], Tolerance);
        points.RemoveAt(points.Count - 1);
        return new List<SvgPath.Contour> { new(points, true) };
    }

    private static Matrix3x2 ReadTransform(string value)
    {
        var matrix = Matrix3x2.Identity;
        foreach (Match transform in Transforms.Matches(value ?? ""))
        {
            var args = SvgPath.ReadNumbers(transform.Groups[2].Value);
            var next = transform.Groups[1].Value switch
            {
                "translate" when args.Length is 1 or 2 => Matrix3x2.CreateTranslation(args[0], args.Length == 2 ? args[1] : 0f),
                "rotate" when args.Length == 1 => Matrix3x2.CreateRotation(args[0] * MathF.PI / 180f),
                "rotate" when args.Length == 3 => Matrix3x2.CreateRotation(args[0] * MathF.PI / 180f, new Vector2(args[1], args[2])),
                "scale" when args.Length is 1 or 2 => Matrix3x2.CreateScale(args[0], args.Length == 2 ? args[1] : args[0]),
                "matrix" when args.Length == 6 => new Matrix3x2(args[0], args[1], args[2], args[3], args[4], args[5]),
                _ => throw new NotSupportedException($"Unsupported SVG transform '{transform.Value}'."),
            };
            matrix = next * matrix;
        }
        return matrix;
    }

    private static float ReadLength(string value)
    {
        value = value.Trim();
        return SvgPath.Number(value.EndsWith("px", StringComparison.OrdinalIgnoreCase) ? value[..^2] : value);
    }

    private static float ReadOpacity(Dictionary<string, string> style, string property)
    {
        var value = style.GetValueOrDefault(property, "1").Trim();
        var opacity = value.EndsWith('%') ? SvgPath.Number(value[..^1]) * 0.01f : SvgPath.Number(value);
        return Math.Clamp(opacity, 0f, 1f);
    }

    private SvgColor ReadColor(string paint, float opacity)
    {
        paint = paint.Trim();
        if (opacity <= 0f || paint.Equals("none", StringComparison.OrdinalIgnoreCase)) return default;
        var server = PaintServer.Match(paint);
        var color = server.Success ? Average(server.Groups[1].Value) : ParseColor(paint);
        return color with { A = (byte)Math.Round(color.A * opacity) };
    }

    private static SvgColor ParseColor(string paint)
    {
        if (paint.StartsWith('#'))
        {
            var hex = paint[1..];
            if (hex.Length is 3 or 4) hex = string.Concat(hex.Select(c => new string(c, 2)));
            if (hex.Length is 6 or 8 && uint.TryParse(hex, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var rgba))
            {
                if (hex.Length == 6) rgba = (rgba << 8) | 255u;
                return new SvgColor((byte)(rgba >> 24), (byte)(rgba >> 16), (byte)(rgba >> 8), (byte)rgba);
            }
        }
        else if ((paint.StartsWith("rgb(", StringComparison.OrdinalIgnoreCase) || paint.StartsWith("rgba(", StringComparison.OrdinalIgnoreCase)) && !paint.Contains('%'))
        {
            var channels = SvgPath.ReadNumbers(paint);
            if (channels.Length is 3 or 4)
                return new SvgColor(Channel(channels[0]), Channel(channels[1]), Channel(channels[2]), channels.Length == 4 ? Channel(channels[3] * 255f) : (byte)255);
        }
        else
        {
            var named = System.Drawing.Color.FromName(paint);
            if (named.IsKnownColor && !named.IsSystemColor) return new SvgColor(named.R, named.G, named.B, named.A);
        }
        throw new NotSupportedException($"Unsupported SVG paint '{paint}'.");
    }

    private static byte Channel(float value) => (byte)Math.Round(Math.Clamp(value, 0f, 255f));

    // 그라디언트는 stop 색들, 패턴은 그 안의 채움 색들의 평균. 게임에 있는 UI 셰이더는 단색만 그린다.
    private SvgColor Average(string id)
    {
        if (!_averages.TryGetValue(id, out var average))
        {
            _averages[id] = null; // 자기를 가리키는 정의가 있어도 끝나게 한다
            var colors = _byId.TryGetValue(id, out var server) ? PaintColors(server).ToList() : new List<SvgColor>();
            if (colors.Count > 0)
                average = new SvgColor(Channel((float)colors.Average(c => c.R)), Channel((float)colors.Average(c => c.G)),
                    Channel((float)colors.Average(c => c.B)), Channel((float)colors.Average(c => c.A)));
            _averages[id] = average;
        }
        return average ?? throw new NotSupportedException($"No usable SVG paint definition '#{id}'.");
    }

    private IEnumerable<SvgColor> PaintColors(XElement server)
    {
        if (server.Name.LocalName == "pattern")
        {
            foreach (var shape in server.Descendants().Where(e => !e.HasElements && !NotDrawn.Contains(e.Name.LocalName)))
            {
                var style = StyleOf(shape, new Dictionary<string, string>());
                var fill = ReadColor(style.GetValueOrDefault("fill", "black"), ReadOpacity(style, "fill-opacity"));
                if (fill.A != 0) yield return fill;
            }
            yield break;
        }

        // stop 은 href 로 이어진 다른 그라디언트에 있을 수 있다.
        var seen = new HashSet<XElement>();
        while (server != null && seen.Add(server))
        {
            var stops = server.Elements().Where(e => e.Name.LocalName == "stop").ToList();
            foreach (var stop in stops)
            {
                var style = StyleOf(stop, new Dictionary<string, string>());
                var color = ParseColor(style.GetValueOrDefault("stop-color", "black"));
                yield return color with { A = Channel(color.A * ReadOpacity(style, "stop-opacity")) };
            }
            if (stops.Count > 0) yield break;
            var href = (string)server.Attributes().FirstOrDefault(a => a.Name.LocalName == "href");
            server = href != null && href.StartsWith('#') ? _byId.GetValueOrDefault(href[1..]) : null;
        }
    }
}

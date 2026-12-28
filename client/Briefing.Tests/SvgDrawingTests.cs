using System.IO;
using System.Linq;
using System.Numerics;
using Briefing.Core.Map.Svg;

namespace Briefing.Tests;

// 층 SVG 를 색칠한 사각형 조각으로 바꾸는 일. 조각 모양 대신 어느 점이 무슨 색인지로 본다.
public class SvgDrawingTests
{
    private static SvgDrawing Load(string body, string viewBox = "0 0 100 100") =>
        SvgDrawing.Parse($"<svg xmlns=\"http://www.w3.org/2000/svg\" xmlns:xlink=\"http://www.w3.org/1999/xlink\" viewBox=\"{viewBox}\">{body}</svg>");

    // 그 점을 덮는 마지막(맨 위) 조각의 색. 부드러운 가장자리는 세지 않는다. 없으면 null.
    private static string At(SvgDrawing drawing, float x, float y)
    {
        string found = null;
        foreach (var q in drawing.Quads)
        {
            if (q.Edge || !Inside(new Vector2(x, y), q.A, q.B, q.C, q.D)) continue;
            found = $"{q.Color.R:x2}{q.Color.G:x2}{q.Color.B:x2}{q.Color.A:x2}";
        }
        return found;
    }

    private static bool Inside(Vector2 p, params Vector2[] corners)
    {
        bool plus = false, minus = false;
        for (var i = 0; i < corners.Length; i++)
        {
            var a = corners[i];
            var b = corners[(i + 1) % corners.Length];
            var cross = (b.X - a.X) * (p.Y - a.Y) - (b.Y - a.Y) * (p.X - a.X);
            plus |= cross > 0;
            minus |= cross < 0;
        }
        return !(plus && minus);
    }

    [Fact]
    public void Reads_the_view_box()
    {
        var d = Load("<rect width='1' height='1'/>", "5 6 70.5 80");
        Assert.Equal((5f, 6f, 70.5f, 80f), (d.X, d.Y, d.Width, d.Height));
    }

    [Theory]
    [InlineData("<svg/>")]
    [InlineData("<svg viewBox='0 0 0 10'/>")]
    [InlineData("<html viewBox='0 0 10 10'/>")]
    public void Rejects_a_document_without_a_usable_view_box(string text) =>
        Assert.Throws<InvalidDataException>(() => SvgDrawing.Parse(text));

    [Fact]
    public void Ignores_a_byte_order_mark() =>
        Assert.NotEmpty(SvgDrawing.Parse("\uFEFF<svg viewBox='0 0 10 10'><rect width='5' height='5'/></svg>").Quads);

    [Fact]
    public void Fills_basic_shapes_in_document_order()
    {
        var d = Load("<rect x='10' y='10' width='40' height='40' fill='#f00'/><circle cx='50' cy='50' r='10' fill='#00ff00'/>" +
                     "<polygon points='80,80 90,80 90,90 80,90' fill='gold'/>");
        Assert.Equal("ff0000ff", At(d, 20, 20));
        Assert.Equal("00ff00ff", At(d, 45, 48)); // 원이 사각형 위에 온다
        Assert.Equal("ffd700ff", At(d, 85, 85));
        Assert.Null(At(d, 5, 5));
        Assert.Null(At(d, 59, 59)); // 원의 바깥 모서리
    }

    [Fact]
    public void Path_commands_keep_the_current_point()
    {
        // 상대·절대, 이어지는 숫자 쌍, 닫은 뒤 이어 그리기
        var d = Load("<path d='M10,10h20v20H10Z M50 10 l20 0 0 20-20 0z m0 40 h10 v10 h-10z'/>");
        Assert.Equal("000000ff", At(d, 20, 20));
        Assert.Equal("000000ff", At(d, 60, 20));
        Assert.Equal("000000ff", At(d, 55, 55));
        Assert.Null(At(d, 40, 20));
    }

    [Fact]
    public void Curves_are_flattened()
    {
        var d = Load("<path d='M10 50 C10 10 90 10 90 50 Z' fill='red'/><path d='M10 90 Q50 50 90 90 Z' fill='blue'/>");
        Assert.Equal("ff0000ff", At(d, 50, 22)); // 꼭대기는 y = 20
        Assert.Null(At(d, 50, 18));
        Assert.Equal("0000ffff", At(d, 50, 72)); // 꼭대기는 y = 70
        Assert.Null(At(d, 50, 68));
    }

    [Fact]
    public void Fill_rule_decides_holes()
    {
        const string nested = "d='M0 0H60V60H0Z M20 20H40V40H20Z'";
        Assert.Equal("000000ff", At(Load($"<path {nested}/>"), 30, 30));
        Assert.Null(At(Load($"<path fill-rule='evenodd' {nested}/>"), 30, 30));
    }

    [Fact]
    public void Style_beats_class_and_class_beats_attribute()
    {
        var d = Load("<style>.a, .b { fill: #00ff00; } .b { fill: blue }</style>" +
                     "<rect width='10' height='10' fill='red' class='a'/><rect x='20' width='10' height='10' class='b a'/>" +
                     "<rect x='40' width='10' height='10' class='a' style='fill: #123456;'/>");
        Assert.Equal("00ff00ff", At(d, 5, 5));
        Assert.Equal("0000ffff", At(d, 25, 5)); // 같은 세기면 나중 규칙
        Assert.Equal("123456ff", At(d, 45, 5));
    }

    [Fact]
    public void Groups_pass_on_style_transform_and_opacity()
    {
        var d = Load("<g fill='red' opacity='.5' transform='translate(50 50) rotate(90)'><rect width='20' height='10' fill-opacity='.5'/></g>");
        Assert.Equal("ff000040", At(d, 45, 60)); // 90도 돌아 왼쪽 아래로 눕는다
        Assert.Null(At(d, 60, 55));
    }

    [Fact]
    public void Strokes_follow_width_and_dashes()
    {
        var d = Load("<line x1='0' y1='10' x2='100' y2='10' stroke='red' stroke-width='4px'/>" +
                     "<polyline points='0,50 100,50' fill='none' stroke='blue' stroke-width='4' stroke-dasharray='10'/>");
        Assert.Equal("ff0000ff", At(d, 50, 11.5f));
        Assert.Null(At(d, 50, 12.5f));
        Assert.Equal("0000ffff", At(d, 5, 50));
        Assert.Null(At(d, 15, 50));
        Assert.Equal("0000ffff", At(d, 25, 50));
    }

    // 셰이더 없이는 그라디언트를 못 그리므로 평균색 하나로 칠한다. 색은 xlink:href 로 이어진 정의에 있다.
    [Fact]
    public void Gradients_become_their_average_color()
    {
        var d = Load("<defs><linearGradient id='base'><stop offset='0' style='stop-color:#000000;stop-opacity:1'/>" +
                     "<stop offset='1' stop-color='#ffffff' stop-opacity='0'/></linearGradient>" +
                     "<linearGradient id='use' xlink:href='#base' x1='1'/></defs><rect width='10' height='10' style='fill:url(#use)'/>");
        Assert.Equal("80808080", At(d, 5, 5));
        Assert.Empty(d.Skipped);
    }

    [Fact]
    public void Patterns_become_the_average_of_their_fills()
    {
        var d = Load("<defs><pattern id='p'><rect width='9' height='9' style='fill: none;'/><g><polygon points='0 0 1 0 1 1' style='fill: red;'/>" +
                     "<polygon points='0 0 1 0 1 1' style='fill: #fcc;'/></g></pattern></defs><rect width='10' height='10' fill='url(#p)'/>");
        Assert.Equal("ff6666ff", At(d, 5, 5));
    }

    // 모드 맵은 우리가 못 읽는 것을 쓸 수 있다. 그 도형만 빠지고 나머지는 그려야 한다.
    [Fact]
    public void Skips_only_what_it_cannot_read()
    {
        var d = Load("<style>#id { fill: red }</style><text>hi</text><path d='M0 0 A5 5 0 0 1 9 9'/><rect width='10' height='10' fill='url(#gone)'/>" +
                     "<rect x='20' width='10' height='10' transform='skewX(3)'/><rect x='40' width='10' height='10' fill='red'/>");
        Assert.Equal("ff0000ff", At(d, 45, 5));
        Assert.Null(At(d, 25, 5));
        Assert.Equal(5, d.Skipped.Count);
    }

    [Fact]
    public void Repeated_problems_are_reported_once() =>
        Assert.Single(Load("<text/><text/><rect width='1' height='1'/>").Skipped);

    [Fact]
    public void Hidden_shapes_make_no_quads() =>
        Assert.Empty(Load("<rect width='9' height='9' display='none'/><rect width='9' height='9' opacity='0'/><rect width='9' height='9' fill='none'/>").Quads);

    // 가장자리는 A→B 의 왼쪽이 도형 바깥이어야 밖으로 번진다. 뒤집힌 변환에서도 같아야 한다.
    [Theory]
    [InlineData("")]
    [InlineData("transform='matrix(-1 0 0 1 100 0)'")]
    public void Soft_edges_face_outward(string transform)
    {
        var d = Load($"<rect x='40' y='40' width='20' height='20' {transform}/>");
        var edges = d.Quads.Where(q => q.Edge).ToList();
        Assert.Equal(4, edges.Count);
        foreach (var e in edges)
        {
            var along = Vector2.Normalize(e.B - e.A);
            var outside = (e.A + e.B) / 2 + new Vector2(along.Y, -along.X);
            Assert.Null(At(d, outside.X, outside.Y));
        }
    }
}

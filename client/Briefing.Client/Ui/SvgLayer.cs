using System;
using System.Collections.Generic;
using System.Diagnostics;
using Briefing.Core.Map.Svg;
using UnityEngine;

namespace Briefing.Ui;

// 지도 한 층. SvgDrawing 을 메시 여러 개로 나눠 그린다. 붙은 RectTransform 에 viewBox 를 꽉 차게 늘인다(웹과 같다).
// 가장자리는 화면에서 1픽셀 폭으로 옅어지는 띠를 둘러 매끄럽게 한다. 확대하면 폭이 달라지므로 확대가 멈춘 뒤 다시 맞춘다.
// SPT-DynamicMaps 5.0 의 SvgMapRenderer 를 바탕으로 했다(MIT, THIRD_PARTY_NOTICES.md).
internal sealed class SvgLayer : MonoBehaviour
{
    public SvgLayer(IntPtr pointer) : base(pointer) { }

    private const int QuadsPerMesh = 4096;       // 메시 하나의 꼭짓점이 65,535 를 넘지 않게
    private const float EdgeSettleSeconds = 0.1f; // 확대가 이만큼 멈춰 있으면 띠를 다시 맞춘다
    private const float EdgeTolerance = 0.125f;   // 폭이 이 비율보다 덜 달라졌으면 그대로 둔다

    private sealed class Part
    {
        internal SvgMeshGraphic Graphic;
        internal Mesh Mesh;
        internal Vector3[] Positions;
        internal List<(int Vertex, Vector3 Outward)> Edges;
        internal float EdgeWidth;
    }

    private readonly List<Part> _parts = new List<Part>();
    private RectTransform _holder; // viewBox 크기 그대로이고 localScale 로 칸에 맞춘다
    private Color _tint = Color.white;
    private float _seenWidth;
    private float _seenAt;

    internal bool HasDrawing => _parts.Count > 0;

    internal static SvgLayer Create(Transform parent, string name)
    {
        var rt = UiKit.NewRect(name);
        rt.gameObject.layer = parent.gameObject.layer;
        rt.SetParent(parent, false);
        // 자기 Canvas 가 있으면 지도를 끌거나 마커가 바뀔 때 이 많은 꼭짓점을 다시 모으지 않는다.
        rt.gameObject.AddComponent<Canvas>();
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
        return rt.gameObject.AddComponent<SvgLayer>();
    }

    // 도중에 실패하면 반쯤 그린 것을 지우고 예외를 그대로 던진다.
    internal void SetDrawing(SvgDrawing drawing)
    {
        Clear();
        try { Build(drawing); }
        catch
        {
            Clear();
            throw;
        }
    }

    private void Build(SvgDrawing drawing)
    {
        var sw = Stopwatch.StartNew();
        _holder = UiKit.NewRect("Svg");
        _holder.gameObject.layer = gameObject.layer;
        _holder.SetParent(transform, false);
        _holder.anchorMin = _holder.anchorMax = _holder.pivot = new Vector2(0f, 1f);
        _holder.anchoredPosition = Vector2.zero;
        _holder.sizeDelta = new Vector2(drawing.Width, drawing.Height);
        FitHolder();

        var soft = Plugin.SmoothMapEdges.Value;
        var width = _seenWidth = EdgeWidth();
        var quads = new List<SvgQuad>(QuadsPerMesh);
        foreach (var quad in drawing.Quads)
        {
            if (quad.Edge && !soft) continue;
            quads.Add(quad);
            if (quads.Count == QuadsPerMesh) AddPart(drawing, quads, width);
        }
        if (quads.Count > 0) AddPart(drawing, quads, width);
        Log.Info($"map layer {name}: {_parts.Count} mesh(es) in {sw.ElapsedMilliseconds} ms");
    }

    internal void SetTint(Color tint)
    {
        _tint = tint;
        foreach (var part in _parts) part.Graphic.color = tint;
    }

    // 메시는 GameObject 와 함께 지워지지 않으므로 따로 지운다.
    internal void Clear()
    {
        foreach (var part in _parts) if (part.Mesh != null) Destroy(part.Mesh);
        _parts.Clear();
        if (_holder != null) Destroy(_holder.gameObject);
        _holder = null;
    }

    private void OnDestroy() => UiKit.Guard("map layer cleanup", Clear);

    private void OnRectTransformDimensionsChange()
    {
        if (_holder != null) UiKit.Guard("map layer fit", FitHolder);
    }

    private void FitHolder()
    {
        var size = ((RectTransform)transform).rect.size;
        var box = _holder.sizeDelta;
        _holder.localScale = new Vector3(size.x / box.x, size.y / box.y, 1f);
    }

    // quads 를 메시 하나로 만들고 비운다.
    private void AddPart(SvgDrawing drawing, List<SvgQuad> quads, float edgeWidth)
    {
        var positions = new Vector3[quads.Count * 4];
        var colors = new Color32[quads.Count * 4];
        var triangles = new int[quads.Count * 6];
        var edges = new List<(int, Vector3)>();
        Vector3 At(System.Numerics.Vector2 p) => new Vector3(p.X - drawing.X, drawing.Y - p.Y);
        for (var i = 0; i < quads.Count; i++)
        {
            var q = quads[i];
            var v = i * 4;
            positions[v] = At(q.A);
            positions[v + 1] = At(q.B);
            positions[v + 2] = At(q.C);
            positions[v + 3] = At(q.D);
            var color = new Color32(q.Color.R, q.Color.G, q.Color.B, q.Color.A);
            colors[v] = colors[v + 1] = colors[v + 2] = colors[v + 3] = color;
            if (q.Edge)
            {
                // C, D 는 각각 B, A 자리에서 시작해 바깥으로 밀려나며 투명해진다.
                colors[v + 2].a = colors[v + 3].a = 0;
                var along = positions[v + 1] - positions[v];
                edges.Add((v, new Vector3(-along.y, along.x).normalized));
            }
            var t = i * 6;
            triangles[t] = v;
            triangles[t + 1] = v + 1;
            triangles[t + 2] = v + 2;
            triangles[t + 3] = v;
            triangles[t + 4] = v + 2;
            triangles[t + 5] = v + 3;
        }
        quads.Clear();

        var part = new Part { Positions = positions, Edges = edges };
        PushEdges(part, edgeWidth);
        // 꺼 둔 층의 메시는 게임이 보기에 아무도 안 쓰는 것이라 정리 대상이 된다.
        part.Mesh = new Mesh { hideFlags = HideFlags.DontUnloadUnusedAsset };
        part.Mesh.vertices = positions;
        part.Mesh.colors32 = colors;
        part.Mesh.uv = new Vector2[positions.Length];
        part.Mesh.triangles = triangles; // 이때 bounds 도 계산된다
        _parts.Add(part);

        var rt = UiKit.NewRect("Mesh");
        rt.gameObject.layer = gameObject.layer;
        rt.SetParent(_holder, false);
        rt.pivot = new Vector2(0f, 1f); // 꼭짓점의 원점이 왼쪽 위다
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
        part.Graphic = rt.gameObject.AddComponent<SvgMeshGraphic>();
        part.Graphic.raycastTarget = false;
        part.Graphic.color = _tint;
        part.Graphic.SetMesh(part.Mesh);
    }

    private static void PushEdges(Part part, float width)
    {
        var p = part.Positions;
        foreach (var (v, outward) in part.Edges)
        {
            p[v + 2] = p[v + 1] + outward * width;
            p[v + 3] = p[v] + outward * width;
        }
        part.EdgeWidth = width;
    }

    private void Update()
    {
        if (_holder == null || _parts.Count == 0) return;
        try { UpdateEdges(); }
        catch (Exception e)
        {
            enabled = false; // 매 프레임 같은 오류를 남기지 않는다. 그림은 그대로 보인다
            Log.Error($"briefing map edges failed: {e}");
        }
    }

    // 끊기지 않게 한 프레임에 메시 하나씩만 고친다.
    private void UpdateEdges()
    {
        var width = EdgeWidth();
        var now = Time.unscaledTime;
        if (Mathf.Abs(width - _seenWidth) > _seenWidth * 0.005f)
        {
            _seenWidth = width;
            _seenAt = now;
            return;
        }
        if (now - _seenAt < EdgeSettleSeconds) return;
        foreach (var part in _parts)
        {
            if (part.Edges.Count == 0 || Mathf.Abs(width - part.EdgeWidth) <= part.EdgeWidth * EdgeTolerance) continue;
            PushEdges(part, width);
            part.Mesh.vertices = part.Positions;
            part.Mesh.RecalculateBounds();
            part.Graphic.SetVerticesDirty();
            return;
        }
    }

    // 화면 1픽셀이 viewBox 단위로 얼마인지. 화면에 놓이기 전이라 잴 수 없으면 1.
    private float EdgeWidth()
    {
        var canvas = _holder.GetComponentInParent<Canvas>();
        if (canvas == null) return 1f;
        canvas = canvas.rootCanvas;
        var cam = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
        var units = _holder.sizeDelta.x;
        var from = RectTransformUtility.WorldToScreenPoint(cam, _holder.TransformPoint(Vector3.zero));
        var to = RectTransformUtility.WorldToScreenPoint(cam, _holder.TransformPoint(new Vector3(units, 0f)));
        var pixels = (to - from).magnitude;
        return pixels > 0.01f && float.IsFinite(pixels) ? Mathf.Clamp(units / pixels, 0.001f, 8f) : 1f;
    }
}

using System;
using UnityEngine;
using UnityEngine.UI;

namespace Briefing.Ui;

// 미리 만든 메시를 그대로 그린다. VertexHelper 로 다시 채우지 않아 꼭짓점이 많아도 색만 바꿀 때 가볍다.
// SPT-DynamicMaps 5.0 의 SvgMeshGraphic 과 같은 방식이다(MIT, THIRD_PARTY_NOTICES.md).
internal sealed class SvgMeshGraphic : MaskableGraphic
{
    public SvgMeshGraphic(IntPtr pointer) : base(pointer) { }

    private Mesh _mesh;

    internal void SetMesh(Mesh mesh)
    {
        _mesh = mesh;
        SetVerticesDirty();
    }

    public override void UpdateGeometry()
    {
        if (_mesh == null) return;
        canvasRenderer.SetMesh(_mesh);
        canvasRenderer.SetColor(color); // 메시의 색에 곱해진다
    }
}

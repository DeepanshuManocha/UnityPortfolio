using UnityEngine;
using UnityEngine.UI;

/// <summary>Tint an existing sliced image without an additional texture or material.</summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Image))]
public sealed class UIHorizontalGradient : BaseMeshEffect
{
    [SerializeField] private Color left = Color.white;
    [SerializeField] private Color right = Color.white;

    public override void ModifyMesh(VertexHelper mesh)
    {
        if (!IsActive()) return;
        Rect bounds = graphic.rectTransform.rect;
        UIVertex vertex = default;
        for (int i = 0; i < mesh.currentVertCount; ++i)
        {
            mesh.PopulateUIVertex(ref vertex, i);
            float t = Mathf.InverseLerp(bounds.xMin, bounds.xMax, vertex.position.x);
            vertex.color = (Color)vertex.color * Color.Lerp(left, right, t);
            mesh.SetUIVertex(vertex, i);
        }
    }
}

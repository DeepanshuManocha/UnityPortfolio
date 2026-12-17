using UnityEngine;
using UnityEngine.UI;

/// <summary>The card artwork scales with the RectTransform. Badges and text are separate, editable UI children.</summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(CanvasRenderer))]
public sealed class CareerMilestonePanel : MaskableGraphic
{
    [SerializeField] private Color headerTop = new Color32(114, 64, 206, 255);
    [SerializeField] private Color headerBottom = new Color32(70, 28, 144, 255);
    [SerializeField, Min(1)] private float headerHeight = 110f;

    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        Rect r = rectTransform.rect;
        if (r.width < 8 || r.height < 8) return;

        float radius = Mathf.Min(14f, Mathf.Min(r.width, r.height) * 0.2f);
        float seam = r.yMax - Mathf.Clamp(headerHeight, radius + 1, r.height - radius);
        Rounded(mesh, r, radius, radius, color, color);
        var band = Rect.MinMaxRect(r.xMin + 1, seam, r.xMax - 1, r.yMax - 1);
        Rounded(mesh, band, radius - 1, 0, headerTop, headerBottom);

        var ink = Color.Lerp(headerTop, headerBottom, 0.45f);
        Rounded(mesh, new Rect(r.center.x - 23, seam - 25, 46, 2.6f), 1.3f, 1.3f, ink, ink);
        for (int i = -2; i <= 2; ++i)
            Rounded(mesh, new Rect(r.center.x + 16.5f * i - 3.5f, r.yMin + 31, 7, 7), 3.5f, 3.5f, headerTop, headerBottom);
    }

    // Clockwise corner arcs around a convex fill. Vertex colours give the band its gradient.
    private static void Rounded(VertexHelper mesh, Rect rect, float top, float bottom, Color a, Color b)
    {
        int first = mesh.currentVertCount;
        mesh.AddVert(rect.center, Color.Lerp(a, b, 0.5f), Vector2.zero);
        for (int corner = 0; corner < 4; ++corner)
        {
            float radius = corner == 0 || corner == 3 ? top : bottom;
            int steps = radius > 4 ? 7 : 3;
            Vector2 centre = new Vector2(corner < 2 ? rect.xMax - radius : rect.xMin + radius,
                corner == 0 || corner == 3 ? rect.yMax - radius : rect.yMin + radius);
            for (int j = 0; j <= (radius > 0 ? steps : 0); ++j)
            {
                float angle = (corner + (float)j / steps) * (Mathf.PI * 0.5f);
                Vector2 p = centre + new Vector2(Mathf.Sin(angle), Mathf.Cos(angle)) * radius;
                Color tint = Color.Lerp(a, b, (rect.yMax - p.y) / rect.height);
                int index = mesh.currentVertCount;
                mesh.AddVert(p, tint, Vector2.zero);
                if (index > first + 1) mesh.AddTriangle(first, index - 1, index);
            }
        }
        mesh.AddTriangle(first, mesh.currentVertCount - 1, first + 1);
    }
}

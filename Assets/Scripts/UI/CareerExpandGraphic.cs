using UnityEngine;
using UnityEngine.UI;

/// <summary>The Expand pill, glow and arrows share the standard UI material and one raycast target.</summary>
[DisallowMultipleComponent, RequireComponent(typeof(CanvasRenderer))]
public sealed class CareerExpandGraphic : MaskableGraphic
{
    [SerializeField] private Color violet = new Color32(160, 135, 255, 255);
    [SerializeField] private Color cyan = new Color32(80, 229, 245, 255);
    [SerializeField, Min(1f)] private float stroke = 3f;

    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        Rect rect = rectTransform.rect;
        if (rect.height < 8f || rect.width < rect.height) return;

        float radius = rect.height * 0.5f;
        float inner = radius - Mathf.Min(stroke, radius * 0.5f);
        const int segments = 18;
        const int stride = 6;
        const int count = (segments + 1) * 2;
        Color left = new Color32(32, 27, 62, 255);
        Color right = new Color32(16, 29, 54, 255);
        Vector2 uv = Vector2.zero;
        mesh.AddVert(rect.center, Color.Lerp(left, right, 0.5f) * color, uv);

        // Sweep both end caps clockwise. The connecting edges form the straight sides.
        for (int i = 0; i < count; ++i)
        {
            bool start = i <= segments;
            float angle = (start ? i : i - 1) * Mathf.PI / segments;
            Vector2 normal = new Vector2(Mathf.Sin(angle), Mathf.Cos(angle));
            Vector2 centre = rect.center + Vector2.right * ((start ? 1f : -1f) * (rect.width * 0.5f - radius));
            float t = (centre.x + normal.x * radius - rect.xMin) / rect.width;
            Color fill = Color.Lerp(left, right, t) * color;
            Color edge = Color.Lerp(violet, cyan, t) * color;
            Color glow = Color.Lerp(edge, new Color32(92, 112, 255, 255), 0.55f);
            glow.a = 0.07f * color.a;
            mesh.AddVert(centre + normal * (inner - 0.5f), fill, uv);
            mesh.AddVert(centre + normal * (inner + 0.5f), edge, uv);
            mesh.AddVert(centre + normal * (radius - 0.5f), edge, uv);
            mesh.AddVert(centre + normal * (radius + 0.5f), glow, uv);
            glow.a *= 0.22f;
            mesh.AddVert(centre + normal * (radius * 1.2f), glow, uv);
            glow.a = 0;
            mesh.AddVert(centre + normal * (radius * 1.48f), glow, uv);
        }

        for (int i = 0; i < count; ++i)
        {
            int a = 1 + i * stride;
            int b = 1 + (i + 1) % count * stride;
            mesh.AddTriangle(0, a, b);
            for (int k = 0; k < stride - 1; ++k)
            {
                mesh.AddTriangle(a + k, a + k + 1, b + k + 1);
                mesh.AddTriangle(a + k, b + k + 1, b + k);
            }
        }

        // Opposite arrows in a 24-unit icon, aligned to the right of the TMP label.
        Vector2 origin = new Vector2(rect.xMax - 1.28f * radius, rect.center.y);
        float unit = rect.height / 48f;
        Arrow(mesh, origin, unit, cyan * color);
        Arrow(mesh, origin, -unit, cyan * color);
    }

    private static void Arrow(VertexHelper mesh, Vector2 origin, float unit, Color tint)
    {
        int first = mesh.currentVertCount;
        void Point(float x, float y) => mesh.AddVert(origin + new Vector2(x, y) * unit, tint, Vector2.zero);

        Point(1, 9); Point(9, 9); Point(9, 1); Point(6.8f, 1);
        Point(6.8f, 6.8f); Point(1, 6.8f);
        mesh.AddTriangle(first, first + 1, first + 4);
        mesh.AddTriangle(first, first + 4, first + 5);
        mesh.AddTriangle(first + 1, first + 2, first + 3);
        mesh.AddTriangle(first + 1, first + 3, first + 4);
        Point(0.4f, 2.6f); Point(6.8f, 9); Point(9, 6.8f); Point(2.6f, 0.4f);
        mesh.AddTriangle(first + 6, first + 7, first + 8);
        mesh.AddTriangle(first + 6, first + 8, first + 9);
    }
}

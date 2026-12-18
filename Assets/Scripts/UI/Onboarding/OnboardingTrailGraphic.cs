using UnityEngine;
using UnityEngine.UI;

/// <summary>Draws the dotted route and the short-lived chapter trail with the standard UI material.</summary>
[DisallowMultipleComponent, RequireComponent(typeof(CanvasRenderer))]
public sealed class OnboardingTrailGraphic : MaskableGraphic
{
    public enum Style { Lightning, TwinSlash, Comet, None }

    // The chapter roll prototype uses a 704px viewport mapped to a 1920-wide canvas.
    internal const float ReferencePixel = 1920f / 704f;
    [SerializeField] private bool drawRoute;
    private Vector2 _start, _end;
    private float _progress, _tail, _opacity, _age, _travel, _linger;
    private Color _primary, _secondary;
    private Style _style = Style.None;

    protected override void OnEnable()
    {
        base.OnEnable();
        raycastTarget = false;
    }

    protected override void OnDisable()
    {
        _style = Style.None;
        base.OnDisable();
    }

    public void RenderTrail(Vector2 start, Vector2 end, float progress, float age, float travel, float linger,
        Color primary, Color secondary, Style style)
    {
        if (style == Style.None || age <= 0f || age >= travel + linger || Mathf.Approximately(start.x, end.x))
        {
            ClearTrail();
            return;
        }

        _start = start;
        _end = end;
        _progress = progress;
        _age = age;
        _travel = travel;
        _linger = linger;
        float retract = travel * (269f / 560f);
        _tail = Mathf.SmoothStep(0f, 1f, (age - retract) / (travel + linger - retract));
        _opacity = Mathf.SmoothStep(1f, 0f, (age - travel) / linger);
        _primary = primary;
        _secondary = secondary;
        _style = style;
        SetVerticesDirty();
    }

    public void ClearTrail()
    {
        if (_style == Style.None) return;
        _style = Style.None;
        SetVerticesDirty();
    }

    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        if (drawRoute)
        {
            Rect rect = rectTransform.rect;
            float left = rect.xMin + rect.width * .1f, right = rect.xMax - rect.width * .1f;
            for (float x = left; x < right; x += 8f * ReferencePixel)
                Quad(mesh, x, rect.center.y - ReferencePixel, Mathf.Min(2.8f * ReferencePixel, right - x),
                    2f * ReferencePixel, color);
            return;
        }
        if (_style == Style.None) return;

        float brightness = _opacity * Mathf.SmoothStep(0f, 1f, _age / .125f);
        DrawRibbon(mesh, _tail, brightness, 0);
        if (_style != Style.Comet) DrawRibbon(mesh, _tail, brightness, 1);
        DrawSparks(mesh);
    }

    internal static Vector2 GuidePath(Vector2 start, Vector2 end, float t) =>
        Vector2.Lerp(start, end, t) + Vector2.up * (20f * ReferencePixel * t * (1f - t));

    private void DrawRibbon(VertexHelper mesh, float tail, float brightness, int strand)
    {
        const int stride = 8, segments = 16;
        float side = strand == 0 ? -1f : 1f;
        // Flip the cross-section on the return journey to preserve triangle winding.
        float radius = Mathf.Sign(_end.x - _start.x) * ReferencePixel;
        Color tint = (strand == 0 ? _primary : _secondary) * color;

        // Fixed knots keep the electric forks still as the guide uncovers the path.
        int first = Mathf.FloorToInt(tail * segments);
        int last = Mathf.CeilToInt(_progress * segments);
        for (int i = first; i <= last; ++i)
        {
            float t = Mathf.Clamp((float)i / segments, tail, _progress);
            float u = Mathf.InverseLerp(tail, _progress, t);
            Vector2 p = GuidePath(_start, _end, t);
            float width = radius;
            if (_style == Style.Lightning)
            {
                p.y -= ReferencePixel * (side * 3f + 3.2f * Mathf.Sin(36f * t + 7f * strand)
                    + 2.8f * Mathf.Cos(13f * t + 4f * strand));
            }
            else if (_style == Style.TwinSlash)
            {
                p.y += ReferencePixel * side * (2f + 3f * Mathf.Sin(Mathf.PI * t));
                width *= 1.3f;
            }
            else
            {
                tint = Color.Lerp(_secondary, _primary, u) * color;
                width *= 1f + 1.6f * u;
            }

            float alpha = brightness * tint.a * Mathf.Min(1f, u / .26f);
            Color core = Color.Lerp(tint, Color.white, .75f);
            int b = mesh.currentVertCount;
            BandVertex(mesh, p, -6f * width, tint, 0f);
            BandVertex(mesh, p, -2.5f * width, tint, .24f * alpha);
            BandVertex(mesh, p, -.925f * width, tint, alpha);
            BandVertex(mesh, p, -.35f * width, core, alpha);
            BandVertex(mesh, p, .35f * width, core, alpha);
            BandVertex(mesh, p, .925f * width, tint, alpha);
            BandVertex(mesh, p, 2.5f * width, tint, .24f * alpha);
            BandVertex(mesh, p, 6f * width, tint, 0f);
            if (i == first) continue;
            for (int k = b; k < b + stride - 1; ++k)
            {
                mesh.AddTriangle(k - stride, k - stride + 1, k + 1);
                mesh.AddTriangle(k - stride, k + 1, k);
            }
        }
    }

    private static void BandVertex(VertexHelper mesh, Vector2 point, float offset, Color tint, float opacity)
    {
        point.y += offset;
        tint.a = opacity;
        mesh.AddVert(point, tint, Vector2.zero);
    }

    private void DrawSparks(VertexHelper mesh)
    {
        float direction = Mathf.Sign(_end.x - _start.x);
        const int count = 13;
        const float size = 2f * ReferencePixel;
        for (int i = 0; i < count; ++i)
        {
            float t = (i + .18f) / count, age = (_age - t * _travel) / _linger;
            if (age <= 0f || age >= 1f) continue;
            Vector2 p = GuidePath(_start, _end, Mathf.SmoothStep(0f, 1f, t));
            p.x -= ReferencePixel * direction * 10f * age;
            p.y -= ReferencePixel * (Mathf.Sin(7f * i) * (8f + 14f * age) - 5f * age);
            Color tint = Color.Lerp(i % 2 == 0 ? _primary : _secondary, Color.white, i % 2 == 0 ? .55f : .35f) * color;
            tint.a *= _opacity * Mathf.Sin(Mathf.PI * age);
            Quad(mesh, p.x, p.y - size, size, size, tint);
        }
    }

    private static void Quad(VertexHelper mesh, float x, float y, float width, float height, Color tint)
    {
        int b = mesh.currentVertCount;
        mesh.AddVert(new Vector2(x, y), tint, Vector2.zero);
        mesh.AddVert(new Vector2(x, y + height), tint, Vector2.zero);
        mesh.AddVert(new Vector2(x + width, y + height), tint, Vector2.zero);
        mesh.AddVert(new Vector2(x + width, y), tint, Vector2.zero);
        mesh.AddTriangle(b, b + 1, b + 2);
        mesh.AddTriangle(b, b + 2, b + 3);
    }
}

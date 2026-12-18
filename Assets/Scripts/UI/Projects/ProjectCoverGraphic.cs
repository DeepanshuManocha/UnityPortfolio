using UnityEngine;
using UnityEngine.Sprites;
using UnityEngine.UI;

/// <summary>Rounded, centre-cropped cover or label shade, both using the standard UI material.</summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(CanvasRenderer))]
public sealed class ProjectCoverGraphic : MaskableGraphic
{
    [SerializeField] private Sprite cover;
    [SerializeField, HideInInspector] private Rect coverRegion;
    [SerializeField] private bool shade;
    [SerializeField, Min(0f)] private float radius = 26f;

    public override Texture mainTexture => cover != null ? cover.texture : base.mainTexture;

    public void SetCover(Sprite sprite, Rect region = default)
    {
        if (cover == sprite && coverRegion == region) return;
        cover = sprite;
        coverRegion = region;
        SetVerticesDirty();
        SetMaterialDirty();
    }

    // Horizontal strips trace the corners and gradient stops. No stencil, custom shader or runtime textures.
    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        Rect rect = rectTransform.rect;
        if (rect.width <= 0f || rect.height <= 0f || (!shade && cover == null)) return;
        Vector4 uv = new(0f, 0f, 1f, 1f);
        if (cover != null)
        {
            uv = DataUtility.GetOuterUV(cover);
            float aspect = cover.rect.width / cover.rect.height;
            if (coverRegion.width > 0f && coverRegion.height > 0f)
            {
                float du = uv.z - uv.x, dv = uv.w - uv.y;
                uv = new Vector4(uv.x + du * coverRegion.xMin, uv.y + dv * coverRegion.yMin,
                    uv.x + du * coverRegion.xMax, uv.y + dv * coverRegion.yMax);
                aspect *= coverRegion.width / coverRegion.height;
            }
            float scale = (rect.width / rect.height) / aspect;
            float x = Mathf.Max(0f, 1f - scale) * (uv.z - uv.x) * .5f;
            float y = Mathf.Max(0f, 1f - 1f / scale) * (uv.w - uv.y) * .5f;
            uv += new Vector4(x, y, -x, -y);
        }

        float r = Mathf.Min(radius, Mathf.Min(rect.width * .5f, rect.height * .14f));
        void Row(float t, float inset, float opacity)
        {
            int i = mesh.currentVertCount;
            Color c = color;
            c.a *= opacity;
            float u = inset / rect.width * (uv.z - uv.x);
            float v = Mathf.Lerp(uv.y, uv.w, t);
            float y = rect.yMin + rect.height * t;
            mesh.AddVert(new Vector3(rect.xMin + inset, y), c, new Vector2(uv.x + u, v));
            mesh.AddVert(new Vector3(rect.xMax - inset, y), c, new Vector2(uv.z - u, v));
            if (i < 2) return;
            mesh.AddTriangle(i - 2, i, i - 1);
            mesh.AddTriangle(i - 1, i, i + 1);
        }

        float bottomOpacity = shade ? .98f : 1f;
        for (int i = 0; i <= 5; i++)
        {
            float a = i * Mathf.PI / 10f;
            Row(r * (1f - Mathf.Cos(a)) / rect.height, r * (1f - Mathf.Sin(a)), bottomOpacity);
        }
        if (shade)
        {
            // One continuous fade. Squaring the reveal preserves contrast at
            // the title without a visible change in slope through the middle.
            const int fadeSteps = 24;
            for (int i = 0; i <= fadeSteps; i++)
            {
                float t = i / (float)fadeSteps;
                float reveal = Mathf.SmoothStep(0f, 1f, t);
                Row(Mathf.Lerp(.21f, .79f, t), 0f, bottomOpacity * (1f - reveal * reveal));
            }
        }
        for (int i = 5; i >= 0; i--)
        {
            float a = i * Mathf.PI / 10f;
            Row(1f - r * (1f - Mathf.Cos(a)) / rect.height, r * (1f - Mathf.Sin(a)), shade ? 0f : 1f);
        }
    }
}

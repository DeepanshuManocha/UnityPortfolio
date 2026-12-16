using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Submit selected room materials once, behind the WebGL loading screen.</summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Camera))]
public sealed class PortfolioShaderWarmup : MonoBehaviour
{
    [Tooltip("Prepare the selected shaders on the first frame of the WebGL player.")]
    [SerializeField] private bool enableWarmup = true;

    [Tooltip("One renderer per shader variant. Use room meshes with automatic bounds.")]
    [SerializeField] private MeshRenderer[] targets;

    private Camera _camera;
    private bool _boundsOverridden;

    private void Start()
    {
        if (!enableWarmup || Application.platform != RuntimePlatform.WebGLPlayer ||
            targets == null || targets.Length == 0)
            return;

        _camera = GetComponent<Camera>();
        RenderPipelineManager.beginCameraRendering += BeginWarmup;
    }

    private void BeginWarmup(ScriptableRenderContext context, Camera camera)
    {
        if (camera != _camera) return;

        RenderPipelineManager.beginCameraRendering -= BeginWarmup;
        RenderPipelineManager.endCameraRendering += EndWarmup;
        _boundsOverridden = true;

        // Include a point inside the frustum for this cull only. URP draws the real
        // lightmapped meshes with the tour's keywords. Their vertices stay offscreen.
        Vector3 inside = camera.ViewportToWorldPoint(
            new Vector3(0.5f, 0.5f, camera.nearClipPlane + 0.1f));
        foreach (MeshRenderer target in targets)
        {
            if (target == null) continue;
            Bounds bounds = target.bounds;
            bounds.Encapsulate(inside);
            target.bounds = bounds;
        }
    }

    private void EndWarmup(ScriptableRenderContext context, Camera camera)
    {
        if (camera == _camera) RestoreBounds();
    }

    private void OnDisable()
    {
        RenderPipelineManager.beginCameraRendering -= BeginWarmup;
        RestoreBounds();
    }

    private void RestoreBounds()
    {
        if (!_boundsOverridden) return;

        RenderPipelineManager.endCameraRendering -= EndWarmup;
        _boundsOverridden = false;
        foreach (MeshRenderer target in targets)
        {
            if (target != null) target.ResetBounds();
        }
    }
}

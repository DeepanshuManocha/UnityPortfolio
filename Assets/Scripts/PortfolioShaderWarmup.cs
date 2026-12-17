using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Submit the room and project UI materials once, behind the WebGL loading screen.</summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Camera))]
public sealed class PortfolioShaderWarmup : MonoBehaviour
{
    [Header("Room")]
    [InspectorName("Enable Room Warmup")]
    [Tooltip("Prepare the selected room materials on the first frame of the WebGL player.")]
    [SerializeField] private bool enableWarmup = true;

    [Tooltip("One renderer per shader variant. Use room meshes with automatic bounds.")]
    [SerializeField] private MeshRenderer[] targets;

    [Header("Project UI")]
    [InspectorName("Enable UI Warmup")]
    [Tooltip("Draw the project panel once behind the WebGL loader to prepare its mask and text shaders.")]
    [SerializeField] private bool enableUIWarmup = true;
    [SerializeField] private ProjectDetailView projectDetail;

    private Camera _camera;
    private bool _boundsOverridden;

#if UNITY_WEBGL && !UNITY_EDITOR
    [System.Runtime.InteropServices.DllImport("__Internal")]
    private static extern void PortfolioRoomReady();
#endif

    private System.Collections.IEnumerator Start()
    {
        if (Application.platform != RuntimePlatform.WebGLPlayer) yield break;

        if (enableWarmup && targets != null && targets.Length > 0)
        {
            _camera = GetComponent<Camera>();
            RenderPipelineManager.beginCameraRendering += BeginWarmup;
        }

        if (enableUIWarmup && projectDetail != null && projectDetail.isActiveAndEnabled)
            yield return projectDetail.WarmUpUI();

        // Submit a clean frame after the temporary UI has been removed.
        yield return new WaitForEndOfFrame();
#if UNITY_WEBGL && !UNITY_EDITOR
        PortfolioRoomReady();
#endif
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

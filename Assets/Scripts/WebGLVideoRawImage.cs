using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;

[DefaultExecutionOrder(1000)]
public class WebGLVideoRawImage : MonoBehaviour
{
    [SerializeField] private VideoPlayer videoPlayer;
    [SerializeField] private RawImage rawImage;
    [SerializeField] private RenderTexture renderTexture;
    [SerializeField] private string videoFileName = "Itachi.mp4";

    private readonly Plane[] _planes = new Plane[6];
    private readonly Vector3[] _corners = new Vector3[4];
    private Camera _camera;
    private Matrix4x4 _lastViewProjection;
    private Matrix4x4 _lastTransform;
    private Rect _lastRect;
    private bool _inView;
    private bool _paused;
    private bool _preparing;
    private bool _requested;

    private void OnEnable()
    {
        videoPlayer.playOnAwake = false;
        videoPlayer.source = VideoSource.Url;
        videoPlayer.url = Application.streamingAssetsPath + "/" + videoFileName;
        videoPlayer.audioOutputMode = VideoAudioOutputMode.None;
        videoPlayer.renderMode = VideoRenderMode.RenderTexture;
        videoPlayer.targetTexture = renderTexture;
        rawImage.texture = renderTexture;
        videoPlayer.prepareCompleted += OnPrepared;
        videoPlayer.errorReceived += OnError;
    }

    private void LateUpdate()
    {
        if (!_camera || !_camera.isActiveAndEnabled)
            _camera = Camera.main;

        SetPlayback(!_paused && _camera && rawImage.isActiveAndEnabled &&
                    rawImage.canvas && rawImage.canvas.isActiveAndEnabled && IsInView());
    }

    private bool IsInView()
    {
        // The graphic lives on a world-space canvas. Scene View cameras should never start it.
        var rect = rawImage.rectTransform;
        var viewProjection = _camera.projectionMatrix * _camera.worldToCameraMatrix;
        if (_lastViewProjection == viewProjection && _lastTransform == rect.localToWorldMatrix &&
            _lastRect == rect.rect)
            return _inView;

        _lastViewProjection = viewProjection;
        _lastTransform = rect.localToWorldMatrix;
        _lastRect = rect.rect;
        rect.GetWorldCorners(_corners);
        var bounds = new Bounds(_corners[0], Vector3.zero);
        for (int i = 1; i < _corners.Length; i++)
            bounds.Encapsulate(_corners[i]);

        GeometryUtility.CalculateFrustumPlanes(viewProjection, _planes);
        _inView = GeometryUtility.TestPlanesAABB(_planes, bounds);
        return _inView;
    }

    private void SetPlayback(bool visible)
    {
        if (visible == _requested) return;
        _requested = visible;
        if (!visible)
        {
            // Keep the last frame and the playback position for the return trip.
            if (videoPlayer.isPrepared) videoPlayer.Pause();
            return;
        }

        if (!renderTexture.IsCreated()) renderTexture.Create();
        if (_preparing) return;
        if (videoPlayer.isPrepared)
            videoPlayer.Play();
        else
        {
            _preparing = true;
            videoPlayer.Prepare();
        }
    }

    private void OnPrepared(VideoPlayer player)
    {
        _preparing = false;
        if (_requested) player.Play();
    }

    private void OnError(VideoPlayer player, string message)
    {
        _preparing = false;
        Debug.LogError($"VideoPlayer error: {message} URL: {player.url}", this);
    }

    private void OnApplicationPause(bool paused)
    {
        _paused = paused;
        if (paused) SetPlayback(false);
    }

    private void OnDisable()
    {
        videoPlayer.prepareCompleted -= OnPrepared;
        videoPlayer.errorReceived -= OnError;
        videoPlayer.Stop();
        _requested = _preparing = false;
    }
}

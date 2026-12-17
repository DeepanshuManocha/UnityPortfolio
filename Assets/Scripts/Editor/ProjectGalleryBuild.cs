using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

/// <summary>
/// Export opaque portfolio photos at build time. Only the WebGL scene copy gets URL-backed
/// media. The source ScriptableObjects and the designer's in-scene previews stay editable.
/// </summary>
public sealed class ProjectGalleryBuild : BuildPlayerProcessor, IProcessSceneWithReport
{
    const string Cache = "Library/Portfolio/ProjectPhotos";
    const string Root = "ProjectPhotos/";
    const string Source = "Assets/Art/Project Data/";
    const int ThumbWidth = 320;
    const int ThumbHeight = 180;

    // Content changes give the browser a new URL. The cache format version includes encoding
    // settings, so a recipe change can invalidate old thumbnails without altering any sprites.
    static string Key(Sprite image)
    {
        if (!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(image, out string guid, out long id))
            throw new BuildFailedException("Missing project sprite ID: " + image.name);
        var hash = AssetDatabase.GetAssetDependencyHash(AssetDatabase.GetAssetPath(image));
        return Hash128.Compute($"gallery-v1/{guid}/{id}/{hash}").ToString();
    }

    static bool IsPhoto(ProjectMedia media)
    {
        if (media == null || media.IsVideo || !media.Image) return false;
        var path = AssetDatabase.GetAssetPath(media.Image);
        return path.StartsWith(Source, StringComparison.Ordinal) &&
               path.EndsWith(".png", StringComparison.OrdinalIgnoreCase);
    }

    public override void PrepareForBuild(BuildPlayerContext context)
    {
        var options = context.BuildPlayerOptions;
        if (options.target != BuildTarget.WebGL) return;
        var photos = AssetDatabase.GetDependencies(options.scenes, true)
            .Where(p => AssetDatabase.GetMainAssetTypeAtPath(p) == typeof(ProjectsSectionData))
            .SelectMany(p => AssetDatabase.LoadAssetAtPath<ProjectsSectionData>(p).Projects)
            .Where(p => p != null)
            .SelectMany(p => p.Media).Where(IsPhoto).Select(m => m.Image).Distinct()
            .GroupBy(s => AssetDatabase.GetAssetPath(s));

        Directory.CreateDirectory(Cache);
        foreach (var sheet in photos)
        {
            Texture2D raw = null;
            try
            {
                foreach (var sprite in sheet)
                {
                    string id = Key(sprite);
                    var file = Path.Combine(Cache, id + ".jpg");
                    var thumb = Path.Combine(Cache, id + "-thumb.jpg");
                    if (!File.Exists(file) || !File.Exists(thumb))
                    {
                        if (!raw)
                        {
                            raw = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
                            if (!raw.LoadImage(File.ReadAllBytes(sheet.Key)))
                                throw new BuildFailedException("Unreadable gallery sheet: " + sheet.Key);
                        }
                        Encode(raw, sprite, file, thumb);
                    }
                    context.AddAdditionalPathToStreamingAssets(file, Root + Path.GetFileName(file));
                    context.AddAdditionalPathToStreamingAssets(thumb, Root + Path.GetFileName(thumb));
                }
            }
            finally { if (raw) Object.DestroyImmediate(raw); }
        }
    }

    static void Encode(Texture2D source, Sprite sprite, string file, string thumb)
    {
        Rect r = sprite.rect;
        int w = Mathf.RoundToInt(r.width), h = Mathf.RoundToInt(r.height);
        // Use source pixels before platform compression. Unity's origin is bottom left.
        var photo = new Texture2D(w, h, TextureFormat.RGB24, false, true);
        float scale = Mathf.Min(1f, Mathf.Min((float)ThumbWidth / w, (float)ThumbHeight / h));
        int tw = Mathf.Max(1, Mathf.RoundToInt(w * scale));
        int th = Mathf.Max(1, Mathf.RoundToInt(h * scale));
        var preview = new Texture2D(tw, th, TextureFormat.RGB24, false, true);
        try
        {
            photo.SetPixels(source.GetPixels((int)r.x, (int)r.y, w, h));
            var colors = new Color[tw * th];
            for (int y = 0; y < th; ++y)
                for (int x = 0; x < tw; ++x)
                    colors[y * tw + x] = photo.GetPixelBilinear((x + .5f) / tw, (y + .5f) / th);
            preview.SetPixels(colors);
            File.WriteAllBytes(file, photo.EncodeToJPG(92));
            File.WriteAllBytes(thumb, preview.EncodeToJPG(88));
        }
        finally
        {
            Object.DestroyImmediate(preview);
            Object.DestroyImmediate(photo);
        }
    }

    public void OnProcessScene(Scene scene, BuildReport report)
    {
        if (report == null || report.summary.platform != BuildTarget.WebGL) return;
        foreach (var root in scene.GetRootGameObjects())
        foreach (var view in root.GetComponentsInChildren<ProjectsSectionView>(true))
        {
            using var so = new SerializedObject(view);
            var data = so.FindProperty("data");
            var section = data.objectReferenceValue as ProjectsSectionData;
            if (!section) continue;
            var copy = Object.Instantiate(section);
            using var sectionCopy = new SerializedObject(copy);
            var projects = sectionCopy.FindProperty("projects");
            for (int i = 0; i < projects.arraySize; ++i)
            {
                var item = projects.GetArrayElementAtIndex(i);
                var project = item.objectReferenceValue as ProjectData;
                if (project && project.Media.Any(IsPhoto))
                    item.objectReferenceValue = CopyForWeb(project);
            }
            sectionCopy.ApplyModifiedPropertiesWithoutUndo();
            data.objectReferenceValue = copy;
            so.ApplyModifiedPropertiesWithoutUndo();
        }
        // Preview images on the inactive modal would otherwise keep entire sheets loaded.
        foreach (var root in scene.GetRootGameObjects())
        foreach (var modal in root.GetComponentsInChildren<ProjectDetailView>(true))
        foreach (var image in modal.GetComponentsInChildren<Image>(true))
        {
            if (!image.sprite) continue;
            var path = AssetDatabase.GetAssetPath(image.sprite);
            if (path.StartsWith(Source, StringComparison.Ordinal) && path.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
                image.sprite = null;
        }
    }

    static ProjectData CopyForWeb(ProjectData source)
    {
        var copy = Object.Instantiate(source);
        using var so = new SerializedObject(copy);
        var media = so.FindProperty("media");
        for (int i = 0; i < media.arraySize; ++i)
        {
            var photo = source.Media[i];
            if (!IsPhoto(photo)) continue;
            string file = Key(photo.Image) + ".jpg";
            if (!File.Exists(Path.Combine(Cache, file)))
                throw new BuildFailedException("Project photo missing during export: " + photo.Image.name);
            var item = media.GetArrayElementAtIndex(i);
            item.FindPropertyRelative("streamedPhoto").stringValue = Root + file;
            item.FindPropertyRelative("streamedSize").vector2IntValue = Vector2Int.RoundToInt(photo.Image.rect.size);
            item.FindPropertyRelative("image").objectReferenceValue = null;
        }
        so.ApplyModifiedPropertiesWithoutUndo();
        return copy;
    }
}

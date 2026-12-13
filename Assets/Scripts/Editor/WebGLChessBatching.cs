using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

// Runs on the build's scene copy. Keep individual pieces editable and lightmappable in the project.
public sealed class WebGLChessBatching : IProcessSceneWithReport
{
    public int callbackOrder => 0;

    public void OnProcessScene(Scene scene, BuildReport report)
    {
        if (report == null || report.summary.platform != BuildTarget.WebGL) return;
        CombinePieces(scene);
    }

    internal static void CombinePieces(Scene scene)
    {
        if (scene.path != "Assets/Scenes/SampleScene.unity") return;
        var board = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<Transform>())
            .FirstOrDefault(t => t.name == "ChessBoard");
        if (!board) return;

        var pieces = board.GetComponentsInChildren<MeshRenderer>()
            .Where(r => r.enabled && IsPiece(r.sharedMaterial)).ToArray();
        if (pieces.Length != 32 || !pieces.All(CanBatch))
        {
            Debug.LogWarning("Chess layout or lightmaps changed. Keeping individual pieces.");
            return;
        }

        var groups = pieces.GroupBy(r => new
        {
            r.sharedMaterial, r.lightmapIndex, r.shadowCastingMode, r.receiveShadows,
            r.reflectionProbeUsage, r.lightProbeUsage, r.probeAnchor, r.renderingLayerMask, r.gameObject.layer
        }).ToArray();

        var copies = new Dictionary<Mesh, Mesh>();
        try
        {
            foreach (var group in groups)
            {
                if (group.Count() < 2) continue;
                var anchor = group.First();
                var parts = group.Select(r => new CombineInstance
                {
                    mesh = ReadableMesh(r.GetComponent<MeshFilter>().sharedMesh, copies),
                    transform = anchor.worldToLocalMatrix * r.localToWorldMatrix,
                    lightmapScaleOffset = RelativeUVs(r.lightmapScaleOffset, anchor.lightmapScaleOffset)
                }).ToArray();

                var combined = new Mesh { name = $"{anchor.sharedMaterial.name}_LM{anchor.lightmapIndex}" };
                if (parts.Sum(p => p.mesh.vertexCount) > 65535) combined.indexFormat = IndexFormat.UInt32;
                combined.CombineMeshes(parts, true, true, true);
                if (combined.GetIndexCount(0) != parts.Sum(p => (long)p.mesh.GetIndexCount(0)) ||
                    !combined.HasVertexAttribute(VertexAttribute.TexCoord1))
                    throw new BuildFailedException("Incomplete chess geometry or baked UVs for " + combined.name);

                anchor.GetComponent<MeshFilter>().sharedMesh = combined;
                foreach (var other in group.Skip(1))
                {
                    other.enabled = false;
                    other.GetComponent<MeshFilter>().sharedMesh = null;
                }
            }
            Debug.Log($"Chess batching: {pieces.Length} static pieces in {groups.Length} material/lightmap groups.");
        }
        finally
        {
            foreach (var mesh in copies.Values) Object.DestroyImmediate(mesh);
        }
    }

    private static bool IsPiece(Material material)
    {
        var path = AssetDatabase.GetAssetPath(material);
        return path == "Assets/Art/3D/Chess/M_Chess_Ivory.mat" ||
               path == "Assets/Art/3D/Chess/M_Chess_Midnight.mat";
    }

    private static bool CanBatch(MeshRenderer r)
    {
        if (!r.TryGetComponent(out MeshFilter filter)) return false;
        var mesh = filter.sharedMesh;
        return mesh && mesh.subMeshCount == 1 && r.sharedMaterials.Length == 1 &&
               GameObjectUtility.AreStaticEditorFlagsSet(r.gameObject, StaticEditorFlags.BatchingStatic) &&
               !r.HasPropertyBlock() && !r.GetComponentInParent<Animator>() && !r.GetComponent<MonoBehaviour>() &&
               r.lightmapIndex >= 0 && r.lightmapIndex < 65534 && r.lightmapScaleOffset.x > 0 &&
               r.lightmapScaleOffset.y > 0 && mesh.HasVertexAttribute(VertexAttribute.TexCoord1);
    }

    // The original renderer keeps its baked atlas transform. Express every other piece relative to it.
    private static Vector4 RelativeUVs(Vector4 source, Vector4 anchor) =>
        new Vector4(source.x / anchor.x, source.y / anchor.y,
                    (source.z - anchor.z) / anchor.x, (source.w - anchor.w) / anchor.y);

    // Use editor access for imported meshes without enabling Read/Write on player assets.
    private static Mesh ReadableMesh(Mesh source, Dictionary<Mesh, Mesh> copies)
    {
        if (source.isReadable) return source;
        if (copies.TryGetValue(source, out var copy)) return copy;

        using var data = MeshUtility.AcquireReadOnlyMeshData(source);
        var buffer = Mesh.AllocateWritableMeshData(1);
        var input = data[0];
        var output = buffer[0];
        output.SetVertexBufferParams(input.vertexCount, source.GetVertexAttributes());
        for (int i = 0; i < input.vertexBufferCount; i++)
            input.GetVertexData<byte>(i).CopyTo(output.GetVertexData<byte>(i));
        if (input.indexFormat == IndexFormat.UInt16) CopyIndices<ushort>(input, output);
        else CopyIndices<uint>(input, output);
        output.subMeshCount = 1;
        output.SetSubMesh(0, input.GetSubMesh(0));
        copy = new Mesh();
        Mesh.ApplyAndDisposeWritableMeshData(buffer, copy);
        copies.Add(source, copy);
        return copy;
    }

    private static void CopyIndices<T>(Mesh.MeshData input, Mesh.MeshData output) where T : struct
    {
        var indices = input.GetIndexData<T>();
        output.SetIndexBufferParams(indices.Length, input.indexFormat);
        indices.CopyTo(output.GetIndexData<T>());
    }
}

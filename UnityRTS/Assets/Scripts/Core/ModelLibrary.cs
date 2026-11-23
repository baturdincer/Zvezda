using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;

namespace Zvezda
{
    /// <summary>
    /// Loads the procedurally generated models from Resources/Models/*.bytes.
    ///
    /// The files are produced by tools/modelgen (Python). Format: "ZVM1", vertex count, index count,
    /// then per vertex 3 float position + 3 float normal + 4 byte colour, then uint32 indices.
    /// Loading meshes ourselves keeps the art pipeline independent of Unity's model importer and of
    /// imported materials, and makes the result identical in the editor and in a build.
    /// </summary>
    public static class ModelLibrary
    {
        static readonly Dictionary<string, Mesh> cache = new Dictionary<string, Mesh>();

        public static Mesh Get(string name)
        {
            if (cache.TryGetValue(name, out var cached)) return cached;
            Mesh mesh = null;
            var asset = Resources.Load<TextAsset>("Models/" + name);
            if (asset != null)
            {
                try { mesh = Parse(asset.bytes, name); }
                catch (System.Exception e) { Debug.LogWarning("Zvezda: model '" + name + "' is unreadable: " + e.Message); }
            }
            cache[name] = mesh;       // a missing model is cached as null; callers fall back to primitives
            return mesh;
        }

        static Mesh Parse(byte[] data, string name)
        {
            using (var reader = new BinaryReader(new MemoryStream(data)))
            {
                if (reader.ReadByte() != 'Z' || reader.ReadByte() != 'V' || reader.ReadByte() != 'M' || reader.ReadByte() != '1')
                    throw new InvalidDataException("bad header");
                int vertexCount = reader.ReadInt32();
                int indexCount = reader.ReadInt32();
                if (vertexCount <= 0 || indexCount <= 0 || vertexCount > 2000000 || indexCount > 6000000)
                    throw new InvalidDataException("bad counts");
                var positions = new Vector3[vertexCount];
                var normals = new Vector3[vertexCount];
                var colors = new Color32[vertexCount];
                for (int i = 0; i < vertexCount; i++)
                {
                    positions[i] = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
                    normals[i] = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
                    colors[i] = new Color32(reader.ReadByte(), reader.ReadByte(), reader.ReadByte(), reader.ReadByte());
                }
                var indices = new int[indexCount];
                for (int i = 0; i < indexCount; i++) indices[i] = (int)reader.ReadUInt32();

                var mesh = new Mesh { name = name };
                mesh.indexFormat = vertexCount > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
                mesh.vertices = positions;
                mesh.normals = normals;
                mesh.colors32 = colors;
                mesh.triangles = indices;
                mesh.RecalculateBounds();
                return mesh;
            }
        }

        /// <summary>Creates a child object showing the model, tinted with `team`. Returns null if the model is missing.</summary>
        /// <summary>
        /// A model for a bloc is stored as "{name}_{bloc id}" (tools/modelgen); without one the shared "{name}" is used.
        /// </summary>
        public static GameObject Spawn(Transform parent, string name, Color team, string faction = null)
        {
            var mesh = !string.IsNullOrEmpty(faction) ? Get(name + "_" + faction) : null;
            if (mesh == null) mesh = Get(name);
            if (mesh == null) return null;
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = Visuals.SharedMaterial(team);
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return go;
        }
    }
}

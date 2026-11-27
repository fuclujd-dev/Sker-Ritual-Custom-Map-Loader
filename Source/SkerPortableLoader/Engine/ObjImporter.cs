using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;

namespace SkerRitualMapEditor
{
    /// <summary>One renderable chunk of an imported OBJ (one per usemtl group).</summary>
    internal sealed class ImportedPart
    {
        public string Name;
        public Mesh Mesh;
        public Color Color = new Color(0.6f, 0.6f, 0.6f, 1f);
        public Texture2D Texture;
    }

    internal sealed class MaterialData
    {
        public Color Color = new Color(0.6f, 0.6f, 0.6f, 1f);
        public Texture2D Texture;
    }

    /// <summary>
    /// Text OBJ importer for legally obtained map assets. Handles v / vt / f (v, v/vt, v/vt/vn, v//vn),
    /// negative indices, polygon fan triangulation, usemtl grouping and Kd colours from .mtl files.
    /// Import settings come from the piece AssetKey: "file.obj|scale|axis" where scale is a number or
    /// "auto" (extent over 400 units is treated as inches) and axis is "zup" or "yup" (default yup).
    /// </summary>
    internal static class ObjImporter
    {
        public const int MaxVertices = 400000;
        public const int MaxTriangles = 300000;
        public const string InchesToMetres = "0.0254";

        public static string ImportDirectory(string mapDirectory)
        {
            return Path.Combine(mapDirectory, "Imports");
        }

        public static void ParseKey(string assetKey, out string file, out string scaleText, out bool zUp)
        {
            var parts = (assetKey ?? string.Empty).Split('|');
            file = parts.Length > 0 ? parts[0].Trim() : string.Empty;
            scaleText = parts.Length > 1 ? parts[1].Trim() : "auto";
            zUp = parts.Length > 2 && parts[2].Trim().Equals("zup", StringComparison.OrdinalIgnoreCase);
        }

        public static List<ImportedPart> Load(string objPath, string scaleText, bool zUp, out string error)
        {
            error = null;
            var result = new List<ImportedPart>();
            try {
                if (!File.Exists(objPath)) {
                    error = "OBJ file not found: " + objPath;
                    return result;
                }

                var positions = new List<Vector3>();
                var uvs = new List<Vector2>();
                var materials = new Dictionary<string, MaterialData>(StringComparer.OrdinalIgnoreCase);
                var groups = new Dictionary<string, GroupBuilder>(StringComparer.OrdinalIgnoreCase);
                var current = GetGroup(groups, "default");
                var totalVerts = 0;
                var totalTris = 0;

                foreach (var raw in File.ReadLines(objPath)) {
                    var line = raw.Trim();
                    if (line.Length < 2 || line[0] == '#') continue;
                    var tok = line.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
                    switch (tok[0]) {
                        case "v":
                            if (tok.Length >= 4) positions.Add(new Vector3(F(tok[1]), F(tok[2]), F(tok[3])));
                            break;
                        case "vt":
                            if (tok.Length >= 3) uvs.Add(new Vector2(F(tok[1]), F(tok[2])));
                            break;
                        case "mtllib":
                            LoadMtl(Path.Combine(Path.GetDirectoryName(objPath) ?? string.Empty, line.Substring(6).Trim()), materials);
                            break;
                        case "usemtl":
                            current = GetGroup(groups, tok.Length > 1 ? tok[1] : "default");
                            MaterialData matData;
                            if (tok.Length > 1 && materials.TryGetValue(tok[1], out matData) && matData != null) {
                                current.Color = matData.Color;
                                current.Texture = matData.Texture;
                            }
                            break;
                        case "f":
                            if (tok.Length < 4) break;
                            var corner = new List<int>(tok.Length - 1);
                            for (var i = 1; i < tok.Length; i++) {
                                var comps = tok[i].Split('/');
                                var vi = Resolve(comps[0], positions.Count);
                                var ti = comps.Length > 1 && comps[1].Length > 0 ? Resolve(comps[1], uvs.Count) : -1;
                                if (vi < 0 || vi >= positions.Count) { corner.Clear(); break; }
                                corner.Add(current.Vertex(vi, ti, positions, uvs));
                            }
                            for (var i = 1; i + 1 < corner.Count; i++) {
                                current.Tris.Add(corner[0]);
                                current.Tris.Add(corner[i]);
                                current.Tris.Add(corner[i + 1]);
                                totalTris++;
                            }
                            totalVerts = 0;
                            foreach (var g in groups.Values) totalVerts += g.Verts.Count;
                            if (totalVerts > MaxVertices || totalTris > MaxTriangles) {
                                error = $"OBJ exceeds safety limits ({MaxVertices} verts / {MaxTriangles} tris).";
                                return result;
                            }
                            break;
                    }
                }

                if (positions.Count == 0) {
                    error = "OBJ contains no vertices.";
                    return result;
                }

                var scale = ResolveScale(scaleText, positions);
                foreach (var pair in groups) {
                    var g = pair.Value;
                    if (g.Tris.Count < 3) continue;
                    result.Add(BuildPart(pair.Key, g, scale, zUp));
                }
                if (result.Count == 0) error = "OBJ has no faces.";
            } catch (Exception exception) {
                error = "OBJ import failed: " + exception.Message;
                Destroy(result);
                result.Clear();
            }
            return result;
        }

        public static void Destroy(List<ImportedPart> parts)
        {
            if (parts == null) return;
            for (var i = 0; i < parts.Count; i++) {
                if (parts[i] == null) continue;
                if (parts[i].Mesh != null) UnityEngine.Object.Destroy(parts[i].Mesh);
                if (parts[i].Texture != null) UnityEngine.Object.Destroy(parts[i].Texture);
            }
        }

        private static ImportedPart BuildPart(string name, GroupBuilder g, float scale, bool zUp)
        {
            var verts = new Vector3[g.Verts.Count];
            for (var i = 0; i < verts.Length; i++) {
                var p = g.Verts[i] * scale;
                // Both conversions are reflections, so triangle winding is flipped below.
                verts[i] = zUp ? new Vector3(p.x, p.z, p.y) : new Vector3(-p.x, p.y, p.z);
            }
            var tris = g.Tris.ToArray();
            for (var i = 0; i + 2 < tris.Length; i += 3) {
                var t = tris[i + 1]; tris[i + 1] = tris[i + 2]; tris[i + 2] = t;
            }

            var mesh = new Mesh();
            mesh.name = "MapEditor_Obj_" + name;
            if (verts.Length > 65000) mesh.indexFormat = IndexFormat.UInt32;
            mesh.vertices = verts;
            mesh.uv = g.Uvs.ToArray();
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return new ImportedPart { Name = name, Mesh = mesh, Color = g.Color, Texture = g.Texture };
        }

        private static float ResolveScale(string scaleText, List<Vector3> positions)
        {
            float explicitScale;
            if (!string.IsNullOrEmpty(scaleText) && !scaleText.Equals("auto", StringComparison.OrdinalIgnoreCase) &&
                float.TryParse(scaleText, NumberStyles.Float, CultureInfo.InvariantCulture, out explicitScale) && explicitScale > 0f) {
                return explicitScale;
            }
            var min = positions[0];
            var max = positions[0];
            for (var i = 1; i < positions.Count; i++) {
                min = Vector3.Min(min, positions[i]);
                max = Vector3.Max(max, positions[i]);
            }
            var size = max - min;
            var extent = Mathf.Max(size.x, Mathf.Max(size.y, size.z));
            return extent > 400f ? 0.0254f : 1f;
        }

        private static GroupBuilder GetGroup(Dictionary<string, GroupBuilder> groups, string name)
        {
            GroupBuilder g;
            if (!groups.TryGetValue(name, out g)) {
                g = new GroupBuilder();
                groups[name] = g;
            }
            return g;
        }

        private static void LoadMtl(string path, Dictionary<string, MaterialData> materials)
        {
            try {
                if (!File.Exists(path)) {
                    MapEditorPlugin.Logger.LogWarning($"[MapEditor] MTL file not found: {path}");
                    return;
                }
                var dir = Path.GetDirectoryName(path) ?? string.Empty;
                MaterialData currentMat = null;
                foreach (var raw in File.ReadLines(path)) {
                    var tok = raw.Trim().Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
                    if (tok.Length == 0) continue;
                    if (tok[0] == "newmtl" && tok.Length > 1) {
                        currentMat = new MaterialData();
                        materials[tok[1]] = currentMat;
                    } else if (tok[0] == "Kd" && tok.Length >= 4 && currentMat != null) {
                        currentMat.Color = new Color(Mathf.Clamp01(F(tok[1])), Mathf.Clamp01(F(tok[2])), Mathf.Clamp01(F(tok[3])), 1f);
                    } else if (tok[0] == "map_Kd" && tok.Length > 1 && currentMat != null) {
                        var relIdx = raw.IndexOf("map_Kd", StringComparison.OrdinalIgnoreCase);
                        var relPath = raw.Substring(relIdx + 6).Trim();
                        var normalizedRelPath = relPath.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar);
                        var texPath = Path.Combine(dir, normalizedRelPath);
                        if (File.Exists(texPath)) {
                            try {
                                var bytes = File.ReadAllBytes(texPath);
                                Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<byte> il2cppBytes = bytes;
                                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, true);
                                if (ImageConversion.LoadImage(tex, il2cppBytes, false)) {
                                    tex.name = Path.GetFileNameWithoutExtension(relPath);
                                    tex.wrapMode = TextureWrapMode.Repeat;
                                    tex.filterMode = FilterMode.Bilinear;
                                    currentMat.Texture = tex;
                                    MapEditorPlugin.Logger.LogInfo($"[MapEditor] Loaded texture for {tok[1]}: {normalizedRelPath} ({tex.width}x{tex.height})");
                                } else {
                                    MapEditorPlugin.Logger.LogWarning($"[MapEditor] ImageConversion.LoadImage returned false for {texPath}");
                                }
                            } catch (Exception ex) {
                                MapEditorPlugin.Logger.LogError($"[MapEditor] Exception loading texture {texPath}: {ex.Message}");
                            }
                        } else {
                            MapEditorPlugin.Logger.LogWarning($"[MapEditor] Texture file does not exist: {texPath}");
                        }
                    }
                }
            } catch (Exception ex) {
                MapEditorPlugin.Logger.LogError($"[MapEditor] Exception reading MTL file {path}: {ex.Message}");
            }
        }

        private static int Resolve(string text, int count)
        {
            int index;
            if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out index)) return -1;
            return index > 0 ? index - 1 : count + index;
        }

        private static float F(string text)
        {
            float value;
            return float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) ? value : 0f;
        }

        private sealed class GroupBuilder
        {
            public readonly List<Vector3> Verts = new List<Vector3>();
            public readonly List<Vector2> Uvs = new List<Vector2>();
            public readonly List<int> Tris = new List<int>();
            public Color Color = new Color(0.6f, 0.6f, 0.6f, 1f);
            public Texture2D Texture;
            private readonly Dictionary<long, int> _lookup = new Dictionary<long, int>();

            public int Vertex(int vi, int ti, List<Vector3> positions, List<Vector2> uvs)
            {
                var key = ((long)vi << 32) | (uint)(ti + 1);
                int index;
                if (_lookup.TryGetValue(key, out index)) return index;
                index = Verts.Count;
                Verts.Add(positions[vi]);
                Uvs.Add(ti >= 0 && ti < uvs.Count ? uvs[ti] : Vector2.zero);
                _lookup[key] = index;
                return index;
            }
        }
    }
}

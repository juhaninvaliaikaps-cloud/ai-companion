using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Happi.Sauna;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEditor.U2D.Animation;
using UnityEditor.U2D.PSD;
using UnityEditor.U2D.Sprites;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.U2D;
using UnityEngine.U2D.Animation;

namespace Happi.Sauna.Editor
{
    public static class SaunaSceneSetup
    {
        const string Folder = "Assets/HerRoom/Sauna";
        const string PsdPath = Folder + "/happi_sauna_pov_dusk_layers.psd";
        const string ScenePath = Folder + "/SaunaTest.unity";
        const string ClipPath = Folder + "/SaunaBreath.anim";
        const string ControllerPath = Folder + "/SaunaBreath.controller";
        const string SteamClipPath = Folder + "/SaunaSteamDrift.anim";
        const string SteamControllerPath = Folder + "/SaunaSteamDrift.controller";
        const float SteamCycle = 18f;
        const float SteamRise = 0.34f;
        const float SteamSide = -0.16f;
        const string SweatMatPath = Folder + "/SaunaSweat.mat";
        const string RendererPath = Folder + "/SaunaRenderer.asset";
        const string PipelinePath = "Assets/_Project/Settings/UniversalRenderPipelineAsset.asset";
        const string ShotFolder = @"E:\LOOT\sauna-test-shots";
        const string PlayFlag = "Happi.Sauna.PlayCapture";
        const float Cycle = 7f;
        const float InhalePortion = 0.4f;
        const float PinPsdY = 860f;
        const float ChestPsdY = 520f;
        const float HeadPsdY = 370f;
        const float PixelsPerUnit = 100f;

        static readonly string[] SkinnedLayers = { "body_skin", "towel", "head_face", "hair" };

        [MenuItem("Happi/Build Sauna Test")]
        public static void BuildAll()
        {
            if (UnityEditor.EditorApplication.isPlaying || UnityEditor.EditorApplication.isPlayingOrWillChangePlaymode)
            {
                const string message = "Build Sauna Test cannot run in Play mode. Exit Play mode, then run Happi → Build Sauna Test again.";
                Debug.LogError(message);
                Directory.CreateDirectory(ShotFolder);
                File.WriteAllLines(Path.Combine(ShotFolder, "setup-report.txt"), new[] { message });
                if (Application.isBatchMode)
                    UnityEditor.EditorApplication.Exit(1);
                return;
            }

            var report = new List<string>();
            try
            {
                Directory.CreateDirectory(ShotFolder);
                if (!File.Exists(PsdPath))
                    throw new FileNotFoundException("Sauna PSD is missing. Copy happi_sauna_pov_dusk_layers.psd into " + PsdPath, PsdPath);

                ConfigureImporter();
                AssetDatabase.ImportAsset(PsdPath, ImportAssetOptions.ForceUpdate);
                if (EnsureSteamImported(report))
                    AssetDatabase.ImportAsset(PsdPath, ImportAssetOptions.ForceUpdate);
                var prefab = LoadPrefab();
                var sprites = LoadSprites();
                report.Add("sprites: " + string.Join(", ", sprites.Select(s => s.name)));

                var doc = DocumentSize(sprites);
                var center = new Vector2(doc.x * 0.5f, doc.y * 0.5f);
                var provider = (ISpriteEditorDataProvider)AssetImporter.GetAtPath(PsdPath);
                provider.InitSpriteEditorDataProvider();
                var bounds = AlphaBounds(provider, sprites, prefab, center, report);
                var bones = PlaceBones(bounds, center, report);
                WriteRig(provider, sprites, prefab, bones, center, report);
                provider.Apply();
                AssetDatabase.ImportAsset(PsdPath, ImportAssetOptions.ForceUpdate);
                WriteWeights(report);

                prefab = LoadPrefab();
                sprites = LoadSprites();
                LogSkin(sprites, report);
                var clip = CreateBreathClip(prefab);
                var controller = CreateController(clip);
                var sweat = CreateSweatMaterial(sprites);
                RemoveAddedHeat(report);
                CreateScene(prefab, controller, sweat, report);
                AssetDatabase.SaveAssets();
                CapturePoses(clip);

                File.WriteAllLines(Path.Combine(ShotFolder, "setup-report.txt"), report);
                Debug.Log("Sauna test scene built.\n" + string.Join("\n", report));
            }
            catch (Exception exception)
            {
                report.Add(exception.ToString());
                Directory.CreateDirectory(ShotFolder);
                File.WriteAllLines(Path.Combine(ShotFolder, "setup-report.txt"), report);
                Debug.LogError(exception);
                if (Application.isBatchMode)
                    UnityEditor.EditorApplication.Exit(1);
                return;
            }
        }

        public static void PlayAndCapture()
        {
            SessionState.SetBool(PlayFlag, true);
            SessionState.SetString(PlayFlag + ".since", DateTime.UtcNow.Ticks.ToString());
            EditorSceneManager.OpenScene(ScenePath);
            UnityEditor.EditorApplication.EnterPlaymode();
        }

        static void ConfigureImporter()
        {
            AssetDatabase.SetImporterOverride<PSDImporter>(PsdPath);
            AssetDatabase.ImportAsset(PsdPath, ImportAssetOptions.ForceUpdate);
            var importer = AssetImporter.GetAtPath(PsdPath) as PSDImporter;
            if (importer == null)
                throw new InvalidOperationException("Unity did not treat the file as a PSD Importer asset: " + PsdPath);

            var so = new SerializedObject(importer);
            var texture = so.FindProperty("m_TextureImporterSettings");
            SetInt(texture, "textureType", (int)TextureImporterType.Sprite);
            SetInt(texture, "spriteMode", (int)SpriteImportMode.Multiple);
            SetFloat(texture, "spritePixelsPerUnit", PixelsPerUnit);
            SetInt(texture, "spriteAlignment", (int)SpriteAlignment.Center);
            SetInt(texture, "spriteMeshType", (int)SpriteMeshType.Tight);
            SetInt(texture, "alphaIsTransparency", 1);
            SetInt(texture, "sRGBTexture", 1);
            SetInt(texture, "mipmapEnabled", 0);
            SetInt(texture, "filterMode", (int)FilterMode.Bilinear);
            SetInt(texture, "npotScale", (int)TextureImporterNPOTScale.None);
            SetInt(texture, "wrapModeU", (int)TextureWrapMode.Clamp);
            SetInt(texture, "wrapModeV", (int)TextureWrapMode.Clamp);
            SetBool(so, "m_CharacterMode", true);
            SetBool(so, "m_MosaicLayers", true);
            // The importer keeps the previous sprite height. Neck skin painted above that old rect is never drawn unless the rect is rebuilt from the layer.
            SetBool(so, "m_ResliceFromLayer", true);
            SetInt(so.FindProperty("m_DocumentAlignment"), null, (int)SpriteAlignment.Center);
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        static bool EnsureSteamImported(List<string> report)
        {
            var importer = AssetImporter.GetAtPath(PsdPath);
            if (importer == null)
                return false;

            var so = new SerializedObject(importer);
            var layers = so.FindProperty("psdLayers") ?? so.FindProperty("m_PSDLayers");
            if (layers == null || !layers.isArray)
            {
                report.Add("importer has no psdLayers list; steam must be discovered on import");
                return false;
            }

            var wanted = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "steam", "shadow", "body_underlay", "arm_upper", "arm_fore", "arm_hand"
            };
            var names = new List<string>();
            var changed = false;
            for (var i = 0; i < layers.arraySize; i++)
            {
                var layer = layers.GetArrayElementAtIndex(i);
                var layerName = layer.FindPropertyRelative("name") ?? layer.FindPropertyRelative("m_Name");
                var label = layerName != null ? layerName.stringValue : "";
                names.Add(label);
                if (!wanted.Contains(label))
                    continue;

                var imported = layer.FindPropertyRelative("isImported") ?? layer.FindPropertyRelative("m_IsImported");
                if (imported != null && imported.propertyType == SerializedPropertyType.Boolean && !imported.boolValue)
                {
                    imported.boolValue = true;
                    changed = true;
                    report.Add("marked " + label + " imported");
                }
            }

            if (changed)
                so.ApplyModifiedPropertiesWithoutUndo();
            else if (!names.Any(name => NameIs(name, "steam")))
                report.Add("new layers were not in the importer list yet. Found: " + string.Join(", ", names));
            return changed;
        }

        static GameObject LoadPrefab()
        {
            var prefab = AssetDatabase.LoadMainAssetAtPath(PsdPath) as GameObject;
            if (prefab == null)
                throw new InvalidOperationException("PSD import did not produce a character prefab. Use as Rig needs to stay on.");
            return prefab;
        }

        static Sprite[] LoadSprites()
        {
            return AssetDatabase.LoadAllAssetRepresentationsAtPath(PsdPath).OfType<Sprite>().ToArray();
        }

        static Vector2Int DocumentSize(Sprite[] sprites)
        {
            var provider = (ISpriteEditorDataProvider)AssetImporter.GetAtPath(PsdPath);
            provider.InitSpriteEditorDataProvider();
            var character = provider.GetDataProvider<ICharacterDataProvider>();
            if (character != null)
            {
                var size = character.GetCharacterData().dimension;
                if (size.x > 0 && size.y > 0)
                    return size;
            }

            return new Vector2Int(720, 1280);
        }

        static Dictionary<string, Rect> AlphaBounds(
            ISpriteEditorDataProvider provider,
            Sprite[] sprites,
            GameObject prefab,
            Vector2 center,
            List<string> report)
        {
            var texture = provider.GetDataProvider<ITextureDataProvider>()?.GetReadableTexture2D();
            Color32[] pixels = null;
            var texWidth = 0;
            if (texture != null)
            {
                pixels = texture.GetPixels32();
                texWidth = texture.width;
            }

            var bounds = new Dictionary<string, Rect>(StringComparer.OrdinalIgnoreCase);
            foreach (var renderer in prefab.GetComponentsInChildren<SpriteRenderer>(true))
            {
                var sprite = renderer.sprite;
                if (sprite == null)
                    continue;

                var pivotDoc = PivotDocument(renderer.transform, center);
                Rect rect;
                if (pixels == null)
                {
                    var world = renderer.bounds;
                    var min = DocumentOf(world.min, center);
                    var max = DocumentOf(world.max, center);
                    rect = Rect.MinMaxRect(min.x, min.y, max.x, max.y);
                }
                else
                {
                    rect = OpaqueRect(sprite, pixels, texWidth, pivotDoc);
                }

                bounds[renderer.gameObject.name] = rect;
                report.Add($"{renderer.gameObject.name} bounds {rect} pivotDoc {pivotDoc}");
            }

            foreach (var required in new[]
            {
                "background", "window_sky", "shadow", "steam", "body_underlay", "hair", "body_skin", "towel",
                "arm_upper", "arm_fore", "arm_hand", "head_face"
            })
            {
                if (!bounds.Keys.Any(name => string.Equals(name, required, StringComparison.OrdinalIgnoreCase)))
                    throw new InvalidOperationException("Missing PSD layer '" + required + "'. Found: " + string.Join(", ", bounds.Keys));
            }

            return bounds;
        }

        static Rect OpaqueRect(Sprite sprite, Color32[] pixels, int texWidth, Vector2 pivotDoc)
        {
            var tr = sprite.textureRect;
            var width = Mathf.RoundToInt(sprite.rect.width);
            var height = Mathf.RoundToInt(sprite.rect.height);
            var minX = width;
            var minY = height;
            var maxX = -1;
            var maxY = -1;
            for (var py = 0; py < height; py++)
            {
                var ty = Mathf.Clamp(Mathf.FloorToInt(tr.y) + py, 0, pixels.Length / texWidth - 1);
                for (var px = 0; px < width; px++)
                {
                    var tx = Mathf.Clamp(Mathf.FloorToInt(tr.x) + px, 0, texWidth - 1);
                    if (pixels[ty * texWidth + tx].a <= 16)
                        continue;
                    if (px < minX) minX = px;
                    if (py < minY) minY = py;
                    if (px > maxX) maxX = px;
                    if (py > maxY) maxY = py;
                }
            }

            if (maxX < minX)
                return new Rect(pivotDoc.x - 10f, pivotDoc.y - 10f, 20f, 20f);

            var origin = pivotDoc - sprite.pivot;
            return Rect.MinMaxRect(origin.x + minX, origin.y + minY, origin.x + maxX, origin.y + maxY);
        }

        static Vector2 PivotDocument(Transform transform, Vector2 center)
        {
            var position = transform.position;
            return new Vector2(position.x * PixelsPerUnit + center.x, position.y * PixelsPerUnit + center.y);
        }

        static Vector2 DocumentOf(Vector3 prefabPoint, Vector2 center)
        {
            return new Vector2(prefabPoint.x * PixelsPerUnit + center.x, prefabPoint.y * PixelsPerUnit + center.y);
        }

        struct BoneDef
        {
            public string name;
            public int parent;
            public Vector2 document;
            public float length;
        }

        static BoneDef[] PlaceBones(Dictionary<string, Rect> bounds, Vector2 center, List<string> report)
        {
            var body = bounds["body_skin"];
            var face = bounds["head_face"];
            var hair = bounds["hair"];
            var chest = new Vector2(body.center.x, body.yMin + body.height * 0.62f);
            var seat = new Vector2(body.center.x, body.yMin + body.height * 0.22f);
            var head = face.center;
            var neck = Vector2.Lerp(chest, head, 0.58f);
            var hairRoot = new Vector2(hair.center.x, hair.yMax - hair.height * 0.12f);
            hairRoot = Vector2.Lerp(hairRoot, new Vector2(head.x, face.yMax), 0.35f);
            var hairLeft = new Vector2(hair.xMin + hair.width * 0.28f, hair.center.y);
            var hairRight = new Vector2(hair.xMax - hair.width * 0.28f, hair.center.y);
            var hairBack = new Vector2(hair.center.x, hair.yMin + hair.height * 0.28f);
            hairLeft = PushApart(hairRoot, hairLeft, new Vector2(-1f, -0.2f));
            hairRight = PushApart(hairRoot, hairRight, new Vector2(1f, -0.2f));
            hairBack = PushApart(hairRoot, hairBack, new Vector2(0f, -1f));

            var bones = new[]
            {
                Bone("root", -1, center, Vector2.Distance(center, chest)),
                Bone("seat", 0, seat, 48f),
                Bone("chest", 0, chest, Vector2.Distance(chest, neck)),
                Bone("neck", 0, neck, Vector2.Distance(neck, head)),
                Bone("head", 3, head, 70f),
                Bone("hair_root", 4, hairRoot, 40f),
                Bone("hair_left", 5, hairLeft, 80f),
                Bone("hair_right", 5, hairRight, 80f),
                Bone("hair_back", 5, hairBack, 110f)
            };

            foreach (var bone in bones)
                report.Add($"bone {bone.name} parent {bone.parent} doc {bone.document}");
            return bones;
        }

        static BoneDef Bone(string name, int parent, Vector2 document, float length)
        {
            return new BoneDef { name = name, parent = parent, document = document, length = Mathf.Max(24f, length) };
        }

        static Vector2 PushApart(Vector2 origin, Vector2 point, Vector2 fallback)
        {
            if (Vector2.Distance(origin, point) >= 28f)
                return point;
            return origin + fallback.normalized * 48f;
        }

        static void WriteRig(
            ISpriteEditorDataProvider provider,
            Sprite[] sprites,
            GameObject prefab,
            BoneDef[] bones,
            Vector2 center,
            List<string> report)
        {
            var character = provider.GetDataProvider<ICharacterDataProvider>();
            var boneProvider = provider.GetDataProvider<ISpriteBoneDataProvider>();
            var meshProvider = provider.GetDataProvider<ISpriteMeshDataProvider>();
            if (character == null || boneProvider == null || meshProvider == null)
                throw new InvalidOperationException("PSD importer is not in Use as Rig mode, so character data cannot be written.");

            var data = character.GetCharacterData();
            data.bones = ToCharacterBones(bones);
            data.pivot = new Vector2(0.5f, 0.5f);
            if (data.parts == null)
                throw new InvalidOperationException("The PSD importer returned no character parts.");

            var rects = provider.GetSpriteRects().ToDictionary(rect => Norm(rect.spriteID.ToString()), rect => rect);
            var texture = provider.GetDataProvider<ITextureDataProvider>()?.GetReadableTexture2D();
            Color32[] pixels = null;
            var texWidth = 0;
            if (texture != null)
            {
                pixels = texture.GetPixels32();
                texWidth = texture.width;
            }

            for (var i = 0; i < data.parts.Length; i++)
            {
                var part = data.parts[i];
                if (!rects.TryGetValue(Norm(part.spriteId), out var rect))
                    continue;

                var influence = InfluenceFor(rect.name);
                part.bones = influence.Select(name => IndexOf(bones, name)).ToArray();
                data.parts[i] = part;
                if (influence.Length == 0)
                {
                    boneProvider.SetBones(rect.spriteID, new List<SpriteBone>());
                    continue;
                }

                var sprite = sprites.FirstOrDefault(item => string.Equals(item.name, rect.name, StringComparison.OrdinalIgnoreCase));
                var renderer = prefab.GetComponentsInChildren<SpriteRenderer>(true)
                    .FirstOrDefault(item => string.Equals(item.gameObject.name, rect.name, StringComparison.OrdinalIgnoreCase));
                if (sprite == null || renderer == null)
                    throw new InvalidOperationException("Could not match layer " + rect.name + " to a sprite.");

                var spriteBones = SpriteBones(bones, influence, rect, renderer.transform, center);
                boneProvider.SetBones(rect.spriteID, spriteBones);
                meshProvider.SetVertices(rect.spriteID, Array.Empty<Vertex2DMetaData>());
                meshProvider.SetIndices(rect.spriteID, Array.Empty<int>());
                meshProvider.SetEdges(rect.spriteID, Array.Empty<Vector2Int>());
                report.Add(rect.name + " uses the importer tight mesh, " + spriteBones.Count + " bones");
            }

            character.SetCharacterData(data);
        }

        static SpriteBone[] ToCharacterBones(BoneDef[] bones)
        {
            var output = new SpriteBone[bones.Length];
            for (var i = 0; i < bones.Length; i++)
            {
                var local = bones[i].parent < 0
                    ? bones[i].document
                    : bones[i].document - bones[bones[i].parent].document;
                output[i] = MakeBone(bones[i].name, bones[i].parent, local, bones[i].length, BoneColor(i));
            }

            return output;
        }

        static List<SpriteBone> SpriteBones(BoneDef[] bones, string[] influence, SpriteRect rect, Transform renderer, Vector2 center)
        {
            var list = new List<SpriteBone>(influence.Length);
            var pivotOffset = Vector2.Scale(rect.rect.size, rect.pivot);
            var pivotDoc = PivotDocument(renderer, center);
            for (var i = 0; i < influence.Length; i++)
            {
                var index = IndexOf(bones, influence[i]);
                var parentInSubset = -1;
                var parent = bones[index].parent;
                if (parent >= 0)
                    parentInSubset = Array.IndexOf(influence, bones[parent].name);

                // Document positions, so a new seat bone does not have to exist on the prefab yet.
                var localPixels = parentInSubset < 0
                    ? bones[index].document - pivotDoc + pivotOffset
                    : bones[index].document - bones[parent].document;
                list.Add(MakeBone(influence[i], parentInSubset, localPixels, bones[index].length, BoneColor(index)));
            }

            return list;
        }

        static SpriteBone MakeBone(string name, int parent, Vector2 local, float length, Color color)
        {
            return new SpriteBone
            {
                name = name,
                parentId = parent,
                position = new Vector3(local.x, local.y, 0f),
                rotation = Quaternion.identity,
                length = length,
                color = color,
                guid = Guid.NewGuid().ToString("N")
            };
        }

        static void BuildMesh(
            ISpriteMeshDataProvider meshProvider,
            GUID spriteId,
            Sprite sprite,
            Color32[] pixels,
            int texWidth,
            List<SpriteBone> spriteBones,
            List<string> report)
        {
            var width = Mathf.Max(1, Mathf.RoundToInt(sprite.rect.width));
            var height = Mathf.Max(1, Mathf.RoundToInt(sprite.rect.height));
            var step = Mathf.Clamp(Mathf.RoundToInt(Mathf.Max(width, height) / 26f), 16, 42);
            var cols = Mathf.CeilToInt(width / (float)step) + 1;
            var rows = Mathf.CeilToInt(height / (float)step) + 1;
            var solid = new bool[Mathf.Max(1, cols - 1), Mathf.Max(1, rows - 1)];
            var tr = sprite.textureRect;
            var readable = pixels != null && texWidth > 0;

            for (var py = 0; py < height; py++)
            {
                for (var px = 0; px < width; px++)
                {
                    if (readable && !Opaque(pixels, texWidth, tr, px, py))
                        continue;
                    var cx = Mathf.Min(px / step, solid.GetLength(0) - 1);
                    var cy = Mathf.Min(py / step, solid.GetLength(1) - 1);
                    solid[cx, cy] = true;
                }
            }

            var point = new Dictionary<long, int>();
            var vertices = new List<Vertex2DMetaData>();
            var indices = new List<int>();
            var pivot = sprite.pivot;

            void AddCorner(int gx, int gy)
            {
                var key = ((long)gx << 32) | (uint)gy;
                if (point.ContainsKey(key))
                    return;
                var px = Mathf.Min(gx * step, width);
                var py = Mathf.Min(gy * step, height);
                var position = new Vector2(px - pivot.x, py - pivot.y);
                point[key] = vertices.Count;
                vertices.Add(new Vertex2DMetaData
                {
                    position = position,
                    boneWeight = Weight(position, spriteBones)
                });
            }

            for (var y = 0; y < solid.GetLength(1); y++)
            {
                for (var x = 0; x < solid.GetLength(0); x++)
                {
                    if (!solid[x, y])
                        continue;
                    AddCorner(x, y);
                    AddCorner(x + 1, y);
                    AddCorner(x + 1, y + 1);
                    AddCorner(x, y + 1);
                    var i00 = point[((long)x << 32) | (uint)y];
                    var i10 = point[((long)(x + 1) << 32) | (uint)y];
                    var i11 = point[((long)(x + 1) << 32) | (uint)(y + 1)];
                    var i01 = point[((long)x << 32) | (uint)(y + 1)];
                    indices.Add(i00);
                    indices.Add(i10);
                    indices.Add(i11);
                    indices.Add(i00);
                    indices.Add(i11);
                    indices.Add(i01);
                }
            }

            if (vertices.Count < 3)
                throw new InvalidOperationException("Mesh generation found no opaque pixels on " + sprite.name);

            meshProvider.SetVertices(spriteId, vertices.ToArray());
            meshProvider.SetIndices(spriteId, indices.ToArray());
            meshProvider.SetEdges(spriteId, Array.Empty<Vector2Int>());
            report.Add($"{sprite.name} mesh {vertices.Count} verts, {indices.Count / 3} tris, {spriteBones.Count} bones");
        }

        static bool Opaque(Color32[] pixels, int texWidth, Rect textureRect, int px, int py)
        {
            var tx = Mathf.Clamp(Mathf.FloorToInt(textureRect.x) + px, 0, texWidth - 1);
            var ty = Mathf.Clamp(Mathf.FloorToInt(textureRect.y) + py, 0, pixels.Length / texWidth - 1);
            return pixels[ty * texWidth + tx].a > 16;
        }

        static BoneWeight Weight(Vector2 position, List<SpriteBone> bones)
        {
            if (bones.Count == 1)
            {
                return new BoneWeight { boneIndex0 = 0, weight0 = 1f };
            }

            var absolute = AbsolutePositions(bones);
            var best = 0;
            var second = 0;
            var bestScore = -1f;
            var secondScore = -1f;
            for (var i = 0; i < absolute.Length; i++)
            {
                var score = 1f / (Vector2.Distance(position, absolute[i]) + 12f);
                if (score > bestScore)
                {
                    second = best;
                    secondScore = bestScore;
                    best = i;
                    bestScore = score;
                }
                else if (score > secondScore)
                {
                    second = i;
                    secondScore = score;
                }
            }

            var sum = bestScore + Mathf.Max(0f, secondScore);
            return new BoneWeight
            {
                boneIndex0 = best,
                boneIndex1 = second,
                weight0 = bestScore / sum,
                weight1 = secondScore > 0f ? secondScore / sum : 0f
            };
        }

        static Vector2[] AbsolutePositions(List<SpriteBone> bones)
        {
            var world = new Vector2[bones.Count];
            for (var i = 0; i < bones.Count; i++)
            {
                var local = (Vector2)bones[i].position;
                world[i] = bones[i].parentId < 0 ? local : world[bones[i].parentId] + local;
            }

            return world;
        }

        static string[] InfluenceFor(string layer)
        {
            if (NameIs(layer, "body_skin") || NameIs(layer, "towel") || NameIs(layer, "head_face") || NameIs(layer, "hair")
                || NameIs(layer, "shadow")
                || NameIs(layer, "arm_upper") || NameIs(layer, "arm_fore") || NameIs(layer, "arm_hand"))
                return new[] { "seat", "chest" };
            return Array.Empty<string>();
        }

        static void WriteWeights(List<string> report)
        {
            var prefab = LoadPrefab();
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                instance.transform.position = Vector3.zero;
            try
            {
                var provider = (ISpriteEditorDataProvider)AssetImporter.GetAtPath(PsdPath);
                provider.InitSpriteEditorDataProvider();
                var boneProvider = provider.GetDataProvider<ISpriteBoneDataProvider>();
                var meshProvider = provider.GetDataProvider<ISpriteMeshDataProvider>();
                var character = provider.GetDataProvider<ICharacterDataProvider>().GetCharacterData();
                var docHeight = character.dimension.y > 1 ? character.dimension.y : 1280;
                var center = new Vector2(character.dimension.x > 1 ? character.dimension.x * 0.5f : 360f, docHeight * 0.5f);
                var boneDocument = BoneDocumentPositions(character.bones);
                var sprites = LoadSprites();
                foreach (var rect in provider.GetSpriteRects())
                {
                    var influence = InfluenceFor(rect.name);
                    if (influence.Length == 0)
                        continue;

                    var sprite = sprites.FirstOrDefault(item => string.Equals(item.name, rect.name, StringComparison.OrdinalIgnoreCase));
                    var renderer = instance.GetComponentsInChildren<SpriteRenderer>(true)
                        .FirstOrDefault(item => string.Equals(item.gameObject.name, rect.name, StringComparison.OrdinalIgnoreCase));
                    if (sprite == null || renderer == null)
                        throw new InvalidOperationException("Could not weight layer " + rect.name);

                    var bones = new BoneDef[character.bones.Length];
                    for (var i = 0; i < bones.Length; i++)
                    {
                        bones[i] = new BoneDef
                        {
                            name = character.bones[i].name,
                            parent = character.bones[i].parentId,
                            length = character.bones[i].length,
                            document = boneDocument[i]
                        };
                    }
                    boneProvider.SetBones(rect.spriteID, SpriteBones(bones, influence, rect, renderer.transform, center));

                    var positions = sprite.GetVertexAttribute<Vector3>(VertexAttribute.Position);
                    var indexBuffer = sprite.GetIndices();
                    if (positions.Length < 3 || indexBuffer.Length < 3)
                    {
                        report.Add(rect.name + " has no generated mesh to weight");
                        continue;
                    }

                    var pivotOffset = Vector2.Scale(rect.rect.size, rect.pivot);
                    var planted = 0;
                    var vertices = new Vertex2DMetaData[positions.Length];
                    for (var i = 0; i < positions.Length; i++)
                    {
                        var point = new Vector3(positions[i].x, positions[i].y, 0f);
                        var doc = DocumentOf(renderer.transform.TransformPoint(point), center);
                        var psdY = docHeight - doc.y;
                        var weight = SharedBreathWeight(psdY);
                        if (weight.weight0 > 0.99f)
                            planted++;
                        vertices[i] = new Vertex2DMetaData
                        {
                            position = (Vector2)point * PixelsPerUnit + pivotOffset,
                            boneWeight = weight
                        };
                    }
                    report.Add(rect.name + " planted " + planted + " of " + vertices.Length + " outline verts");

                    var indices = new int[indexBuffer.Length];
                    for (var i = 0; i < indexBuffer.Length; i++)
                        indices[i] = indexBuffer[i];
                    meshProvider.SetVertices(rect.spriteID, vertices);
                    meshProvider.SetIndices(rect.spriteID, indices);
                    report.Add(rect.name + " weighted " + vertices.Length + " verts to " + string.Join(", ", influence));
                }

                provider.Apply();
                AssetDatabase.ImportAsset(PsdPath, ImportAssetOptions.ForceUpdate);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(instance);
            }
        }

        static void LogSkin(Sprite[] sprites, List<string> report)
        {
            var prefab = LoadPrefab();
            foreach (var sprite in sprites)
            {
                var bones = sprite.GetBones();
                var binds = sprite.GetBindPoses();
                var positions = sprite.GetVertexAttribute<Vector3>(VertexAttribute.Position);
                var first = positions.Length > 0 ? positions[0] : Vector3.zero;
                report.Add($"{sprite.name} imported bones {bones?.Length ?? 0} binds {binds.Length} verts {sprite.GetVertexCount()} first {first}");
                if (bones == null || bones.Length == 0 || binds.Length == 0)
                    continue;

                var renderer = prefab.GetComponentsInChildren<SpriteRenderer>(true)
                    .FirstOrDefault(item => item.sprite == sprite);
                var bone = Find(prefab.transform, bones[0].name);
                var expected = renderer != null ? renderer.transform.InverseTransformPoint(bone.position) : Vector3.zero;
                report.Add($"{sprite.name} bone0 {bones[0].name} imported {bones[0].position} expected {expected} bindT {binds[0].GetColumn(3)}");
            }
        }

        // Character bones are stored as parent-local pixels. Sprite skinning needs the same document position the skeleton uses, or a shared weight shears the mesh at rest.
        static Vector2[] BoneDocumentPositions(UnityEngine.U2D.SpriteBone[] bones)
        {
            var document = new Vector2[bones.Length];
            for (var i = 0; i < bones.Length; i++)
            {
                var local = (Vector2)bones[i].position;
                var parent = bones[i].parentId;
                document[i] = parent < 0 ? local : document[parent] + local;
            }

            return document;
        }

        static float Smooth01(float from, float to, float value)
        {
            if (Mathf.Approximately(from, to))
                return 0f;
            var t = Mathf.Clamp01((value - from) / (to - from));
            return t * t * (3f - 2f * t);
        }

        // PSD y grows downward. Full chest rise at the upper chest, half at the head, zero at the hips and hands.
        static BoneWeight SharedBreathWeight(float psdY)
        {
            float rise;
            if (psdY >= PinPsdY)
                rise = 0f;
            else if (psdY >= ChestPsdY)
                rise = 1f - Smooth01(ChestPsdY, PinPsdY, psdY);
            else
                rise = Mathf.Lerp(1f, 0.5f, Smooth01(ChestPsdY, HeadPsdY, psdY));

            return new BoneWeight
            {
                boneIndex0 = 0,
                boneIndex1 = 1,
                weight0 = 1f - rise,
                weight1 = rise
            };
        }

        static BoneWeight Weight(Vector2 position, Vector2[] bones)
        {
            if (bones.Length == 1)
                return new BoneWeight { boneIndex0 = 0, weight0 = 1f };

            var best = 0;
            var second = 0;
            var bestScore = -1f;
            var secondScore = -1f;
            for (var i = 0; i < bones.Length; i++)
            {
                var score = 1f / (Vector2.Distance(position, bones[i]) + 0.12f);
                if (score > bestScore)
                {
                    second = best;
                    secondScore = bestScore;
                    best = i;
                    bestScore = score;
                }
                else if (score > secondScore)
                {
                    second = i;
                    secondScore = score;
                }
            }

            var sum = bestScore + Mathf.Max(0f, secondScore);
            return new BoneWeight
            {
                boneIndex0 = best,
                boneIndex1 = bones.Length > 1 ? second : 0,
                weight0 = bestScore / sum,
                weight1 = secondScore > 0f ? secondScore / sum : 0f
            };
        }

        static AnimationClip CreateBreathClip(GameObject prefab)
        {
            var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(ClipPath);
            if (clip == null)
            {
                clip = new AnimationClip { frameRate = 30f, name = "SaunaBreath" };
                AssetDatabase.CreateAsset(clip, ClipPath);
            }

            clip.ClearCurves();
            clip.frameRate = 30f;
            // Eight pixels at a vertex fully weighted to the chest. The head is half of that by weight, not by a second motion.
            SetPositionWave(clip, prefab, "chest", 0.08f, 0f);
            SetPositionWave(clip, prefab, "neck", 0f, 0f);
            SetPositionWave(clip, prefab, "head", 0f, 0f);

            var settings = AnimationUtility.GetAnimationClipSettings(clip);
            settings.loopTime = true;
            AnimationUtility.SetAnimationClipSettings(clip, settings);
            EditorUtility.SetDirty(clip);
            return clip;
        }

        static void SetPositionWave(AnimationClip clip, GameObject root, string bone, float rise, float phase)
        {
            var transform = Find(root.transform, bone);
            var path = AnimationUtility.CalculateTransformPath(transform, root.transform);
            var baseline = transform.localPosition.y;
            var x = transform.localPosition.x;
            var z = transform.localPosition.z;
            SetCurve(clip, path, "localPosition.x", _ => x);
            SetCurve(clip, path, "localPosition.z", _ => z);
            SetCurve(clip, path, "localPosition.y", time => baseline + rise * Breath(time, phase));
        }

        static void SetEulerWave(AnimationClip clip, GameObject root, string bone, float degrees, float phase)
        {
            var transform = Find(root.transform, bone);
            var path = AnimationUtility.CalculateTransformPath(transform, root.transform);
            var baseline = transform.localEulerAngles.z;
            if (baseline > 180f)
                baseline -= 360f;
            SetCurve(clip, path, "localEulerAnglesRaw.x", _ => 0f);
            SetCurve(clip, path, "localEulerAnglesRaw.y", _ => 0f);
            SetCurve(clip, path, "localEulerAnglesRaw.z", time => baseline + degrees * Mathf.Sin((time / Cycle) * Mathf.PI * 2f - phase));
        }

        static void SetCurve(AnimationClip clip, string path, string property, Func<float, float> sample)
        {
            var keys = new Keyframe[25];
            for (var i = 0; i < keys.Length; i++)
            {
                var time = Cycle * i / (keys.Length - 1);
                keys[i] = new Keyframe(time, sample(time));
            }

            var curve = new AnimationCurve(keys);
            for (var i = 0; i < curve.length; i++)
                curve.SmoothTangents(i, 0f);
            clip.SetCurve(path, typeof(Transform), property, curve);
        }

        static float Breath(float time, float phase)
        {
            var t = Mathf.Repeat(time - phase, Cycle);
            var inhale = Cycle * InhalePortion;
            if (t < inhale)
            {
                var u = t / inhale;
                return 0.5f - 0.5f * Mathf.Cos(u * Mathf.PI);
            }

            var v = (t - inhale) / (Cycle - inhale);
            return 0.5f + 0.5f * Mathf.Cos(v * Mathf.PI);
        }

        static AnimatorController CreateController(AnimationClip clip)
        {
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            if (controller == null)
                controller = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);

            var machine = controller.layers[0].stateMachine;
            var state = machine.states.Select(child => child.state).FirstOrDefault(item => item.name == "Breath");
            if (state == null)
                state = machine.AddState("Breath");
            state.motion = clip;
            machine.defaultState = state;
            EditorUtility.SetDirty(controller);
            return controller;
        }

        static AnimationClip CreateSteamDrift(SpriteRenderer steam)
        {
            var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(SteamClipPath);
            if (clip == null)
            {
                clip = new AnimationClip { frameRate = 30f, name = "SaunaSteamDrift" };
                AssetDatabase.CreateAsset(clip, SteamClipPath);
            }

            clip.ClearCurves();
            clip.frameRate = 30f;
            var origin = steam.transform.localPosition;
            var color = steam.color;
            SetSteamCurve(clip, "", typeof(Transform), "localPosition.x", time => origin.x + SteamSide * SteamTravel(time));
            SetSteamCurve(clip, "", typeof(Transform), "localPosition.y", time => origin.y + SteamRise * SteamTravel(time));
            SetSteamCurve(clip, "", typeof(Transform), "localPosition.z", _ => origin.z);
            SetSteamCurve(clip, "", typeof(SpriteRenderer), "m_Color.r", _ => color.r);
            SetSteamCurve(clip, "", typeof(SpriteRenderer), "m_Color.g", _ => color.g);
            SetSteamCurve(clip, "", typeof(SpriteRenderer), "m_Color.b", _ => color.b);
            SetSteamCurve(clip, "", typeof(SpriteRenderer), "m_Color.a", time => color.a * SteamWindow(time));

            var settings = AnimationUtility.GetAnimationClipSettings(clip);
            settings.loopTime = true;
            AnimationUtility.SetAnimationClipSettings(clip, settings);
            EditorUtility.SetDirty(clip);
            return clip;
        }

        static float SteamTravel(float time)
        {
            return Mathf.SmoothStep(0.14f, 0.86f, time / SteamCycle);
        }

        static float SteamWindow(float time)
        {
            var u = time / SteamCycle;
            return Mathf.SmoothStep(0f, 0.14f, u) * (1f - Mathf.SmoothStep(0.86f, 1f, u));
        }

        static void SetSteamCurve(AnimationClip clip, string path, Type type, string property, Func<float, float> sample)
        {
            var keys = new Keyframe[25];
            for (var i = 0; i < keys.Length; i++)
            {
                var time = SteamCycle * i / (keys.Length - 1);
                keys[i] = new Keyframe(time, sample(time));
            }

            var curve = new AnimationCurve(keys);
            for (var i = 0; i < curve.length; i++)
                curve.SmoothTangents(i, 0f);
            clip.SetCurve(path, type, property, curve);
        }

        static AnimatorController CreateSteamController(AnimationClip clip)
        {
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(SteamControllerPath);
            if (controller == null)
                controller = AnimatorController.CreateAnimatorControllerAtPath(SteamControllerPath);

            var machine = controller.layers[0].stateMachine;
            var state = machine.states.Select(child => child.state).FirstOrDefault(item => item.name == "Drift");
            if (state == null)
                state = machine.AddState("Drift");
            state.motion = clip;
            machine.defaultState = state;
            EditorUtility.SetDirty(controller);
            return controller;
        }

        static Material CreateSweatMaterial(Sprite[] sprites)
        {
            var shader = Shader.Find("Happi/SaunaSweat");
            if (shader == null)
                throw new InvalidOperationException("Happi/SaunaSweat shader did not compile.");
            var material = AssetDatabase.LoadAssetAtPath<Material>(SweatMatPath);
            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, SweatMatPath);
            }
            material.shader = shader;
            material.SetFloat("_Speed", 0.08f);
            material.SetFloat("_DripPixels", 40f);
            var body = sprites.FirstOrDefault(item => NameIs(item.name, "body_skin"));
            if (body != null && body.texture != null && body.texture.width > 0 && body.texture.height > 0)
            {
                var rect = body.textureRect;
                float width = body.texture.width;
                float height = body.texture.height;
                material.SetVector("_TexelSize", new Vector4(1f / width, 1f / height, width, height));
                material.SetVector("_UvRect", new Vector4(
                    rect.x / width,
                    rect.y / height,
                    (rect.x + rect.width) / width,
                    (rect.y + rect.height) / height));
            }
            EditorUtility.SetDirty(material);
            return material;
        }

        static void ApplySweat(SpriteRenderer renderer, Material sweat)
        {
            renderer.sharedMaterial = sweat;
            var sprite = renderer.sprite;
            if (sprite == null || sprite.texture == null || sprite.texture.width <= 0)
                return;

            var rect = sprite.textureRect;
            float width = sprite.texture.width;
            float height = sprite.texture.height;
            var block = new MaterialPropertyBlock();
            renderer.GetPropertyBlock(block);
            block.SetVector("_TexelSize", new Vector4(1f / width, 1f / height, width, height));
            block.SetVector("_UvRect", new Vector4(
                rect.x / width,
                rect.y / height,
                (rect.x + rect.width) / width,
                (rect.y + rect.height) / height));
            block.SetFloat("_Speed", 0.08f);
            block.SetFloat("_DripPixels", 40f);
            renderer.SetPropertyBlock(block);
        }

        static void RemoveAddedHeat(List<string> report)
        {
            var pipeline = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(PipelinePath);
            var renderer = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(RendererPath);
            if (pipeline == null || renderer == null)
            {
                report.Add("no added heat renderer to remove");
                return;
            }

            var pipelineObject = new SerializedObject(pipeline);
            var list = pipelineObject.FindProperty("m_RendererDataList");
            var kept = new List<UnityEngine.Object>();
            for (var i = 0; i < list.arraySize; i++)
            {
                var entry = list.GetArrayElementAtIndex(i).objectReferenceValue;
                if (entry != null && entry != renderer)
                    kept.Add(entry);
            }
            if (kept.Count == list.arraySize)
            {
                report.Add("heat renderer already off the pipeline");
                return;
            }

            list.arraySize = kept.Count;
            for (var i = 0; i < kept.Count; i++)
                list.GetArrayElementAtIndex(i).objectReferenceValue = kept[i];
            var defaultIndex = pipelineObject.FindProperty("m_DefaultRendererIndex");
            if (defaultIndex != null && defaultIndex.intValue >= kept.Count)
                defaultIndex.intValue = 0;
            pipelineObject.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(pipeline);
            report.Add("removed the added heat renderer from the pipeline");
        }

        static void CreateScene(GameObject prefab, RuntimeAnimatorController controller, Material sweat, List<string> report)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var character = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            character.transform.position = Vector3.zero;

            var animator = character.GetComponent<Animator>();
            if (animator == null)
                animator = character.AddComponent<Animator>();
            animator.runtimeAnimatorController = controller;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            animator.applyRootMotion = false;

            foreach (var renderer in character.GetComponentsInChildren<SpriteRenderer>(true))
            {
                var part = renderer.gameObject.name;
                if (NameIs(part, "body_skin") || NameIs(part, "arm_upper") || NameIs(part, "arm_fore") || NameIs(part, "arm_hand"))
                    ApplySweat(renderer, sweat);
            }

            var steamRenderer = character.GetComponentsInChildren<SpriteRenderer>(true)
                .FirstOrDefault(item => NameIs(item.gameObject.name, "steam"));
            if (steamRenderer == null)
                throw new InvalidOperationException("Missing PSD layer 'steam'.");
            var steamOrder = steamRenderer.sortingOrder;
            if (steamRenderer.transform.parent != character.transform)
                steamRenderer.transform.SetParent(character.transform, true);
            steamRenderer.sortingOrder = steamOrder;
            var drift = CreateSteamDrift(steamRenderer);
            var steamAnimator = steamRenderer.gameObject.AddComponent<Animator>();
            steamAnimator.runtimeAnimatorController = CreateSteamController(drift);
            steamAnimator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            report.Add("painted steam drifts on " + steamRenderer.gameObject.name);

            var cameraObject = new GameObject("Main Camera");
            cameraObject.tag = "MainCamera";
            var camera = cameraObject.AddComponent<Camera>();
            camera.orthographic = true;
            camera.orthographicSize = 1280f / PixelsPerUnit * 0.5f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.08f, 0.05f, 0.04f, 1f);
            camera.nearClipPlane = 0.01f;
            camera.farClipPlane = 30f;
            camera.transform.position = new Vector3(0f, 0f, -10f);
            cameraObject.AddComponent<AudioListener>();
            var extra = cameraObject.AddComponent<UniversalAdditionalCameraData>();
            extra.SetRenderer(0);
            extra.renderShadows = false;
            extra.renderPostProcessing = false;

            EditorSceneManager.SaveScene(scene, ScenePath);
            report.Add("scene " + ScenePath);
        }

        static void CapturePoses(AnimationClip clip)
        {
            var scene = EditorSceneManager.OpenScene(ScenePath);
            var character = scene.GetRootGameObjects().First(go => go.GetComponentInChildren<SpriteRenderer>() != null);
            var camera = Camera.main;
            if (camera == null)
                throw new InvalidOperationException("Sauna test scene has no main camera.");

            AnimationMode.StartAnimationMode();
            try
            {
                CaptureAt(character, camera, clip, 0f, "sauna-rest.png");
                CaptureAt(character, camera, clip, Cycle * InhalePortion, "sauna-inhale.png");
                CaptureAt(character, camera, clip, Cycle * 0.78f, "sauna-exhale.png");
            }
            finally
            {
                AnimationMode.StopAnimationMode();
            }
        }

        static void CaptureAt(GameObject character, Camera camera, AnimationClip clip, float time, string file)
        {
            AnimationMode.BeginSampling();
            AnimationMode.SampleAnimationClip(character, clip, time);
            AnimationMode.EndSampling();
            DeformSkins();
            Render(camera, Path.Combine(ShotFolder, file));
        }

        static void DeformSkins()
        {
            var deform = typeof(SpriteSkin).GetMethod("DeformForPreviewUpdate", BindingFlags.Instance | BindingFlags.NonPublic);
            if (deform == null)
                throw new InvalidOperationException("SpriteSkin preview deform is missing, so the breath frames cannot be captured.");

            foreach (var skin in UnityEngine.Object.FindObjectsByType<SpriteSkin>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                skin.alwaysUpdate = true;
                deform.Invoke(skin, null);
            }
        }

        public static void Render(Camera camera, string path)
        {
            var rt = new RenderTexture(720, 1280, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var previous = camera.targetTexture;
            camera.targetTexture = rt;
            camera.Render();
            var previousActive = RenderTexture.active;
            RenderTexture.active = rt;
            var image = new Texture2D(720, 1280, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, 720, 1280), 0, 0);
            image.Apply();
            File.WriteAllBytes(path, image.EncodeToPNG());
            camera.targetTexture = previous;
            RenderTexture.active = previousActive;
            UnityEngine.Object.DestroyImmediate(image);
            UnityEngine.Object.DestroyImmediate(rt);
            Debug.Log("Wrote " + path);
        }

        static Transform Find(Transform root, string name)
        {
            foreach (var transform in root.GetComponentsInChildren<Transform>(true))
            {
                if (transform.name == name)
                    return transform;
            }

            throw new InvalidOperationException("Missing bone '" + name + "' under " + root.name);
        }

        static int IndexOf(BoneDef[] bones, string name)
        {
            for (var i = 0; i < bones.Length; i++)
            {
                if (bones[i].name == name)
                    return i;
            }

            throw new InvalidOperationException("Unknown bone " + name);
        }

        static bool NameIs(string value, string expected)
        {
            return string.Equals(value, expected, StringComparison.OrdinalIgnoreCase);
        }

        static string Norm(string id)
        {
            return (id ?? string.Empty).Replace("-", "").ToLowerInvariant();
        }

        static Color BoneColor(int index)
        {
            var colors = new[]
            {
                new Color(0.9f, 0.3f, 0.3f),
                new Color(0.95f, 0.55f, 0.3f),
                new Color(0.95f, 0.85f, 0.35f),
                new Color(0.4f, 0.8f, 0.4f),
                new Color(0.35f, 0.7f, 0.95f),
                new Color(0.45f, 0.45f, 0.95f),
                new Color(0.7f, 0.45f, 0.9f),
                new Color(0.9f, 0.5f, 0.7f)
            };
            return colors[index % colors.Length];
        }

        static void SetBool(SerializedObject so, string name, bool value)
        {
            var property = so.FindProperty(name);
            if (property != null)
                property.boolValue = value;
        }

        static void SetInt(SerializedProperty parent, string name, int value)
        {
            if (parent == null)
                return;
            var property = string.IsNullOrEmpty(name) ? parent : parent.FindPropertyRelative(name);
            if (property == null)
                return;
            if (property.propertyType == SerializedPropertyType.Boolean)
                property.boolValue = value != 0;
            else
                property.intValue = value;
        }

        static void SetFloat(SerializedProperty parent, string name, float value)
        {
            var property = parent != null ? parent.FindPropertyRelative(name) : null;
            if (property != null)
                property.floatValue = value;
        }
    }

    [InitializeOnLoad]
    static class SaunaPlayCapture
    {
        const string PlayFlag = "Happi.Sauna.PlayCapture";
        const string Trigger = @"E:\LOOT\sauna-test-shots\play-requested.txt";
        const string ScenePath = "Assets/HerRoom/Sauna/SaunaTest.unity";
        static int s_Shots;
        static float s_NextTime;

        static SaunaPlayCapture()
        {
            var requested = File.Exists(Trigger) || SessionState.GetBool(PlayFlag, false);
            if (!requested)
                return;
            SessionState.SetBool(PlayFlag, true);
            if (string.IsNullOrEmpty(SessionState.GetString(PlayFlag + ".since", "")))
                SessionState.SetString(PlayFlag + ".since", DateTime.UtcNow.Ticks.ToString());
            s_Shots = 0;
            s_NextTime = 2.4f;
            UnityEditor.EditorApplication.playModeStateChanged += OnPlayMode;
            UnityEditor.EditorApplication.update += Tick;
        }

        static void OnPlayMode(UnityEditor.PlayModeStateChange state)
        {
            if (state != UnityEditor.PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(PlayFlag, false))
                return;

            try
            {
                var camera = Camera.main;
                if (camera == null)
                    throw new InvalidOperationException("Sauna play mode has no camera.");
                var animator = UnityEngine.Object.FindAnyObjectByType<Animator>();
                Directory.CreateDirectory(@"E:\LOOT\sauna-test-shots");
                var samples = new[] { 0.5f, 0f, 0.75f };
                for (var i = 0; i < samples.Length; i++)
                {
                    if (animator != null)
                    {
                        animator.Play("Breath", 0, samples[i]);
                        animator.Update(0f);
                    }
                    DeformPlayingSkins();
                    SaunaSceneSetup.Render(camera, Path.Combine(@"E:\LOOT\sauna-test-shots", "sauna-play-" + i + ".png"));
                    s_Shots++;
                }
                Finish(0);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                Finish(1);
            }
        }

        static void DeformPlayingSkins()
        {
            var deform = typeof(SpriteSkin).GetMethod("DeformForPreviewUpdate", BindingFlags.Instance | BindingFlags.NonPublic);
            if (deform == null)
                return;
            foreach (var skin in UnityEngine.Object.FindObjectsByType<SpriteSkin>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                deform.Invoke(skin, null);
        }

        static void Tick()
        {
            var started = SessionState.GetString(PlayFlag + ".since", "0");
            long.TryParse(started, out var ticks);
            var elapsed = ticks > 0 ? TimeSpan.FromTicks(DateTime.UtcNow.Ticks - ticks).TotalSeconds : 0;
            if (elapsed > 120)
            {
                Finish(s_Shots > 0 ? 0 : 2);
                return;
            }

            UnityEditor.EditorApplication.QueuePlayerLoopUpdate();
            if (!UnityEditor.EditorApplication.isPlaying)
            {
                if (!SessionState.GetBool(PlayFlag + ".launching", false))
                {
                    SessionState.SetBool(PlayFlag + ".launching", true);
                    EditorSceneManager.OpenScene(ScenePath);
                    UnityEditor.EditorApplication.EnterPlaymode();
                }
                return;
            }

            if (Time.time < s_NextTime || s_Shots >= 3)
                return;

            var camera = Camera.main;
            if (camera == null)
                return;
            Directory.CreateDirectory(@"E:\LOOT\sauna-test-shots");
            SaunaSceneSetup.Render(camera, Path.Combine(@"E:\LOOT\sauna-test-shots", "sauna-play-" + s_Shots + ".png"));
            s_Shots++;
            s_NextTime += 2.4f;
            if (s_Shots < 3)
                return;

            Finish(0);
        }

        static void Finish(int code)
        {
            UnityEditor.EditorApplication.update -= Tick;
            UnityEditor.EditorApplication.playModeStateChanged -= OnPlayMode;
            SessionState.SetBool(PlayFlag, false);
            SessionState.SetBool(PlayFlag + ".launching", false);
            if (File.Exists(Trigger))
                File.Delete(Trigger);
            if (UnityEditor.EditorApplication.isPlaying)
                UnityEditor.EditorApplication.isPlaying = false;
            UnityEditor.EditorApplication.Exit(code);
        }
    }
}

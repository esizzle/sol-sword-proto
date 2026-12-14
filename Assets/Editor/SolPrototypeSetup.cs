using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;
using Sol.Combat;
using Sol.Player;
using Sol.Training;
using Sol.UI;

namespace Sol.EditorTools
{
    /// <summary>
    /// One-click generator for the SOL training-arena prototype: materials, attack data, prefabs and the scene.
    /// Menu: SOL ▸ Build Training Arena. Re-running rebuilds prefabs and the scene but keeps existing attack tuning
    /// (use SOL ▸ Regenerate Attack Data to reset it).
    /// </summary>
    public static class SolPrototypeSetup
    {
        public const string ScenePath = "Assets/Scenes/TrainingArena.unity";
        const string MaterialsDir = "Assets/Materials";
        const string PrefabsDir = "Assets/Prefabs";
        const string AttacksDir = "Assets/ScriptableObjects/Attacks";
        const string LibraryPath = "Assets/ScriptableObjects/AttackLibrary.asset";
        const string InputPath = "Assets/Input/SolControls.inputactions";
        const string VolumeProfilePath = "Assets/Settings/SampleSceneProfile.asset";

        static bool _batch;

        // ───────────────────────────────────────────── Menu entry points

        [MenuItem("SOL/Build Training Arena", priority = 0)]
        public static void BuildFromMenu()
        {
            _batch = false;
            if (File.Exists(ScenePath) &&
                !EditorUtility.DisplayDialog("SOL Setup",
                    "This rebuilds TrainingArena.unity and the prototype prefabs (attack tuning is kept). Continue?",
                    "Build", "Cancel"))
                return;
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            WithTmpEssentials(() => BuildAll(overwriteAttacks: false),
                () => Debug.LogError("[SOL] TextMeshPro essentials could not be imported. Use Window > TextMeshPro > Import TMP Essential Resources, then run SOL > Build Training Arena again."));
        }

        [MenuItem("SOL/Regenerate Attack Data (resets tuning)", priority = 20)]
        public static void RegenerateAttacksFromMenu()
        {
            if (!EditorUtility.DisplayDialog("SOL Setup",
                    "Overwrite all 15 attack assets with the default poses, timings and damage?", "Overwrite", "Cancel"))
                return;
            CreateAttackData(overwrite: true);
            AssetDatabase.SaveAssets();
        }

        [MenuItem("SOL/Run Attack Verification", priority = 40)]
        public static void VerifyFromMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            bool ok = SolAttackVerifier.Run(out string report);
            Debug.Log(report);
            EditorUtility.DisplayDialog("SOL Attack Verification", ok ? "All checks passed. See Console for the report." : "Some checks FAILED. See Console.", "OK");
        }

        /// <summary>
        /// Command line (do NOT pass -quit; this method exits Unity itself):
        /// Unity -batchmode -nographics -projectPath ... -executeMethod Sol.EditorTools.SolPrototypeSetup.BuildAndVerifyBatch
        /// Exit codes: 0 pass, 1 exception, 2 TMP essentials unavailable, 3 verification failed.
        /// </summary>
        public static void BuildAndVerifyBatch()
        {
            _batch = true;
            WithTmpEssentials(() =>
            {
                int code = 0;
                try
                {
                    BuildAll(overwriteAttacks: false);
                    bool ok = SolAttackVerifier.Run(out string report);
                    Debug.Log(report);
                    if (!ok) code = 3;
                }
                catch (System.Exception e)
                {
                    Debug.LogException(e);
                    code = 1;
                }
                EditorApplication.Exit(code);
            }, () =>
            {
                Debug.LogError("[SOL] TMP essentials unavailable");
                EditorApplication.Exit(2);
            });
        }

        // ───────────────────────────────────────────── TextMeshPro

        static bool TmpReady() => Resources.Load<TMP_Settings>("TMP Settings") != null;

        /// <summary>
        /// Runs <paramref name="onReady"/> once the TMP Essential Resources exist, importing them first if needed.
        /// Package import is asynchronous (it completes on a later editor update, also in batch mode), so we wait for it.
        /// </summary>
        static void WithTmpEssentials(System.Action onReady, System.Action onFailed)
        {
            if (TmpReady()) { onReady(); return; }

            string pkgPath = null;
            var info = UnityEditor.PackageManager.PackageInfo.FindForAssetPath("Packages/com.unity.ugui/package.json");
            if (info != null && Directory.Exists(info.resolvedPath))
                pkgPath = Directory.GetFiles(info.resolvedPath, "*.unitypackage", SearchOption.AllDirectories)
                    .FirstOrDefault(p => Path.GetFileName(p).Contains("Essential"));
            if (pkgPath == null) { onFailed(); return; }

            Debug.Log($"[SOL] Importing TMP Essential Resources from {pkgPath}");
            double deadline = EditorApplication.timeSinceStartup + 180.0;
            bool finished = false;

            void Complete(bool success)
            {
                if (finished) return;
                finished = true;
                AssetDatabase.importPackageCompleted -= OnCompleted;
                AssetDatabase.importPackageFailed -= OnFailed;
                EditorApplication.update -= Poll;
                // Give the importer one more tick so TMP Settings is loadable.
                EditorApplication.delayCall += () =>
                {
                    AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
                    if (success && TmpReady()) { Debug.Log("[SOL] TMP Essential Resources imported"); onReady(); }
                    else onFailed();
                };
            }
            void OnCompleted(string _) => Complete(true);
            void OnFailed(string _, string error) { Debug.LogError($"[SOL] TMP import failed: {error}"); Complete(false); }
            void Poll()
            {
                if (TmpReady()) Complete(true);
                else if (EditorApplication.timeSinceStartup > deadline) Complete(false);
            }

            AssetDatabase.importPackageCompleted += OnCompleted;
            AssetDatabase.importPackageFailed += OnFailed;
            EditorApplication.update += Poll;
            AssetDatabase.ImportPackage(pkgPath, false);
        }

        static TMP_FontAsset DefaultFont => TMP_Settings.defaultFontAsset;

        // ───────────────────────────────────────────── Orchestration

        public static void BuildAll(bool overwriteAttacks)
        {
            // Make sure nothing is mid-import: references to assets that get re-imported during the build are lost.
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            EnsureFolder("Assets/Scenes");
            EnsureFolder(MaterialsDir);
            EnsureFolder(PrefabsDir);
            EnsureFolder("Assets/ScriptableObjects");
            EnsureFolder(AttacksDir);

            var mats = new Mats();
            var library = CreateAttackData(overwriteAttacks);
            AssetDatabase.ImportAsset(InputPath, ImportAssetOptions.ForceSynchronousImport);
            var input = AssetDatabase.LoadAssetAtPath<InputActionAsset>(InputPath);
            if (input == null) Debug.LogError($"[SOL] Input actions not found at {InputPath}");

            GameObject swordPrefab = BuildSwordPrefab(mats);
            GameObject dummyPrefab = BuildDummyPrefab(mats);
            DamageNumber damageNumberPrefab = BuildDamageNumberPrefab();

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            BuildEnvironment(mats);

            var spawn = new GameObject("PlayerSpawn").transform;
            spawn.SetPositionAndRotation(new Vector3(0f, 0f, -4f), Quaternion.identity);

            var dummy = (GameObject)PrefabUtility.InstantiatePrefab(dummyPrefab);
            dummy.transform.SetPositionAndRotation(Vector3.zero, Quaternion.Euler(0f, 180f, 0f));

            GameObject player = BuildPlayer(mats, swordPrefab, library, input, spawn);
            PrefabUtility.SaveAsPrefabAssetAndConnect(player, $"{PrefabsDir}/Player.prefab", InteractionMode.AutomatedAction);

            BuildUI(player, dummy.GetComponent<TrainingDummy>(), damageNumberPrefab);

            EditorSceneManager.SaveScene(scene, ScenePath);
            int repaired = RepairReferences(out string repairReport);
            Debug.Log(repairReport);
            if (repaired < 0) Debug.LogError("[SOL] Some references are still missing after the build. See the [SOL Repair] report.");
            AddSceneToBuildSettings(ScenePath);
            AssetDatabase.SaveAssets();
            Debug.Log("[SOL] Training arena built. Press Play. (Controller or WASD/mouse; F1 toggles the debug panel.)");
        }

        // ───────────────────────────────────────────── Materials

        class Mats
        {
            public readonly Material Floor = Lit("Floor_DarkMetal", new Color(0.16f, 0.165f, 0.175f), 0.75f, 0.45f);
            public readonly Material Wall = Lit("Wall_GreyMetal", new Color(0.22f, 0.225f, 0.235f), 0.6f, 0.35f);
            public readonly Material Structure = Lit("Structure_Black", new Color(0.03f, 0.03f, 0.035f), 0.4f, 0.55f);
            public readonly Material AccentRed = Lit("Accent_Red", Color.black, 0f, 0.5f, new Color(1f, 0.08f, 0.04f) * 3f);
            public readonly Material AccentOrange = Lit("Accent_Orange", Color.black, 0f, 0.5f, new Color(1f, 0.42f, 0.08f) * 2.5f);
            public readonly Material Blade = Lit("Sword_Blade", new Color(0.12f, 0.12f, 0.13f), 0.95f, 0.85f);
            public readonly Material BladeEdge = Lit("Sword_EdgeGlow", new Color(0.3f, 0.02f, 0.02f), 0f, 0.6f, new Color(1f, 0.05f, 0.03f) * 4f);
            public readonly Material Handle = Lit("Sword_Handle", new Color(0.02f, 0.02f, 0.02f), 0.2f, 0.3f);
            public readonly Material Arm = Lit("Player_ArmArmour", new Color(0.09f, 0.09f, 0.1f), 0.7f, 0.45f);
            public readonly Material Dummy = Lit("Dummy_Body", new Color(0.36f, 0.33f, 0.29f), 0.1f, 0.25f, Color.black);
            public readonly Material DummyJoint = Lit("Dummy_Joint", new Color(0.05f, 0.05f, 0.05f), 0.5f, 0.4f);
        }

        static Material Lit(string name, Color baseColor, float metallic, float smoothness, Color? emission = null)
        {
            string path = $"{MaterialsDir}/{name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                var shader = Shader.Find("Universal Render Pipeline/Lit");
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.SetColor("_BaseColor", baseColor);
            mat.SetFloat("_Metallic", metallic);
            mat.SetFloat("_Smoothness", smoothness);
            if (emission.HasValue)
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", emission.Value);
                mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            }
            else mat.DisableKeyword("_EMISSION");
            EditorUtility.SetDirty(mat);
            return mat;
        }

        // ───────────────────────────────────────────── Primitive helpers

        static GameObject Prim(PrimitiveType type, string name, Transform parent, Vector3 localPos, Vector3 localScale,
            Material mat, bool keepCollider = false, Quaternion? localRot = null)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = localRot ?? Quaternion.identity;
            go.transform.localScale = localScale;
            if (mat != null) go.GetComponent<Renderer>().sharedMaterial = mat;
            if (!keepCollider) Object.DestroyImmediate(go.GetComponent<Collider>());
            return go;
        }

        static Transform Empty(string name, Transform parent, Vector3 localPos)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.localPosition = localPos;
            return t;
        }

        static void Set(Object target, string property, Object value)
        {
            var so = new SerializedObject(target);
            var p = so.FindProperty(property);
            if (p == null) { Debug.LogError($"[SOL] {target.GetType().Name}.{property} not found"); return; }
            p.objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        static void SetArray(Object target, string property, Object[] values)
        {
            var so = new SerializedObject(target);
            var p = so.FindProperty(property);
            p.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++) p.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        // ───────────────────────────────────────────── Sword

        static GameObject BuildSwordPrefab(Mats m)
        {
            var root = new GameObject("MartianSword");
            var t = root.transform;
            // Grip origin is where the hand holds the sword. Blade runs along +Y, cutting edges along ±X.
            Prim(PrimitiveType.Cylinder, "Handle", t, new Vector3(0f, -0.09f, 0f), new Vector3(0.034f, 0.1f, 0.034f), m.Handle);
            Prim(PrimitiveType.Sphere, "Pommel", t, new Vector3(0f, -0.2f, 0f), new Vector3(0.05f, 0.05f, 0.05f), m.Structure);
            Prim(PrimitiveType.Cube, "Guard", t, new Vector3(0f, 0.015f, 0f), new Vector3(0.17f, 0.03f, 0.05f), m.Structure);
            Prim(PrimitiveType.Cube, "GuardGlow", t, new Vector3(0f, 0.015f, 0f), new Vector3(0.12f, 0.012f, 0.055f), m.BladeEdge);
            Prim(PrimitiveType.Cube, "Blade", t, new Vector3(0f, 0.53f, 0f), new Vector3(0.05f, 1.0f, 0.012f), m.Blade);
            Prim(PrimitiveType.Cube, "Edge_R", t, new Vector3(0.026f, 0.52f, 0f), new Vector3(0.005f, 0.98f, 0.008f), m.BladeEdge);
            Prim(PrimitiveType.Cube, "Edge_L", t, new Vector3(-0.026f, 0.52f, 0f), new Vector3(0.005f, 0.98f, 0.008f), m.BladeEdge);
            Prim(PrimitiveType.Cube, "TipPoint", t, new Vector3(0f, 1.03f, 0f), new Vector3(0.036f, 0.036f, 0.012f), m.Blade,
                localRot: Quaternion.Euler(0f, 0f, 45f));
            var bladeBase = Empty("BladeBase", t, new Vector3(0f, 0.04f, 0f));
            var bladeTip = Empty("BladeTip", t, new Vector3(0f, 1.05f, 0f));

            var hd = root.AddComponent<SwordHitDetection>();
            Set(hd, "bladeBase", bladeBase);
            Set(hd, "bladeTip", bladeTip);

            foreach (var r in root.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = ShadowCastingMode.On;
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, $"{PrefabsDir}/MartianSword.prefab");
            Object.DestroyImmediate(root);
            return prefab;
        }

        // ───────────────────────────────────────────── Dummy

        static GameObject BuildDummyPrefab(Mats m)
        {
            var root = new GameObject("TrainingDummy");
            var dummy = root.AddComponent<TrainingDummy>();
            var t = root.transform;

            // Local +Z is the dummy's front, +X its right-hand side.
            void Region(PrimitiveType type, BodyRegion region, Vector3 pos, Vector3 scale)
            {
                var go = Prim(type, region.ToString(), t, pos, scale, m.Dummy, keepCollider: true);
                var hb = go.AddComponent<DummyHitbox>();
                hb.Configure(region, dummy);
                SetArray(hb, "flashRenderers", new Object[] { go.GetComponent<Renderer>() });
            }

            Region(PrimitiveType.Sphere, BodyRegion.Head, new Vector3(0f, 1.65f, 0f), new Vector3(0.26f, 0.26f, 0.26f));
            Region(PrimitiveType.Cube, BodyRegion.Torso, new Vector3(0f, 1.2f, 0f), new Vector3(0.42f, 0.6f, 0.24f));
            Region(PrimitiveType.Capsule, BodyRegion.LeftArm, new Vector3(-0.3f, 1.17f, 0f), new Vector3(0.13f, 0.33f, 0.13f));
            Region(PrimitiveType.Capsule, BodyRegion.RightArm, new Vector3(0.3f, 1.17f, 0f), new Vector3(0.13f, 0.33f, 0.13f));
            Region(PrimitiveType.Capsule, BodyRegion.LeftLeg, new Vector3(-0.12f, 0.45f, 0f), new Vector3(0.18f, 0.43f, 0.18f));
            Region(PrimitiveType.Capsule, BodyRegion.RightLeg, new Vector3(0.12f, 0.45f, 0f), new Vector3(0.18f, 0.43f, 0.18f));

            // Pelvis counts as torso so there is no gap between torso and legs.
            var pelvis = Prim(PrimitiveType.Cube, "Pelvis", t, new Vector3(0f, 0.86f, 0f), new Vector3(0.36f, 0.14f, 0.22f), m.Dummy, keepCollider: true);
            var phb = pelvis.AddComponent<DummyHitbox>();
            phb.Configure(BodyRegion.Torso, dummy);
            SetArray(phb, "flashRenderers", new Object[] { pelvis.GetComponent<Renderer>() });

            Prim(PrimitiveType.Cylinder, "Neck", t, new Vector3(0f, 1.52f, 0f), new Vector3(0.09f, 0.03f, 0.09f), m.DummyJoint);
            Prim(PrimitiveType.Cube, "Visor", t, new Vector3(0f, 1.67f, 0.115f), new Vector3(0.17f, 0.035f, 0.03f), m.AccentRed);
            Prim(PrimitiveType.Cube, "ChestMark", t, new Vector3(0f, 1.33f, 0.122f), new Vector3(0.06f, 0.06f, 0.005f), m.AccentOrange);

            // Floor pedestal (visual only).
            Prim(PrimitiveType.Cylinder, "PedestalGlow", t, new Vector3(0f, 0.004f, 0f), new Vector3(1.15f, 0.004f, 1.15f), m.AccentOrange);
            Prim(PrimitiveType.Cylinder, "Pedestal", t, new Vector3(0f, 0.01f, 0f), new Vector3(1.05f, 0.01f, 1.05f), m.Structure);

            var prefab = PrefabUtility.SaveAsPrefabAsset(root, $"{PrefabsDir}/TrainingDummy.prefab");
            Object.DestroyImmediate(root);
            return prefab;
        }

        // ───────────────────────────────────────────── Damage number

        static DamageNumber BuildDamageNumberPrefab()
        {
            var go = new GameObject("DamageNumber");
            var tmp = go.AddComponent<TextMeshPro>();
            if (DefaultFont != null) tmp.font = DefaultFont;
            tmp.text = "30";
            tmp.fontSize = 3f;
            tmp.fontStyle = FontStyles.Bold;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            tmp.outlineWidth = 0.2f;
            tmp.outlineColor = new Color32(0, 0, 0, 200);
            tmp.rectTransform.sizeDelta = new Vector2(2f, 0.6f);
            go.AddComponent<DamageNumber>();
            var prefab = PrefabUtility.SaveAsPrefabAsset(go, $"{PrefabsDir}/DamageNumber.prefab");
            Object.DestroyImmediate(go);
            return prefab.GetComponent<DamageNumber>();
        }

        // ───────────────────────────────────────────── Environment

        static void BuildEnvironment(Mats m)
        {
            RenderSettings.skybox = null;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.09f, 0.09f, 0.105f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = new Color(0.03f, 0.025f, 0.025f);
            RenderSettings.fogDensity = 0.025f;

            var arena = new GameObject("Arena").transform;
            const float half = 10f, wallH = 5f, wallT = 0.5f;

            Prim(PrimitiveType.Cube, "Floor", arena, new Vector3(0f, -0.1f, 0f), new Vector3(2f * half, 0.2f, 2f * half), m.Floor, keepCollider: true);
            for (int i = -3; i <= 3; i++)
            {
                Prim(PrimitiveType.Cube, $"FloorSeamX{i}", arena, new Vector3(i * 2.5f, 0.002f, 0f), new Vector3(0.03f, 0.004f, 2f * half), m.Structure);
                Prim(PrimitiveType.Cube, $"FloorSeamZ{i}", arena, new Vector3(0f, 0.002f, i * 2.5f), new Vector3(2f * half, 0.004f, 0.03f), m.Structure);
            }

            Prim(PrimitiveType.Cube, "Wall_N", arena, new Vector3(0f, wallH / 2f, half + wallT / 2f), new Vector3(2f * half + 2f * wallT, wallH, wallT), m.Wall, true);
            Prim(PrimitiveType.Cube, "Wall_S", arena, new Vector3(0f, wallH / 2f, -half - wallT / 2f), new Vector3(2f * half + 2f * wallT, wallH, wallT), m.Wall, true);
            Prim(PrimitiveType.Cube, "Wall_E", arena, new Vector3(half + wallT / 2f, wallH / 2f, 0f), new Vector3(wallT, wallH, 2f * half), m.Wall, true);
            Prim(PrimitiveType.Cube, "Wall_W", arena, new Vector3(-half - wallT / 2f, wallH / 2f, 0f), new Vector3(wallT, wallH, 2f * half), m.Wall, true);

            // Black structural pillars and trims, red/orange accent strips.
            float p = half - 0.3f;
            Vector3[] pillars =
            {
                new Vector3(p, 0, p), new Vector3(-p, 0, p), new Vector3(p, 0, -p), new Vector3(-p, 0, -p),
                new Vector3(0, 0, p), new Vector3(0, 0, -p), new Vector3(p, 0, 0), new Vector3(-p, 0, 0)
            };
            for (int i = 0; i < pillars.Length; i++)
                Prim(PrimitiveType.Cube, $"Pillar{i}", arena, pillars[i] + Vector3.up * (wallH / 2f + 0.1f), new Vector3(0.6f, wallH + 0.2f, 0.6f), m.Structure, true);

            for (int side = 0; side < 4; side++)
            {
                Quaternion rot = Quaternion.Euler(0f, side * 90f, 0f);
                Vector3 inward = rot * new Vector3(0f, 0f, half - 0.03f);
                Vector3 along = rot * new Vector3(2f * half, 0f, 0f);
                Vector3 scaleFor(float h, float d) => new Vector3(Mathf.Abs(along.x) > 1f ? 2f * half : d, h, Mathf.Abs(along.z) > 1f ? 2f * half : d);
                Prim(PrimitiveType.Cube, $"BaseTrim{side}", arena, inward + Vector3.up * 0.15f, scaleFor(0.3f, 0.08f), m.Structure);
                Prim(PrimitiveType.Cube, $"TopTrim{side}", arena, inward + Vector3.up * (wallH - 0.2f), scaleFor(0.4f, 0.08f), m.Structure);
                Prim(PrimitiveType.Cube, $"RedStrip{side}", arena, inward * 0.998f + Vector3.up * 1.1f, scaleFor(0.04f, 0.09f), m.AccentRed);
                Prim(PrimitiveType.Cube, $"OrangeStrip{side}", arena, inward * 0.998f + Vector3.up * 4.2f, scaleFor(0.03f, 0.09f), m.AccentOrange);
            }

            for (int i = -2; i <= 2; i++)
                Prim(PrimitiveType.Cube, $"CeilingBeam{i}", arena, new Vector3(0f, wallH + 0.2f, i * 4f), new Vector3(2f * half, 0.3f, 0.3f), m.Structure);

            // Lighting.
            var lights = new GameObject("Lighting").transform;
            var sun = new GameObject("Key Light").AddComponent<Light>();
            sun.transform.SetParent(lights, false);
            sun.type = LightType.Directional;
            sun.transform.rotation = Quaternion.Euler(58f, -35f, 0f);
            sun.color = new Color(1f, 0.92f, 0.85f);
            sun.intensity = 0.55f;
            sun.shadows = LightShadows.Soft;

            var spot = new GameObject("Dummy Spot").AddComponent<Light>();
            spot.transform.SetParent(lights, false);
            spot.type = LightType.Spot;
            spot.transform.SetPositionAndRotation(new Vector3(0f, 4.8f, -1.2f), Quaternion.Euler(75f, 0f, 0f));
            spot.spotAngle = 70f;
            spot.range = 12f;
            spot.intensity = 18f;
            spot.color = new Color(1f, 0.9f, 0.82f);
            spot.shadows = LightShadows.Soft;

            void Accent(string name, Vector3 pos, Color c, float intensity)
            {
                var l = new GameObject(name).AddComponent<Light>();
                l.transform.SetParent(lights, false);
                l.transform.position = pos;
                l.type = LightType.Point;
                l.color = c;
                l.intensity = intensity;
                l.range = 7f;
                l.shadows = LightShadows.None;
            }
            Color red = new Color(1f, 0.12f, 0.06f), orange = new Color(1f, 0.45f, 0.12f);
            Accent("Red N", new Vector3(0f, 1.2f, half - 0.6f), red, 2.5f);
            Accent("Red S", new Vector3(0f, 1.2f, -half + 0.6f), red, 2.5f);
            Accent("Red E", new Vector3(half - 0.6f, 1.2f, 0f), red, 2.5f);
            Accent("Red W", new Vector3(-half + 0.6f, 1.2f, 0f), red, 2.5f);
            Accent("Orange NE", new Vector3(half - 1f, 4f, half - 1f), orange, 3f);
            Accent("Orange NW", new Vector3(-half + 1f, 4f, half - 1f), orange, 3f);
            Accent("Orange SE", new Vector3(half - 1f, 4f, -half + 1f), orange, 3f);
            Accent("Orange SW", new Vector3(-half + 1f, 4f, -half + 1f), orange, 3f);

            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(VolumeProfilePath);
            if (profile != null)
            {
                var vol = new GameObject("Global Volume").AddComponent<Volume>();
                vol.isGlobal = true;
                vol.sharedProfile = profile;
            }
        }

        // ───────────────────────────────────────────── Player

        static GameObject BuildPlayer(Mats m, GameObject swordPrefab, AttackLibrary library, InputActionAsset input, Transform spawn)
        {
            var player = new GameObject("Player");
            player.tag = "Player";
            player.transform.SetPositionAndRotation(spawn.position, spawn.rotation);

            var cc = player.AddComponent<CharacterController>();
            cc.height = 1.8f;
            cc.radius = 0.35f;
            cc.center = new Vector3(0f, 0.9f, 0f);
            cc.stepOffset = 0.3f;
            cc.skinWidth = 0.03f;

            const float eye = 1.7f;
            var camPivot = Empty("CameraPivot", player.transform, new Vector3(0f, eye, 0f));
            camPivot.gameObject.tag = "MainCamera";
            var cam = camPivot.gameObject.AddComponent<Camera>();
            cam.nearClipPlane = 0.03f;
            cam.farClipPlane = 200f;
            cam.fieldOfView = 75f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.02f, 0.02f, 0.025f);
            camPivot.gameObject.AddComponent<AudioListener>();
            var camData = cam.GetUniversalAdditionalCameraData();
            camData.renderPostProcessing = true;

            var rig = Empty("SwordRig", player.transform, new Vector3(0f, eye, 0f));
            var grip = Empty("SwordGrip", rig, new Vector3(0.28f, -0.36f, 0.42f));
            grip.localRotation = Quaternion.Euler(50f, 0f, 10f);
            var sword = (GameObject)PrefabUtility.InstantiatePrefab(swordPrefab, grip);
            sword.transform.localPosition = Vector3.zero;
            sword.transform.localRotation = Quaternion.identity;

            var arm = Empty("RightArm", rig, Vector3.zero);
            var forearm = Prim(PrimitiveType.Cylinder, "Forearm", arm, Vector3.zero, Vector3.one * 0.07f, m.Arm);
            var hand = Prim(PrimitiveType.Cube, "Hand", arm, Vector3.zero, new Vector3(0.085f, 0.1f, 0.09f), m.Arm);
            forearm.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
            hand.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
            var armComp = arm.gameObject.AddComponent<FirstPersonArm>();
            Set(armComp, "grip", grip);
            Set(armComp, "forearm", forearm.transform);
            Set(armComp, "hand", hand.transform);

            var animator = rig.gameObject.AddComponent<SwordAnimator>();
            Set(animator, "grip", grip);
            Set(animator, "previewAttack", library.Get(AttackDirection.Right, AttackIntensity.Normal));

            var movement = player.AddComponent<PlayerMovement>();
            var look = player.AddComponent<PlayerLook>();
            Set(look, "cameraPivot", camPivot);
            Set(look, "playerCamera", cam);

            var combat = player.AddComponent<CombatController>();
            Set(combat, "attackLibrary", library);
            Set(combat, "swordMotion", animator);
            Set(combat, "hitDetection", sword.GetComponent<SwordHitDetection>());
            Set(combat, "instigator", player);

            var aim = rig.gameObject.AddComponent<SwordRigAim>();
            Set(aim, "look", look);
            Set(aim, "combat", combat);

            var handler = player.AddComponent<PlayerInputHandler>();
            Set(handler, "actions", input);
            Set(handler, "movement", movement);
            Set(handler, "look", look);
            Set(handler, "combat", combat);

            Set(sword.GetComponent<SwordHitDetection>(), "ownerRoot", player.transform);
            return player;
        }

        // ───────────────────────────────────────────── UI

        static void BuildUI(GameObject player, TrainingDummy dummy, DamageNumber damageNumberPrefab)
        {
            var canvasGo = new GameObject("HUD", typeof(RectTransform));
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            // Crosshair: four small bars around a gap.
            var cross = new GameObject("Crosshair", typeof(RectTransform)).GetComponent<RectTransform>();
            cross.SetParent(canvasGo.transform, false);
            cross.anchorMin = cross.anchorMax = new Vector2(0.5f, 0.5f);
            cross.sizeDelta = Vector2.zero;
            void Bar(string n, Vector2 pos, Vector2 size)
            {
                var r = new GameObject(n, typeof(RectTransform), typeof(Image)).GetComponent<RectTransform>();
                r.SetParent(cross, false);
                r.anchoredPosition = pos;
                r.sizeDelta = size;
                var img = r.GetComponent<Image>();
                img.color = new Color(1f, 1f, 1f, 0.8f);
                img.raycastTarget = false;
            }
            Bar("Top", new Vector2(0, 7), new Vector2(2, 7));
            Bar("Bottom", new Vector2(0, -7), new Vector2(2, 7));
            Bar("Left", new Vector2(-7, 0), new Vector2(7, 2));
            Bar("Right", new Vector2(7, 0), new Vector2(7, 2));

            // Debug panel.
            var panel = new GameObject("DebugPanel", typeof(RectTransform), typeof(Image)).GetComponent<RectTransform>();
            panel.SetParent(canvasGo.transform, false);
            panel.anchorMin = panel.anchorMax = panel.pivot = new Vector2(0f, 1f);
            panel.anchoredPosition = new Vector2(16f, -16f);
            panel.sizeDelta = new Vector2(470f, 400f);
            var bg = panel.GetComponent<Image>();
            bg.color = new Color(0f, 0f, 0f, 0.6f);
            bg.raycastTarget = false;

            var textRt = new GameObject("Text", typeof(RectTransform)).GetComponent<RectTransform>();
            textRt.SetParent(panel, false);
            textRt.anchorMin = Vector2.zero;
            textRt.anchorMax = Vector2.one;
            textRt.offsetMin = new Vector2(14f, 10f);
            textRt.offsetMax = new Vector2(-14f, -10f);
            var tmp = textRt.gameObject.AddComponent<TextMeshProUGUI>();
            if (DefaultFont != null) tmp.font = DefaultFont;
            tmp.fontSize = 20f;
            tmp.color = new Color(0.92f, 0.92f, 0.92f);
            tmp.alignment = TextAlignmentOptions.TopLeft;
            tmp.raycastTarget = false;
            tmp.text = "COMBAT DEBUG";

            var dbg = canvasGo.AddComponent<CombatDebugUI>();
            Set(dbg, "combat", player.GetComponent<CombatController>());
            Set(dbg, "input", player.GetComponent<PlayerInputHandler>());
            Set(dbg, "dummy", dummy);
            Set(dbg, "panel", panel.gameObject);
            Set(dbg, "text", tmp);

            var spawner = new GameObject("DamageNumbers").AddComponent<DamageNumberSpawner>();
            Set(spawner, "prefab", damageNumberPrefab);
            Set(spawner, "viewCamera", player.GetComponentInChildren<Camera>());
        }

        // ───────────────────────────────────────────── Attack data

        /// <summary>Creates (or, with overwrite, resets) the 15 attack assets and the library.</summary>
        public static AttackLibrary CreateAttackData(bool overwrite)
        {
            EnsureFolder("Assets/ScriptableObjects");
            EnsureFolder(AttacksDir);
            var all = new List<AttackData>();
            foreach (AttackDirection dir in System.Enum.GetValues(typeof(AttackDirection)))
            foreach (AttackIntensity inten in System.Enum.GetValues(typeof(AttackIntensity)))
            {
                string path = $"{AttacksDir}/Attack_{inten}_{dir}.asset";
                var data = AssetDatabase.LoadAssetAtPath<AttackData>(path);
                bool created = false;
                if (data == null)
                {
                    data = ScriptableObject.CreateInstance<AttackData>();
                    AssetDatabase.CreateAsset(data, path);
                    created = true;
                }
                if (created || overwrite)
                {
                    AttackPresets.Fill(data, dir, inten);
                    EditorUtility.SetDirty(data);
                }
                all.Add(data);
            }

            var library = AssetDatabase.LoadAssetAtPath<AttackLibrary>(LibraryPath);
            if (library == null)
            {
                library = ScriptableObject.CreateInstance<AttackLibrary>();
                AssetDatabase.CreateAsset(library, LibraryPath);
            }
            library.SetAttacks(all);
            EditorUtility.SetDirty(library);
            AssetDatabase.SaveAssets();
            return library;
        }

        [MenuItem("SOL/Repair References", priority = 30)]
        public static void RepairFromMenu()
        {
            int fixedCount = RepairReferences(out string report);
            Debug.Log(report);
            EditorUtility.DisplayDialog("SOL Repair", fixedCount < 0
                ? "Some references could not be repaired. See Console."
                : $"Done. {fixedCount} reference(s) repaired. See Console.", "OK");
        }

        /// <summary>
        /// Re-loads every asset the prototype depends on BY PATH and re-assigns every asset reference held by the
        /// attack library, the Player prefab and the TrainingArena scene, then reads them back to verify.
        /// Asset references can come out empty if an asset was being (re)imported while the build ran, because the
        /// in-memory object we held was replaced. Loading fresh by path afterwards avoids that.
        /// Returns the number of references fixed, or -1 if any are still missing.
        /// </summary>
        public static int RepairReferences(out string report)
        {
            var sb = new System.Text.StringBuilder("[SOL Repair] Reference check\n");
            int fixedCount = 0;
            bool failed = false;

            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            // 1. Attack library contents.
            var library = AssetDatabase.LoadAssetAtPath<AttackLibrary>(LibraryPath);
            if (library == null) { sb.AppendLine($"  MISSING {LibraryPath}"); failed = true; }
            else
            {
                var attacks = new List<AttackData>();
                foreach (AttackDirection dir in System.Enum.GetValues(typeof(AttackDirection)))
                foreach (AttackIntensity inten in System.Enum.GetValues(typeof(AttackIntensity)))
                {
                    var a = AssetDatabase.LoadAssetAtPath<AttackData>($"{AttacksDir}/Attack_{inten}_{dir}.asset");
                    if (a == null) { sb.AppendLine($"  MISSING attack asset {inten} {dir}"); failed = true; }
                    else attacks.Add(a);
                }
                bool libOk = library.Attacks.Count == attacks.Count && library.Attacks.All(x => x != null);
                if (!libOk)
                {
                    library.SetAttacks(attacks);
                    EditorUtility.SetDirty(library);
                    AssetDatabase.SaveAssets();
                    fixedCount++;
                    sb.AppendLine("  fixed AttackLibrary attack list");
                }
            }

            var input = AssetDatabase.LoadAssetAtPath<InputActionAsset>(InputPath);
            if (input == null) { sb.AppendLine($"  MISSING {InputPath}"); failed = true; }
            var dnGo = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabsDir}/DamageNumber.prefab");
            var damageNumber = dnGo != null ? dnGo.GetComponent<DamageNumber>() : null;
            if (damageNumber == null) { sb.AppendLine("  MISSING DamageNumber prefab"); failed = true; }
            var preview = AssetDatabase.LoadAssetAtPath<AttackData>($"{AttacksDir}/Attack_Normal_Right.asset");

            bool Assign(Object target, string prop, Object value, string label)
            {
                if (target == null || value == null) return false;
                var so = new SerializedObject(target);
                var p = so.FindProperty(prop);
                if (p == null || p.objectReferenceValue == value) return false;
                p.objectReferenceValue = value;
                so.ApplyModifiedPropertiesWithoutUndo();
                fixedCount++;
                sb.AppendLine($"  fixed {label}");
                return true;
            }

            // 2. Player prefab.
            string playerPath = $"{PrefabsDir}/Player.prefab";
            if (AssetDatabase.LoadAssetAtPath<GameObject>(playerPath) == null) { sb.AppendLine($"  MISSING {playerPath}"); failed = true; }
            else
            {
                var root = PrefabUtility.LoadPrefabContents(playerPath);
                bool changed = false;
                changed |= Assign(root.GetComponent<PlayerInputHandler>(), "actions", input, "Player > PlayerInputHandler.actions");
                changed |= Assign(root.GetComponent<CombatController>(), "attackLibrary", library, "Player > CombatController.attackLibrary");
                changed |= Assign(root.GetComponentInChildren<SwordAnimator>(), "previewAttack", preview, "Player > SwordAnimator.previewAttack");
                if (changed) PrefabUtility.SaveAsPrefabAsset(root, playerPath);
                PrefabUtility.UnloadPrefabContents(root);
            }

            // 3. Scene (scene-level objects and any overrides on the player instance).
            if (File.Exists(ScenePath))
            {
                var active = EditorSceneManager.GetActiveScene();
                var scene = active.path == ScenePath ? active : EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
                bool changed = false;
                foreach (var sp in Object.FindObjectsByType<DamageNumberSpawner>(FindObjectsSortMode.None))
                    changed |= Assign(sp, "prefab", damageNumber, "Scene > DamageNumberSpawner.prefab");
                foreach (var h in Object.FindObjectsByType<PlayerInputHandler>(FindObjectsSortMode.None))
                    changed |= Assign(h, "actions", input, "Scene > PlayerInputHandler.actions");
                foreach (var c in Object.FindObjectsByType<CombatController>(FindObjectsSortMode.None))
                    changed |= Assign(c, "attackLibrary", library, "Scene > CombatController.attackLibrary");
                if (changed) { EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene); }

                // 4. Verify: every object reference on Sol components in the scene must be set,
                //    and every renderer must have a material.
                foreach (var mb in Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                {
                    string ns = mb != null ? mb.GetType().Namespace : null;
                    if (ns == null || !ns.StartsWith("Sol")) continue;
                    var so = new SerializedObject(mb);
                    var it = so.GetIterator();
                    while (it.NextVisible(true))
                    {
                        if (it.propertyType != SerializedPropertyType.ObjectReference || it.name == "m_Script") continue;
                        if (it.name == "viewCamera" || it.name == "instigator") continue;
                        if (it.objectReferenceValue == null)
                        {
                            failed = true;
                            sb.AppendLine($"  STILL EMPTY {mb.GetType().Name}.{it.propertyPath} on '{mb.name}'");
                        }
                    }
                }
                int noMat = 0;
                foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                    if (r.sharedMaterial == null) { noMat++; if (noMat <= 5) sb.AppendLine($"  renderer without material: {r.name}"); }
                if (noMat > 0) { failed = true; sb.AppendLine($"  {noMat} renderer(s) without material: run SOL > Build Training Arena"); }
            }

            sb.AppendLine(failed ? "[SOL Repair] RESULT: problems remain" : $"[SOL Repair] RESULT: OK ({fixedCount} fixed)");
            report = sb.ToString();
            return failed ? -1 : fixedCount;
        }

        // ───────────────────────────────────────────── Misc

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path)?.Replace('\\', '/');
            if (!string.IsNullOrEmpty(parent) && !AssetDatabase.IsValidFolder(parent)) EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }

        static void AddSceneToBuildSettings(string path)
        {
            var scenes = EditorBuildSettings.scenes.Where(s => s.path != path).ToList();
            scenes.Insert(0, new EditorBuildSettingsScene(path, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }
    }
}

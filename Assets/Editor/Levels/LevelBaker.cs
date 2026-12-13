using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Drifty.EditorTools
{
    /// <summary>
    /// Bakes every level in LevelCatalog into its own self-contained scene (Assets/Scenes/Levels/LevelXX):
    /// road meshes, track data, decals, start gate, themed environment, racers on the grid, camera, lighting and HUD.
    /// Re-run "Drifty/Bake All Levels" after changing a recipe, a theme or the RaceCar prefab.
    /// </summary>
    public static class LevelBaker
    {
        private const string ScenesFolder = "Assets/Scenes/Levels";
        private const string MainMenuScene = "Assets/Scenes/MainMenu.unity";
        private const string MapsFolder = "Assets/Resources/LevelMaps";
        private const string PrefabsFolder = "Assets/Prefabs";
        private const string CarPrefabPath = PrefabsFolder + "/RaceCar.prefab";
        private const string SystemsPrefabPath = PrefabsFolder + "/PersistentSystems.prefab";
        private const string PreviewFolder = "Temp/TrackPreview";

        // =====================================================================
        // Menu entry points
        // =====================================================================

        [MenuItem("Drifty/Bake All Levels")]
        private static void BakeAllMenu() => Debug.Log(BakeAll());

        [MenuItem("Drifty/Preview Track Layouts")]
        private static void PreviewMenu() => Debug.Log(PreviewAll());

        [MenuItem("Drifty/Unlock All Levels")]
        private static void UnlockAllMenu() => LevelProgress.UnlockAll();

        [MenuItem("Drifty/Reset Career Progress")]
        private static void ResetProgressMenu() => LevelProgress.ResetAll();

        public static string BakeAll()
        {
            var report = new StringBuilder();
            AssetFactory.ClearCaches();
            EnsureSystemsPrefab();
            for (int i = 0; i < LevelCatalog.Count; i++)
            {
                report.Append(BakeLevel(i));
            }
            UpdateBuildSettings();
            AssetDatabase.SaveAssets();
            EditorSceneManager.OpenScene(MainMenuScene, OpenSceneMode.Single);
            return report.ToString();
        }

        /// <summary>Builds the layouts only and writes debug maps to Temp/TrackPreview (fast design loop).</summary>
        public static string PreviewAll()
        {
            Directory.CreateDirectory(PreviewFolder);
            var report = new StringBuilder();
            for (int i = 0; i < LevelCatalog.Count; i++)
            {
                TrackLayout layout = TrackShapeBuilder.Build(LevelCatalog.Get(i));
                Texture2D tex = MapRenderer.RenderDebug(layout, 900);
                File.WriteAllBytes($"{PreviewFolder}/{LevelProgress.SceneName(i)}.png", tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                report.Append(layout.Report);
            }
            return report.ToString();
        }

        // =====================================================================
        // One level
        // =====================================================================

        public static string BakeLevel(int index)
        {
            LevelDesign design = LevelCatalog.Get(index);
            string sceneName = LevelProgress.SceneName(index);
            string levelFolder = $"{AssetFactory.LevelsFolder}/{sceneName}";
            AssetFactory.EnsureFolder(levelFolder);
            AssetFactory.EnsureFolder(ScenesFolder);
            AssetFactory.EnsureFolder(MapsFolder);

            GameObject systemsPrefab = EnsureSystemsPrefab();
            GameObject carPrefab = EnsureCarPrefab();

            TrackLayout layout = TrackShapeBuilder.Build(design);
            Texture2D map = AssetFactory.WritePng(MapRenderer.RenderMinimap(layout, 512), $"{MapsFolder}/{sceneName}.png",
                FilterMode.Bilinear, TextureWrapMode.Clamp, alpha: true);

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            SetupLighting(design.Theme, levelFolder);

            var trackGo = new GameObject("Track");
            RaceTrack track = trackGo.AddComponent<RaceTrack>();
            track.Bake(layout.Main, layout.Branches.ToArray(), layout.BoostPads.ToArray(), layout.Gaps.ToArray(), map, layout.Bounds);
            BuildRoadAndDecals(trackGo.transform, layout, design.Theme, levelFolder);
            BuildStartGate(trackGo.transform, layout.Main, design.Theme);

            var environment = new GameObject("Environment");
            EnvironmentBuilder.Build(environment.transform, design.Theme, layout, design.Seed);

            var raceGo = new GameObject("RaceManager");
            SetFields(raceGo.AddComponent<RaceManager>(), ("levelIndex", index), ("laps", design.Laps));

            GameObject player = BuildGrid(design, layout.Main, carPrefab);
            BuildCamera(player);
            BuildPostProcessing();
            PrefabUtility.InstantiatePrefab(systemsPrefab, scene);
            BuildUi();

            EditorSceneManager.SaveScene(scene, $"{ScenesFolder}/{sceneName}.unity");
            return $"[{sceneName}] {layout.Report}";
        }

        // =====================================================================
        // Lighting & sky
        // =====================================================================

        private static void SetupLighting(EnvironmentTheme theme, string levelFolder)
        {
            Material sky = AssetFactory.CopyMaterial("Assets/Materials/ArcadeSkybox.mat", $"{levelFolder}/Sky.mat");
            sky.SetColor("_TopColor", theme.skyTop);
            sky.SetColor("_MidColor", theme.skyMid);
            sky.SetColor("_HorizonColor", theme.skyHorizon);
            sky.SetColor("_GroundColor", theme.skyGround);
            sky.SetColor("_SunColor", theme.sun);
            sky.SetColor("_CloudColor", theme.cloud);
            sky.SetColor("_CloudShadowColor", theme.cloudShadow);
            sky.SetFloat("_CloudCoverage", theme.cloudCoverage);
            EditorUtility.SetDirty(sky);

            var sunGo = new GameObject("Sun");
            Light sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = theme.lightColor;
            sun.intensity = theme.lightIntensity;
            sun.shadows = LightShadows.Soft;
            sunGo.transform.rotation = Quaternion.Euler(theme.lightAngles.x, theme.lightAngles.y, 0f);

            RenderSettings.skybox = sky;
            RenderSettings.sun = sun;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = theme.ambientSky;
            RenderSettings.ambientEquatorColor = theme.ambientEquator;
            RenderSettings.ambientGroundColor = theme.ambientGround;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = theme.fog;
            RenderSettings.fogStartDistance = theme.fogStart;
            RenderSettings.fogEndDistance = theme.fogEnd;
        }

        // =====================================================================
        // Road
        // =====================================================================

        private static void BuildRoadAndDecals(Transform trackRoot, TrackLayout layout, EnvironmentTheme theme, string levelFolder)
        {
            Material road = AssetFactory.CopyMaterial("Assets/Materials/ArcadeRoad.mat", $"{levelFolder}/Road.mat");
            road.SetColor("_AsphaltColor", theme.asphalt);
            road.SetColor("_LaneShadeColor", theme.lane);
            road.SetColor("_SideWallColor", theme.sideWall);
            road.SetColor("_UndersideColor", theme.underside);
            road.SetColor("_CurbColorA", theme.curbA);
            road.SetColor("_CurbColorB", theme.curbB);
            road.SetColor("_CenterLineColor", theme.centerLine);
            EditorUtility.SetDirty(road);

            Material checker = AssetFactory.UnlitDecal("Decal_Checker", AssetFactory.CheckerTexture());
            Material hazard = AssetFactory.UnlitDecal("Decal_Hazard", AssetFactory.HazardTexture());
            Material boost = AssetFactory.UnlitDecal("Decal_Boost", AssetFactory.BoostTexture());

            // Build every mesh first, then store them in one asset file so scenes stay small.
            var decks = new List<(Mesh mesh, string name)>();
            for (int p = 0; p <= layout.Branches.Count; p++)
            {
                TrackPath path = layout.GetPath(p);
                int k = 0;
                foreach (var chunk in TrackMeshBuilder.Chunks(path))
                {
                    Mesh mesh = TrackMeshBuilder.BuildDeck(path, chunk.from, chunk.to, chunk.capStart, chunk.capEnd);
                    mesh.name = $"Deck_{p}_{k++}";
                    decks.Add((mesh, mesh.name));
                }
            }

            TrackPath main = layout.Main;
            var decals = new List<(Mesh mesh, Material material, string name)>
            {
                (TrackMeshBuilder.BuildRibbon(main, -1.5f, 1.5f, -main.halfWidth, main.halfWidth, 0.05f, 3f), checker, "StartLine")
            };

            foreach (GapInfo gap in layout.Gaps)
            {
                TrackPath path = layout.GetPath(gap.path);
                decals.Add((TrackMeshBuilder.BuildRibbon(path, gap.start - 6f, gap.start - 0.3f, -path.halfWidth, path.halfWidth, 0.05f, 6f), hazard, $"RampLip_{gap.path}"));
            }

            var padTriggers = new List<(Vector3 center, Quaternion rotation, Vector3 size)>();
            foreach (BoostPadInfo pad in layout.BoostPads)
            {
                decals.Add((TrackMeshBuilder.BuildRibbon(main, pad.distance - pad.length * 0.5f, pad.distance + pad.length * 0.5f,
                    pad.lateral - pad.width * 0.5f, pad.lateral + pad.width * 0.5f, 0.06f, 5f), boost, "BoostPad"));
                padTriggers.Add(PadTrigger(main, pad.distance, pad.lateral, pad.length, pad.width));
            }

            // Every shortcut starts with a boost strip so the jump at its end always clears the gap.
            for (int b = 0; b < layout.Branches.Count; b++)
            {
                TrackPath branch = layout.Branches[b];
                const float from = 6f, to = 18f;
                float width = branch.halfWidth * 1.2f;
                decals.Add((TrackMeshBuilder.BuildRibbon(branch, from, to, -width * 0.5f, width * 0.5f, 0.06f, 5f), boost, $"ShortcutBoost_{b}"));
                padTriggers.Add(PadTrigger(branch, (from + to) * 0.5f, 0f, to - from, width));
            }

            string meshPath = $"{levelFolder}/TrackMeshes.asset";
            AssetFactory.Save(decks[0].mesh, meshPath);
            for (int i = 1; i < decks.Count; i++) AssetDatabase.AddObjectToAsset(decks[i].mesh, meshPath);
            foreach (var decal in decals)
            {
                decal.mesh.name = decal.name;
                AssetDatabase.AddObjectToAsset(decal.mesh, meshPath);
            }
            AssetDatabase.ImportAsset(meshPath);

            var roadRoot = new GameObject("Road");
            roadRoot.transform.SetParent(trackRoot, false);
            foreach (var deck in decks)
            {
                var go = new GameObject(deck.name);
                go.transform.SetParent(roadRoot.transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = deck.mesh;
                go.AddComponent<MeshRenderer>().sharedMaterial = road;
                go.AddComponent<MeshCollider>().sharedMesh = deck.mesh;
                GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
            }

            var decalRoot = new GameObject("Decals");
            decalRoot.transform.SetParent(trackRoot, false);
            foreach (var decal in decals)
            {
                var go = new GameObject(decal.name);
                go.transform.SetParent(decalRoot.transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = decal.mesh;
                var renderer = go.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = decal.material;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
            }

            foreach (var trigger in padTriggers)
            {
                var go = new GameObject("BoostTrigger");
                go.transform.SetParent(decalRoot.transform, false);
                go.transform.SetPositionAndRotation(trigger.center, trigger.rotation);
                var box = go.AddComponent<BoxCollider>();
                box.isTrigger = true;
                box.size = trigger.size;
                box.center = new Vector3(0f, trigger.size.y * 0.5f, 0f);
                go.AddComponent<BoostPad>();
            }
        }

        private static (Vector3, Quaternion, Vector3) PadTrigger(TrackPath path, float distance, float lateral, float length, float width)
        {
            int i = path.IndexAtDistance(distance);
            Vector3 fwd = path.forwards[i];
            return (path.PointAtDistance(distance, lateral), Quaternion.LookRotation(fwd, Vector3.up), new Vector3(width, 3f, length));
        }

        private static void BuildStartGate(Transform trackRoot, TrackPath main, EnvironmentTheme theme)
        {
            var gate = new GameObject("StartGate");
            gate.transform.SetParent(trackRoot, false);

            Vector3 center = main.points[0];
            Vector3 right = main.rights[0];
            Vector3 fwd = main.forwards[0];
            fwd.y = 0f;
            Quaternion rot = Quaternion.LookRotation(fwd.normalized, Vector3.up);
            float half = main.DrivableHalfWidth + 1.4f;
            const float bannerHeight = 10.5f;
            float pillarBottom = -TrackMeshBuilder.DeckThickness;
            float pillarHeight = bannerHeight + 1.2f - pillarBottom;

            Mesh cube = AssetFactory.Builtin("Cube");
            Material pillarMat = AssetFactory.Toon(theme.curbA);
            foreach (float side in new[] { -1f, 1f })
            {
                Vector3 pos = center + right * (side * half) + Vector3.up * (pillarBottom + pillarHeight * 0.5f);
                AddMesh(gate.transform, "Pillar", cube, pillarMat, pos, rot, new Vector3(1.8f, pillarHeight, 1.8f));
            }

            Material checker = AssetDatabase.LoadAssetAtPath<Material>($"{AssetFactory.SharedFolder}/Materials/Decal_Checker.mat");
            AddMesh(gate.transform, "Banner", cube, checker, center + Vector3.up * bannerHeight, rot, new Vector3(half * 2f + 1.8f, 2.6f, 0.8f));
        }

        private static void AddMesh(Transform parent, string name, Mesh mesh, Material material, Vector3 position, Quaternion rotation, Vector3 scale)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(position, rotation);
            go.transform.localScale = scale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
        }

        // =====================================================================
        // Racers
        // =====================================================================

        /// <summary>Lines the bots up on a staggered grid behind the start line; the player starts last. Returns the player.</summary>
        private static GameObject BuildGrid(LevelDesign design, TrackPath main, GameObject carPrefab)
        {
            var racers = new GameObject("Racers");
            int total = design.BotCount + 1;
            GameObject player = null;
            var rng = new System.Random(design.Seed * 31);

            for (int slot = 0; slot < total; slot++)
            {
                int row = slot / 2;
                int col = slot % 2;
                float distance = main.length - 14f - row * 12f - col * 5f;
                float lateral = col == 0 ? -4.8f : 4.8f;
                Vector3 position = main.PointAtDistance(distance, lateral) + Vector3.up * 0.05f;
                Vector3 fwd = main.forwards[main.IndexAtDistance(distance)];
                fwd.y = 0f;
                Quaternion rotation = Quaternion.LookRotation(fwd.normalized, Vector3.up);

                bool isPlayer = slot == total - 1;
                string carModel = isPlayer ? design.PlayerCar : design.BotCars[slot % design.BotCars.Length];
                string name = isPlayer ? "You" : design.BotNames[slot % design.BotNames.Length];

                var car = (GameObject)PrefabUtility.InstantiatePrefab(carPrefab);
                car.name = isPlayer ? "PlayerCar" : "Bot_" + name;
                car.transform.SetParent(racers.transform, false);
                car.transform.SetPositionAndRotation(position, rotation);
                SetFields(car.GetComponent<Racer>(), ("displayName", name), ("isPlayer", isPlayer));

                Transform visual = car.transform.Find("CarVisual");
                GameObject modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Models/Vehicles/{carModel}/{carModel}.fbx");
                if (modelAsset != null)
                {
                    var model = (GameObject)PrefabUtility.InstantiatePrefab(modelAsset, visual);
                    model.transform.localPosition = Vector3.zero;
                    model.transform.localRotation = Quaternion.identity;
                }
                else
                {
                    Debug.LogWarning($"Car model '{carModel}' not found.");
                }

                if (isPlayer)
                {
                    car.tag = "Player";
                    car.AddComponent<PlayerDriver>();
                    player = car;
                }
                else
                {
                    // Cars nearer the front are a little stronger; aggression varies per bot.
                    float frontBonus = (total - 1 - slot) / (float)Mathf.Max(1, total - 1) * 0.12f - 0.06f;
                    float skill = Mathf.Clamp01(design.BotSkill + frontBonus);
                    float aggression = (float)rng.NextDouble() * 0.7f + design.BotSkill * 0.3f;
                    SetFields(car.AddComponent<BotDriver>(), ("skill", skill), ("aggression", Mathf.Clamp01(aggression)));
                }
            }

            return player;
        }

        private static GameObject EnsureCarPrefab()
        {
            GameObject existing = AssetDatabase.LoadAssetAtPath<GameObject>(CarPrefabPath);
            if (existing != null) return existing;

            AssetFactory.EnsureFolder(PrefabsFolder);
            var root = new GameObject("RaceCar");

            Rigidbody rb = root.AddComponent<Rigidbody>();
            rb.mass = 1200f;
            rb.linearDamping = 0.15f;
            rb.angularDamping = 2f;
            rb.automaticCenterOfMass = false;
            rb.centerOfMass = new Vector3(0f, -0.2f, 0f);
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            rb.constraints = RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;

            BoxCollider box = root.AddComponent<BoxCollider>();
            box.size = new Vector3(1.9f, 1.2f, 4.2f);
            box.center = new Vector3(0f, 0.6f, 0f);

            var visual = new GameObject("CarVisual");
            visual.transform.SetParent(root.transform, false);

            root.AddComponent<Racer>();
            SetFields(root.AddComponent<CarController>(), ("visualModelRoot", visual.transform));
            SetFields(root.AddComponent<DriftSkidMarks>(), ("skidMarkMaterial", AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/SkidMark.mat")));

            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, CarPrefabPath);
            Object.DestroyImmediate(root);
            return prefab;
        }

        /// <summary>Turns the main menu's PersistentSystems (audio, quality, transitions) into a prefab shared by all scenes.</summary>
        private static GameObject EnsureSystemsPrefab()
        {
            GameObject existing = AssetDatabase.LoadAssetAtPath<GameObject>(SystemsPrefabPath);
            if (existing != null) return existing;

            AssetFactory.EnsureFolder(PrefabsFolder);
            Scene menu = EditorSceneManager.OpenScene(MainMenuScene, OpenSceneMode.Single);
            GameObject systems = GameObject.Find("PersistentSystems");
            GameObject prefab = PrefabUtility.SaveAsPrefabAssetAndConnect(systems, SystemsPrefabPath, InteractionMode.AutomatedAction);
            EditorSceneManager.SaveScene(menu);
            return prefab;
        }

        // =====================================================================
        // Camera, post-processing, UI
        // =====================================================================

        private static void BuildCamera(GameObject player)
        {
            var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
            Camera cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 65f;
            cam.nearClipPlane = 0.3f;
            cam.farClipPlane = 1400f;
            cam.clearFlags = CameraClearFlags.Skybox;
            camGo.AddComponent<AudioListener>();

            var urp = camGo.AddComponent<UniversalAdditionalCameraData>();
            urp.renderPostProcessing = true;
            urp.renderShadows = true;

            camGo.transform.position = player.transform.TransformPoint(new Vector3(0f, 6.2f, -10.8f));
            camGo.transform.LookAt(player.transform.position + Vector3.up * 1.3f);

            SetFields(camGo.AddComponent<ArcadeDriftCamera>(),
                ("target", player.transform),
                ("targetRigidbody", player.GetComponent<Rigidbody>()));
        }

        private static void BuildPostProcessing()
        {
            var go = new GameObject("Global Volume");
            Volume volume = go.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.sharedProfile = AssetDatabase.LoadAssetAtPath<VolumeProfile>("Assets/Settings/SampleSceneProfile.asset");
        }

        private static void BuildUi()
        {
            var canvasGo = new GameObject("RaceCanvas", typeof(RectTransform)) { layer = 5 };
            Canvas canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            CanvasScaler scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1080f, 1920f);
            scaler.matchWidthOrHeight = 0.5f;
            canvasGo.AddComponent<GraphicRaycaster>();

            var wheelGo = new GameObject("SteeringWheel", typeof(RectTransform), typeof(Image)) { layer = 5 };
            wheelGo.transform.SetParent(canvasGo.transform, false);
            var wheelRect = (RectTransform)wheelGo.transform;
            wheelRect.anchorMin = wheelRect.anchorMax = new Vector2(0.5f, 0f);
            wheelRect.anchoredPosition = new Vector2(0f, 220f);
            wheelRect.sizeDelta = new Vector2(280f, 280f);
            Image wheelImage = wheelGo.GetComponent<Image>();
            wheelImage.sprite = LoadSprite("ArcadeSteeringWheel");
            wheelImage.color = new Color(1f, 1f, 1f, 0.94f);
            wheelImage.preserveAspect = true;
            wheelImage.raycastPadding = new Vector4(-40f, -40f, -40f, -40f);
            SetFields(wheelGo.AddComponent<SteeringWheelUI>(), ("wheelGraphic", wheelRect));

            SetFields(canvasGo.AddComponent<RaceHUD>(),
                ("buttonSprite", LoadSprite("ArcadePlayButton")),
                ("pauseIconSprite", LoadSprite("ArcadeSettingsIcon")),
                ("steeringWheel", wheelGo));

            var eventSystem = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            eventSystem.GetComponent<InputSystemUIInputModule>().AssignDefaultActions();
        }

        private static Sprite LoadSprite(string name) => AssetDatabase.LoadAssetAtPath<Sprite>($"Assets/UI/Sprites/{name}.png");

        private static void UpdateBuildSettings()
        {
            var scenes = new List<EditorBuildSettingsScene> { new EditorBuildSettingsScene(MainMenuScene, true) };
            for (int i = 0; i < LevelCatalog.Count; i++)
            {
                scenes.Add(new EditorBuildSettingsScene($"{ScenesFolder}/{LevelProgress.SceneName(i)}.unity", true));
            }
            EditorBuildSettings.scenes = scenes.ToArray();
        }

        // =====================================================================
        // Serialized field helper (private [SerializeField] fields, records prefab overrides)
        // =====================================================================

        private static void SetFields(Object target, params (string name, object value)[] fields)
        {
            var so = new SerializedObject(target);
            foreach (var (name, value) in fields)
            {
                SerializedProperty prop = so.FindProperty(name);
                if (prop == null)
                {
                    Debug.LogError($"[LevelBaker] Field '{name}' not found on {target.GetType().Name}.");
                    continue;
                }

                switch (value)
                {
                    case null: prop.objectReferenceValue = null; break;
                    case Object obj: prop.objectReferenceValue = obj; break;
                    case int i when prop.propertyType == SerializedPropertyType.Enum: prop.enumValueIndex = i; break;
                    case int i: prop.intValue = i; break;
                    case float f: prop.floatValue = f; break;
                    case bool b: prop.boolValue = b; break;
                    case string s: prop.stringValue = s; break;
                    case Color c: prop.colorValue = c; break;
                    case Vector3 v: prop.vector3Value = v; break;
                    default: Debug.LogError($"[LevelBaker] Unsupported value type for '{name}'."); break;
                }
            }
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}

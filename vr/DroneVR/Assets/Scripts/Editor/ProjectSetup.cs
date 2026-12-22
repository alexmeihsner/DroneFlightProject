using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEditor.XR.Management;
using UnityEditor.XR.Management.Metadata;
using UnityEditor.XR.OpenXR.Features;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using UnityEngine.Rendering;
using UnityEngine.XR.Management;
using UnityEngine.XR.OpenXR;
using UnityEngine.XR.OpenXR.Features.Interactions;
using UnityEngine.XR.OpenXR.Features.MetaQuestSupport;

namespace DroneVR.Editor
{
    /// <summary>Sets up Quest build settings and creates the starter scene the first time the project opens.</summary>
    static class ProjectSetup
    {
        const string ScenePath = "Assets/Scenes/Flight.unity";
        const string GeneratedFolder = "Assets/Generated";
        const string ModelFolder = "Assets/Models"; // written by hardware/convert_for_vr.py
        const string XrSettingsPath = "Assets/XR/XRGeneralSettingsPerBuildTarget.asset";

        [InitializeOnLoadMethod]
        static void SetUpOnFirstOpen()
        {
            if (Application.isBatchMode || File.Exists(ScenePath)) return;
            EditorApplication.update += WaitUntilReady;
        }

        static void WaitUntilReady()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode) return;
            EditorApplication.update -= WaitUntilReady;
            SetUp();
        }

        /// <summary>Also usable from the command line with -executeMethod DroneVR.Editor.ProjectSetup.SetUp.</summary>
        internal static void SetUp()
        {
            if (!File.Exists(ScenePath)) CreateScene();
            ConfigureForQuest();
        }

        [MenuItem("DroneVR/Configure for Quest")]
        static void ConfigureForQuest()
        {
            PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.Android, "com.droneflightproject.dronevr");
            PlayerSettings.SetScriptingBackend(BuildTargetGroup.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel29;
            PlayerSettings.Android.forceInternetPermission = true;
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { GraphicsDeviceType.Vulkan });
            EditorUserBuildSettings.androidBuildSubtarget = MobileTextureSubtarget.ASTC;

            EnableOpenXR();
            AssetDatabase.SaveAssets();

            // Last, because switching platform reloads all scripts.
            if (!EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android))
                Debug.LogError("Could not switch to Android. Add Android Build Support to this Unity version in Unity Hub.");
        }

        static void EnableOpenXR()
        {
            if (!EditorBuildSettings.TryGetConfigObject(XRGeneralSettings.k_SettingsKey, out XRGeneralSettingsPerBuildTarget xr) || xr == null)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(XrSettingsPath));
                xr = ScriptableObject.CreateInstance<XRGeneralSettingsPerBuildTarget>();
                AssetDatabase.CreateAsset(xr, XrSettingsPath);
                EditorBuildSettings.AddConfigObject(XRGeneralSettings.k_SettingsKey, xr, true);
            }
            if (!xr.HasManagerSettingsForBuildTarget(BuildTargetGroup.Android))
                xr.CreateDefaultManagerSettingsForBuildTarget(BuildTargetGroup.Android);
            XRManagerSettings manager = xr.ManagerSettingsForBuildTarget(BuildTargetGroup.Android);
            if (!XRPackageMetadataStore.AssignLoader(manager, typeof(OpenXRLoader).FullName, BuildTargetGroup.Android))
                Debug.LogError("Could not enable OpenXR. Turn it on in Project Settings > XR Plug-in Management > Android.");
            EditorUtility.SetDirty(manager);
            EditorUtility.SetDirty(xr);

            FeatureHelpers.RefreshFeatures(BuildTargetGroup.Android);
            OpenXRSettings openXr = OpenXRSettings.GetSettingsForBuildTargetGroup(BuildTargetGroup.Android);
            EnableFeature<MetaQuestFeature>(openXr);
            EnableFeature<OculusTouchControllerProfile>(openXr);
            EnableFeature<MetaQuestTouchPlusControllerProfile>(openXr);
        }

        static void EnableFeature<T>(OpenXRSettings settings) where T : UnityEngine.XR.OpenXR.Features.OpenXRFeature
        {
            T feature = settings != null ? settings.GetFeature<T>() : null;
            if (feature == null)
            {
                Debug.LogError($"Could not enable {typeof(T).Name}. Turn it on in Project Settings > XR Plug-in Management > OpenXR.");
                return;
            }
            feature.enabled = true;
            EditorUtility.SetDirty(feature);
        }

        [MenuItem("DroneVR/Rebuild Flight Scene")]
        static void RebuildScene()
        {
            if (EditorUtility.DisplayDialog("Rebuild Flight Scene", "This replaces the Flight scene, including any changes you made to it by hand.", "Rebuild", "Cancel"))
                CreateScene();
        }

        static void CreateScene()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Directory.CreateDirectory("Assets/Scenes");
            Directory.CreateDirectory(GeneratedFolder);
            AssetDatabase.Refresh();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
            // Without this, anything the sun does not hit is pure black.
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.5f, 0.53f, 0.58f);

            BuildField();
            Camera fpvCamera = BuildDrone(out DroneModel drone);
            FlightHud hud = BuildPilotStation(fpvCamera, out Transform station);
            Camera outsideCamera = BuildControlRoom(station, drone.transform);
            new GameObject("Flight App").AddComponent<FlightApp>().Assign(drone, hud, fpvCamera, outsideCamera);

            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
        }

        static void BuildField()
        {
            Transform field = new GameObject("Field").transform;
            Material grass = SaveMaterial("Grass", "Standard", new Color(0.25f, 0.4f, 0.22f));
            Material orange = SaveMaterial("Marker", "Standard", new Color(0.95f, 0.45f, 0.1f));
            GameObject ground = Shape(PrimitiveType.Plane, "Ground", field, new Vector3(0f, -0.05f, 0f), Vector3.one * 20f, grass);
            ground.isStatic = true;
            Material pad = SaveMaterial("Landing Pad", "Standard", new Color(0.75f, 0.77f, 0.8f));
            Shape(PrimitiveType.Cylinder, "Landing Pad", field, new Vector3(0f, -0.03f, 0f), new Vector3(1.6f, 0.02f, 1.6f), pad).isStatic = true;
            // Poles every 10 m give a sense of speed and direction.
            for (int x = -4; x <= 4; x++)
                for (int z = 0; z <= 8; z++)
                    if (x != 0)
                        Shape(PrimitiveType.Cylinder, "Pole", field, new Vector3(x * 10f, 1.5f, z * 10f), new Vector3(0.2f, 1.5f, 0.2f), orange).isStatic = true;
        }

        static Camera BuildDrone(out DroneModel model)
        {
            model = new GameObject("Virtual Drone").AddComponent<DroneModel>();
            Transform drone = model.transform;
            AddModel("DroneFrame", drone, Vector3.zero);

            // Each line: model name, meters right of center, meters forward of center.
            var clockwise = new List<Transform>();
            var counterclockwise = new List<Transform>();
            foreach (string line in File.ReadAllLines($"{ModelFolder}/Propellers.txt"))
            {
                string[] part = line.Split(' ');
                var position = new Vector3(float.Parse(part[1], CultureInfo.InvariantCulture), 0f, float.Parse(part[2], CultureInfo.InvariantCulture));
                (part[0] == "PropellerCW" ? clockwise : counterclockwise).Add(AddModel(part[0], drone, position));
            }
            model.Assign(clockwise.ToArray(), counterclockwise.ToArray());

            var camera = new GameObject("FPV Camera").AddComponent<Camera>();
            camera.transform.SetParent(drone, false);
            camera.transform.localPosition = new Vector3(0f, 0.021f, 0.09f); // just in front of the modeled camera
            camera.transform.localRotation = Quaternion.Euler(-10f, 0f, 0f);
            camera.fieldOfView = 80f;
            camera.nearClipPlane = 0.05f;
            camera.farClipPlane = 300f;
            camera.stereoTargetEye = StereoTargetEyeMask.None;
            return camera;
        }

        static Transform AddModel(string name, Transform parent, Vector3 position)
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>($"{ModelFolder}/{name}.obj");
            if (asset == null) throw new FileNotFoundException($"{ModelFolder}/{name}.obj is missing. Run hardware/convert_for_vr.py.");
            Transform model = ((GameObject)PrefabUtility.InstantiatePrefab(asset, parent)).transform;
            model.localPosition = position;
            return model;
        }

        // The FPV picture is a screen in front of the pilot. Attaching the pilot's own view to the
        // drone instead would cause motion sickness. Live video can replace the texture later.
        static FlightHud BuildPilotStation(Camera fpvCamera, out Transform station)
        {
            station = new GameObject("Pilot Station").transform;
            // A dark room far below the field, so the pilot and the drone never see each other's scenery.
            station.position = new Vector3(0f, -100f, 0f);
            Material floor = SaveMaterial("Room Floor", "Standard", new Color(0.09f, 0.1f, 0.12f));
            Material frame = SaveMaterial("Screen Frame", "Standard", new Color(0.03f, 0.03f, 0.035f));
            Shape(PrimitiveType.Cube, "Floor", station, new Vector3(0f, -0.05f, 0f), new Vector3(7f, 0.1f, 6f), floor);

            var origin = new GameObject("XR Origin").AddComponent<XROrigin>();
            origin.transform.SetParent(station, false);
            var offset = new GameObject("Camera Offset");
            offset.transform.SetParent(origin.transform, false);
            offset.transform.localPosition = new Vector3(0f, 1.5f, 0f);
            var head = new GameObject("Main Camera") { tag = "MainCamera" };
            head.transform.SetParent(offset.transform, false);
            var headCamera = head.AddComponent<Camera>();
            headCamera.nearClipPlane = 0.05f;
            headCamera.farClipPlane = 30f;
            headCamera.fieldOfView = 75f; // desktop only; the headset sets its own
            headCamera.clearFlags = CameraClearFlags.SolidColor;
            headCamera.backgroundColor = new Color(0.015f, 0.018f, 0.025f);
            head.AddComponent<AudioListener>();
            var tracking = head.AddComponent<TrackedPoseDriver>();
            tracking.positionInput = new InputActionProperty(new InputAction("Position", InputActionType.Value, "<XRHMD>/centerEyePosition", expectedControlType: "Vector3"));
            tracking.rotationInput = new InputActionProperty(new InputAction("Rotation", InputActionType.Value, "<XRHMD>/centerEyeRotation", expectedControlType: "Quaternion"));
            tracking.trackingStateInput = new InputActionProperty(new InputAction("Tracking State", InputActionType.Value, "<XRHMD>/trackingState", expectedControlType: "Integer"));
            origin.CameraFloorOffsetObject = offset;
            origin.Camera = headCamera;
            origin.CameraYOffset = 1.5f;
            origin.RequestedTrackingOriginMode = XROrigin.TrackingOriginMode.Floor;

            var texture = new RenderTexture(1280, 720, 24) { name = "FPV", antiAliasing = 2 };
            AssetDatabase.CreateAsset(texture, $"{GeneratedFolder}/FPV.renderTexture");
            fpvCamera.targetTexture = texture;
            Material screenMaterial = SaveMaterial("FPV Screen", "Unlit/Texture", Color.white);
            screenMaterial.mainTexture = texture;
            EditorUtility.SetDirty(screenMaterial);

            Transform screen = new GameObject("FPV Screen").transform;
            screen.SetParent(station, false);
            screen.localPosition = new Vector3(0f, 1.5f, 2.2f);
            Shape(PrimitiveType.Quad, "Picture", screen, Vector3.zero, new Vector3(3.2f, 1.8f, 1f), screenMaterial);
            Shape(PrimitiveType.Cube, "Frame", screen, new Vector3(0f, 0f, 0.04f), new Vector3(3.3f, 1.9f, 0.06f), frame);

            var hud = screen.gameObject.AddComponent<FlightHud>();
            hud.Assign(Label("Status", screen, new Vector3(0f, 0.8f, -0.02f)), Label("Readings", screen, new Vector3(0f, -0.72f, -0.02f)),
                BuildStartMenu(screen, out TextMesh menuMessage), menuMessage);
            return hud;
        }

        static GameObject BuildStartMenu(Transform screen, out TextMesh message)
        {
            Material background = SaveMaterial("Menu", "Unlit/Color", new Color(0.03f, 0.05f, 0.08f));
            Material simulation = SaveMaterial("Menu Simulation", "Unlit/Color", new Color(0.05f, 0.3f, 0.4f));
            Material real = SaveMaterial("Menu Real", "Unlit/Color", new Color(0.5f, 0.22f, 0.04f));

            Transform menu = new GameObject("Start Menu").transform;
            menu.SetParent(screen, false);
            Shape(PrimitiveType.Quad, "Background", menu, new Vector3(0f, 0f, -0.005f), new Vector3(3.2f, 1.8f, 1f), background);
            Shape(PrimitiveType.Quad, "Simulation", menu, new Vector3(-0.75f, 0f, -0.01f), new Vector3(1.35f, 0.75f, 1f), simulation);
            Shape(PrimitiveType.Quad, "Real Drone", menu, new Vector3(0.75f, 0f, -0.01f), new Vector3(1.35f, 0.75f, 1f), real);
            Label("Title", menu, new Vector3(0f, 0.62f, -0.02f)).text = "CHOOSE WHAT TO FLY";
            MenuText("Simulation Text", menu, -0.75f, "SIMULATION\n\nFly the modeled drone\nNo hardware needed\n\nPress X  (keyboard: 1)");
            MenuText("Real Drone Text", menu, 0.75f, "REAL DRONE\n\nConnect over Wi-Fi\nReal propellers will spin\n\nPress Y  (keyboard: 2)");
            message = Label("Message", menu, new Vector3(0f, -0.62f, -0.02f));
            message.characterSize = 0.01f;
            return menu.gameObject;
        }

        static void MenuText(string name, Transform menu, float x, string content)
        {
            TextMesh text = Label(name, menu, new Vector3(x, 0f, -0.02f));
            text.characterSize = 0.0105f;
            text.text = content;
        }

        // Everything around the main screen: walls, a desk with the controls on it, and two side screens.
        static Camera BuildControlRoom(Transform station, Transform drone)
        {
            Material wall = SaveMaterial("Room Wall", "Standard", new Color(0.13f, 0.15f, 0.19f));
            Material desk = SaveMaterial("Desk", "Standard", new Color(0.2f, 0.21f, 0.24f));
            Material panel = SaveMaterial("Panel", "Unlit/Color", new Color(0.03f, 0.05f, 0.08f));
            Material glow = SaveMaterial("Light Strip", "Unlit/Color", new Color(0.1f, 0.65f, 0.85f));

            Transform room = new GameObject("Control Room").transform;
            room.SetParent(station, false);
            Shape(PrimitiveType.Cube, "Front Wall", room, new Vector3(0f, 1.5f, 3f), new Vector3(7f, 3f, 0.1f), wall);
            Shape(PrimitiveType.Cube, "Back Wall", room, new Vector3(0f, 1.5f, -3f), new Vector3(7f, 3f, 0.1f), wall);
            Shape(PrimitiveType.Cube, "Ceiling", room, new Vector3(0f, 3.05f, 0f), new Vector3(7f, 0.1f, 6f), wall);
            foreach (float side in new[] { -1f, 1f })
            {
                Shape(PrimitiveType.Cube, "Side Wall", room, new Vector3(side * 3.5f, 1.5f, 0f), new Vector3(0.1f, 3f, 6f), wall);
                Shape(PrimitiveType.Cube, "Light Strip", room, new Vector3(side * 3.43f, 2.8f, 0f), new Vector3(0.03f, 0.04f, 5.8f), glow);
                Shape(PrimitiveType.Cube, "Desk Leg", room, new Vector3(side * 0.95f, 0.36f, 0.95f), new Vector3(0.06f, 0.72f, 0.5f), desk);
            }
            Shape(PrimitiveType.Cube, "Light Strip", room, new Vector3(0f, 2.8f, 2.93f), new Vector3(6.8f, 0.04f, 0.03f), glow);
            Shape(PrimitiveType.Cube, "Desk Top", room, new Vector3(0f, 0.74f, 0.95f), new Vector3(2.1f, 0.04f, 0.6f), desk);

            // Tilted toward the pilot, and low enough not to cover the main screen.
            Transform controls = Panel("Controls", room, new Vector3(0f, 0.88f, 1f), Quaternion.Euler(40f, 0f, 0f), new Vector2(1.7f, 0.34f), panel);
            Text("Actions", controls, new Vector2(-0.8f, 0f), 0.0039f, "CONTROLS\nArm\nClimb / descend\nTurn\nMove\nEMERGENCY STOP\nSwap views\nStart menu");
            Text("Quest", controls, new Vector2(-0.3f, 0f), 0.0039f, "QUEST 3\nHold both grips 1 s\nLeft stick up / down\nLeft stick left / right\nRight stick\nHold B\nA\nMenu button (disarmed)");
            Text("Keyboard", controls, new Vector2(0.32f, 0f), 0.0039f, "KEYBOARD (EDITOR)\nHold Space 1 s\nW / S\nA / D\nArrow keys\nHold K\nV\nM (disarmed)");

            Transform steps = Panel("How To Fly", room, new Vector3(-2.2f, 1.5f, 1.45f), Quaternion.Euler(0f, -55f, 0f), new Vector2(1.3f, 0.9f), panel);
            Text("Steps", steps, new Vector2(-0.58f, 0f), 0.0105f, "HOW TO FLY\n\n1. Center the sticks, then arm\n2. Climb to take off\n3. Descend to the ground to land\n4. Hold emergency stop to disarm\n\nEmergency stop in the air\nmakes the drone fall.");

            Transform outside = Panel("Outside View", room, new Vector3(2.2f, 1.5f, 1.45f), Quaternion.Euler(0f, 55f, 0f), new Vector2(1.3f, 0.9f), panel);
            var texture = new RenderTexture(640, 360, 24) { name = "Outside" };
            AssetDatabase.CreateAsset(texture, $"{GeneratedFolder}/Outside.renderTexture");
            Material picture = SaveMaterial("Outside Screen", "Unlit/Texture", Color.white);
            picture.mainTexture = texture;
            EditorUtility.SetDirty(picture);
            Shape(PrimitiveType.Quad, "Picture", outside, new Vector3(0f, -0.05f, -0.01f), new Vector3(1.22f, 0.686f, 1f), picture);
            Text("Title", outside, new Vector2(-0.58f, 0.37f), 0.0065f, "SECOND VIEW (VIRTUAL)");

            var chase = new GameObject("Outside Camera").AddComponent<Camera>();
            chase.transform.position = new Vector3(0f, 0.35f, -0.9f);
            chase.fieldOfView = 35f;
            chase.nearClipPlane = 0.05f;
            chase.farClipPlane = 150f;
            chase.stereoTargetEye = StereoTargetEyeMask.None;
            chase.targetTexture = texture;
            chase.gameObject.AddComponent<ChaseCamera>().Assign(drone);
            return chase;
        }

        static Transform Panel(string name, Transform parent, Vector3 position, Quaternion rotation, Vector2 size, Material material)
        {
            Transform panel = new GameObject(name).transform;
            panel.SetParent(parent, false);
            panel.localPosition = position;
            panel.localRotation = rotation;
            Shape(PrimitiveType.Cube, "Backing", panel, new Vector3(0f, 0f, 0.02f), new Vector3(size.x, size.y, 0.03f), material);
            return panel;
        }

        static void Text(string name, Transform parent, Vector2 leftMiddle, float size, string content)
        {
            TextMesh text = Label(name, parent, new Vector3(leftMiddle.x, leftMiddle.y, -0.01f));
            text.anchor = TextAnchor.MiddleLeft;
            text.alignment = TextAlignment.Left;
            text.characterSize = size;
            text.text = content;
        }

        static TextMesh Label(string name, Transform parent, Vector3 position)
        {
            var text = new GameObject(name).AddComponent<TextMesh>();
            text.transform.SetParent(parent, false);
            text.transform.localPosition = position;
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.GetComponent<MeshRenderer>().sharedMaterial = text.font.material;
            text.anchor = TextAnchor.MiddleCenter;
            text.alignment = TextAlignment.Center;
            text.fontSize = 64;
            text.characterSize = 0.014f;
            return text;
        }

        static GameObject Shape(PrimitiveType type, string name, Transform parent, Vector3 position, Vector3 scale, Material material)
        {
            GameObject shape = GameObject.CreatePrimitive(type);
            shape.name = name;
            Object.DestroyImmediate(shape.GetComponent<Collider>());
            shape.transform.SetParent(parent, false);
            shape.transform.localPosition = position;
            shape.transform.localScale = scale;
            shape.GetComponent<MeshRenderer>().sharedMaterial = material;
            return shape;
        }

        static Material SaveMaterial(string name, string shader, Color color)
        {
            var material = new Material(Shader.Find(shader)) { name = name };
            if (material.HasProperty("_Color")) material.color = color;
            AssetDatabase.CreateAsset(material, $"{GeneratedFolder}/{name}.mat");
            return material;
        }

        [MenuItem("DroneVR/Build APK")]
        static void BuildApk()
        {
            Directory.CreateDirectory("Builds");
            BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = "Builds/DroneVR.apk",
                targetGroup = BuildTargetGroup.Android,
                target = BuildTarget.Android,
                options = BuildOptions.Development,
            });
            Debug.Log($"Build {report.summary.result}: {report.summary.outputPath}");
        }
    }
}

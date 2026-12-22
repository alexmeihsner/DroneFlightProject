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
            CreateScene();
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

            BuildField();
            Camera fpvCamera = BuildDrone(out Transform drone);
            FlightHud hud = BuildPilotStation(fpvCamera);
            new GameObject("Flight App").AddComponent<FlightApp>().Assign(drone, hud);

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
            // Poles every 10 m give a sense of speed and direction.
            for (int x = -4; x <= 4; x++)
                for (int z = 0; z <= 8; z++)
                    if (x != 0)
                        Shape(PrimitiveType.Cylinder, "Pole", field, new Vector3(x * 10f, 1.5f, z * 10f), new Vector3(0.2f, 1.5f, 0.2f), orange).isStatic = true;
        }

        static Camera BuildDrone(out Transform drone)
        {
            drone = new GameObject("Virtual Drone").transform;
            Material dark = SaveMaterial("Drone", "Standard", new Color(0.12f, 0.12f, 0.14f));
            Shape(PrimitiveType.Cube, "Body", drone, new Vector3(0f, 0.03f, 0f), new Vector3(0.08f, 0.05f, 0.16f), dark);
            foreach (float angle in new[] { 45f, -45f })
                Shape(PrimitiveType.Cube, "Arm", drone, new Vector3(0f, 0.03f, 0f), new Vector3(0.02f, 0.01f, 0.23f), dark).transform.localRotation = Quaternion.Euler(0f, angle, 0f);

            var camera = new GameObject("FPV Camera").AddComponent<Camera>();
            camera.transform.SetParent(drone, false);
            camera.transform.localPosition = new Vector3(0f, 0.07f, 0.1f);
            camera.transform.localRotation = Quaternion.Euler(-10f, 0f, 0f);
            camera.fieldOfView = 80f;
            camera.nearClipPlane = 0.05f;
            camera.farClipPlane = 300f;
            camera.stereoTargetEye = StereoTargetEyeMask.None;
            return camera;
        }

        // The FPV picture is a screen in front of the pilot. Attaching the pilot's own view to the
        // drone instead would cause motion sickness. Live video can replace the texture later.
        static FlightHud BuildPilotStation(Camera fpvCamera)
        {
            Transform station = new GameObject("Pilot Station").transform;
            station.position = new Vector3(0f, 0f, -5f);

            var origin = new GameObject("XR Origin").AddComponent<XROrigin>();
            origin.transform.SetParent(station, false);
            var offset = new GameObject("Camera Offset");
            offset.transform.SetParent(origin.transform, false);
            offset.transform.localPosition = new Vector3(0f, 1.5f, 0f);
            var head = new GameObject("Main Camera") { tag = "MainCamera" };
            head.transform.SetParent(offset.transform, false);
            var headCamera = head.AddComponent<Camera>();
            headCamera.nearClipPlane = 0.05f;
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

            var hud = screen.gameObject.AddComponent<FlightHud>();
            hud.Assign(Label("Status", screen, new Vector3(0f, 0.8f, -0.02f)), Label("Readings", screen, new Vector3(0f, -0.72f, -0.02f)));
            return hud;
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

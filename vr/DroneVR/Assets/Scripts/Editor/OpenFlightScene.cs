using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DroneVR.Editor
{
    /// <summary>
    /// Unity starts with a blank scene when it has not opened this project before. This opens the
    /// Flight scene instead, once per Unity session, and never replaces a scene with unsaved changes.
    /// </summary>
    static class OpenFlightScene
    {
        const string ScenePath = "Assets/Scenes/Flight.unity";
        const string DoneKey = "DroneVR.OpenedFlightScene";

        [InitializeOnLoadMethod]
        static void OnLoad()
        {
            if (!Application.isBatchMode && !SessionState.GetBool(DoneKey, false)) EditorApplication.update += WaitUntilReady;
        }

        static void WaitUntilReady()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode) return;
            EditorApplication.update -= WaitUntilReady;
            if (!File.Exists(ScenePath)) return; // ProjectSetup is about to create it
            SessionState.SetBool(DoneKey, true);

            Scene active = SceneManager.GetActiveScene();
            bool blank = string.IsNullOrEmpty(active.path) && !active.isDirty && SceneManager.sceneCount == 1;
            Debug.Log($"DroneVR: current scene is '{active.path}', unsaved changes: {active.isDirty}.");
            if (blank || active.path == ScenePath) Open();
            else Debug.Log("DroneVR: another scene is open. Use DroneVR > Open Flight Scene.");
        }

        [MenuItem("DroneVR/Open Flight Scene")]
        static void Open()
        {
            if (SceneManager.GetActiveScene().path != ScenePath)
            {
                if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
                EditorSceneManager.OpenScene(ScenePath);
            }

            // Fill the screen with a still picture so it is not black before Play is pressed.
            GameObject fpv = GameObject.Find("FPV Camera");
            if (fpv != null) fpv.GetComponent<Camera>().Render();

            GameObject screen = GameObject.Find("FPV Screen");
            if (screen == null) return;
            Selection.activeGameObject = screen;
            SceneView view = SceneView.lastActiveSceneView;
            if (view != null) view.LookAt(screen.transform.position, Quaternion.identity, 2.5f, false, true);
            Debug.Log($"DroneVR: Flight scene open with {SceneManager.GetActiveScene().rootCount} top-level objects.");
        }
    }
}

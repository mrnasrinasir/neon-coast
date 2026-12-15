using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;

namespace NeonCoast.EditorTools
{
    /// Step 2 helper: one-click Web builds of the prototype with a chosen graphics API.
    /// Builds go to <project>/Builds/Web-WebGL2 or Builds/Web-WebGPU and open in your
    /// default browser through Unity's local server.
    public static class WebBuildTools
    {
        const string Scene = "Assets/NeonCoast/Scenes/Prototype.unity";

        [MenuItem("Neon Coast/Web Build/WebGL 2 - Build and Run")]
        static void BuildWebGL2() => Build("WebGL2", GraphicsDeviceType.OpenGLES3);

        [MenuItem("Neon Coast/Web Build/WebGPU - Build and Run")]
        static void BuildWebGPU() => Build("WebGPU", GraphicsDeviceType.WebGPU);

        [MenuItem("Neon Coast/Web Build/Open Builds Folder")]
        static void OpenFolder()
        {
            Directory.CreateDirectory("Builds");
            EditorUtility.RevealInFinder(Path.GetFullPath("Builds"));
        }

        /// Entry point for the GitHub Actions web build (game-ci/unity-builder).
        /// Builds WebGL 2 to the path passed as -customBuildPath and exits non-zero on failure.
        public static void BuildForCI()
        {
            string path = "build/WebGL/WebGL";
            var args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
                if (args[i] == "-customBuildPath") path = args[i + 1];
            if (System.Array.IndexOf(args, "-regenerateScene") >= 0)
            {
                Debug.Log("Neon Coast CI: regenerating the prototype scene from the builder scripts");
                PrototypeSceneBuilder.Build();
            }
            ApplyWebSettings(GraphicsDeviceType.OpenGLES3);
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { Scene }, locationPathName = path, target = BuildTarget.WebGL, options = BuildOptions.None,
            });
            var s = report.summary;
            Debug.Log($"Neon Coast CI build: {s.result}, {s.totalSize / (1024f * 1024f):0.0} MB, {s.totalErrors} errors, output {path}");
            EditorApplication.Exit(s.result == BuildResult.Succeeded ? 0 : 1);
        }

        static void ApplyWebSettings(GraphicsDeviceType api)
        {
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.WebGL, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.WebGL, new[] { api });
            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Gzip;
            PlayerSettings.WebGL.decompressionFallback = true; // runs from any static host without server headers
            PlayerSettings.WebGL.dataCaching = true;
            PlayerSettings.WebGL.debugSymbolMode = WebGLDebugSymbolMode.Embedded;   // readable function names in crash stacks (diagnosing an iOS startup crash)
            PlayerSettings.productName = "Neon Coast prototype";
        }

        static void Build(string label, GraphicsDeviceType api)
        {
            if (!File.Exists(Scene))
            {
                EditorUtility.DisplayDialog("Neon Coast", "Run Neon Coast > Build Prototype Scene first.", "OK");
                return;
            }
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.WebGL &&
                !EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.WebGL, BuildTarget.WebGL))
            {
                EditorUtility.DisplayDialog("Neon Coast", "Could not switch to the Web platform. Check that Web Build Support is installed for this Unity version (Unity Hub > Installs > gear icon > Add modules).", "OK");
                return;
            }

            ApplyWebSettings(api);

            var options = new BuildPlayerOptions
            {
                scenes = new[] { Scene },
                locationPathName = Path.Combine("Builds", "Web-" + label),
                target = BuildTarget.WebGL,
                options = BuildOptions.AutoRunPlayer,
            };
            BuildReport report = BuildPipeline.BuildPlayer(options);
            var s = report.summary;
            string msg = $"Neon Coast {label} build: {s.result}, {s.totalSize / (1024f * 1024f):0.0} MB, {s.totalTime.TotalMinutes:0.0} min, {s.totalErrors} errors. Output: {s.outputPath}";
            if (s.result == BuildResult.Succeeded) Debug.Log(msg); else Debug.LogError(msg);
        }
    }
}

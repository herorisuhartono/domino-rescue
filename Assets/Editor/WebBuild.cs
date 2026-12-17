using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;

namespace DominoRescue {
    public static class WebBuild {
        [MenuItem("Domino Rescue/Build Web (local)")]
        public static void Build() {
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.WebGL)
                throw new InvalidOperationException("Switch to Web in Build Profiles, or run with -buildTarget WebGL.");
            PlayerSettings.productName="Domino Rescue";
            PlayerSettings.defaultWebScreenWidth=1280;
            PlayerSettings.defaultWebScreenHeight=720;
            PlayerSettings.WebGL.compressionFormat=WebGLCompressionFormat.Disabled;
            PlayerSettings.WebGL.nameFilesAsHashes=false;
            PlayerSettings.WebGL.template="PROJECT:Workbench";
            var target=Environment.GetEnvironmentVariable("DOMINO_WEB_OUTPUT");
            if(string.IsNullOrWhiteSpace(target)) target=Path.GetFullPath("Build/Web");
            var result=BuildPipeline.BuildPlayer(new BuildPlayerOptions {
                scenes=new[]{"Assets/Scenes/Workshop.unity"}, locationPathName=target, target=BuildTarget.WebGL, options=BuildOptions.None
            });
            if(result.summary.result!=BuildResult.Succeeded) throw new InvalidOperationException($"Web build {result.summary.result}");
        }
    }
}

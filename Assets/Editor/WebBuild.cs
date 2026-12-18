using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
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

    // The browser's middle-click autoscroll must not compete with orbit.
    // Cancel only its default action; the canvas still receives Unity input.
    internal sealed class WebCanvasInput : IPostprocessBuildWithReport {
        public int callbackOrder => 1000;

        public void OnPostprocessBuild(BuildReport report) {
            if(report.summary.platform!=BuildTarget.WebGL) return;
            string output=Path.GetFullPath(report.summary.outputPath);
            string index=Directory.Exists(output) ? Path.Combine(output,"index.html") : output;
            if(!File.Exists(index) || !index.EndsWith(".html",StringComparison.OrdinalIgnoreCase)) return;
            string page=File.ReadAllText(index);
            const string id="domino-canvas-input";
            if(page.Contains(id)) return;
            const string script="<script id=\"domino-canvas-input\">" +
                "(()=>{const c=document.getElementById('unity-canvas')||document.querySelector('canvas');if(!c)return;" +
                "const middle=e=>{if(e.button===1)e.preventDefault();};" +
                "c.addEventListener('mousedown',middle,{passive:false});" +
                "c.addEventListener('auxclick',middle,{passive:false});" +
                "c.addEventListener('contextmenu',e=>e.preventDefault());})();</script>\n";
            int end=page.LastIndexOf("</body>",StringComparison.OrdinalIgnoreCase);
            File.WriteAllText(index,end<0?page+script:page.Insert(end,script));
        }
    }
}

var scenes = new System.Collections.Generic.List<string>();
foreach (var s in UnityEditor.EditorBuildSettings.scenes) if (s.enabled) scenes.Add(s.path);
if (scenes.Count == 0) scenes.Add("Assets/Scenes/Main.unity");
var opts = new UnityEditor.BuildPlayerOptions
{
    scenes = scenes.ToArray(),
    locationPathName = System.IO.Path.GetFullPath(System.IO.Path.Combine(UnityEngine.Application.dataPath, "../../Builds/Escape/Escape.exe")),
    target = UnityEditor.BuildTarget.StandaloneWindows64,
    options = UnityEditor.BuildOptions.None,
};
var report = UnityEditor.BuildPipeline.BuildPlayer(opts);
var sum = report.summary;
return $"{sum.result} errors={sum.totalErrors} size={sum.totalSize / (1024 * 1024)}MB time={sum.totalTime} -> {opts.locationPathName}";

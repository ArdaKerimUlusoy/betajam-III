using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

/// <summary>
/// Windows build alınınca KumandaSunucu klasörünü .exe'nin yanına kopyalar,
/// böylece derlenmiş oyun da telefon sunucusunu kendisi başlatabilir.
/// </summary>
public class CopyPhoneServerOnBuild : IPostprocessBuildWithReport
{
    public int callbackOrder => 0;

    public void OnPostprocessBuild(BuildReport report)
    {
        var target = report.summary.platform;
        if (target != BuildTarget.StandaloneWindows && target != BuildTarget.StandaloneWindows64) return;

        string source = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "KumandaSunucu"));
        if (!Directory.Exists(source)) return;

        string dest = Path.Combine(Path.GetDirectoryName(report.summary.outputPath), "KumandaSunucu");
        if (Directory.Exists(dest)) FileUtil.DeleteFileOrDirectory(dest);
        FileUtil.CopyFileOrDirectory(source, dest);
        Debug.Log("Kartopu: KumandaSunucu build klasörüne kopyalandı → " + dest);
    }
}

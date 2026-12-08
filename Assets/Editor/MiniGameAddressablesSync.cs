using System;
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 旧的本地 AA 同步工具。当前项目已改为远程加载，AA 的 catalog/settings/bundle
/// 都从 GitHub Pages 获取，不再需要把 StreamingAssets/aa 复制进小游戏包。
/// 这里保留文件以便需要切回全本地时恢复，但默认禁用自动同步。
/// </summary>
[InitializeOnLoad]
public static class MiniGameAddressablesSync
{
    private static readonly bool SyncEnabled = false;

    private const string WebglAaDir = "webgl/StreamingAssets/aa";
    private const string MiniGameAaDir = "minigame/StreamingAssets/aa";

    // 记录上次同步的目录签名（catalog.json 的最后写入时间 + 文件数），避免重复拷贝
    private static string lastSignature = string.Empty;

    static MiniGameAddressablesSync()
    {
        EditorApplication.update += TrySync;
    }

    private static string ProjectRoot
    {
        get { return Directory.GetParent(Application.dataPath).FullName; }
    }

    [MenuItem("工具/同步Addressables到小游戏包", false, 0)]
    public static void SyncNow()
    {
        if (!SyncEnabled)
        {
            Debug.Log("[Addressables同步] 当前为远程加载模式，不需要同步 StreamingAssets/aa 到小游戏包。");
            return;
        }
        DoSync(true);
    }

    private static void TrySync()
    {
        // 只在非播放、非编译状态检测，避免频繁 IO
        if (EditorApplication.isPlaying || EditorApplication.isCompiling)
        {
            return;
        }
        DoSync(false);
    }

    private static void DoSync(bool manual)
    {
        if (!SyncEnabled)
        {
            return;
        }

        string src = Path.Combine(ProjectRoot, WebglAaDir);
        string dst = Path.Combine(ProjectRoot, MiniGameAaDir);

        if (!Directory.Exists(src))
        {
            return;
        }

        // 小游戏包目录不存在说明还没构建过小游戏，不处理
        string miniGameRoot = Path.Combine(ProjectRoot, "minigame");
        if (!Directory.Exists(miniGameRoot))
        {
            return;
        }

        string signature = GetSignature(src);
        if (!manual && signature == lastSignature)
        {
            return;
        }

        try
        {
            if (Directory.Exists(dst))
            {
                Directory.Delete(dst, true);
            }
            CopyDirectory(src, dst);
            lastSignature = signature;
            Debug.Log($"[Addressables同步] 已将 {WebglAaDir} 同步到 {MiniGameAaDir}（{CountFiles(dst)} 个文件）。");
        }
        catch (Exception e)
        {
            Debug.LogError($"[Addressables同步] 同步失败: {e.Message}");
        }
    }

    private static string GetSignature(string dir)
    {
        try
        {
            int count = Directory.GetFiles(dir, "*", SearchOption.AllDirectories).Length;
            var catalog = Path.Combine(dir, "catalog.json");
            long ticks = File.Exists(catalog) ? File.GetLastWriteTimeUtc(catalog).Ticks : 0;
            return ticks + "_" + count;
        }
        catch
        {
            return string.Empty;
        }
    }

    private static int CountFiles(string dir)
    {
        return Directory.GetFiles(dir, "*", SearchOption.AllDirectories).Length;
    }

    private static void CopyDirectory(string src, string dst)
    {
        Directory.CreateDirectory(dst);
        foreach (string file in Directory.GetFiles(src))
        {
            File.Copy(file, Path.Combine(dst, Path.GetFileName(file)), true);
        }
        foreach (string subDir in Directory.GetDirectories(src))
        {
            string name = Path.GetFileName(subDir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            CopyDirectory(subDir, Path.Combine(dst, name));
        }
    }
}

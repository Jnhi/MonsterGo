using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.GUI;
using UnityEditor.AddressableAssets.Settings;
using UnityEditor.Callbacks;
using UnityEngine;

public class CreateAddressable
{
    /// <summary>
    /// 本地AB包路径
    /// </summary>
    public static string LOCALROOT = Application.dataPath + "/AddressableAssets/Local";
    /// <summary>
    /// 远程AB包路径
    /// </summary>
    public static string REMOTEROOT = Application.dataPath + "/AddressableAssets/Remote";

    public static string settings_asset = "Assets/AddressableAssetsData/AddressableAssetSettings.asset";

    private const string CdnPublishDirPrefKey = "MonsterGo.CdnPublishDir";

    private static string ProjectRoot
    {
        get { return Directory.GetParent(Application.dataPath).FullName; }
    }

    static AddressableAssetSettings setting { 
        get{
            return getSettingsObject(settings_asset); 
        } 
    }

    static AddressableAssetSettings getSettingsObject(string settingsAsset) {
        // This step is optional, you can also use the default settings:
        //settings = AddressableAssetSettingsDefaultObject.Settings;
        AddressableAssetSettings setting = AssetDatabase.LoadAssetAtPath<ScriptableObject>(settingsAsset) as AddressableAssetSettings;
        if (setting == null)
        {
            Debug.LogError($"{settingsAsset} couldn't be found or isn't " + $"a settings object.");
        }
        return setting;
    }


    [MenuItem("工具/产品资源分组", false, 0)]
    internal static void UpdateProductGroups()
    {
        int groupCount = 0;
        int entryCount = 0;
        DirectoryInfo localDirInfo = new DirectoryInfo(LOCALROOT);
        // 遍历本地AB目录下所有的子目录
        foreach (DirectoryInfo childDirInfo in localDirInfo.GetDirectories())
        {
            CreateGroup(childDirInfo,"Local_");
            groupCount++;
        }

        DirectoryInfo remoteDirInfo = new DirectoryInfo(REMOTEROOT);
        // 遍历远程AB目录下所有的子目录（如有）
        if (remoteDirInfo.Exists)
        {
            foreach (DirectoryInfo childDirInfo in remoteDirInfo.GetDirectories())
            {
                CreateGroup(childDirInfo,"Remote_");
                groupCount++;
            }
        }
        // 0=全部远程, 1=分包, 2=整包全本地
        // 微信小游戏：全部资源走 GitHub Pages CDN
        markStatus(0);

        foreach (var g in setting.groups)
        {
            entryCount += g.entries.Count;
        }
        Debug.Log($"[产品资源分组] 完成：扫描 {groupCount} 个目录，当前共 {setting.groups.Count} 个组、{entryCount} 个资源。全部设为远程路径。");
    }

    [MenuItem("工具/打包", false, 0)]
    internal static void Pack()
    {
        UpdateProductGroups();
        DisableBrokenBuildLayoutReport();
        Debug.Log("[打包] 开始构建 Addressables 内容...");
        AddressableAssetSettings.BuildPlayerContent();
        Debug.Log($"[打包] Addressables 内容构建完成：bundle 在 ServerData/{UnityEditor.EditorUserBuildSettings.activeBuildTarget}，catalog/settings 在 Library/com.unity.addressables/aa。");
        PublishCdnArtifacts();
    }
    private static AddressableAssetGroup FindGroup(string groupName)
    {
        for (int i = 0; i < setting.groups.Count; ++i)
        {
            if (groupName == setting.groups[i].Name) 
            { 
                return setting.groups[i]; 
            }
        }
        return null;
    }

    /// <summary>
    /// 创建分组
    /// </summary>
    /// <param name="dirInfo"></param>
    private static void CreateGroup(DirectoryInfo dirInfo,String prefix)
    {
        string groupName = prefix + dirInfo.Name;
        AddressableAssetGroup group = FindGroup(groupName);
        if (group == null)
        {
            // 从默认组复制 BundledAssetGroupSchema + ContentUpdateGroupSchema
            var schemas = new List<AddressableAssetGroupSchema>();
            foreach (var schema in setting.DefaultGroup.Schemas)
            {
                schemas.Add(schema);
            }
            group = setting.CreateGroup(groupName, false, false, true, schemas);
        }
        // 将指定目录下的文件和子目录添加到分组当中
        AddDirectoryToGroup(group, dirInfo);
    }

    /// <summary>
    /// 将资源塞入组
    /// </summary>
    /// <param name="group"></param>
    /// <param name="dirInfo"></param>
    private static void AddDirectoryToGroup(AddressableAssetGroup group, DirectoryInfo dirInfo)
    {
        foreach (FileInfo fileInfo in dirInfo.GetFiles("*.*"))
        {
            // 跳过.meta文件
            if (fileInfo.Extension == ".meta")
                continue;

            // 获得一个相对Assets的路径，但是要包含Assets，如Assets/Res/Cube/Sphere1.prefab
            string fullname = fileInfo.FullName.Replace("\\", "/");
            string path = fullname.Substring(fullname.IndexOf("Assets"));
            //要打包资源的路径转成guid
            string guid = AssetDatabase.AssetPathToGUID(path);
            // 创建资源
            AddressableAssetEntry entry = setting.CreateOrMoveEntry(guid, group, false, true);//要打包的资产条目   会将要打包的路径移动到group节点下
            //entry.SetLabel("Label", true, false, true);//第一个参数是创建这个标签  第二个是 是否开启标签 
            string address = path.Substring(path.IndexOf("/") + 1);
            address = address.Substring(address.IndexOf("/") + 1);
            address = address.Substring(address.IndexOf("/") + 1);
            if (fileInfo.Extension == ".js")
                entry.SetLabel("JS",true);

            entry.SetAddress(address);
        }
        // 遍历子目录
        foreach (DirectoryInfo childDirInfo in dirInfo.GetDirectories())
        {
            AddDirectoryToGroup(group, childDirInfo);
        }
    }

    /// <summary>
    /// 标记为资源分组
    /// 0 小包，所有资源存放资源服务器
    /// 1 分包 ，Local资源存本地，Remoted资源存资源服务器
    /// 2 整包，所有资源存本地
    /// </summary>
    private static void markStatus(int status)
    {
        List<AddressableAssetGroup> deleteList = new List<AddressableAssetGroup>();
        for (int i = 0; i < setting.groups.Count; i++)
        {
            var group = setting.groups[i];
            if (group.name != "Default Local Group" && group.name != "Built In Data")
            {
                if (group.entries.Count <= 0)
                {
                    ///删除没有资源的分组
                    deleteList.Add(group);
                }
                else
                {
                    foreach (var schema in group.Schemas)
                    {
                        if (schema is UnityEditor.AddressableAssets.Settings.GroupSchemas
                                .BundledAssetGroupSchema)
                        {
                            bool bundleCrc = true;
                            string buildPath = AddressableAssetSettings.kLocalBuildPath;
                            string loadPath = AddressableAssetSettings.kLocalLoadPath;
                            // bool isIncludeBuild = true;
                            if (group.name.Contains("Local_"))
                            {
                                // isIncludeBuild = true;
                                bundleCrc = status == 0;
                                // 远程模式必须把 BuildPath 也设为 Remote.BuildPath，否则 Unity 会报
                                // “dynamic-lookup version of StreamingAssets” 与 LoadPath 不匹配。
                                buildPath = status == 0 ? AddressableAssetSettings.kRemoteBuildPath : AddressableAssetSettings.kLocalBuildPath;
                                loadPath = status == 0 ? AddressableAssetSettings.kRemoteLoadPath : AddressableAssetSettings.kLocalLoadPath;
                            }
                            else if (group.name.Contains("Remote_"))
                            {
                                bundleCrc = !(status == 2);
                                // isIncludeBuild = false;
                                buildPath = status == 2 ? AddressableAssetSettings.kLocalBuildPath : AddressableAssetSettings.kRemoteBuildPath;
                                loadPath = status == 2 ? AddressableAssetSettings.kLocalLoadPath : AddressableAssetSettings.kRemoteLoadPath;
                            }
                            else if (group.name.Contains("UpdateGroup_"))
                            {
                                // isIncludeBuild = false;
                                bundleCrc = true;
                                buildPath = AddressableAssetSettings.kRemoteBuildPath;
                                loadPath = AddressableAssetSettings.kRemoteLoadPath;
                            }
                            var bundledAssetGroupSchema = (schema as UnityEditor.AddressableAssets.Settings.GroupSchemas.BundledAssetGroupSchema);
                            bundledAssetGroupSchema.BuildPath.SetVariableByName(group.Settings, buildPath);
                            bundledAssetGroupSchema.LoadPath.SetVariableByName(group.Settings, loadPath);

                            bundledAssetGroupSchema.UseAssetBundleCrc = bundleCrc;
                            bundledAssetGroupSchema.BundleNaming = UnityEditor.AddressableAssets.Settings.GroupSchemas.BundledAssetGroupSchema.BundleNamingStyle.NoHash;
                            bundledAssetGroupSchema.BundleMode = UnityEditor.AddressableAssets.Settings.GroupSchemas.BundledAssetGroupSchema.BundlePackingMode.PackTogether;
                            // bundledAssetGroupSchema.IncludeInBuild = isIncludeBuild;
                        }
                        else if (schema is UnityEditor.AddressableAssets.Settings.GroupSchemas.ContentUpdateGroupSchema)
                        {
                            var updateGroupSchema = (schema as UnityEditor.AddressableAssets.Settings.GroupSchemas.ContentUpdateGroupSchema);

                            if (group.name.Contains("Local_"))
                            {
                                updateGroupSchema.StaticContent = !(status == 0);
                            }
                            else if (group.name.Contains("Remote_"))
                            {
                                updateGroupSchema.StaticContent = (status == 2);
                            }
                            else if (group.name.Contains("UpdateGroup_"))
                            {
                                updateGroupSchema.StaticContent = false;
                            }

                        }
                    }
                }
            }
        }
        for (int i = 0; i < deleteList.Count; i++)
        {
            setting.RemoveGroup(deleteList[i]);
        }
    }

    [MenuItem("工具/设置CDN发布目录", false, 0)]
    internal static void ChooseCdnPublishDir()
    {
        string current = GetCdnPublishDir();
        string selected = EditorUtility.OpenFolderPanel("选择 CDN 发布目录", current, "");
        if (string.IsNullOrEmpty(selected))
        {
            return;
        }
        EditorPrefs.SetString(CdnPublishDirPrefKey, selected);
        Debug.Log($"[CDN发布] 发布目录已设置为：{selected}");
    }

    [MenuItem("工具/复制到CDN发布目录", false, 0)]
    internal static void CopyToCdnPublishDir()
    {
        PublishCdnArtifacts();
    }

    [PostProcessBuild(100)]
    internal static void OnPostprocessBuild(BuildTarget target, string pathToBuiltProject)
    {
        DisableBrokenBuildLayoutReport();
        string name = target.ToString();
        if (name.IndexOf("Weixin", StringComparison.OrdinalIgnoreCase) >= 0 ||
            name.IndexOf("MiniGame", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            PublishCdnArtifacts();
        }
    }

    private static string GetCdnPublishDir()
    {
        string dir = EditorPrefs.GetString(CdnPublishDirPrefKey, string.Empty);
        if (string.IsNullOrEmpty(dir))
        {
            dir = Path.GetFullPath(Path.Combine(ProjectRoot, "..", "MonsterGoCDN"));
        }
        return dir;
    }

    private static void DisableBrokenBuildLayoutReport()
    {
        if (ProjectConfigData.GenerateBuildLayout)
        {
            ProjectConfigData.GenerateBuildLayout = false;
            Debug.Log("[打包] 已关闭 Addressables Debug Build Layout，避免 1.22.4-t1 的 BuildLayout 报告误报。");
        }
    }

    internal static void PublishCdnArtifacts()
    {
        try
        {
            string publishDir = GetCdnPublishDir();
            string catalogDir = FindLatestCatalogDir();
            if (catalogDir == null)
            {
                Debug.LogError("[CDN发布] 找不到 Addressables catalog.json，请先执行打包。");
                return;
            }

            string catalogPath = Path.Combine(catalogDir, "catalog.json");
            string targetRoot = Path.Combine(publishDir, "StreamingAssets", "aa");
            Directory.CreateDirectory(targetRoot);

            List<string> targetFolders = ReadRemoteTargetFolders(catalogPath);
            HashSet<string> referencedFiles = ReadRemoteFileNames(catalogPath);
            if (targetFolders.Count == 0)
            {
                targetFolders.Add("MiniGame");
            }

            ClearTargetFolders(targetRoot, targetFolders);

            foreach (string folder in targetFolders)
            {
                string destDir = Path.Combine(targetRoot, folder);
                Directory.CreateDirectory(destDir);
                CopyFile(catalogPath, Path.Combine(destDir, "catalog.json"));
                CopyFile(Path.Combine(catalogDir, "settings.json"), Path.Combine(destDir, "settings.json"));

                // 微信小游戏仍从 CDN 根目录读取 catalog/settings；
                // WebGL 的 catalog 已打进网页包，只需要 bundle。
                if (folder.Equals("MiniGame", StringComparison.OrdinalIgnoreCase))
                {
                    CopyFile(catalogPath, Path.Combine(targetRoot, "catalog.json"));
                    CopyFile(Path.Combine(catalogDir, "settings.json"), Path.Combine(targetRoot, "settings.json"));
                }
            }

            int copiedFileCount = 0;
            int skippedStaleCount = 0;
            foreach (string folder in targetFolders)
            {
                string sourceDir = Path.Combine(ProjectRoot, "ServerData", folder);
                if (!Directory.Exists(sourceDir))
                {
                    Debug.LogWarning($"[CDN发布] 找不到远程资源目录：{sourceDir}");
                    continue;
                }

                string destDir = Path.Combine(targetRoot, folder);
                Directory.CreateDirectory(destDir);

                foreach (string file in Directory.GetFiles(sourceDir))
                {
                    string fileName = Path.GetFileName(file);
                    string extension = Path.GetExtension(fileName);
                    if (extension.Equals(".meta", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }
                    if (extension.Equals(".bundle", StringComparison.OrdinalIgnoreCase) &&
                        !referencedFiles.Contains(fileName))
                    {
                        skippedStaleCount++;
                        continue;
                    }
                    File.Copy(file, Path.Combine(destDir, fileName), true);
                    copiedFileCount++;
                }
            }

            Debug.Log($"[CDN发布] 已更新平台目录 {string.Join(", ", targetFolders)}，复制 catalog/settings 和 {copiedFileCount} 个远程文件到：{targetRoot}（跳过 {skippedStaleCount} 个旧 bundle），其他平台目录保持不变。");
        }
        catch (Exception e)
        {
            Debug.LogError($"[CDN发布] 复制失败：{e}");
        }
    }

    private static void ClearTargetFolders(string targetRoot, IEnumerable<string> folders)
    {
        string normalizedTargetRoot = Path.GetFullPath(targetRoot).TrimEnd(
            Path.DirectorySeparatorChar,
            Path.AltDirectorySeparatorChar);
        string normalizedProjectRoot = Path.GetFullPath(ProjectRoot).TrimEnd(
            Path.DirectorySeparatorChar,
            Path.AltDirectorySeparatorChar);
        string normalizedAssetsDir = Path.GetFullPath(Application.dataPath).TrimEnd(
            Path.DirectorySeparatorChar,
            Path.AltDirectorySeparatorChar);

        if (string.Equals(normalizedTargetRoot, normalizedProjectRoot, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(normalizedTargetRoot, normalizedAssetsDir, StringComparison.OrdinalIgnoreCase) ||
            !normalizedTargetRoot.Replace('\\', '/').EndsWith("/StreamingAssets/aa", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("CDN 发布目标根目录不合法，拒绝清理。");
        }

        Directory.CreateDirectory(normalizedTargetRoot);

        foreach (string folder in folders)
        {
            if (string.IsNullOrWhiteSpace(folder) ||
                folder.Contains("/") || folder.Contains("\\") || folder == "." || folder == "..")
            {
                throw new InvalidOperationException($"非法的 CDN 平台目录名：{folder}");
            }

            string destDir = Path.Combine(normalizedTargetRoot, folder);
            if (Directory.Exists(destDir))
            {
                Directory.Delete(destDir, true);
            }
        }
    }

    private static string FindLatestCatalogDir()
    {
        string root = Path.Combine(ProjectRoot, "Library", "com.unity.addressables", "aa");
        if (!Directory.Exists(root))
        {
            return null;
        }

        string activeDir = Path.Combine(root, EditorUserBuildSettings.activeBuildTarget.ToString());
        if (File.Exists(Path.Combine(activeDir, "catalog.json")))
        {
            return activeDir;
        }

        string latestDir = null;
        DateTime latestTime = DateTime.MinValue;
        foreach (string dir in Directory.GetDirectories(root))
        {
            string catalog = Path.Combine(dir, "catalog.json");
            if (!File.Exists(catalog))
            {
                continue;
            }

            DateTime time = File.GetLastWriteTimeUtc(catalog);
            if (time > latestTime)
            {
                latestTime = time;
                latestDir = dir;
            }
        }
        return latestDir;
    }

    private static List<string> ReadRemoteTargetFolders(string catalogPath)
    {
        var folders = new List<string>();
        if (!File.Exists(catalogPath))
        {
            return folders;
        }

        var uniqueFolders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        MatchCollection matches = Regex.Matches(
            File.ReadAllText(catalogPath),
            @"StreamingAssets/aa/([^/""]+)/",
            RegexOptions.IgnoreCase);

        foreach (Match match in matches)
        {
            string folder = match.Groups[1].Value;
            if (string.Equals(folder, "AddressablesLink", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            uniqueFolders.Add(folder);
        }

        folders.AddRange(uniqueFolders);
        return folders;
    }

    private static HashSet<string> ReadRemoteFileNames(string catalogPath)
    {
        var files = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (!File.Exists(catalogPath))
        {
            return files;
        }

        MatchCollection matches = Regex.Matches(
            File.ReadAllText(catalogPath),
            @"StreamingAssets/aa/[^/""]+/([^/""?]+\.bundle)",
            RegexOptions.IgnoreCase);

        foreach (Match match in matches)
        {
            files.Add(match.Groups[1].Value);
        }
        return files;
    }

    private static void CopyFile(string source, string destination)
    {
        if (!File.Exists(source))
        {
            Debug.LogError($"[CDN发布] 缺少文件：{source}");
            return;
        }
        File.Copy(source, destination, true);
    }

}

using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.ShortcutManagement;
using UnityEngine;

namespace Yuwanovo.MaskPainter
{
    public enum MaskSaveFormat
    {
        Project = 0,
        Psd = 1,
        Ask = 2
    }

    public enum MaskGpuPriority
    {
        GpuFirst = 0,
        Auto = 1,
        CpuFirst = 2
    }

    /// <summary>v0.12.0 用户级设置（EditorPrefs 持久化）+ 默认路径约定。</summary>
    public static class MaskPainterSettings
    {
        private const string Prefix = "MaskPainter.v012.";

        public const int DefaultUndoSteps = 100;
        public const int DefaultUndoMemoryMB = 512;
        public const int DefaultAutoSaveMinutes = 10;

        public static int DefaultSaveFormat
        {
            get { return Mathf.Clamp(EditorPrefs.GetInt(Prefix + "DefaultSaveFormat", (int)MaskSaveFormat.Project), 0, 2); }
            set { EditorPrefs.SetInt(Prefix + "DefaultSaveFormat", Mathf.Clamp(value, 0, 2)); }
        }

        public static int AutoSaveMinutes
        {
            get { return Mathf.Clamp(EditorPrefs.GetInt(Prefix + "AutoSaveMinutes", DefaultAutoSaveMinutes), 0, 720); }
            set { EditorPrefs.SetInt(Prefix + "AutoSaveMinutes", Mathf.Clamp(value, 0, 720)); }
        }

        public static int UndoSteps
        {
            get { return Mathf.Clamp(EditorPrefs.GetInt(Prefix + "UndoSteps", DefaultUndoSteps), 10, 200); }
            set { EditorPrefs.SetInt(Prefix + "UndoSteps", Mathf.Clamp(value, 10, 200)); }
        }

        public static int UndoMemoryMB
        {
            get { return Mathf.Clamp(EditorPrefs.GetInt(Prefix + "UndoMemoryMB", DefaultUndoMemoryMB), 64, 8192); }
            set { EditorPrefs.SetInt(Prefix + "UndoMemoryMB", Mathf.Clamp(value, 64, 8192)); }
        }

        public static int GpuPriority
        {
            get { return Mathf.Clamp(EditorPrefs.GetInt(Prefix + "GpuPriority", (int)MaskGpuPriority.GpuFirst), 0, 2); }
            set { EditorPrefs.SetInt(Prefix + "GpuPriority", Mathf.Clamp(value, 0, 2)); }
        }

        public static bool ShowHud
        {
            get { return EditorPrefs.GetBool(Prefix + "ShowHud", true); }
            set { EditorPrefs.SetBool(Prefix + "ShowHud", value); }
        }

        public static bool LockSceneSave
        {
            get { return EditorPrefs.GetBool(Prefix + "LockSceneSave", false); }
            set { EditorPrefs.SetBool(Prefix + "LockSceneSave", value); }
        }

        public static bool ConfirmOverwrite
        {
            get { return EditorPrefs.GetBool(Prefix + "ConfirmOverwrite", true); }
            set { EditorPrefs.SetBool(Prefix + "ConfirmOverwrite", value); }
        }

        public static bool CopyImportedAssets
        {
            get { return EditorPrefs.GetBool(Prefix + "CopyImportedAssets", true); }
            set { EditorPrefs.SetBool(Prefix + "CopyImportedAssets", value); }
        }

        public static bool ShowRasterWarning
        {
            get { return EditorPrefs.GetBool(Prefix + "ShowRasterWarning", true); }
            set { EditorPrefs.SetBool(Prefix + "ShowRasterWarning", value); }
        }

        public static bool AutoSaveEnabled
        {
            get { return AutoSaveMinutes > 0; }
        }

        public static string LastProjectDir
        {
            get { return EditorPrefs.GetString(Prefix + "LastProjectDir", ProjectRoot); }
            set { EditorPrefs.SetString(Prefix + "LastProjectDir", value ?? ""); }
        }

        public static string LastExportDir
        {
            get { return EditorPrefs.GetString(Prefix + "LastExportDir", ExportsDir); }
            set { EditorPrefs.SetString(Prefix + "LastExportDir", value ?? ""); }
        }

        public static string LastComputerExportDir
        {
            get { return EditorPrefs.GetString(Prefix + "LastComputerExportDir", DownloadsDir); }
            set { EditorPrefs.SetString(Prefix + "LastComputerExportDir", value ?? ""); }
        }

        public static string LastImportDir
        {
            get { return EditorPrefs.GetString(Prefix + "LastImportDir", ""); }
            set { EditorPrefs.SetString(Prefix + "LastImportDir", value ?? ""); }
        }

        // ---------------- 路径约定 ----------------
        public static string ProjectRoot
        {
            get
            {
                try
                {
                    string root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
                    return Path.Combine(root, "MaskPainterProjects");
                }
                catch
                {
                    return Path.Combine(Application.dataPath, "MaskPainterProjects");
                }
            }
        }

        public static string AutosaveDir
        {
            get { return Path.Combine(ProjectRoot, "Autosave"); }
        }

        public static string ImagesDir { get { return "Assets/MaskPainter/Images"; } }
        public static string PsdDir { get { return "Assets/MaskPainter/PSD"; } }
        public static string ExportsDir { get { return "Assets/MaskPainter/Exports"; } }
        public static string LegacyMasksDir { get { return "Assets/MaskPainter/Masks"; } }

        public static string ProjectPathToAbsolute(string path)
        {
            if (string.IsNullOrEmpty(path)) return "";
            if (Path.IsPathRooted(path)) return Path.GetFullPath(path);
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            return Path.GetFullPath(Path.Combine(projectRoot, path.Replace('/', Path.DirectorySeparatorChar)));
        }

        public static string ToProjectRelativeIfInside(string absolutePath)
        {
            if (string.IsNullOrEmpty(absolutePath)) return "";
            try
            {
                string root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
                string full = Path.GetFullPath(absolutePath);
                if (full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                    return full.Substring(root.Length + 1).Replace('\\', '/');
            }
            catch { }
            return absolutePath;
        }

        public static string DownloadsDir
        {
            get
            {
                try
                {
                    string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                    string downloads = Path.Combine(profile, "Downloads");
                    if (Directory.Exists(downloads)) return downloads;
                    string userProfile = Environment.GetEnvironmentVariable("USERPROFILE");
                    if (!string.IsNullOrEmpty(userProfile))
                    {
                        downloads = Path.Combine(userProfile, "Downloads");
                        if (Directory.Exists(downloads)) return downloads;
                    }
                    return Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                }
                catch
                {
                    return Application.dataPath;
                }
            }
        }

        public static string SanitizeFileName(string name)
        {
            if (string.IsNullOrEmpty(name)) return "未命名";
            string s = name.Trim();
            foreach (char c in Path.GetInvalidFileNameChars()) s = s.Replace(c, '_');
            s = s.TrimEnd('.', ' ');
            if (s.Length == 0) s = "未命名";
            if (s.Length > 100) s = s.Substring(0, 100);
            return s;
        }

        public static string DefaultPathForFormat(MaskSaveFormat format, string docName, string currentFilePath = null)
        {
            string baseName = SanitizeFileName(string.IsNullOrEmpty(docName) ? "未命名" : docName);
            if (format == MaskSaveFormat.Project)
            {
                string dir = Path.GetDirectoryName(LastProjectDir);
                if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) LastProjectDir = ProjectRoot;
                return Path.Combine(LastProjectDir ?? ProjectRoot, baseName + ".mpmask");
            }
            if (format == MaskSaveFormat.Psd)
            {
                string dir = string.IsNullOrEmpty(LastProjectDir) || !Directory.Exists(LastProjectDir) ? ProjectRoot : LastProjectDir;
                return Path.Combine(dir, baseName + ".psd");
            }
            return Path.Combine(ExportsDir, baseName + ".png");
        }

        public static string FormatDisplayName(MaskSaveFormat f)
        {
            switch (f)
            {
                case MaskSaveFormat.Project: return "工程 .mpmask（推荐）";
                case MaskSaveFormat.Psd: return "PSD";
                default: return "每次询问";
            }
        }

        public static string GpuPriorityDisplayName(int p)
        {
            switch (p)
            {
                case (int)MaskGpuPriority.Auto: return "自动";
                case (int)MaskGpuPriority.CpuFirst: return "CPU 优先";
                default: return "GPU 优先（默认）";
            }
        }

        public static void ResetOtherDefaults()
        {
            DefaultSaveFormat = (int)MaskSaveFormat.Project;
            AutoSaveMinutes = DefaultAutoSaveMinutes;
            UndoSteps = DefaultUndoSteps;
            UndoMemoryMB = DefaultUndoMemoryMB;
            GpuPriority = (int)MaskGpuPriority.GpuFirst;
            ShowHud = true;
            ConfirmOverwrite = true;
            CopyImportedAssets = true;
            ShowRasterWarning = true;
            // 注意：LockSceneSave 属于当前会话安全开关，恢复默认时也恢复为关。
            LockSceneSave = false;
            MaskSceneSaveLock.RestoreStaleOnLoad();
        }
    }

    /// <summary>
    /// 锁定 Unity 场景保存快捷键（File→Save / Save As）。原理：临时切换到一份可写的快捷键配置（MaskPainterSceneLock，继承当前配置），
    /// 在该配置里把 Save/Save As 重绑为空；解锁/关闭窗口/重载/退出时切回原配置并清理。用户原配置与自定义快捷键不被修改。
    /// 只禁用快捷键；File 菜单点击、其它脚本/自动保存无法阻止，界面如实说明。
    /// </summary>
    public static class MaskSceneSaveLock
    {
        private const string PrefActive = "MaskPainter.v012.SceneLock.Active";
        private const string PrefOrigProfile = "MaskPainter.v012.SceneLock.OrigProfile";
        private const string PrefTempProfile = "MaskPainter.v012.SceneLock.TempProfile";
        private const string PrefIds = "MaskPainter.v012.SceneLock.Ids";
        private const string TempProfilePrefix = "MPLock";
        private static readonly string[] TargetIds =
        {
            "Main Menu/File/Save",
            "Main Menu/File/Save As..."
        };

        public static bool IsActive
        {
            get { return EditorPrefs.GetBool(PrefActive, false); }
            private set { EditorPrefs.SetBool(PrefActive, value); }
        }

        public static string StatusMessage = "";
        public static bool LastLockSucceeded = false;

        public static bool LockNow()
        {
            try
            {
                ClearStoredOverrides();
                var mgr = ShortcutManager.instance;
                string orig = mgr.activeProfileId;
                if (string.IsNullOrEmpty(orig)) orig = "Default";
                EditorPrefs.SetString(PrefOrigProfile, orig);
                // 清理此前可能残留的临时配置（删除在 Unity 中可能延迟生效，这里按前缀兜底）。
                try
                {
                    foreach (string pid in mgr.GetAvailableProfileIds())
                    {
                        if (string.IsNullOrEmpty(pid) || pid == orig) continue;
                        if (pid.StartsWith(TempProfilePrefix, StringComparison.Ordinal))
                        {
                            try { mgr.DeleteProfile(pid); } catch { }
                        }
                    }
                }
                catch { }
                // 每次锁定都创建新的短命临时配置：Unity 删除 profile 后 IsProfileIdValid 可能短暂仍为 true，
                // 复用旧名会出现 "Profile not available"；唯一名可稳定创建，解锁时切回原配置并删除。
                string temp = TempProfilePrefix + DateTime.Now.ToString("HHmmss") + Guid.NewGuid().ToString("N").Substring(0, 4);
                EditorPrefs.SetString(PrefTempProfile, temp);
                try
                {
                    mgr.CreateProfile(temp);
                }
                catch (Exception exCreate)
                {
                    throw new InvalidOperationException("创建临时快捷键配置失败：" + exCreate.Message);
                }
                try
                {
                    mgr.activeProfileId = temp;
                }
                catch (Exception exActive)
                {
                    try { mgr.DeleteProfile(temp); } catch { }
                    EditorPrefs.DeleteKey(PrefTempProfile);
                    throw new InvalidOperationException("切换到临时快捷键配置失败：" + exActive.Message);
                }
                if (mgr.IsProfileReadOnly(temp))
                {
                    throw new InvalidOperationException("临时快捷键配置不可写");
                }
                var locked = new List<string>();
                var skipped = new List<string>();
                foreach (string id in TargetIds)
                {
                    try
                    {
                        mgr.RebindShortcut(id, ShortcutBinding.empty);
                        bool ok = string.IsNullOrEmpty(mgr.GetShortcutBinding(id).ToString());
                        if (ok) locked.Add(id);
                        else skipped.Add(id);
                    }
                    catch
                    {
                        skipped.Add(id);
                    }
                }
                EditorPrefs.SetBool(PrefActive, locked.Count > 0);
                EditorPrefs.SetString(PrefOrigProfile, orig);
                EditorPrefs.SetString(PrefTempProfile, temp);
                EditorPrefs.SetString(PrefIds, string.Join("|", locked.ToArray()));
                IsActive = locked.Count > 0;
                LastLockSucceeded = locked.Count > 0;
                if (locked.Count == 0)
                {
                    // 失败：立即切回原配置，不留下临时配置影响其它快捷键。
                    try { mgr.activeProfileId = orig; } catch { }
                    try { if (mgr.IsProfileIdValid(temp)) mgr.DeleteProfile(temp); } catch { }
                    EditorPrefs.DeleteKey(PrefActive);
                    StatusMessage = "场景保存锁定不可用：未能禁用 Unity 快捷键（可能被版本限制）；窗口内 Ctrl+S 仍只保存插件文件；File 菜单/快捷键仍可保存场景。";
                    return false;
                }
                // 验证其它快捷键仍在（临时配置应继承原配置）。
                bool otherOk = true;
                try { otherOk = !string.IsNullOrEmpty(mgr.GetShortcutBinding("Main Menu/Edit/Undo").ToString()); } catch { }
                if (!otherOk)
                {
                    StatusMessage = "场景保存快捷键已锁定；注意：临时快捷键配置未继承其它快捷键，可在 Edit→Shortcuts 查看（关闭插件后恢复原配置）。";
                }
                else if (skipped.Count > 0)
                {
                    StatusMessage = "场景保存快捷键已锁定（Ctrl+S / Ctrl+Shift+S）；部分快捷键跳过（" + skipped.Count + " 项）。File 菜单点击/脚本保存仍可保存场景；关闭插件后恢复。";
                }
                else
                {
                    StatusMessage = "场景保存快捷键已锁定：Ctrl+S / Ctrl+Shift+S 不再保存场景（插件窗口内 Ctrl+S 仍保存插件文件）。File 菜单点击/脚本保存无法阻止；关闭插件窗口/关闭选项/重载后自动恢复。";
                }
                return true;
            }
            catch (Exception ex)
            {
                try
                {
                    var mgr = ShortcutManager.instance;
                    string orig = EditorPrefs.GetString(PrefOrigProfile, "");
                    if (!string.IsNullOrEmpty(orig)) mgr.activeProfileId = orig;
                    string temp = EditorPrefs.GetString(PrefTempProfile, "");
                    if (!string.IsNullOrEmpty(temp))
                    {
                        try { if (mgr.IsProfileIdValid(temp) && temp != mgr.activeProfileId) mgr.DeleteProfile(temp); } catch { }
                    }
                }
                catch { }
                EditorPrefs.DeleteKey(PrefTempProfile);
                EditorPrefs.DeleteKey(PrefOrigProfile);
                EditorPrefs.DeleteKey(PrefActive);
                IsActive = false;
                LastLockSucceeded = false;
                StatusMessage = "场景保存锁定不可用：" + ex.Message + "（窗口内 Ctrl+S 仍只保存插件文件）";
                return false;
            }
        }

        public static void UnlockNow()
        {
            try { ClearStoredOverrides(); } catch { }
            IsActive = false;
            LastLockSucceeded = false;
        }

        /// <summary>切回原快捷键配置并删除/清理临时配置；同时清理遗留状态（崩溃恢复）。</summary>
        private static void ClearStoredOverrides()
        {
            try
            {
                var mgr = ShortcutManager.instance;
                string orig = EditorPrefs.GetString(PrefOrigProfile, "");
                string temp = EditorPrefs.GetString(PrefTempProfile, "");
                bool hadTemp = !string.IsNullOrEmpty(temp);
                if (hadTemp)
                {
                    if (!string.IsNullOrEmpty(orig) && orig != temp)
                    {
                        try { mgr.activeProfileId = orig; } catch { }
                    }
                    try
                    {
                        if (mgr.IsProfileIdValid(temp) && temp != mgr.activeProfileId) mgr.DeleteProfile(temp);
                    }
                    catch { }
                }
                else
                {
                    string ids = EditorPrefs.GetString(PrefIds, "");
                    if (!string.IsNullOrEmpty(ids))
                    {
                        foreach (string id in ids.Split('|'))
                        {
                            if (string.IsNullOrEmpty(id)) continue;
                            try { mgr.ClearShortcutOverride(id); } catch { }
                        }
                    }
                }
            }
            catch { }
            EditorPrefs.DeleteKey(PrefIds);
            EditorPrefs.DeleteKey(PrefOrigProfile);
            EditorPrefs.DeleteKey(PrefTempProfile);
            EditorPrefs.DeleteKey(PrefActive);
            IsActive = false;
        }

        /// <summary>窗口启用/重载后调用：清理上次遗留状态，再按设置决定是否锁定。</summary>
        public static void OnWindowEnable(bool lockSetting)
        {
            ClearStoredOverrides();
            IsActive = false;
            if (lockSetting) LockNow();
            else
            {
                LastLockSucceeded = false;
                StatusMessage = "场景保存未锁定（File 菜单/快捷键可正常保存场景）。";
            }
        }

        public static void OnWindowDisable()
        {
            UnlockNow();
        }

        /// <summary>启动/重载/退出时清理遗留锁定（防崩溃后快捷键仍停留在临时配置）。</summary>
        public static void RestoreStaleOnLoad()
        {
            ClearStoredOverrides();
            IsActive = false;
            LastLockSucceeded = false;
        }
    }

    [InitializeOnLoad]
    public static class MaskSceneSaveLockBootstrap
    {
        static MaskSceneSaveLockBootstrap()
        {
            try { MaskSceneSaveLock.RestoreStaleOnLoad(); } catch { }
            EditorApplication.quitting += MaskSceneSaveLock.RestoreStaleOnLoad;
            AssemblyReloadEvents.beforeAssemblyReload += MaskSceneSaveLock.RestoreStaleOnLoad;
        }
    }
}

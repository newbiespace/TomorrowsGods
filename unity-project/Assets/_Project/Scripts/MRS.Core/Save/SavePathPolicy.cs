using System;
using System.IO;
using UnityEngine;

namespace MRS.Core.Save
{
    /// <summary>
    /// 存档根目录的安全策略（fail-closed；纯静态、无 UnityEditor 依赖，可在 EditMode 直接单测）。
    ///
    /// 背景（TG-DEV-05 WP-A1）：SlotRootOverrideForTests 原来是公开自动属性，任何代码都能把
    /// 存档根目录改成真实玩家存档位置、项目源码目录或任意路径；LifeSummaryGenerator 直写
    /// persistentDataPath，可绕过 TG-ART 存档隔离。本类提供唯一的安全验证入口：只有
    /// 「系统临时目录内、已存在、自身与整条父链无重解析点、且不在项目/真实存档目录内」
    /// 的目录才允许作为测试隔离覆盖根。
    ///
    /// 设计取舍：不依赖调用者自觉遵守约定；任一环节异常或无法确认一律拒绝。
    /// </summary>
    public static class SavePathPolicy
    {
        private static readonly StringComparison PathComparison =
            Path.DirectorySeparatorChar == '\\'
                ? StringComparison.OrdinalIgnoreCase
                : StringComparison.Ordinal;

        /// <summary>
        /// 校验 candidate 是否可作为测试/隔离存档根目录。
        /// 成功时 normalized 为归一化绝对路径；失败时 reason 说明拒绝原因且 normalized 为 null。
        /// </summary>
        public static bool TryValidateIsolationRoot(
            string candidate, out string normalized, out string reason)
        {
            normalized = null;
            if (string.IsNullOrWhiteSpace(candidate))
            {
                reason = "路径为空或仅含空白";
                return false;
            }
            if (candidate.IndexOf('\0') >= 0)
            {
                reason = "路径含空字符";
                return false;
            }
            try
            {
                if (candidate.IndexOfAny(Path.GetInvalidPathChars()) >= 0)
                {
                    reason = "路径含系统非法字符";
                    return false;
                }

                string full;
                try
                {
                    full = Path.GetFullPath(candidate);
                }
                catch (Exception e)
                {
                    reason = "路径归一化失败：" + e.Message;
                    return false;
                }

                if (!Path.IsPathRooted(full))
                {
                    reason = "不是绝对路径";
                    return false;
                }

                // 白名单：只允许系统临时目录的严格子目录，排除其他任意位置。
                if (!IsStrictlyInside(full, Path.GetTempPath()))
                {
                    reason = "不在系统临时目录内（只允许隔离测试目录）";
                    return false;
                }

                if (!Directory.Exists(full))
                {
                    reason = "目录不存在";
                    return false;
                }

                if (HasReparsePointInChain(full))
                {
                    reason = "目录自身或父链存在重解析点（junction/symlink）";
                    return false;
                }

                string projectRoot = Path.GetDirectoryName(Application.dataPath);
                if (!string.IsNullOrEmpty(projectRoot)
                    && IsInsideOrEqual(full, projectRoot))
                {
                    reason = "指向项目源码目录";
                    return false;
                }

                // 真实玩家存档目录绝不作为覆盖根（即使它碰巧落在临时目录下）。
                if (IsInsideOrEqual(full, Application.persistentDataPath))
                {
                    reason = "指向真实玩家存档目录";
                    return false;
                }

                normalized = full;
                reason = null;
                return true;
            }
            catch (Exception e)
            {
                reason = "校验过程异常：" + e.Message;
                return false;
            }
        }

        /// <summary>path 是否等于 root 或位于 root 之下；无法确认时返回 false。</summary>
        public static bool IsInsideOrEqual(string path, string root)
        {
            if (string.IsNullOrEmpty(path) || string.IsNullOrEmpty(root)) return false;
            try
            {
                string full = NormalizeDirectory(path);
                string baseDir = NormalizeDirectory(root);
                return string.Equals(full, baseDir, PathComparison) || IsStrictlyInside(full, baseDir);
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <summary>path 是否严格位于 root 之下（不等于 root）；无法确认时返回 false。</summary>
        public static bool IsStrictlyInside(string path, string root)
        {
            if (string.IsNullOrEmpty(path) || string.IsNullOrEmpty(root)) return false;
            try
            {
                string full = NormalizeDirectory(path);
                string baseDir = NormalizeDirectory(root)
                    .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                string prefix = baseDir + Path.DirectorySeparatorChar;
                return full.StartsWith(prefix, PathComparison);
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static string NormalizeDirectory(string path)
        {
            return Path.GetFullPath(path);
        }

        /// <summary>
        /// 沿目录自身到文件系统根逐段检查重解析点；不存在、属性读取异常一律返回 true（fail-closed）。
        /// 与 TG-ART 门禁 HasReparsePointInChain 同语义，但位于 Core 以便运行时写盘前复核。
        /// </summary>
        public static bool HasReparsePointInChain(string path)
        {
            try
            {
                string full = Path.GetFullPath(path);
                while (!string.IsNullOrEmpty(full))
                {
                    var info = new DirectoryInfo(full);
                    if (!info.Exists) return true;
                    if ((info.Attributes & FileAttributes.ReparsePoint) != 0) return true;
                    DirectoryInfo parent = info.Parent;
                    if (parent == null) break;
                    if (string.Equals(parent.FullName, full, PathComparison)) break;
                    full = parent.FullName;
                }
                return false;
            }
            catch (Exception)
            {
                return true;
            }
        }
    }
}

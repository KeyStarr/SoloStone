using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;

namespace SoloStoneLauncher
{
    // ─────────────────────────── 日志级别 ───────────────────────────
    public enum LogKind { Info, Action, Good, Warn, Error }

    // ─────────────────────────── 清单条目 ───────────────────────────
    public sealed class PkgEntry
    {
        public string Rel;      // 相对路径，使用 '/' 分隔
        public long Size;
        public string Sha;      // 小写十六进制
    }

    /// <summary>
    /// 内嵌的插件包（payload.zip），包含 manifest.tsv 与全部插件文件。
    /// </summary>
    public sealed class ServerPackage
    {
        public const string ResourceName = "SoloStone.payload.zip";

        public string Name = "SoloStone 插件";
        public string Version = "";
        public string GameVersion = "";
        public string Built = "";
        public int Port = 1119;
        public string ExeName = "Hearthstone.exe";
        public PkgEntry[] Entries = new PkgEntry[0];
        public long TotalBytes;

        public static ServerPackage Load()
        {
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(ResourceName))
            {
                if (s == null) throw new InvalidOperationException("内置插件数据缺失（payload.zip 未嵌入）。");
                using (ZipArchive zip = new ZipArchive(s, ZipArchiveMode.Read))
                {
                    ZipArchiveEntry mf = zip.GetEntry("manifest.tsv");
                    if (mf == null) throw new InvalidOperationException("内置插件清单缺失（manifest.tsv）。");
                    string text;
                    using (StreamReader r = new StreamReader(mf.Open(), Encoding.UTF8))
                        text = r.ReadToEnd();
                    return Parse(text);
                }
            }
        }

        public static ServerPackage Parse(string text)
        {
            var pkg = new ServerPackage();
            var list = new List<PkgEntry>();
            foreach (string raw in text.Replace("\r\n", "\n").Split('\n'))
            {
                string line = raw.TrimEnd('\r');
                if (line.Length == 0) continue;
                if (line.StartsWith("#"))
                {
                    string[] kv = line.Substring(1).Split(new[] { '\t' }, 2);
                    if (kv.Length < 2) continue;
                    switch (kv[0])
                    {
                        case "name": pkg.Name = kv[1].Replace("服务端", "插件"); break;
                        case "version": pkg.Version = kv[1]; break;
                        case "game": pkg.GameVersion = kv[1]; break;
                        case "built": pkg.Built = kv[1]; break;
                        case "port": pkg.Port = int.Parse(kv[1]); break;
                        case "exe": pkg.ExeName = kv[1]; break;
                    }
                    continue;
                }
                string[] parts = line.Split('\t');
                if (parts.Length < 3) continue;
                var e = new PkgEntry
                {
                    Rel = parts[0],
                    Size = long.Parse(parts[1]),
                    Sha = parts[2].Trim().ToLowerInvariant()
                };
                list.Add(e);
                pkg.TotalBytes += e.Size;
            }
            pkg.Entries = list.ToArray();
            return pkg;
        }

        public PkgEntry Find(string rel)
        {
            foreach (PkgEntry e in Entries)
                if (string.Equals(e.Rel, rel, StringComparison.OrdinalIgnoreCase)) return e;
            return null;
        }

        public string DisplayVersion()
        {
            // 20261117-karazhan13 -> 2026-11-17
            if (Version.Length >= 8 && Version.Substring(0, 8).All(char.IsDigit))
                return Version.Substring(0, 4) + "-" + Version.Substring(4, 2) + "-" + Version.Substring(6, 2);
            return Version;
        }
    }

    // ─────────────────────────── 计划条目 ───────────────────────────
    public sealed class PlanItem
    {
        public PkgEntry Entry;
        public string Target;
        public bool Exists;
        public bool Match;   // 存在且哈希一致
    }

    public sealed class InstallReport
    {
        public bool Ok;
        public string Error;
        public int Added;
        public int Updated;
        public int Unchanged;
        public int Total;
        public string BackupId;
        public string BackupDir;
    }

    public sealed class BackupInfo
    {
        public string Id;
        public string Dir;
        public string Created;
        public string Package;
        public int FileCount;
        public int RolledBack;
    }

    // ─────────────────────────── 安装引擎 ───────────────────────────
    public static class Installer
    {
        public const string BackupFolder = "patch-backups";
        public const string ReceiptFile = ".solostone-install";
        public const string ExeName = "Hearthstone.exe";

        // ── 路径校验 ──
        public static string NormalizeRoot(string root, out string error)
        {
            error = null;
            if (root == null || root.Trim().Length == 0) { error = "未选择游戏目录。"; return null; }
            string full;
            try { full = Path.GetFullPath(root.Trim().Trim('"')); }
            catch (Exception) { error = "路径格式无效。"; return null; }
            full = full.TrimEnd('\\');
            if (!Directory.Exists(full)) { error = "目录不存在：" + full; return null; }
            string driveRoot = Path.GetPathRoot(full).TrimEnd('\\');
            if (string.Equals(full, driveRoot, StringComparison.OrdinalIgnoreCase))
            { error = "不能把磁盘根目录当作游戏目录。"; return null; }
            if (!File.Exists(Path.Combine(full, ExeName)))
            { error = "未找到 " + ExeName + "，这不是炉石离线客户端目录。"; return null; }
            if (!Directory.Exists(Path.Combine(full, "Hearthstone_Data")))
            { error = "未找到 Hearthstone_Data，客户端本体不完整。"; return null; }
            return full;
        }

        /// <summary>
        /// 修复目录完整性标签：若客户端目录被标成“低完整性(Low)”，从中启动的程序会被系统
        /// 降为 Low 运行，游戏内 BepInEx 写不了配置文件 → preloader 崩溃 → 变回原版游戏。
        /// 这里把根目录改回中等完整性并尽力向子项传播（失败忽略，不阻断安装）。
        /// </summary>
        public static void RepairIntegrity(string root)
        {
            try
            {
                RunIcacls(root, "/remove:d Everyone");
                RunIcacls(root, "/setintegritylevel (OI)(CI)M");
                RunIcacls(root, "/setintegritylevel (OI)(CI)M /T /C");
                RunIcacls(root, "/grant *S-1-5-11:(OI)(CI)M");
            }
            catch (Exception) { }
        }

        private static void RunIcacls(string root, string args)
        {
            try
            {
                var psi = new ProcessStartInfo("icacls", "\"" + root + "\" " + args)
                {
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
                Process p = Process.Start(psi);
                if (p != null) p.WaitForExit(20000);
            }
            catch (Exception) { }
        }

        // ── 自身完整性级别（Low 运行会导致游戏内 BepInEx 写不了配置） ──
        [System.Runtime.InteropServices.DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool OpenProcessToken(IntPtr handle, uint access, out IntPtr token);

        [System.Runtime.InteropServices.DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool GetTokenInformation(IntPtr token, int cls, IntPtr buf, int len, out int ret);

        [System.Runtime.InteropServices.DllImport("kernel32.dll")]
        private static extern IntPtr GetCurrentProcess();

        [System.Runtime.InteropServices.DllImport("kernel32.dll")]
        private static extern bool CloseHandle(IntPtr handle);

        public static bool IsLowIntegrity()
        {
            IntPtr tok = IntPtr.Zero, buf = IntPtr.Zero;
            try
            {
                if (!OpenProcessToken(GetCurrentProcess(), 0x0008, out tok)) return false;
                buf = System.Runtime.InteropServices.Marshal.AllocHGlobal(64);
                int ret;
                if (!GetTokenInformation(tok, 25, buf, 64, out ret)) return false;
                IntPtr sid = System.Runtime.InteropServices.Marshal.ReadIntPtr(buf, 0);
                int count = System.Runtime.InteropServices.Marshal.ReadByte(sid, 1);
                int level = System.Runtime.InteropServices.Marshal.ReadInt32(sid, 8 + (count - 1) * 4);
                return level == 0x1000;
            }
            catch (Exception) { return false; }
            finally
            {
                if (buf != IntPtr.Zero) System.Runtime.InteropServices.Marshal.FreeHGlobal(buf);
                if (tok != IntPtr.Zero) CloseHandle(tok);
            }
        }

        // ── 游戏进程 ──
        public static bool IsGameRunning(out int pid)
        {
            pid = 0;
            Process[] ps = Process.GetProcessesByName("Hearthstone");
            if (ps.Length == 0) return false;
            pid = ps[0].Id;
            return true;
        }

        public static bool IsPortListening(int port)
        {
            try
            {
                IPGlobalProperties ip = IPGlobalProperties.GetIPGlobalProperties();
                foreach (IPEndPoint ep in ip.GetActiveTcpListeners())
                    if (ep.Port == port) return true;
            }
            catch (Exception) { }
            return false;
        }

        public static bool CanConnect(int port, int timeoutMs)
        {
            try
            {
                using (TcpClient c = new TcpClient())
                {
                    IAsyncResult ar = c.BeginConnect("127.0.0.1", port, null, null);
                    if (!ar.AsyncWaitHandle.WaitOne(timeoutMs)) return false;
                    c.EndConnect(ar);
                    return c.Connected;
                }
            }
            catch (Exception) { return false; }
        }

        // ── 哈希 ──
        public static string HashFile(string path)
        {
            // 关键：必须允许其它进程同时读写。否则游戏启动时 BepInEx 写配置会撞上共享冲突，
            // preloader 直接崩溃 → 变成原版游戏（FileShare.ReadWrite|Delete 可彻底避免）
            using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 20))
            using (SHA256 sha = SHA256.Create())
            {
                byte[] h = sha.ComputeHash(fs);
                var sb = new StringBuilder(h.Length * 2);
                foreach (byte b in h) sb.Append(b.ToString("x2"));
                return sb.ToString();
            }
        }

        // ── 扫描 ──
        public static PlanItem[] BuildPlan(string root, ServerPackage pkg)
        {
            var items = new PlanItem[pkg.Entries.Length];
            for (int i = 0; i < pkg.Entries.Length; i++)
            {
                PkgEntry e = pkg.Entries[i];
                string target = Path.Combine(root, e.Rel.Replace('/', Path.DirectorySeparatorChar));
                var it = new PlanItem { Entry = e, Target = target };
                it.Exists = File.Exists(target);
                it.Match = it.Exists && string.Equals(HashFile(target), e.Sha, StringComparison.OrdinalIgnoreCase);
                items[i] = it;
            }
            return items;
        }

        public static void Verify(string root, ServerPackage pkg, out int ok, out int differ, out int missing, out List<string> problems)
        {
            ok = differ = missing = 0;
            problems = new List<string>();
            foreach (PkgEntry e in pkg.Entries)
            {
                string target = Path.Combine(root, e.Rel.Replace('/', Path.DirectorySeparatorChar));
                if (!File.Exists(target)) { missing++; problems.Add("缺失  " + e.Rel); continue; }
                if (string.Equals(HashFile(target), e.Sha, StringComparison.OrdinalIgnoreCase)) ok++;
                else { differ++; problems.Add("不一致 " + e.Rel); }
            }
        }

        // ── 安装 ──
        public static InstallReport Install(string root, ServerPackage pkg,
            Action<LogKind, string> log, Action<int> progress)
        {
            var rep = new InstallReport { Total = pkg.Entries.Length };
            string err;
            string gameRoot = NormalizeRoot(root, out err);
            if (gameRoot == null) throw new InvalidOperationException(err);

            int pid;
            if (IsGameRunning(out pid))
                throw new InvalidOperationException("检测到炉石正在运行（PID " + pid + "），请先关闭游戏再安装。");

            log(LogKind.Info, "目标目录：" + gameRoot);
            log(LogKind.Info, "插件版本：" + pkg.Name + " (" + pkg.Version + ")");

            PlanItem[] plan = BuildPlan(gameRoot, pkg);
            PlanItem[] todo = plan.Where(p => !p.Match).ToArray();

            if (todo.Length == 0)
            {
                log(LogKind.Good, "全部 " + plan.Length + " 个文件校验一致，插件已是最新状态，无需安装。");
                rep.Ok = true;
                rep.Unchanged = plan.Length;
                progress(100);
                return rep;
            }

            string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" +
                           Guid.NewGuid().ToString("N").Substring(0, 6);
            rep.BackupId = "solostone-" + stamp;
            rep.BackupDir = Path.Combine(gameRoot, BackupFolder, rep.BackupId);
            string backupFiles = Path.Combine(rep.BackupDir, "files");
            Directory.CreateDirectory(backupFiles);

            string tempRoot = Path.Combine(gameRoot, ".solostone-tmp-" + Guid.NewGuid().ToString("N").Substring(0, 6));
            var meta = new StringBuilder();
            meta.AppendLine("#created\t" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            meta.AppendLine("#package\t" + pkg.Name + " (" + pkg.Version + ")");
            meta.AppendLine("#root\t" + gameRoot);

            int done = 0;
            try
            {
                // 1. 备份将被覆盖的文件
                foreach (PlanItem it in todo)
                {
                    if (!it.Exists) continue;
                    string rel = it.Entry.Rel.Replace('/', Path.DirectorySeparatorChar);
                    string bak = Path.Combine(backupFiles, rel);
                    Directory.CreateDirectory(Path.GetDirectoryName(bak));
                    File.Copy(it.Target, bak, true);
                    string oh = HashFile(bak);
                    if (oh.Length != 64) throw new IOException("备份校验失败：" + it.Entry.Rel);
                    meta.AppendLine(it.Entry.Rel + "\t" + oh);
                }
                // 新装文件（原不存在）也记录，回滚时删除
                foreach (PlanItem it in todo)
                {
                    if (it.Exists) continue;
                    meta.AppendLine(it.Entry.Rel + "\t");
                }
                File.WriteAllText(Path.Combine(rep.BackupDir, "backup.meta"),
                    meta.ToString(), new UTF8Encoding(false));

                log(LogKind.Action, "已备份 " + todo.Count(p => p.Exists) + " 个旧文件 → " + Path.Combine(BackupFolder, rep.BackupId));

                // 2. 用内置数据解包安装
                using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(ServerPackage.ResourceName))
                using (ZipArchive zip = new ZipArchive(s, ZipArchiveMode.Read))
                {
                    foreach (PlanItem it in todo)
                    {
                        string rel = it.Entry.Rel.Replace('/', Path.DirectorySeparatorChar);
                        ZipArchiveEntry z = zip.GetEntry(it.Entry.Rel);
                        if (z == null) throw new IOException("内置数据缺少：" + it.Entry.Rel);
                        if (z.Length != it.Entry.Size) throw new IOException("内置数据大小不符：" + it.Entry.Rel);

                        string tmp = Path.Combine(tempRoot, rel);
                        Directory.CreateDirectory(Path.GetDirectoryName(tmp));
                        using (Stream zi = z.Open())
                        using (FileStream fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
                            zi.CopyTo(fs);

                        string th = HashFile(tmp);
                        if (!string.Equals(th, it.Entry.Sha, StringComparison.OrdinalIgnoreCase))
                            throw new IOException("内置数据校验失败：" + it.Entry.Rel);

                        Directory.CreateDirectory(Path.GetDirectoryName(it.Target));
                        File.Copy(tmp, it.Target, true);

                        string nh = HashFile(it.Target);
                        if (!string.Equals(nh, it.Entry.Sha, StringComparison.OrdinalIgnoreCase))
                            throw new IOException("写入后校验失败：" + it.Entry.Rel);

                        if (it.Exists) { rep.Updated++; log(LogKind.Info, "更新  " + it.Entry.Rel); }
                        else { rep.Added++; log(LogKind.Info, "新增  " + it.Entry.Rel); }

                        done++;
                        progress(todo.Length == 0 ? 100 : (int)(done * 100.0 / todo.Length));
                    }
                }

                // 3. 整体复核
                foreach (PkgEntry e in pkg.Entries)
                {
                    string target = Path.Combine(gameRoot, e.Rel.Replace('/', Path.DirectorySeparatorChar));
                    if (!File.Exists(target)) throw new IOException("整体复核失败，文件缺失：" + e.Rel);
                    if (!string.Equals(HashFile(target), e.Sha, StringComparison.OrdinalIgnoreCase))
                        throw new IOException("整体复核失败，哈希不一致：" + e.Rel);
                }

                rep.Unchanged = plan.Length - todo.Length;
                WriteReceipt(gameRoot, pkg, rep.BackupId, rep.BackupDir);
                log(LogKind.Good, "安装完成：新增 " + rep.Added + " · 更新 " + rep.Updated +
                                  " · 未变 " + rep.Unchanged + "（共 " + rep.Total + " 个文件已校验）");
                rep.Ok = true;
                return rep;
            }
            catch (Exception ex)
            {
                log(LogKind.Error, "安装失败：" + ex.Message);
                log(LogKind.Warn, "开始自动回滚…");
                try
                {
                    foreach (PlanItem it in todo)
                    {
                        string rel = it.Entry.Rel.Replace('/', Path.DirectorySeparatorChar);
                        string bak = Path.Combine(backupFiles, rel);
                        if (it.Exists)
                        {
                            if (!File.Exists(bak)) continue;
                            Directory.CreateDirectory(Path.GetDirectoryName(it.Target));
                            File.Copy(bak, it.Target, true);
                        }
                        else if (File.Exists(it.Target)) File.Delete(it.Target);
                    }
                    log(LogKind.Info, "已恢复到安装前状态，存档与游戏本体未被改动。");
                }
                catch (Exception rex)
                {
                    log(LogKind.Error, "自动回滚异常：" + rex.Message + "；备份位于 " + rep.BackupDir);
                }
                rep.Error = ex.Message;
                throw new InvalidOperationException(ex.Message, ex);
            }
            finally
            {
                TryDeleteDir(tempRoot);
            }
        }

        private static void WriteReceipt(string root, ServerPackage pkg, string backupId, string backupDir)
        {
            var sb = new StringBuilder();
            sb.AppendLine("#version\t" + pkg.Version);
            sb.AppendLine("#name\t" + pkg.Name);
            sb.AppendLine("#installed\t" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            sb.AppendLine("#backup\t" + backupId);
            foreach (PkgEntry e in pkg.Entries) sb.AppendLine(e.Rel + "\t" + e.Sha);
            try
            {
                File.WriteAllText(Path.Combine(root, ReceiptFile), sb.ToString(), new UTF8Encoding(false));
            }
            catch (Exception) { /* 回执写不进不影响安装结果 */ }
        }

        public static string ReadReceiptVersion(string root)
        {
            try
            {
                string p = Path.Combine(root, ReceiptFile);
                if (!File.Exists(p)) return null;
                foreach (string line in File.ReadAllLines(p))
                    if (line.StartsWith("#version\t")) return line.Substring(9).Trim();
            }
            catch (Exception) { }
            return null;
        }

        // ── 备份列表 ──
        public static List<BackupInfo> ListBackups(string root)
        {
            var list = new List<BackupInfo>();
            string bk = Path.Combine(root, BackupFolder);
            if (!Directory.Exists(bk)) return list;
            foreach (string dir in Directory.GetDirectories(bk))
            {
                string metaPath = Path.Combine(dir, "backup.meta");
                if (!File.Exists(metaPath)) continue;
                var info = new BackupInfo { Id = Path.GetFileName(dir), Dir = dir };
                try
                {
                    foreach (string line in File.ReadAllLines(metaPath))
                    {
                        if (line.StartsWith("#created\t")) info.Created = line.Substring(9).Trim();
                        else if (line.StartsWith("#package\t")) info.Package = line.Substring(9).Trim();
                        else if (line.Length > 0 && !line.StartsWith("#")) info.FileCount++;
                    }
                }
                catch (Exception) { }
                list.Add(info);
            }
            list.Sort((a, b) => string.Compare(b.Id, a.Id, StringComparison.Ordinal));
            return list;
        }

        // ── 回滚 ──
        public static int Restore(string root, string backupDir, Action<LogKind, string> log)
        {
            string err;
            string gameRoot = NormalizeRoot(root, out err);
            if (gameRoot == null) throw new InvalidOperationException(err);
            int pid;
            if (IsGameRunning(out pid))
                throw new InvalidOperationException("检测到炉石正在运行（PID " + pid + "），请先关闭游戏再回滚。");

            string metaPath = Path.Combine(backupDir, "backup.meta");
            if (!File.Exists(metaPath)) throw new InvalidOperationException("备份缺少 backup.meta，无法回滚。");

            int restored = 0;
            var missing = new List<string>();
            foreach (string line in File.ReadAllLines(metaPath))
            {
                if (line.Length == 0 || line.StartsWith("#")) continue;
                string[] parts = line.Split('\t');
                if (parts.Length < 2) continue;
                string rel = parts[0].Replace('/', Path.DirectorySeparatorChar);
                string origHash = parts[1].Trim();
                string target = Path.Combine(gameRoot, rel);
                string bak = Path.Combine(backupDir, "files", rel);

                if (origHash.Length == 0)
                {
                    // 安装时新建的文件 → 删除；删除被拒则移到备份的 removed 区，保证游戏目录干净
                    if (!File.Exists(target)) continue;
                    bool removed = false;
                    try { File.Delete(target); removed = !File.Exists(target); }
                    catch (Exception) { removed = false; }
                    if (!removed)
                    {
                        try
                        {
                            string moved = Path.Combine(backupDir, "removed", rel);
                            Directory.CreateDirectory(Path.GetDirectoryName(moved));
                            if (File.Exists(moved)) File.Delete(moved);
                            File.Move(target, moved);
                            removed = !File.Exists(target);
                        }
                        catch (Exception) { removed = false; }
                    }
                    if (removed) { restored++; log(LogKind.Info, "移除  " + parts[0]); }
                    else log(LogKind.Warn, "无法移除（可能被安全软件占用）：" + parts[0] + "，请手动删除");
                    continue;
                }
                if (!File.Exists(bak)) { missing.Add(parts[0]); continue; }
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                File.Copy(bak, target, true);
                if (!string.Equals(HashFile(target), origHash, StringComparison.OrdinalIgnoreCase))
                    throw new IOException("回滚校验失败：" + parts[0]);
                restored++;
                log(LogKind.Info, "恢复  " + parts[0]);
            }
            if (missing.Count > 0)
                throw new IOException("备份文件缺失：" + string.Join("、", missing.ToArray()));
            try { File.Delete(Path.Combine(gameRoot, ReceiptFile)); } catch (Exception) { }
            log(LogKind.Good, "回滚完成，共处理 " + restored + " 个文件。");
            return restored;
        }

        public static string NewBackupDirName()
        {
            return "solostone-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
        }

        // ── 工具 ──
        public static void TryDeleteDir(string dir)
        {
            try { if (dir != null && Directory.Exists(dir)) Directory.Delete(dir, true); }
            catch (Exception) { }
        }

        public static string FormatSize(long bytes)
        {
            if (bytes >= 1L << 30) return (bytes / (double)(1L << 30)).ToString("0.##") + " GB";
            if (bytes >= 1L << 20) return (bytes / (double)(1L << 20)).ToString("0.##") + " MB";
            if (bytes >= 1024) return (bytes / 1024.0).ToString("0") + " KB";
            return bytes + " B";
        }
    }

    // ─────────────────────────── 存档快照 ───────────────────────────
    public sealed class SnapshotInfo
    {
        public string Path;
        public string Name;
        public DateTime When;
        public long Size;
    }

    /// <summary>
    /// saves 目录的整包快照与还原。快照写在 &lt;root&gt;\saves-backups\，不碰 C 盘。
    /// 还原前会把现有 saves 整体改名留档（saves.old-时间戳），出错自动换回。
    /// </summary>
    public static class SavesArchive
    {
        public const string FolderName = "saves-backups";
        private const string Prefix = "saves-";

        public static string Dir(string root) { return Path.Combine(root, FolderName); }

        public static string Snapshot(string root, out int files, out long bytes)
        {
            string saves = Path.Combine(root, "saves");
            if (!Directory.Exists(saves))
                throw new InvalidOperationException("客户端目录下没有 saves（存档）目录，可能还没进过游戏。");

            Directory.CreateDirectory(Dir(root));
            string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
            string final = Path.Combine(Dir(root), Prefix + stamp + ".zip");
            string part = final + ".part";

            files = 0; bytes = 0;
            using (FileStream fs = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None))
            using (ZipArchive zip = new ZipArchive(fs, ZipArchiveMode.Create))
            {
                foreach (string f in Directory.GetFiles(saves, "*", SearchOption.AllDirectories))
                {
                    string rel = f.Substring(saves.Length).TrimStart('\\', '/').Replace('\\', '/');
                    ZipArchiveEntry e = zip.CreateEntry("saves/" + rel, CompressionLevel.Optimal);
                    using (Stream es = e.Open())
                    using (FileStream ins = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                        ins.CopyTo(es, 81920);
                    files++;
                    try { bytes += new FileInfo(f).Length; } catch (Exception) { }
                }
                if (files == 0)
                {
                    ZipArchiveEntry mark = zip.CreateEntry("saves/空存档占位.txt", CompressionLevel.NoCompression);
                    using (Stream es = mark.Open())
                    using (StreamWriter w = new StreamWriter(es, new UTF8Encoding(false)))
                        w.Write("快照时 saves 目录为空。");
                }
            }
            if (File.Exists(final)) File.Delete(final);
            File.Move(part, final);
            return final;
        }

        public static List<SnapshotInfo> List(string root)
        {
            var list = new List<SnapshotInfo>();
            string dir = Dir(root);
            if (!Directory.Exists(dir)) return list;
            foreach (string p in Directory.GetFiles(dir, Prefix + "*.zip"))
            {
                FileInfo fi = new FileInfo(p);
                list.Add(new SnapshotInfo { Path = p, Name = fi.Name, When = fi.LastWriteTime, Size = fi.Length });
            }
            list.Sort((a, b) => b.When.CompareTo(a.When));
            return list;
        }

        public static string Restore(string root, string zipPath, Action<LogKind, string> log)
        {
            int pid;
            if (Installer.IsGameRunning(out pid))
                throw new InvalidOperationException("游戏正在运行（PID " + pid + "），请先关闭游戏再还原存档。");

            string saves = Path.Combine(root, "saves");
            string aside = Path.Combine(root, "saves.old-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"));
            bool moved = false;

            if (Directory.Exists(saves)) { Directory.Move(saves, aside); moved = true; }
            try
            {
                string rootFull = Path.GetFullPath(root);
                using (ZipArchive zip = ZipFile.OpenRead(zipPath))
                {
                    foreach (ZipArchiveEntry e in zip.Entries)
                    {
                        string full = Path.GetFullPath(Path.Combine(root, e.FullName.Replace('/', '\\')));
                        if (!full.StartsWith(rootFull, StringComparison.OrdinalIgnoreCase))
                            throw new InvalidOperationException("压缩包里有异常路径：" + e.FullName);
                        if (e.FullName.EndsWith("/")) { Directory.CreateDirectory(full); continue; }
                        Directory.CreateDirectory(Path.GetDirectoryName(full));
                        using (Stream es = e.Open())
                        using (FileStream os = new FileStream(full, FileMode.Create, FileAccess.Write, FileShare.None))
                            es.CopyTo(os, 81920);
                    }
                }
                if (!Directory.Exists(saves))
                    throw new InvalidOperationException("解包后没有找到 saves 目录，这个压缩包可能不是本工具生成的。");
            }
            catch (Exception)
            {
                Installer.TryDeleteDir(saves);
                if (moved && Directory.Exists(aside)) Directory.Move(aside, saves);
                throw;
            }

            if (moved) log(LogKind.Info, "原存档已留档：" + aside);
            log(LogKind.Good, "存档已还原。");
            return aside;
        }
    }

    // ─────────────────────────── 诊断包 ───────────────────────────
    public static class Diagnostics
    {
        public static string Export(string root, ServerPackage pkg, string launcherLog)
        {
            Directory.CreateDirectory(Path.Combine(root, "diagnostics"));
            string path = Path.Combine(root, "diagnostics",
                "solostone-diag-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".zip");

            using (FileStream fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None))
            using (ZipArchive zip = new ZipArchive(fs, ZipArchiveMode.Create))
            {
                AddText(zip, "系统信息.txt", SystemInfo(root, pkg));
                AddText(zip, "文件校验.txt", VerifyReport(root, pkg));
                AddText(zip, "启动器日志.txt", Tail(launcherLog, 200000));

                AddFile(zip, "日志/LogOutput.log", Path.Combine(root, "BepInEx", "LogOutput.log"));
                try
                {
                    foreach (string p in Directory.GetFiles(root, "preloader_*.log"))
                        AddFile(zip, "日志/" + Path.GetFileName(p), p);
                }
                catch (Exception) { }
                try
                {
                    foreach (string p in Directory.GetFiles(Path.Combine(root, "BepInEx", "config"), "*.cfg"))
                        AddFile(zip, "配置/" + Path.GetFileName(p), p);
                }
                catch (Exception) { }
                AddFile(zip, "安装回执.txt", Path.Combine(root, ".solostone-install"));
                AddFile(zip, "客户端配置.txt", Path.Combine(root, "client.config"));
                AddText(zip, "目录权限.txt", Acl(root));
            }
            return path;
        }

        private static string SystemInfo(string root, ServerPackage pkg)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("SoloStone 插件控制台 · 诊断包");
            sb.AppendLine("生成时间：" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            sb.AppendLine("系统：" + Environment.OSVersion + " · " + (Environment.Is64BitOperatingSystem ? "x64" : "x86") +
                          " · CLR " + Environment.Version);
            sb.AppendLine("客户端目录：" + root);
            sb.AppendLine("插件版本：" + pkg.Version + " · " + pkg.Name);
            sb.AppendLine("游戏版本：" + pkg.GameVersion + " · Aurora 端口 " + pkg.Port);
            sb.AppendLine("文件数：" + pkg.Entries.Length);
            try { sb.AppendLine("安装回执版本：" + Installer.ReadReceiptVersion(root)); } catch (Exception) { }
            try { sb.AppendLine("启动器低完整性：" + (Installer.IsLowIntegrity() ? "是（异常）" : "否")); } catch (Exception) { }
            int pid;
            try { sb.AppendLine("游戏进程：" + (Installer.IsGameRunning(out pid) ? "运行中 PID " + pid : "未运行")); } catch (Exception) { }
            try { sb.AppendLine("1119 端口监听：" + (Installer.IsPortListening(pkg.Port) ? "已监听" : "未监听")); } catch (Exception) { }
            try { sb.AppendLine("存档快照数：" + SavesArchive.List(root).Count); } catch (Exception) { }
            try { sb.AppendLine("补丁备份数：" + Installer.ListBackups(root).Count); } catch (Exception) { }
            return sb.ToString();
        }

        private static string VerifyReport(string root, ServerPackage pkg)
        {
            StringBuilder sb = new StringBuilder();
            try
            {
                int ok, diff, miss;
                List<string> problems;
                Installer.Verify(root, pkg, out ok, out diff, out miss, out problems);
                sb.AppendLine("通过 " + ok + " · 不一致 " + diff + " · 缺失 " + miss);
                sb.AppendLine();
                foreach (string p in problems) sb.AppendLine(p);
                if (problems.Count == 0) sb.AppendLine("全部文件与内嵌清单一致。");
            }
            catch (Exception ex) { sb.AppendLine("校验失败：" + ex.Message); }
            return sb.ToString();
        }

        private static string Acl(string root)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo("icacls", "\"" + root + "\"")
                {
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true
                };
                using (Process p = Process.Start(psi))
                {
                    string o = p.StandardOutput.ReadToEnd();
                    string e = p.StandardError.ReadToEnd();
                    p.WaitForExit(5000);
                    return o + (e.Length > 0 ? "\r\n[stderr]\r\n" + e : "");
                }
            }
            catch (Exception ex) { return "读取 ACL 失败：" + ex.Message; }
        }

        private static string Tail(string text, int max)
        {
            if (text == null) return "";
            if (text.Length <= max) return text;
            return "…（前 " + (text.Length - max) + " 字符已省略）…\r\n" + text.Substring(text.Length - max);
        }

        private static void AddText(ZipArchive zip, string entry, string text)
        {
            ZipArchiveEntry e = zip.CreateEntry(entry, CompressionLevel.Optimal);
            using (Stream s = e.Open())
            using (StreamWriter w = new StreamWriter(s, new UTF8Encoding(false)))
                w.Write(text ?? "");
        }

        private static void AddFile(ZipArchive zip, string entry, string file)
        {
            try
            {
                if (!File.Exists(file)) return;
                ZipArchiveEntry e = zip.CreateEntry(entry, CompressionLevel.Optimal);
                using (Stream s = e.Open())
                using (FileStream fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    fs.CopyTo(s, 81920);
            }
            catch (Exception) { }
        }
    }
}

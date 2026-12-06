using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SoloStoneLauncher
{
    /// <summary>命令行自检入口：供构建后验证安装 / 校验 / 回滚，不弹界面。</summary>
    internal static class TestCli
    {
        public static int Run(string[] args)
        {
            try
            {
                ServerPackage pkg = ServerPackage.Load();
                if (args.Length >= 2 && args[0] == "--install")
                {
                    InstallReport rep = Installer.Install(Arg(args, 1), pkg,
                        (k, m) => Console.WriteLine("[" + k + "] " + m),
                        p => { if (p % 20 == 0) Console.WriteLine("  ... " + p + "%"); });
                    Console.WriteLine("RESULT ok=" + rep.Ok + " added=" + rep.Added +
                                      " updated=" + rep.Updated + " unchanged=" + rep.Unchanged +
                                      " backup=" + rep.BackupId);
                    return 0;
                }
                if (args.Length >= 2 && args[0] == "--verify")
                {
                    int ok, diff, miss;
                    List<string> problems;
                    Installer.Verify(Arg(args, 1), pkg, out ok, out diff, out miss, out problems);
                    Console.WriteLine("RESULT ok=" + ok + " differ=" + diff + " missing=" + miss);
                    foreach (string p in problems) Console.WriteLine("  " + p);
                    return (diff == 0 && miss == 0) ? 0 : 1;
                }
                if (args.Length >= 3 && args[0] == "--restore")
                {
                    string root = Arg(args, 1);
                    string id = Arg(args, 2);
                    string dir = id;
                    if (!Path.IsPathRooted(dir)) dir = Path.Combine(root, "patch-backups", id);
                    if (!Directory.Exists(dir)) throw new IOException("备份不存在：" + dir);
                    Installer.Restore(root, dir, (k, m) => Console.WriteLine("[" + k + "] " + m));
                    Console.WriteLine("RESULT restored");
                    return 0;
                }
                if (args.Length >= 2 && args[0] == "--list")
                {
                    foreach (BackupInfo b in Installer.ListBackups(Arg(args, 1)))
                        Console.WriteLine("BACKUP " + b.Id + " " + b.Created + " files=" + b.FileCount);
                    return 0;
                }
                if (args.Length >= 2 && args[0] == "--probe")
                {
                    string err;
                    string root = Installer.NormalizeRoot(Arg(args, 1), out err);
                    Console.WriteLine("root=" + (root ?? "INVALID") + " err=" + (err ?? ""));
                    if (root != null)
                    {
                        int ok, diff, miss;
                        List<string> problems;
                        Installer.Verify(root, pkg, out ok, out diff, out miss, out problems);
                        Console.WriteLine("ok=" + ok + " differ=" + diff + " missing=" + miss +
                                          " backups=" + Installer.ListBackups(root).Count +
                                          " port1119=" + Installer.IsPortListening(1119));
                    }
                    return 0;
                }
                Console.WriteLine("用法: --install <root> | --verify <root> | --restore <root> <backupId> | --list <root> | --probe <root>");
                return 64;
            }
            catch (Exception ex)
            {
                Console.WriteLine("FAILED: " + ex.Message);
                return 70;
            }
        }

        private static string Arg(string[] a, int i)
        {
            if (i >= a.Length) throw new ArgumentException("缺少参数 " + i);
            return a[i];
        }
    }
    }

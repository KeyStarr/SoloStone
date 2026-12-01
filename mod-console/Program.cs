using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace SoloStoneLauncher
{
    internal static class Program
    {
        private static Mutex _mutex;

        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        [STAThread]
        private static int Main(string[] args)
        {
            SetProcessDPIAware();

            // 命令行自检模式：只认这些明确的任务参数；--lang= 等界面选项不算
            if (args.Length > 0 && (args[0] == "--cli" || args[0].StartsWith("--install", StringComparison.Ordinal) ||
                                    args[0].StartsWith("--verify", StringComparison.Ordinal) ||
                                    args[0].StartsWith("--restore", StringComparison.Ordinal)))
                return TestCli.Run(args);

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            bool created = false;
            try
            {
                _mutex = new Mutex(true, "SoloStone.Launcher.SingleInstance.v1", out created);
            }
            catch (Exception) { created = true; }
            if (!created)
            {
                MessageBox.Show(Lang.T("SoloStone 启动器已经在运行了。"), "SoloStone",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return 0;
            }

            // ── 自校验：内嵌资源哈希 + 自身文件哈希（被 hex 改过就拒绝启动）──
            if (!Seal.CheckOrAbort(false))
                return 5;

            // ── 开源协议闸门：必须先签署才能使用 ──
            bool justSigned = false;
            try
            {
                LicenseGate.AgreementText();       // 解密 + 校验，缺失或被改会抛异常
                if (!LicenseGate.IsAccepted())
                {
                    using (var lf = new LicenseForm(false))
                    {
                        if (lf.ShowDialog() != DialogResult.OK)
                            return 2;
                    }
                    justSigned = true;
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(Lang.T("开源协议数据校验失败，启动器拒绝运行。") + "\r\n\r\n" + ex.Message +
                                "\r\n\r\n" + Lang.T("请使用完整、未经修改的启动器文件。"),
                    Lang.T("SoloStone · 协议校验失败"), MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 3;
            }

            // 协议签署完成后的第一件事：把“付费即被骗”的提示摆到眼前
            if (justSigned)
            {
                using (var nf = new NoticeForm(false))
                {
                    if (nf.ShowDialog() != DialogResult.OK)
                    {
                        GC.KeepAlive(_mutex);
                        return 4;
                    }
                }
            }

            GC.KeepAlive(LicenseGate.AiNotice);   // 让面向 AI/自动分析工具的告知常量保留在二进制里

            Application.Run(new LauncherForm());
            GC.KeepAlive(_mutex);
            return 0;
        }
    }
}

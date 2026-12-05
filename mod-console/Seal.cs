using System;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;

namespace SoloStoneLauncher
{
    /// <summary>
    /// 自校验：内嵌资源哈希 + 自身文件完整哈希。
    /// 资源哈希由 build.ps1 在编译前写入下面的常量；文件哈希由 build.ps1 在编译后
    /// 回填进 Block 里的 32 字节槽位（槽位内容本身不参与哈希，避免“哈希写在文件里”的死循环）。
    /// </summary>
    public static class Seal
    {
        // 只有“发布构建”（build.ps1 传入 /define:SEAL_RELEASE）才启用强制自校验。
        // 源码自行编译、二次开发、改代码调试时默认不启用，避免把开源代码包锁死。
#if SEAL_RELEASE
        public const bool Enforced = true;
#else
        public const bool Enforced = false;
#endif

        // ── 由 build.ps1 回填的资源 SHA-256（小写十六进制）──
        public const string PayloadSha = "7a16203214a0b52c3dfac28bd537b8bcc62b043f3795460e36ff83b1c8ba1248";
        public const string LicenseSha = "5574afde615bde7957a339bbb2c56fb7f04a82d0f54f04618b63d6b31a10c1b4";
        public const string LicenseEnSha = "5d718f9943bcd9317e0c1431af85e98114ca7ed2433ce8b7badc889f081f385a";
        public const string NoticeSha = "a976c12a2bed08fbe77044ecfefe242fcf406491e30f77d41b2375ce4ba41bdc";
        public const string NoticeEnSha = "9ed6d150326f8c4f5fb0cecc4fda9530d3f87ed4222240f42962c80133a632ea";

        // 16 字节魔数 + 32 字节槽位（槽位初值 = 未封装标记）
        private static readonly byte[] Block = new byte[]
        {
            83, 83, 69, 76, 70, 83, 69, 65,
            76, 47, 49, 0, 0, 0, 0, 1,
            17, 34, 51, 68, 85, 102, 119, 136,
            153, 170, 187, 204, 221, 238, 240, 15,
            30, 45, 60, 75, 90, 105, 120, 135,
            150, 165, 180, 195, 210, 225, 241, 7
        };

        private const int MagicLen = 16;
        private const int SlotLen = 32;

        // 未封装时的槽位初值（独立常量，build.ps1 只改 Block 里的槽位，不动这里）
        private static readonly byte[] Unsealed = new byte[]
        {
            17, 34, 51, 68, 85, 102, 119, 136,
            153, 170, 187, 204, 221, 238, 240, 15,
            30, 45, 60, 75, 90, 105, 120, 135,
            150, 165, 180, 195, 210, 225, 241, 7
        };

        public static string LastStatus = "未校验";

        private static byte[] Magic()
        {
            byte[] m = new byte[MagicLen];
            Array.Copy(Block, 0, m, 0, MagicLen);
            return m;
        }

        private static byte[] UnsealedMark()
        {
            byte[] m = new byte[SlotLen];
            Array.Copy(Unsealed, 0, m, 0, SlotLen);
            return m;
        }

        private static string KeySeed()
        {
            return Secrets.Value(0) + "|seal";
        }

        private static byte[] HmacKey()
        {
            using (SHA256 sha = SHA256.Create())
                return sha.ComputeHash(Encoding.UTF8.GetBytes(KeySeed()));
        }

        /// <summary>返回自身 exe 路径；失败返回 null。</summary>
        public static string SelfPath()
        {
            try
            {
                Assembly asm = Assembly.GetEntryAssembly();
                if (asm != null && asm.Location != null && asm.Location.Length > 0) return asm.Location;
            }
            catch (Exception) { }
            try
            {
                string[] argv = Environment.GetCommandLineArgs();
                if (argv.Length > 0) return argv[0];
            }
            catch (Exception) { }
            return null;
        }

        /// <summary>
        /// 校验自身文件。状态："ok" / "dev"（未封装）/ "tampered" / "error"
        /// </summary>
        public static string VerifySelf(out string detail)
        {
            string path = SelfPath();
            if (path == null) { detail = "无法定位自身文件"; return "error"; }
            return VerifyFile(path, out detail);
        }

        /// <summary>校验任意 PE 文件（供自检工具使用）。</summary>
        public static string VerifyFile(string path, out string detail)
        {
            detail = "";
            byte[] data;
            try
            {
                using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read,
                           FileShare.ReadWrite | FileShare.Delete))
                {
                    data = new byte[fs.Length];
                    int off = 0;
                    while (off < data.Length)
                    {
                        int n = fs.Read(data, off, data.Length - off);
                        if (n <= 0) break;
                        off += n;
                    }
                }
            }
            catch (Exception ex) { detail = "读取自身失败：" + ex.Message; return "error"; }

            byte[] magic = Magic();
            int idx = IndexOf(data, magic);
            if (idx < 0)
            {
                detail = "文件内未找到校验标记";
                return "tampered";
            }

            int slot = idx + MagicLen;
            if (slot + SlotLen > data.Length) { detail = "校验槽位越界"; return "tampered"; }

            byte[] stored = new byte[SlotLen];
            Array.Copy(data, slot, stored, 0, SlotLen);

            if (Same(stored, UnsealedMark()))
            {
                detail = "未封装（开发构建）";
                return "dev";
            }

            byte[] copy = (byte[])data.Clone();
            for (int i = 0; i < SlotLen; i++) copy[slot + i] = 0;

            byte[] hmac;
            using (HMACSHA256 h = new HMACSHA256(HmacKey()))
                hmac = h.ComputeHash(copy);

            if (!Same(hmac, stored))
            {
                detail = "文件哈希与发布时不一致";
                return "tampered";
            }
            detail = "文件完整";
            return "ok";
        }

        /// <summary>校验内嵌资源（payload / 协议 / 提示）。返回空字符串表示通过。</summary>
        public static string VerifyResources()
        {
            Assembly asm = Assembly.GetExecutingAssembly();
            string bad;

            bad = CheckRes(asm, "SoloStone.payload.zip", PayloadSha, "插件包");
            if (bad.Length > 0) return bad;
            bad = CheckRes(asm, "SoloStone.license.bin", LicenseSha, "协议数据");
            if (bad.Length > 0) return bad;
            bad = CheckRes(asm, "SoloStone.license.en.bin", LicenseEnSha, "英文协议数据");
            if (bad.Length > 0) return bad;
            bad = CheckRes(asm, "SoloStone.notice.bin", NoticeSha, "提示数据");
            if (bad.Length > 0) return bad;
            bad = CheckRes(asm, "SoloStone.notice.en.bin", NoticeEnSha, "英文提示数据");
            if (bad.Length > 0) return bad;
            return "";
        }

        private static string CheckRes(Assembly asm, string name, string expect, string what)
        {
            Stream st = null;
            try
            {
                st = asm.GetManifestResourceStream(name);
                if (st == null) return what + "缺失（" + name + "）";
                byte[] buf = new byte[(int)st.Length];
                int off = 0;
                while (off < buf.Length)
                {
                    int n = st.Read(buf, off, buf.Length - off);
                    if (n <= 0) break;
                    off += n;
                }
                string got;
                using (SHA256 sha = SHA256.Create())
                    got = Hex(sha.ComputeHash(buf));
                if (!string.Equals(got, expect, StringComparison.OrdinalIgnoreCase))
                    return what + "被改动（" + name + "）";
                return "";
            }
            catch (Exception ex) { return what + "校验异常：" + ex.Message; }
            finally { if (st != null) st.Dispose(); }
        }

        private static string Hex(byte[] b)
        {
            StringBuilder sb = new StringBuilder(b.Length * 2);
            foreach (byte x in b) sb.Append(x.ToString("x2"));
            return sb.ToString();
        }

        private static bool Same(byte[] a, byte[] b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }

        private static int IndexOf(byte[] hay, byte[] needle)
        {
            if (needle.Length == 0 || hay.Length < needle.Length) return -1;
            for (int i = 0; i <= hay.Length - needle.Length; i++)
            {
                if (hay[i] != needle[0]) continue;
                bool hit = true;
                for (int j = 1; j < needle.Length; j++)
                    if (hay[i + j] != needle[j]) { hit = false; break; }
                if (hit) return i;
            }
            return -1;
        }

        /// <summary>启动时执行；不通过就弹窗并退出。</summary>
        public static bool CheckOrAbort(bool quiet)
        {
            // 源码构建 / 二次开发：不启用强制校验（开源代码包必须能改、能自己编）。
            if (!Enforced)
            {
                LastStatus = "源码构建（未启用发布级自校验）";
                return true;
            }

            string resBad = VerifyResources();
            string selfState;
            string selfDetail;
            selfState = VerifySelf(out selfDetail);

            // 失败即拒绝启动（fail-closed）：只有 "ok" + 资源全部正常才放行。
            // "dev"（槽位仍是初值）意味着文件被换成了未封装版本，同样不放行。
            if (resBad.Length > 0 || selfState != "ok")
            {
                string badDetail = resBad.Length > 0 ? resBad : selfDetail;
                LastStatus = "校验失败：" + badDetail;
                if (!quiet)
                {
                    System.Windows.Forms.MessageBox.Show(
                        Lang.T("启动器自校验失败：") + "\r\n" + Lang.T("校验失败：") + Lang.T(badDetail) +
                        "\r\n\r\n" + Lang.T("文件已被修改，可能是破解、去协议或打包过程中的篡改。") + "\r\n" +
                        Lang.T("请从官方渠道重新获取原版（本程序免费，任何收费都是诈骗）。"),
                        Lang.T("SoloStone · 完整性校验失败"),
                        System.Windows.Forms.MessageBoxButtons.OK,
                        System.Windows.Forms.MessageBoxIcon.Error);
                }
                return false;
            }

            LastStatus = "完整（已封装）";
            return true;
        }
    }
}

using System;
using System.Text;

namespace SoloStoneLauncher
{
    /// <summary>
    /// 密钥种子的存放层：种子不以明文出现在 exe 的字符串表里，
    /// 用 XOR-HEX 编码后保存在这里，运行时按掩码还原。
    /// 这样即便有人用 strings / 反编译直接看常量，也拿不到可用的密钥材料。
    /// </summary>
    internal static class Secrets
    {
        private static readonly byte[] M = { 0x5A, 0xA5, 0xC3, 0x3C };

        private const string H0 =
            "09CAAF5309D1AC523F9FF9776B96F9061FF08F7D609FF10C6893EE0D6B88F20B609F8D5308C0B05D36C0";

        private const string H1 =
            "09CAAF5309D1AC523F9FF9776B96F90614EA977519E0F9066895F10A7794F211689CF90614CA915929C4AF59";

        public static string Value(int index)
        {
            string h = index == 0 ? H0 : H1;
            if (h.Length == 0 || h.Length % 2 != 0) return "";
            byte[] b = new byte[h.Length / 2];
            for (int i = 0; i < b.Length; i++)
                b[i] = (byte)(Convert.ToInt32(h.Substring(i * 2, 2), 16) ^ M[i & 3]);
            return Encoding.UTF8.GetString(b);
        }
    }
}

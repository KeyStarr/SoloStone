using System;

namespace SoloStoneLauncher
{
    // 仅用于本机验证协议加密/签署，不随启动器发布
    internal static class LicenseTestMain
    {
        private static int Main(string[] args)
        {
            try
            {
                string mode = args.Length > 0 ? args[0] : "check";
                if (mode == "accept")
                {
                    Console.WriteLine("ACCEPTED_AT=" + LicenseGate.Accept());
                    return 0;
                }
                if (mode == "text")
                {
                    string t = LicenseGate.AgreementText();
                    Console.WriteLine("LEN=" + t.Length);
                    Console.WriteLine("HEAD=" + t.Substring(0, Math.Min(36, t.Length)).Replace("\n", " "));
                    return 0;
                }
                if (mode == "tamper")
                {
                    string p = System.IO.Path.Combine(
                        System.IO.Path.GetDirectoryName(System.Windows.Forms.Application.ExecutablePath),
                        "solostone-license.sig");
                    string s = System.IO.File.ReadAllText(p);
                    System.IO.File.WriteAllText(p, s.Replace("sig=", "sig=0"));
                    Console.WriteLine("TAMPERED isAccepted=" + LicenseGate.IsAccepted());
                    return 0;
                }
                Console.WriteLine("isAccepted=" + LicenseGate.IsAccepted() +
                                  " at=" + LicenseGate.AcceptanceTime());
                return 0;
            }
            catch (Exception ex)
            {
                Console.WriteLine("FAILED: " + ex.Message);
                return 1;
            }
        }
    }
}

using System;

namespace SoloStoneLauncher
{
    internal static class CliMain
    {
        private static int Main(string[] args)
        {
            return TestCli.Run(args);
        }
    }
}

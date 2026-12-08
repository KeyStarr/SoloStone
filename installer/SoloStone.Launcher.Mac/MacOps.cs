using System;
using System.IO;
using System.Threading;

namespace SoloStone
{
    public sealed class TargetResult { public string Problem, Target; public long Required, Free; }

    // Minimal macOS launcher backend used by both the Avalonia UI and CLI commands.
    public sealed class MacLauncherBackend
    {
        public string Root { get; }
        public string BundleDir { get; }

        public MacLauncherBackend(string root = null, string bundleDir = null)
        {
            Root = string.IsNullOrWhiteSpace(root) ? MacHost.DefaultRoot : Path.GetFullPath(root);
            BundleDir = string.IsNullOrWhiteSpace(bundleDir) ? MacHost.BundlePayloadDir : Path.GetFullPath(bundleDir);
        }

        public bool IsInstalled => File.Exists(Path.Combine(Root, "install.json"));

        public string DefaultClientTarget => MacHost.DefaultClientTarget(Root);

        public string[] FindClients() => MacHost.FindClients();

        public Verdict CheckSourceClient(string folder)
        {
            string normalized = MacHost.NormalizeClientFolder(folder);
            if (string.IsNullOrWhiteSpace(normalized) || !Directory.Exists(normalized))
                return ClientPolicy.Blocked("That folder does not exist.");
            string[] idle = MacHost.IdleFailures();
            var facts = ClientFacts.Read(normalized);
            var verdict = ClientGate.Evaluate(facts, TestedClient.Compiled(), null, new NoBindingManifest(), idle);
            if (verdict.Kind != VerdictKind.Block)
            {
                string completeProblem = MacHost.SourceCompletenessProblem(normalized);
                if (completeProblem != null) return ClientPolicy.Blocked(completeProblem);
                string idProblem = ClientIdentity.SourceProblem(normalized);
                if (idProblem != null) return ClientPolicy.Blocked(idProblem);
            }
            return verdict;
        }

        public TargetResult CheckTarget(string target, string source) =>
            MacInstaller.CheckTarget(target, Root, MacHost.NormalizeClientFolder(source));

        public InstallRecord Setup(string source, string target, bool acceptedWarning, Action<int, string, long, long> progress, CancellationToken cancel) =>
            MacInstaller.Setup(Root, source, target, acceptedWarning, BundleDir, progress, cancel);

        public (InstallRecord Record, Verdict Verdict, string Error) LoadStatus()
        {
            if (!IsInstalled) return (null, null, null);
            try
            {
                var record = InstallRecord.Load(Root);
                var verdict = MacInstaller.EvaluateInstalled(record);
                return (record, verdict, null);
            }
            catch (Exception ex)
            {
                return (null, null, ex.Message);
            }
        }

        public int Launch(bool acceptWarning, Action<string> progress) =>
            MacInstaller.Launch(Root, acceptWarning, progress);

        public void Uninstall(bool deleteSaves) =>
            MacInstaller.Uninstall(Root, deleteSaves);
    }
}

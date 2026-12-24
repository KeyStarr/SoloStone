using System;
using System.IO;

namespace SoloStone
{
    // Windows reported "permission was cancelled" (error 1223), or the prompt timed out, for the firewall step.
    // Nothing else was changed: setup keeps the copy, and uninstall stops before it removes anything (the rules go
    // first). With many copied executables the plan is several elevated batches, each its own UAC prompt (#236):
    // a later prompt can be declined after an earlier batch already changed rules, so the partial constructor says
    // what actually happened instead of claiming nothing was removed.
    public sealed class FirewallCancelledException : InvalidOperationException
    {
        public static string RemovingText => Loc.T("Permission wasn't given, so nothing was removed. Click Uninstall again.");
        public FirewallCancelledException(bool removing=false) : base(Cancelled(removing,0,1)) { }
        public FirewallCancelledException(bool removing,int finished,int total) : base(Cancelled(removing,finished,total)) { }
        static string Cancelled(bool removing,int finished,int total) {
            if(finished<=0) return removing ? RemovingText
                : Loc.T("Firewall permission was cancelled. Your copy was kept. Choose offline protection in SoloStone before playing.");
            // A removal batch that ran can still have removed nothing (its rules were already absent, and the batch
            // forces exit zero), so a retry that stops part-way never claims a deletion that did not happen.
            return removing
                ? Loc.F("Permission wasn't given after {0} of {1} permission steps, so some SoloStone firewall rules may already have been removed. Click Uninstall again to finish.", finished, total)
                : Loc.F("Firewall permission was cancelled after {0} of {1} permission steps, so some SoloStone firewall rules may already be in place. Your copy was kept. Retry or choose AppContainer in SoloStone.", finished, total);
        }
    }
    public static class Messages
    {
        public static string UpdateFinishing => Loc.T("SoloStone is finishing an update. The launcher opens by itself when it is done.");
        // Exit 42: the plugin's own checks. detail names what the client lacks.
        public static string ClientBlocked(string detail) => Loc.IsChinese
            ? "此炉石传说客户端不再匹配 SoloStone，因此游戏已停止" + (string.IsNullOrEmpty(detail) ? "。" : "：" + detail + "。") + " 您的存档未被改动。SoloStone 需要针对此客户端更新。"
            : "This Hearthstone client no longer matches SoloStone, so the game stopped"
                + (string.IsNullOrEmpty(detail) ? "." : ": " + detail + ".") + " Your saves were not changed. SoloStone needs an update for this client.";
        // Exit 47: the game's firewall check refused. reason is that check's own sentence, run again by the launcher; null if it now passes.
        public static string FirewallRefused(string reason) => Loc.F("The game could not verify SoloStone's firewall protection and stopped. {0}",
            string.IsNullOrEmpty(reason) ? Loc.T("The rules now look correct. Try launching again.") : Loc.T(reason));
        // One place for what a player sees when something goes wrong. The command line and the windows share it.
        public static string Friendly(Exception e) {
            if (e is InvalidOperationException) return Loc.T(e.Message);
            if (e is OperationCanceledException) return Loc.T("Stopped. Nothing else was changed.");
            if (e is UnauthorizedAccessException) return Loc.T("Windows denied access to a folder. Choose a folder your account owns.");
            if (e is IOException) return Loc.T("A required file is missing, busy, or cannot be copied. Quit Battle.net and the game, check available space, then try again.");
            return Loc.F("SoloStone could not complete this step. Your original game was not changed. Details: {0}", Record(e));
        }
        public static string Unexpected(Exception e) => Loc.F("SoloStone hit a problem in this window. Close SoloStone and start it again. Details: {0}", Record(e));
        // An unexpected failure must stay diagnosable: the friendly sentence hides the type and stack.
        static string Record(Exception e) {
            string path=Path.Combine(Path.GetTempPath(),"SoloStone-error.log");
            try { File.AppendAllText(path,DateTime.UtcNow.ToString("o")+" "+e+Environment.NewLine); } catch(IOException) { } catch(UnauthorizedAccessException) { }
            return path;
        }
        public static bool Expected(Exception e) => e is InvalidOperationException || e is IOException || e is UnauthorizedAccessException || e is OperationCanceledException;
    }
}
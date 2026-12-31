using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;

// SoloStone's opponent, thinking in its own program. Started by the game, talks over its own input and output, ends with the game.
internal static class Program
{
    private static int Main()
    {
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Console.Error.WriteLine("crash: " + e.ExceptionObject);
        // The published helper does not carry an engine: it reads the plugin's own, so positions always fit. Read as bytes, because
        // Wine opens a .NET file through mscoree, which the launcher turns off (it must stay off for the game).
        AssemblyLoadContext.Default.Resolving += (context, name) =>
        {
            if (name.Name != "SabberStoneCore") return null;
            string path = Path.Combine(AppContext.BaseDirectory, "..", "plugins", "SabberStoneCore.dll");
            return File.Exists(path) ? context.LoadFromStream(new MemoryStream(File.ReadAllBytes(path), false)) : null;
        };
        return Serve();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int Serve()
    {
        var clock = Stopwatch.StartNew();
        var input = Console.OpenStandardInput(); var output = Console.OpenStandardOutput();
        Console.SetOut(TextWriter.Null);     // nothing else may write into the answers
        // The game draws; we think with what is left.
        try { Process.GetCurrentProcess().PriorityClass = ProcessPriorityClass.BelowNormal; } catch (Exception) { }
        int cards = 0;
        foreach (var card in SabberStoneCore.Model.Cards.All) cards++;
        new HelperServer(input, output).Run("cards=" + cards + " loadMs=" + clock.ElapsedMilliseconds + " " + HelperServer.Practice(4000) + " runtime=" + Environment.Version + " os=" + Environment.OSVersion.Platform);
        return 0;
    }
}

using System;
using System.IO;
using System.Text.RegularExpressions;

internal static class ClientTestInputs
{
    private static string Validate(string name, string build, string fallback)
    {
        if (string.IsNullOrEmpty(build)) return fallback;
        if (!Regex.IsMatch(build, @"\A[0-9]+\.[0-9]+\.[0-9]+\.[0-9]+\z"))
            throw new InvalidDataException(name + " must be a four-part numeric client version.");
        return build;
    }

    private static string CardBuild =>
        Validate("SOLOSTONE_TEST_CLIENT_BUILD", Environment.GetEnvironmentVariable("SOLOSTONE_TEST_CLIENT_BUILD"), "37.0.0.254477");

    private static string FxBuild
    {
        get
        {
            string fx = Environment.GetEnvironmentVariable("SOLOSTONE_TEST_FX_CLIENT_BUILD");
            if (!string.IsNullOrEmpty(fx)) return Validate("SOLOSTONE_TEST_FX_CLIENT_BUILD", fx, "37.2.0.258741");
            return Validate("SOLOSTONE_TEST_CLIENT_BUILD", Environment.GetEnvironmentVariable("SOLOSTONE_TEST_CLIENT_BUILD"), "37.2.0.258741");
        }
    }

    internal static string CardDatabase => Path.Combine("data", "carddb", CardBuild, "cards.json.gz");
    internal static string EffectCensus => Path.Combine("data", "fx", "empty-playeffect-" + FxBuild + ".tsv");
}

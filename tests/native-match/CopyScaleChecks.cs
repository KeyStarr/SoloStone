internal static partial class Program
{
    private static void CopyScaleChecks()
    {
        const float board = 3 * .92f * .92f;
        Check(SettledScaleRules.CopyFlash(.1f, .1f, .1f, 1, board, board)
            && !SettledScaleRules.CopyFlash(.1f, .1f, .1f, 2, board, board)
            && !SettledScaleRules.CopyFlash(.1f, .1f, .1f, 1, .03f, board)
            && !SettledScaleRules.CopyFlash(.1f, .2f, .1f, 1, board, board)
            && !SettledScaleRules.CopyFlash(.2f, .2f, .2f, 1, board, board), "copy flash only on a stable view");
        Check(SettledScaleRules.Tiny(.03f, 3) && !SettledScaleRules.Tiny(.75f, 3)
            && !SettledScaleRules.Tiny(0, 0), "scale bounds");
        var samples = new SettledScaleRules();
        samples.Begin("A", 0);
        Check(!samples.Claim(20, 88, 4) && !samples.Claim(20, 88, 4), "one observation per sample");
        samples.Begin("A", .5);
        Check(!samples.Claim(20, 89, 4) && !samples.Claim(21, 88, 4) && !samples.Claim(20, 88, 1)
            && samples.Claim(20, 88, 4), "only the same entity, actor and layer can recover");
        samples.Reset();
        samples.Begin("A", 1);
        Check(!samples.Claim(20, 88, 4), "an interruption clears the previous sample");
        samples.Begin("A", 4);
        Check(!samples.Claim(20, 88, 4), "a long pause clears the previous sample");
        for (int i = 1; i <= 15; i++)
        {
            samples.Begin("B", 4 + .5 * i);
            Check(samples.Claim(20, 88, 4) == (i == 2 || i == 4 || i == 8), "bounded retries on a new match");
        }
    }
}

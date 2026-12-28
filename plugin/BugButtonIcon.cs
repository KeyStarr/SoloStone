using System;

// Pure-C# procedural beetle icon painted onto the runtime-read BnetBarMenuButton gear slice.
// Zero external assets and zero Blizzard pixels committed; deck-ui checks symmetry, erase bounds, and alpha preservation.
internal static class BugButtonIcon
{
    internal const int Sheet = 1024, Left = 134, Bottom = 7, Wide = 78, High = 54, Scale = 4;
    internal const int PixelsWide = Wide * Scale, PixelsHigh = High * Scale;

    internal const float GearX = 174.5f - Left;
    internal const float GearY = 34.5f - Bottom;
    internal const float GearRadius = 22f;
    private const float HoleBottom = 16.5f - Bottom, HoleTop = 52.5f - Bottom;
    private static readonly byte[] Hole = { 25, 23, 25 };

    // Replaces the gear inside its circular hole with a dark background and a bright Hearthstone-emerald beetle icon.
    // Pixels are bottom-up RGBA (4 bytes/pixel). Alpha is preserved untouched.
    internal static void Compose(byte[] button)
    {
        if (button == null || button.Length != PixelsWide * PixelsHigh * 4)
            throw new ArgumentException("button picture size");

        for (int y = 0; y < PixelsHigh; y++)
        {
            float py = (y + 0.5f) / Scale;
            float dy = py - GearY;
            for (int x = 0; x < PixelsWide; x++)
            {
                int at = (y * PixelsWide + x) * 4;
                float px = (x + 0.5f) / Scale;
                float dx = px - GearX;
                float far = (float)Math.Sqrt(dx * dx + dy * dy);
                float dark = Math.Min(Fade(GearRadius - far), Math.Min(Fade(py - HoleBottom), Fade(HoleTop - py)));
                if (dark <= 0f) continue;

                // Blend the dark hole over the original gear teeth.
                float r = button[at] * (1f - dark) + Hole[0] * dark;
                float g = button[at + 1] * (1f - dark) + Hole[1] * dark;
                float b = button[at + 2] * (1f - dark) + Hole[2] * dark;

                float ax = Math.Abs(dx);
                float d = BeetleDistance(ax, dy);

                // Soft emerald glow on the dark hole right around the beetle so it pops next to the gear.
                if (d > 0f && d < 3.4f)
                {
                    float glow = Clamp01(1f - d / 3.4f);
                    glow = glow * glow * 0.45f * dark;
                    r += 26f * glow;
                    g += 105f * glow;
                    b += 34f * glow;
                }

                // Crisp dark-emerald outline (0.8 texels outside the silhouette) for clean contrast.
                float outlineCov = Clamp01(0.5f - (d - 0.8f) * Scale);
                if (outlineCov > 0f)
                {
                    float mask = outlineCov * dark;
                    r = r * (1f - mask) + 10f * mask;
                    g = g * (1f - mask) + 26f * mask;
                    b = b * (1f - mask) + 12f * mask;
                }

                // Bright Hearthstone-emerald beetle fill.
                float fillCov = Clamp01(0.5f - d * Scale);
                if (fillCov > 0f)
                {
                    float tY = Clamp01((dy + 11.0f) / 22.0f);
                    float shine = Clamp01(1f - far / 13.5f);
                    float br = 34f + 112f * tY + 26f * shine;
                    float bg = 132f + 114f * tY + 22f * shine;
                    float bb = 44f + 62f * tY + 12f * shine;

                    // Symmetrical wing specular glint so the shell catches light cleanly.
                    float gx = ax - 2.6f, gy = dy - 0.5f;
                    float glint = Clamp01(1f - (float)Math.Sqrt(gx * gx + gy * gy) / 3.4f);
                    float glint2 = glint * glint;
                    br += 32f * glint2;
                    bg += 24f * glint2;
                    bb += 14f * glint2;

                    // Recessed dark wing-split groove and pronotum collar seam so it reads unmistakably as a beetle.
                    bool wingSplit = ax < 0.52f && dy < 3.6f && dy > -10.5f;
                    bool collar = Math.Abs(dy - 3.6f) < 0.52f && ax < 5.7f;
                    if (wingSplit || collar)
                    {
                        br *= 0.30f;
                        bg *= 0.30f;
                        bb *= 0.30f;
                    }

                    // Soft bevel darkening right along the inner edge of the silhouette.
                    float bevel = Clamp01(-d / 1.3f);
                    float shade = 0.78f + 0.22f * bevel;
                    br = ClampByte(br * shade);
                    bg = ClampByte(bg * shade);
                    bb = ClampByte(bb * shade);

                    float mask = fillCov * dark;
                    r = r * (1f - mask) + br * mask;
                    g = g * (1f - mask) + bg * mask;
                    b = b * (1f - mask) + bb * mask;
                }

                button[at] = ClampByte(r);
                button[at + 1] = ClampByte(g);
                button[at + 2] = ClampByte(b);
            }
        }
    }

    private static float BeetleDistance(float ax, float dy)
    {
        float body = EllipseDist(ax, dy + 2.4f, 6.6f, 8.3f);
        float head = EllipseDist(ax, dy - 6.8f, 3.9f, 3.1f);
        float d = Math.Min(body, head);

        // Symmetrical antennae
        d = Math.Min(d, SegmentDist(ax, dy, 1.5f, 9.0f, 4.8f, 12.8f) - 0.95f);

        // Upper legs (bent)
        d = Math.Min(d, SegmentDist(ax, dy, 5.2f, 3.1f, 9.4f, 5.4f) - 1.0f);
        d = Math.Min(d, SegmentDist(ax, dy, 9.4f, 5.4f, 11.8f, 7.6f) - 1.0f);

        // Middle legs
        d = Math.Min(d, SegmentDist(ax, dy, 6.0f, -1.5f, 12.2f, -1.7f) - 1.0f);

        // Lower legs (bent)
        d = Math.Min(d, SegmentDist(ax, dy, 5.2f, -6.0f, 9.2f, -8.4f) - 1.0f);
        d = Math.Min(d, SegmentDist(ax, dy, 9.2f, -8.4f, 11.4f, -11.0f) - 1.0f);

        return d;
    }

    private static float EllipseDist(float x, float y, float rx, float ry)
    {
        float nx = x / rx, ny = y / ry;
        float norm = (float)Math.Sqrt(nx * nx + ny * ny);
        return (norm - 1f) * Math.Min(rx, ry);
    }

    private static float SegmentDist(float px, float py, float ax, float ay, float bx, float by)
    {
        float pax = px - ax, pay = py - ay;
        float bax = bx - ax, bay = by - ay;
        float denom = bax * bax + bay * bay;
        float h = denom <= 0f ? 0f : Clamp01((pax * bax + pay * bay) / denom);
        float dx = pax - bax * h, dy = pay - bay * h;
        return (float)Math.Sqrt(dx * dx + dy * dy);
    }

    private static float Fade(float inside) => Math.Max(0f, Math.Min(1f, inside + 0.5f));
    private static float Clamp01(float value) => value < 0f ? 0f : value > 1f ? 1f : value;
    private static byte ClampByte(float value) => value <= 0f ? (byte)0 : value >= 255f ? (byte)255 : (byte)Math.Round(value);
}

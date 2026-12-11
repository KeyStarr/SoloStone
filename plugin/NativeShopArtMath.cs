using System;
using System.Collections.Generic;
using System.Linq;

// Unity-free parts of the shop tile art (NativeShopTileArt) and the sub-tab cradle, so ShopTests can run them offline.
// Pixels are RGBA bytes, rows bottom-up as Unity reads them.
internal static class NativeShopArtMath
{
    // Plate in the ticket face's shape (0.73 wide per tall).
    internal const int PlateWidth = 256, PlateHeight = 350;
    internal const float ArtCentre = 0.5f;

    // Board render framing (live 2026-10-28): every allowlisted board has a "TableTop" 24 x 16.8 units at
    // (-7.83, -1.16, -3.48) from its root; the frame and corner props sit in a 15.8 x 12.3 window of it, offset
    // (-0.58, 0, -0.24) from its centre. Drawn a quarter turn round (world +X up) into RenderWidth pixels of height.
    internal const int RenderWidth = 1024;
    internal const float AreaX = 15.8f, AreaZ = 12.3f, OffsetX = -0.58f, OffsetZ = -0.24f;
    internal const float TableX = -7.83f, TableY = -1.16f, TableZ = -3.48f;
    // Bump when the renderer changes in a way the framing numbers below do not capture.
    internal const int RenderVersion = 4; // 4: v3 plates could hold magenta (unloaded materials); re-render them.
    internal static int RenderHeightPixels => RenderWidth;
    internal static int RenderWidthPixels => (int)Math.Round(RenderWidth * AreaZ / AreaX);
    // Stable across runs and runtimes (FNV-1a over the invariant framing text); part of every cache header.
    internal static readonly int FramingKey = Fnv(string.Join("|", new object[] { RenderVersion, PlateWidth, PlateHeight, ArtCentre,
        RenderWidth, AreaX, AreaZ, OffsetX, OffsetZ, TableX, TableY, TableZ, "quarter-turn" }
        .Select(v => Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture))));

    internal static int Fnv(string text)
    {
        unchecked
        {
            uint hash = 2166136261;
            foreach (char c in text) { hash ^= c; hash *= 16777619; }
            return (int)hash;
        }
    }

    // The art fitted inside maxWidth x maxHeight (box-filtered, alpha-weighted), centred on a dark gradient plate.
    internal static byte[] Plate(byte[] art, int artWidth, int artHeight, int maxWidth, int maxHeight)
    {
        if (art == null || artWidth <= 0 || artHeight <= 0 || art.Length != artWidth * artHeight * 4) throw new ArgumentException("art size");
        var plate = new byte[PlateWidth * PlateHeight * 4];
        for (int y = 0; y < PlateHeight; y++)
        {
            float t = (float)y / (PlateHeight - 1);
            byte r = Mix(30, 58, t), g = Mix(18, 36, t), b = Mix(44, 82, t);
            for (int x = 0; x < PlateWidth; x++) { int at = (y * PlateWidth + x) * 4; plate[at] = r; plate[at + 1] = g; plate[at + 2] = b; plate[at + 3] = 255; }
        }
        float scale = Math.Min((float)maxWidth / artWidth, (float)maxHeight / artHeight);
        int width = Math.Max(1, Math.Min(PlateWidth, (int)(artWidth * scale))), height = Math.Max(1, Math.Min(PlateHeight, (int)(artHeight * scale)));
        int left = (PlateWidth - width) / 2, low = Math.Max(0, Math.Min(PlateHeight - height, (int)(PlateHeight * ArtCentre) - height / 2));
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                int x0 = Math.Min(artWidth - 1, (int)(x / scale)), x1 = Math.Min(artWidth, Math.Max(x0 + 1, (int)((x + 1) / scale)));
                int y0 = Math.Min(artHeight - 1, (int)(y / scale)), y1 = Math.Min(artHeight, Math.Max(y0 + 1, (int)((y + 1) / scale)));
                float r = 0, g = 0, b = 0, a = 0; int n = 0;
                for (int sy = y0; sy < y1; sy++)
                    for (int sx = x0; sx < x1; sx++)
                    {
                        int s = (sy * artWidth + sx) * 4; float w = art[s + 3] / 255f;
                        r += art[s] * w; g += art[s + 1] * w; b += art[s + 2] * w; a += w; n++;
                    }
                if (a <= 0) continue;
                int at = ((low + y) * PlateWidth + left + x) * 4; float k = a / n;
                plate[at] = Mix(plate[at], (byte)(r / a), k); plate[at + 1] = Mix(plate[at + 1], (byte)(g / a), k);
                plate[at + 2] = Mix(plate[at + 2], (byte)(b / a), k);
            }
        return plate;
    }

    private static byte Mix(byte a, byte b, float t) => (byte)(a + (b - a) * t);

    // Additive effect shaders leave alpha 0 over correct colour; a board window is all board, so it is made opaque.
    internal static void Opaque(byte[] rgba) { for (int i = 3; i < rgba.Length; i += 4) rgba[i] = 255; }

    // A render worth keeping: not mostly black (unloaded/unwarmed first frame), not a flat fill (nothing drawn).
    internal static bool Plausible(byte[] rgba, int width, int height)
    {
        if (rgba == null || width <= 0 || height <= 0 || rgba.Length != width * height * 4) return false;
        double sum = 0, squares = 0; int dark = 0, magenta = 0, n = 0;
        int step = Math.Max(1, width * height / 20000);
        for (int i = 0; i < width * height; i += step)
        {
            int at = i * 4;
            double l = 0.299 * rgba[at] + 0.587 * rgba[at + 1] + 0.114 * rgba[at + 2];
            sum += l; squares += l * l; n++;
            if (l < 16) dark++;
            if (rgba[at] > 240 && rgba[at + 2] > 240 && rgba[at + 1] < 16) magenta++; // Unity's missing-shader colour
        }
        double mean = sum / n, deviation = Math.Sqrt(Math.Max(0, squares / n - mean * mean));
        return mean >= 40 && deviation >= 12 && dark < n / 2 && magenta * 200 < n; // under 0.5% magenta
    }

    // Plate cache file: "SSBP", format 1, framing key, width, height, then RGBA. Anything else is ignored (and re-rendered).
    private const int Magic = 0x50425353, Format = 1, Header = 20;
    internal static byte[] Encode(byte[] plate, int framing)
    {
        if (plate == null || plate.Length != PlateWidth * PlateHeight * 4) throw new ArgumentException("plate size");
        var bytes = new byte[Header + plate.Length];
        BitConverter.GetBytes(Magic).CopyTo(bytes, 0); BitConverter.GetBytes(Format).CopyTo(bytes, 4);
        BitConverter.GetBytes(framing).CopyTo(bytes, 8); BitConverter.GetBytes(PlateWidth).CopyTo(bytes, 12);
        BitConverter.GetBytes(PlateHeight).CopyTo(bytes, 16);
        Buffer.BlockCopy(plate, 0, bytes, Header, plate.Length);
        return bytes;
    }
    internal static byte[] Decode(byte[] bytes, int framing, out string reason)
    {
        reason = null;
        if (bytes == null || bytes.Length != Header + PlateWidth * PlateHeight * 4) { reason = "size"; return null; }
        if (BitConverter.ToInt32(bytes, 0) != Magic || BitConverter.ToInt32(bytes, 4) != Format) { reason = "format"; return null; }
        if (BitConverter.ToInt32(bytes, 8) != framing) { reason = "framing"; return null; }
        if (BitConverter.ToInt32(bytes, 12) != PlateWidth || BitConverter.ToInt32(bytes, 16) != PlateHeight) { reason = "dimensions"; return null; }
        var plate = new byte[PlateWidth * PlateHeight * 4];
        Buffer.BlockCopy(bytes, Header, plate, 0, plate.Length);
        if (!Plausible(plate, PlateWidth, PlateHeight)) { reason = "pixels"; return null; }
        return plate;
    }
    // Ticket material texture transform: the native sampled range (offset + uv * scale over the mesh UV bounds) is mapped
    // onto 0..1 of the art. Returns scaleX, scaleY, offsetX, offsetY.
    internal static float[] TicketTransform(float minU, float minV, float maxU, float maxV, float scaleX, float scaleY, float offsetX, float offsetY)
    {
        float loU = offsetX + minU * scaleX, loV = offsetY + minV * scaleY, hiU = offsetX + maxU * scaleX, hiV = offsetY + maxV * scaleY;
        float sizeU = Math.Max(1e-4f, hiU - loU), sizeV = Math.Max(1e-4f, hiV - loV);
        return new[] { scaleX / sizeU, scaleY / sizeV, (offsetX - loU) / sizeU, (offsetY - loV) / sizeV };
    }

    // Sub-tab cradle: hidden in the local shop when the active category leaves sockets empty.
    // ---- Recipe price plate on Deck tiles (NativeShopTilePrices) ----
    // [Shop] RecipeTilePlate: "none", or ';'-separated key=value: lift = levels from the native price text up to the copied
    // plate (0-4; live 2026-10-30 the text is PrimaryPriceTag/PriceTag/PriceData/Amount, so 2 = PriceTag: frame, coin
    // and text; 1 = PriceData drew only a coin); x / y = the copy's offset from the native plate, in
    // native plate widths / heights along the screen's right / up; scale = of the native plate (0.3-2); text = the label,
    // {0} = the recipe's price; queue = the copied text's UberText render-queue increment (-1 = auto: one above the copied
    // frame, 0-100 fixed). A bad or unknown entry keeps its default and is logged.
    // Live 2026-10-30 (PC, standardsingle): y=0.85 sits between the deck art and the native price, clear of the name.
    internal const string DefaultRecipePlate = "lift=2; x=0; y=0.85; scale=1; text={0} Recipe";
    internal sealed class RecipePlate
    {
        internal bool Enabled = true;
        internal int Lift = 2;
        internal float X, Y = 0.85f, Scale = 1f;
        internal string Text = "{0} Recipe";
        internal int Queue = -1;
        internal string Key => Enabled ? string.Join("|", Queue, Lift, X.ToString("R", Invariant), Y.ToString("R", Invariant), Scale.ToString("R", Invariant), Text) : "none";
        internal string Label(string price) => string.Format(Invariant, Text, price);
    }
    private static readonly System.Globalization.CultureInfo Invariant = System.Globalization.CultureInfo.InvariantCulture;
    internal static RecipePlate ParseRecipePlate(string value, Action<string> log = null)
    {
        var plate = new RecipePlate();
        string setting = (value ?? "").Trim();
        if (setting.Equals("none", StringComparison.OrdinalIgnoreCase)) { plate.Enabled = false; return plate; }
        if (setting.Length == 0) setting = DefaultRecipePlate;
        foreach (string entry in setting.Split(';'))
        {
            if (entry.Trim().Length == 0) continue;
            int at = entry.IndexOf('=');
            string key = at < 0 ? entry.Trim().ToLowerInvariant() : entry.Substring(0, at).Trim().ToLowerInvariant();
            string text = at < 0 ? "" : entry.Substring(at + 1).Trim();
            bool number = float.TryParse(text, System.Globalization.NumberStyles.Float, Invariant, out float n) && !float.IsNaN(n) && !float.IsInfinity(n);
            bool ok = true;
            switch (key)
            {
                case "lift": ok = number && n == Math.Floor(n) && n >= 0 && n <= 4; if (ok) plate.Lift = (int)n; break;
                case "x": ok = number && Math.Abs(n) <= 10; if (ok) plate.X = n; break;
                case "y": ok = number && Math.Abs(n) <= 10; if (ok) plate.Y = n; break;
                case "scale": ok = number && n >= 0.3f && n <= 2f; if (ok) plate.Scale = n; break;
                case "text": ok = ValidLabel(text); if (ok) plate.Text = text; break;
                case "queue": ok = number && n == Math.Floor(n) && n >= -1 && n <= 100; if (ok) plate.Queue = (int)n; break;
                default: ok = false; break;
            }
            if (!ok) log?.Invoke("[NativeShop] RecipeTilePlate: ignored '" + entry.Trim() + "'");
        }
        return plate;
    }
    private static bool ValidLabel(string text)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length > 24 || !text.Contains("{0}")) return false;
        try { string.Format(Invariant, text, "100"); return true; }
        catch (FormatException) { return false; }
    }

    internal static bool HideCradle(bool enabled, string mode, int used, int sockets) =>
        enabled && !string.Equals(mode, "native", StringComparison.OrdinalIgnoreCase) && sockets > 0 && used >= 0 && used < sockets;

    // Composites a native format icon (RGBA32, bottom-up Unity layout) inside a copy of a ShopMainTabs medallion sprite:
    // preserves the outer metallic bevel rim and shadow verbatim, replaces the old center glyph with a radial gradient
    // sampled from the medallion's own purple disc, auto-centers and fits the icon with a soft drop shadow, and lifts
    // icon brightness on hover/selected states. Returns null on invalid inputs or a blank icon so the caller falls back.
    internal static byte[] ComposeMedallionIcon(byte[] frameRgba, byte[] iconRgba, int size, bool lit)
    {
        if (size < 16 || frameRgba == null || iconRgba == null) return null;
        int expected = size * size * 4;
        if (frameRgba.Length != expected || iconRgba.Length != expected) return null;

        float cx = (size - 1) * 0.5f, cy = (size - 1) * 0.5f, half = size * 0.5f;
        const float innerRadius = 0.75f, feather = 0.03f;

        // Sample the native purple medallion fill from the annulus just inside the metallic bevel rim.
        long sumR = 0, sumG = 0, sumB = 0;
        int purpleCount = 0;
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = x - cx, dy = y - cy;
                float rNorm = (float)Math.Sqrt(dx * dx + dy * dy) / half;
                if (rNorm < 0.60f || rNorm > 0.74f) continue;
                int o = (y * size + x) * 4;
                byte r = frameRgba[o], g = frameRgba[o + 1], b = frameRgba[o + 2], a = frameRgba[o + 3];
                if (a >= 200 && b >= 45 && b >= r * 0.75f && g < b * 0.85f)
                { sumR += r; sumG += g; sumB += b; purpleCount++; }
            }
        float baseR = purpleCount >= 8 ? (float)sumR / purpleCount : (lit ? 74f : 56f);
        float baseG = purpleCount >= 8 ? (float)sumG / purpleCount : (lit ? 42f : 30f);
        float baseB = purpleCount >= 8 ? (float)sumB / purpleCount : (lit ? 108f : 84f);

        // Non-transparent bounding box of the source icon so differently padded native textures balance optically.
        int minX = size, minY = size, maxX = -1, maxY = -1;
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
                if (iconRgba[(y * size + x) * 4 + 3] > 16)
                {
                    if (x < minX) minX = x; if (x > maxX) maxX = x;
                    if (y < minY) minY = y; if (y > maxY) maxY = y;
                }
        if (maxX < minX || maxY < minY) return null;

        float span = Math.Max(maxX - minX + 1, maxY - minY + 1);
        float target = size * 0.62f;
        float scale = span / target;
        float srcCx = (minX + maxX) * 0.5f, srcCy = (minY + maxY) * 0.5f;
        float lift = lit ? 1.14f : 1f;

        var output = new byte[expected];
        Buffer.BlockCopy(frameRgba, 0, output, 0, expected);

        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = x - cx, dy = y - cy;
                float rNorm = (float)Math.Sqrt(dx * dx + dy * dy) / half;
                if (rNorm >= innerRadius + feather) continue;

                int o = (y * size + x) * 4;
                float clampedR = Math.Min(rNorm, innerRadius);
                float shade = 1.12f - 0.24f * (clampedR / innerRadius);
                float discR = ClampByte(baseR * shade), discG = ClampByte(baseG * shade), discB = ClampByte(baseB * shade);

                if (rNorm > innerRadius)
                {
                    float t = (rNorm - innerRadius) / feather;
                    float s = t * t * (3f - 2f * t);
                    output[o] = (byte)ClampByte(discR + (frameRgba[o] - discR) * s);
                    output[o + 1] = (byte)ClampByte(discG + (frameRgba[o + 1] - discG) * s);
                    output[o + 2] = (byte)ClampByte(discB + (frameRgba[o + 2] - discB) * s);
                    output[o + 3] = (byte)ClampByte(255f + (frameRgba[o + 3] - 255f) * s);
                    continue;
                }

                float u = dx * scale + srcCx, v = dy * scale + srcCy;
                // Unity RGBA32 is bottom-up (y=0 at bottom), so sampling higher v casts the shadow downward.
                SampleBilinear(iconRgba, size, u, v + 2.0f * scale, out _, out _, out _, out float shadowA);
                float shadowFactor = 1f - 0.45f * (shadowA / 255f);
                float bgR = discR * shadowFactor, bgG = discG * shadowFactor, bgB = discB * shadowFactor;

                SampleBilinear(iconRgba, size, u, v, out float ir, out float ig, out float ib, out float ia);
                float alpha = ia / 255f;
                float fgR = ClampByte(ir * lift), fgG = ClampByte(ig * lift), fgB = ClampByte(ib * lift);

                output[o] = (byte)ClampByte(fgR * alpha + bgR * (1f - alpha));
                output[o + 1] = (byte)ClampByte(fgG * alpha + bgG * (1f - alpha));
                output[o + 2] = (byte)ClampByte(fgB * alpha + bgB * (1f - alpha));
                output[o + 3] = 255;
            }
        return output;
    }

    private static float ClampByte(float value) => value < 0f ? 0f : value > 255f ? 255f : value;

    private static void SampleBilinear(byte[] rgba, int size, float u, float v, out float r, out float g, out float b, out float a)
    {
        if (u < 0f || v < 0f || u > size - 1 || v > size - 1) { r = g = b = a = 0f; return; }
        int x0 = (int)Math.Floor(u), y0 = (int)Math.Floor(v);
        int x1 = Math.Min(x0 + 1, size - 1), y1 = Math.Min(y0 + 1, size - 1);
        float fx = u - x0, fy = v - y0;
        float w00 = (1f - fx) * (1f - fy), w10 = fx * (1f - fy), w01 = (1f - fx) * fy, w11 = fx * fy;
        int o00 = (y0 * size + x0) * 4, o10 = (y0 * size + x1) * 4, o01 = (y1 * size + x0) * 4, o11 = (y1 * size + x1) * 4;
        r = rgba[o00] * w00 + rgba[o10] * w10 + rgba[o01] * w01 + rgba[o11] * w11;
        g = rgba[o00 + 1] * w00 + rgba[o10 + 1] * w10 + rgba[o01 + 1] * w01 + rgba[o11 + 1] * w11;
        b = rgba[o00 + 2] * w00 + rgba[o10 + 2] * w10 + rgba[o01 + 2] * w01 + rgba[o11 + 2] * w11;
        a = rgba[o00 + 3] * w00 + rgba[o10 + 3] * w10 + rgba[o01 + 3] * w01 + rgba[o11 + 3] * w11;
    }
}

// Which board plate to make next, never two at once. With the shop open, its shown tiles go first (on screen before off
// screen, then request order), back to back. With the shop closed, the same leftover requests and then the offered boards
// are pre-warmed only at an idle hub after QuietBeforePrewarm seconds without input, one per PrewarmSpacing seconds.
// A job interrupted by input or a match is parked (made again later); one that fails is given up for the session.
internal sealed class NativeShopArtQueue
{
    internal const float PrewarmSpacing = 1.5f, QuietBeforePrewarm = 4f;
    // Deck 2026-10-28: a cold board costs one 50-80 ms frame, and the first touch of a shared bundle about 1 s.
    internal static bool Quiet(float now, float lastInput) => now - lastInput >= QuietBeforePrewarm;
    // Heavy stages (load, instantiate, draw) run while the shop is open, or at an idle hub with no recent input.
    internal static bool HeavyAllowed(bool shopOpen, bool idle, bool quiet) => shopOpen || idle && quiet;
    private readonly List<int> requested = new List<int>();
    private readonly HashSet<int> visible = new HashSet<int>();
    private readonly HashSet<int> done = new HashSet<int>();
    private readonly List<int> prewarm = new List<int>();
    private float lastStart = float.NegativeInfinity;
    internal bool Busy { get; private set; }
    internal int Current { get; private set; } = -1;

    internal void Request(int board, bool onScreen)
    {
        if (done.Contains(board) || board == Current) return;
        if (!requested.Contains(board)) requested.Add(board);
        if (onScreen) visible.Add(board);
    }
    internal void SetPrewarm(IEnumerable<int> boards) { prewarm.Clear(); prewarm.AddRange(boards.Where(b => !done.Contains(b)).Distinct()); }
    internal bool Has(int board) => done.Contains(board);
    // Next board to start, or -1.
    internal int Next(bool shopOpen, bool idle, bool quiet, float now)
    {
        if (Busy) return -1;
        int next = -1;
        if (shopOpen)
        {
            if (requested.Count != 0) { int shown = requested.FindIndex(visible.Contains); next = requested[shown >= 0 ? shown : 0]; }
        }
        else if (idle && quiet && now - lastStart >= PrewarmSpacing)
        {
            // Leftover shop requests are pre-warm now: same gate and spacing, ahead of the rest.
            if (requested.Count != 0) next = requested[0];
            else { int warm = prewarm.FindIndex(b => !done.Contains(b)); next = warm >= 0 ? prewarm[warm] : -1; }
        }
        if (next < 0) return -1;
        requested.Remove(next); visible.Remove(next); prewarm.Remove(next);
        Busy = true; Current = next; lastStart = now;
        return next;
    }
    // Made, or given up for this session (an error or a failed load): never queued again until Reset.
    internal void Finish(int board) { done.Add(board); requested.Remove(board); visible.Remove(board); prewarm.Remove(board); if (board == Current) { Busy = false; Current = -1; } }
    // Interrupted (input, a match): first in line for the next pre-warm, spacing restarts.
    internal void Park(int board, float now)
    {
        if (board == Current) { Busy = false; Current = -1; }
        if (!done.Contains(board)) { prewarm.Remove(board); prewarm.Insert(0, board); }
        lastStart = now;
    }
    // TileArt mode changed: everything is made again.
    internal void Reset() { requested.Clear(); visible.Clear(); done.Clear(); prewarm.Clear(); Busy = false; Current = -1; lastStart = float.NegativeInfinity; }
}

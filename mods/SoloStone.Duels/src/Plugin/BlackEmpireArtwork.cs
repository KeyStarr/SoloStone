using System;
using UnityEngine;

namespace SoloStoneMods.Duels.Plugin
{
    /// <summary>Prints the expansion art into the original Duels paper's texture and uses its native mesh.</summary>
    internal sealed class BlackEmpireArtwork : IDisposable
    {
        // Inner edge of the original desktop PVPDRLobby_Keyart_Illustration, traced at 512px from the top left.
        private static readonly Vector2[] Opening =
        {
            new Vector2(53, 103), new Vector2(56, 94), new Vector2(65, 84), new Vector2(73, 73),
            new Vector2(110, 70), new Vector2(141, 67), new Vector2(174, 68), new Vector2(227, 66),
            new Vector2(270, 66), new Vector2(309, 61), new Vector2(335, 55), new Vector2(376, 50),
            new Vector2(406, 46), new Vector2(413, 48), new Vector2(423, 62), new Vector2(430, 71),
            new Vector2(433, 111), new Vector2(434, 137), new Vector2(440, 156), new Vector2(442, 179),
            new Vector2(445, 197), new Vector2(449, 219), new Vector2(450, 234), new Vector2(455, 258),
            new Vector2(458, 272), new Vector2(455, 282), new Vector2(447, 293), new Vector2(441, 306),
            new Vector2(432, 311), new Vector2(378, 316), new Vector2(322, 321), new Vector2(263, 327),
            new Vector2(213, 332), new Vector2(167, 337), new Vector2(114, 342), new Vector2(93, 344),
            new Vector2(82, 340), new Vector2(75, 334), new Vector2(68, 320), new Vector2(62, 287),
            new Vector2(57, 248), new Vector2(55, 212), new Vector2(53, 178), new Vector2(52, 137)
        };
        private static readonly Vector2[] OpeningCurve = RoundOpening();
        // Wider crop of the official event panorama, stored 90 degrees counterclockwise in the atlas.
        private static readonly RectInt EmpireSlice = new RectInt(1464, 896, 384, 549);
        private const float PaperSize = 512, FeatherWidth = 3.2f, RimShadowWidth = 14f;
        private static readonly Color32 ParchmentTint = new Color32(194, 154, 112, 255);

        private MeshRenderer paper;
        private Material originalMaterial, printedMaterial;
        private Texture2D printedTexture;
        private bool wasActive;

        internal bool Create(Transform lobby)
        {
            try
            {
                var node = lobby.Find("LeftSection/Paper_Keyart");
                var nativeRenderer = node == null ? null : node.GetComponent<MeshRenderer>();
                var nativeMaterial = nativeRenderer == null ? null : nativeRenderer.sharedMaterial;
                var nativeTexture = nativeMaterial == null ? null : nativeMaterial.mainTexture;
                var atlas = DuelsArt.Get("blackEmpireEvent");
                if (nativeTexture == null || !nativeTexture.name.StartsWith("PVPDRLobby_Keyart_Illustration", StringComparison.Ordinal)
                    || atlas == null || atlas.width != 2048 || atlas.height != 2048)
                {
                    DuelsPlugin.Warn("Duels entry artwork: the native paper or Black Empire event panorama is unavailable");
                    return false;
                }

                var pixels = Read(nativeTexture, new RectInt(0, 0, nativeTexture.width, nativeTexture.height));
                var empire = Read(atlas, EmpireSlice);
                Print(pixels, nativeTexture.width, nativeTexture.height, empire, EmpireSlice.width, EmpireSlice.height);
                printedTexture = new Texture2D(nativeTexture.width, nativeTexture.height, TextureFormat.RGBA32, false);
                printedTexture.name = "Duels Black Empire key art";
                printedTexture.filterMode = nativeTexture.filterMode;
                printedTexture.wrapMode = TextureWrapMode.Clamp;
                printedTexture.SetPixels32(pixels);
                printedTexture.Apply(false, true);

                printedMaterial = new Material(nativeMaterial);
                printedMaterial.mainTexture = printedTexture;
                paper = nativeRenderer;
                originalMaterial = nativeMaterial;
                wasActive = node.gameObject.activeSelf;
                paper.sharedMaterial = printedMaterial;
                node.gameObject.SetActive(true);
                DuelsPlugin.Log("Duels entry artwork: Black Empire panorama bound to " + paper.name + " with "
                    + printedMaterial.shader.name + " (" + printedTexture.width + "x" + printedTexture.height + ")");
                return true;
            }
            catch (Exception error)
            {
                DuelsPlugin.Warn("Duels entry artwork: " + error.GetBaseException().Message);
                Dispose();
                return false;
            }
        }

        private static Color32[] Read(Texture source, RectInt pixels)
        {
            var previous = RenderTexture.active;
            var temporary = RenderTexture.GetTemporary(pixels.width, pixels.height, 0, RenderTextureFormat.ARGB32);
            Texture2D readback = null;
            try
            {
                var scale = new Vector2(pixels.width / (float)source.width, pixels.height / (float)source.height);
                var offset = new Vector2(pixels.x / (float)source.width, 1f - pixels.yMax / (float)source.height);
                Graphics.Blit(source, temporary, scale, offset);
                RenderTexture.active = temporary;
                readback = new Texture2D(pixels.width, pixels.height, TextureFormat.RGBA32, false);
                readback.ReadPixels(new Rect(0, 0, pixels.width, pixels.height), 0, 0, false);
                return readback.GetPixels32();
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(temporary);
                if (readback != null) UnityEngine.Object.Destroy(readback);
            }
        }

        // Both buffers use Unity's bottom-left pixel origin. Work in the paper's top-down reference
        // coordinates, then undo the atlas rotation by sampling x along the paper's down axis.
        internal static void Print(Color32[] parchment, int width, int height, Color32[] panorama, int sourceWidth, int sourceHeight)
        {
            ExtendArtEdges(panorama, sourceWidth, sourceHeight);
            var columns = new Vector2[width];
            for (int x = 0; x < width; x++)
                columns[x] = ApertureBounds(PaperSize * (x + 0.5f) / width, false);

            for (int y = 0; y < height; y++)
            {
                float paperY = PaperSize * (1f - (y + 0.5f) / height);
                var row = ApertureBounds(paperY, true);
                if (row.x >= row.y) continue;
                int first = Math.Max(0, (int)(row.x * width / PaperSize));
                int last = Math.Min(width - 1, (int)(row.y * width / PaperSize));
                for (int x = first; x <= last; x++)
                {
                    float paperX = PaperSize * (x + 0.5f) / width;
                    var column = columns[x];
                    float edge = Math.Min(Math.Min(paperX - row.x, row.y - paperX),
                        Math.Min(paperY - column.x, column.y - paperY));
                    if (edge <= 0) continue;
                    // Inverse basis of the tilted opening measured on the native texture.
                    float u = (255f * (paperX - 54f) - 28f * (paperY - 87f)) / 95924f;
                    float v = (372f * (paperY - 87f) + 38f * (paperX - 54f)) / 95924f;
                    var ink = Sample(panorama, sourceWidth, sourceHeight, Clamp(v), Clamp(u));
                    float rimShadow = 1f - SmoothStep(edge / RimShadowWidth);
                    // Carry the shadow of the native title plaque into the print.
                    float plaqueShadow = SmoothStep((paperX - 120f) / 36f) * SmoothStep((336f - paperX) / 32f)
                        * (1f - SmoothStep((paperY - 66f) / 24f));
                    ink = Mix(ink, ParchmentTint, 0.055f + 0.16f * rimShadow);
                    float shade = 1f - 0.28f * rimShadow - 0.22f * plaqueShadow;
                    ink = new Color32((byte)(ink.r * shade), (byte)(ink.g * shade), (byte)(ink.b * shade), ink.a);
                    int index = y * width + x;
                    float coverage = SmoothStep(edge / FeatherWidth) * ink.a / 255f;
                    parchment[index] = Mix(parchment[index], ink, coverage);
                }
            }
        }

        private static Vector2[] RoundOpening()
        {
            const int steps = 4;
            int count = Opening.Length;
            var curve = new Vector2[count * steps];
            for (int i = 0; i < count; i++)
            {
                var before = Opening[(i + count - 1) % count];
                var start = Opening[i];
                var end = Opening[(i + 1) % count];
                var after = Opening[(i + 2) % count];
                var startTangent = (end - before) * 0.5f;
                var endTangent = (after - start) * 0.5f;
                var delta = end - start;
                for (int step = 0; step < steps; step++)
                {
                    float t = step / (float)steps;
                    curve[i * steps + step] = start + t * (startTangent + t *
                        (3f * delta - 2f * startTangent - endTangent + t * (startTangent + endTangent - 2f * delta)));
                }
            }
            return curve;
        }

        private static Vector2 ApertureBounds(float position, bool horizontal)
        {
            float near = float.PositiveInfinity, far = float.NegativeInfinity;
            for (int i = 0, j = OpeningCurve.Length - 1; i < OpeningCurve.Length; j = i++)
            {
                var start = OpeningCurve[j];
                var end = OpeningCurve[i];
                float startAxis = horizontal ? start.y : start.x;
                float endAxis = horizontal ? end.y : end.x;
                if ((startAxis > position) == (endAxis > position)) continue;
                float startCross = horizontal ? start.x : start.y;
                float endCross = horizontal ? end.x : end.y;
                float crossing = startCross + (endCross - startCross) * ((position - startAxis) / (endAxis - startAxis));
                near = Math.Min(near, crossing);
                far = Math.Max(far, crossing);
            }
            return new Vector2(near, far);
        }

        // The panorama's long edges are cut to the event banner's shape. Reflect the adjacent ink
        // into those narrow transparent margins so the former illustration cannot show through.
        private static void ExtendArtEdges(Color32[] pixels, int width, int height)
        {
            for (int y = 0; y < height; y++)
            {
                int row = y * width;
                int first = 0, last = width - 1;
                while (first < width && pixels[row + first].a < 250) first++;
                if (first == width) continue;
                while (last > first && pixels[row + last].a < 250) last--;
                for (int x = 0; x < first; x++)
                    pixels[row + x] = pixels[row + Math.Min(last, 2 * first - x)];
                for (int x = last + 1; x < width; x++)
                    pixels[row + x] = pixels[row + Math.Max(first, 2 * last - x)];
            }
        }

        private static Color32 Sample(Color32[] pixels, int width, int height, float u, float v)
        {
            float x = u * (width - 1), y = v * (height - 1);
            int x0 = (int)x, y0 = (int)y;
            int x1 = Math.Min(width - 1, x0 + 1), y1 = Math.Min(height - 1, y0 + 1);
            var a = Mix(pixels[y0 * width + x0], pixels[y0 * width + x1], x - x0);
            var b = Mix(pixels[y1 * width + x0], pixels[y1 * width + x1], x - x0);
            return Mix(a, b, y - y0);
        }

        private static Color32 Mix(Color32 a, Color32 b, float mix)
        {
            return new Color32(
                (byte)(a.r + (b.r - a.r) * mix + 0.5f),
                (byte)(a.g + (b.g - a.g) * mix + 0.5f),
                (byte)(a.b + (b.b - a.b) * mix + 0.5f),
                a.a);
        }

        private static float Clamp(float value) { return Math.Max(0f, Math.Min(1f, value)); }

        private static float SmoothStep(float value)
        {
            float t = Clamp(value);
            return t * t * (3f - 2f * t);
        }

        public void Dispose()
        {
            if (paper != null && paper.sharedMaterial == printedMaterial)
            {
                paper.sharedMaterial = originalMaterial;
                paper.gameObject.SetActive(wasActive);
            }
            if (printedMaterial != null) UnityEngine.Object.Destroy(printedMaterial);
            if (printedTexture != null) UnityEngine.Object.Destroy(printedTexture);
            paper = null;
            printedMaterial = null;
            printedTexture = null;
        }
    }
}

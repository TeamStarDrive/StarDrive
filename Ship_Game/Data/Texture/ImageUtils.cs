using System;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Xna.Framework.Graphics;
using Color = Microsoft.Xna.Framework.Color;
using Rectangle = SDGraphics.Rectangle;
#pragma warning disable CA1060
#pragma warning disable CA2101

namespace Ship_Game.Data.Texture
{
    [Flags]
    public enum DDSFlags
    {
        //! Use DXT1 compression. Alpha channel will be discarded.
        Dxt1 = ( 1 << 0 ),
        //! Use DXT5 compression.
        Dxt5 = ( 1 << 1 ),
        //! Source is BGRA rather than RGBA
        SourceBGRA = ( 1 << 2 ),
        //! Source is BGRA rather than RGBA
        Dxt1BGRA = Dxt1 | SourceBGRA,
        Dxt5BGRA = Dxt5 | SourceBGRA,
    }

    // what LoadDds does with the alpha of the pixels it reads
    public enum DdsAlpha
    {
        PremultiplyIfStraight, // premultiplied, unless no pixel is brighter than its alpha
        Straight,              // kept as the file holds them, but a broken DXT5 alpha plane is forced opaque
        Premultiply,           // all premultiplied, for a file known to hold straight pixels
    }

    public static class ImageUtils
    {
        // Color is a BGRA little-endian struct
        public static Color[] DecompressDxt5(Texture2D tex)
        {
            var dxtData = new byte[tex.Width * tex.Height];
            tex.GetData(dxtData);
            return DxtReader.DecompressData(tex.Width, tex.Height, dxtData, DxtReader.PixelFormat.DXT5);
        }

        public static Color[] DecompressDxt1(Texture2D tex)
        {
            var dxtData = new byte[(tex.Width * tex.Height) / 2];
            tex.GetData(dxtData);
            return DxtReader.DecompressData(tex.Width, tex.Height, dxtData, DxtReader.PixelFormat.DXT1);
        }

        // one texel of a DXT1 image's blocks, decoded as DecompressDxt1 decodes it, but transparent black where its block marks it transparent
        public static Color Dxt1Texel(byte[] blocks, int width, int x, int y)
        {
            int block = ((y >> 2) * (width >> 2) + (x >> 2)) * 8;
            int c0 = blocks[block] | blocks[block + 1] << 8;
            int c1 = blocks[block + 2] | blocks[block + 3] << 8;
            int code = blocks[block + 4 + (y & 3)] >> ((x & 3) * 2) & 3;
            Color a = Rgb565(c0), b = Rgb565(c1);
            return code switch
            {
                0 => a,
                1 => b,
                2 => c0 > c1 ? Third(a, b) : new Color((a.R + b.R) / 2, (a.G + b.G) / 2, (a.B + b.B) / 2),
                _ => c0 > c1 ? Third(b, a) : Color.Transparent,
            };
        }

        static Color Rgb565(int c)
        {
            int r = c >> 11 & 31, g = c >> 5 & 63, b = c & 31;
            return new Color(r << 3 | r >> 2, g << 2 | g >> 4, b << 3 | b >> 2);
        }

        // two thirds of the way from b to a
        static Color Third(Color a, Color b) => new((2 * a.R + b.R + 1) / 3, (2 * a.G + b.G + 1) / 3, (2 * a.B + b.B + 1) / 3);

        static unsafe Color[] BytesToColor(byte[] pixels)
        {
            var colors = new Color[pixels.Length / 4];
            fixed (byte* pDecompressed = pixels)
            {
                byte* src = pDecompressed;
                for (int i = 0; i < colors.Length; ++i, src+=4)
                {
                    colors[i] = new Color(src[0], src[1], src[2], src[3]);
                }
            }
            return colors;
        }

        [DllImport("SDNative.dll")]
        static extern unsafe void ConvertBGRAtoRGBA(int width, int height, Color* rgbaImage);

        public static unsafe void ConvertToRGBA(int width, int height, Color[] bgraImage)
        {
            fixed (Color* pColor = bgraImage)
                ConvertBGRAtoRGBA(width, height, pColor);
        }

        [DllImport("SDNative.dll")]
        static extern unsafe void CopyBGRAtoRGBA(int width, int height, Color* src, Color* dst);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        delegate void OnImageLoaded([MarshalAs(UnmanagedType.LPArray, SizeParamIndex=1)] Color[] color,
                                    int size, int width, int height);

        [DllImport("SDNative.dll")]
        static extern IntPtr LoadPNGImage([MarshalAs(UnmanagedType.LPStr)] string filename,
                                          OnImageLoaded onLoaded);

        // Default `premultiplyAlpha=true` since Phase 3.3 (2026-05-03): MonoGame's
        // BlendState.AlphaBlend expects premul bytes, and most direct PNG callers
        // (YouLose/YouWin text panels, cursors, faction art, ad-hoc UI sprites)
        // need premul to avoid white-edge halos. PremultiplyAlpha skips a buffer
        // with no pixel brighter than its alpha (see its body), so atlas-pipeline
        // reloads of premul-baked atlas-PNG files don't double-premul.
        // Atlas sources load straight instead (an XNB's color pixels arrive premultiplied and are
        // unpremultiplied for a DDS copy); the texture cache premultiplies its DDS copies on load
        // and its PNG copies as a direct load of the source file would.
        public static Texture2D LoadPng(GraphicsDevice device, string filename, bool premultiplyAlpha = true)
        {
            Texture2D tex = null;
            void OnLoaded(Color[] color, int size, int width, int height)
            {
                if (premultiplyAlpha)
                    PremultiplyAlpha(color, size);
                tex = new Texture2D(device, width, height, false, SurfaceFormat.Color);
                tex.SetData(color);
            }

            IntPtr error = LoadPNGImage(filename, OnLoaded);
            if (error != IntPtr.Zero)
            {
                string message = Marshal.PtrToStringAnsi(error);
                throw new Exception($"Load PNG {filename} failed: {message}");
            }
            return tex;
        }

        public static Color[] LoadPngPixels(string filename, out int width, out int height)
        {
            Color[] pixels = null;
            int loadedWidth = 0, loadedHeight = 0;
            void OnLoaded(Color[] color, int size, int w, int h)
            {
                pixels = color;
                loadedWidth = w;
                loadedHeight = h;
            }

            IntPtr error = LoadPNGImage(filename, OnLoaded);
            if (error != IntPtr.Zero)
            {
                string message = Marshal.PtrToStringAnsi(error);
                throw new Exception($"Load PNG {filename} failed: {message}");
            }
            width = loadedWidth;
            height = loadedHeight;
            return pixels;
        }

        public static Texture2D LoadDds(GraphicsDevice device, string filename, bool keepDxt1 = false,
                                        DdsAlpha alpha = DdsAlpha.PremultiplyIfStraight)
        {
            using FileStream fs = File.OpenRead(filename);
            DxtReader dds;
            try
            {
                dds = new DxtReader(fs, keepDxt1);
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                throw new Exception($"Load DDS {filename} failed: {e.Message}", e);
            }
            if (dds.MissingBytes > 0)
                Log.Warning($"LoadDds '{filename}': the file is {dds.MissingBytes} bytes short of its image, which loads blank there");
            // the GPU decodes each DXT1 texel as the decoding and premultiplying below do: opaque, or transparent black
            if (dds.Dxt1Blocks != null)
            {
                var dxt1 = new Texture2D(device, dds.Width, dds.Height, false, SurfaceFormat.Dxt1);
                dxt1.SetData(dds.Dxt1Blocks, 0, dds.Dxt1BaseLevelSize);
                return dxt1;
            }
            if (dds.DecodedImage.Length == 0 || dds.Width == 0 || dds.Height == 0)
                throw new Exception($"Load DDS {filename} failed: DxtReader produced no pixels");
            // DxtReader's internal buffer is over-sized; trim to base-level pixel count.
            int pixelCount = dds.Width * dds.Height;
            if (dds.DecodedImage.Length < pixelCount)
                throw new Exception($"Load DDS {filename} failed: decoded {dds.DecodedImage.Length} pixels, need {pixelCount}");
            // Broken alpha-plane detection: scan for the legacy XNA-3.1 mesh-
            // exporter trap where the FBX writer stuffed TransparencyFactor
            // directly into the texture's alpha plane without inversion (see
            // SunBurnStubs.SetTransparencyModeAndMap). Result: a DXT5 with
            // alpha=0 everywhere but valid RGB. PremultiplyAlpha would zero
            // the RGB; the hull then renders pure black with only the
            // additive glow pass visible. If every pixel has alpha=0 but
            // some pixel has non-zero RGB, treat as opaque — a texture with
            // alpha=0 everywhere can't be a legitimate alpha-blend source
            // (it would render fully transparent), so there's no false-
            // positive risk.
            // Gated on DXT5: DXT1's 1-bit-alpha mode legitimately decodes
            // "transparent black" placeholder pixels with A=0 (e.g. the
            // 4x4 blank.dds stub) — those don't need rescuing, and forcing
            // them opaque would change their semantics.
            // a texture cache file is not rescued: its source's load rescued a broken plane, though an XNB's DXT5 blocks are copied as they are
            if (alpha != DdsAlpha.Premultiply && dds.Format == DxtReader.PixelFormat.DXT5
                && HasBrokenAlphaPlane(dds.DecodedImage, pixelCount))
            {
                for (int i = 0; i < pixelCount; ++i)
                    dds.DecodedImage[i].A = 255;
                Log.Warning($"LoadDds '{filename}': broken alpha plane (A=0 everywhere); forcing opaque");
            }
            else if (alpha == DdsAlpha.Premultiply)
            {
                MultiplyAlpha(dds.DecodedImage, pixelCount);
            }
            else if (alpha == DdsAlpha.PremultiplyIfStraight)
            {
                // Pre-multiply RGB by alpha. DxtReader produces non-premultiplied
                // data, but MonoGame's SpriteBatch default (BlendState.AlphaBlend)
                // is premultiplied. Without this, A=0 pixels keep their RGB and
                // the AlphaBlend blend formula (result.rgb = src.rgb +
                // dest.rgb*(1-src.a)) saturates to white wherever the source is
                // bright-and-transparent (e.g. Bridge.dds viewport area, which is
                // R=255 G=255 B=255 A=0 in the source DDS). XNA 3.1's
                // Texture2D.FromFile / MonoGame's Texture2D.FromStream both
                // pre-multiply on PNG load; this function (added in §2.3) needs
                // to match that contract.
                PremultiplyAlpha(dds.DecodedImage, pixelCount);
            }
            var tex = new Texture2D(device, dds.Width, dds.Height, false, SurfaceFormat.Color);
            tex.SetData(dds.DecodedImage, 0, pixelCount);
            return tex;
        }

        // Detect the broken-plane signature: every pixel A=0 but at least one
        // pixel has non-zero RGB.
        static bool HasBrokenAlphaPlane(Color[] pixels, int count)
        {
            bool anyRgb = false;
            for (int i = 0; i < count; ++i)
            {
                Color c = pixels[i];
                if (c.A != 0) return false; // legitimate alpha somewhere → not broken
                if ((c.R | c.G | c.B) != 0) anyRgb = true;
            }
            return anyRgb;
        }

        // In-place premultiply that leaves alone a buffer which already looks premultiplied.
        //
        // The heuristic skip lets callers that may receive already-premul data (a PNG
        // texture cache file, a PNG atlas packed from premultiplied textures) leave it
        // as it is. The heuristic mirrors Xna31Compat.PremultiplyAlphaIfNeeded /
        // Primitives2D.ToPremulIfNeeded: a pixel with RGB > A on any channel proves
        // the buffer is non-premul; if no such pixel exists the buffer is consistent
        // with premultiplied or fully-opaque data and is left untouched.
        public static void PremultiplyAlpha(Color[] pixels, int count)
        {
            // Heuristic short-circuit: scan for proof of non-premul. Returns on the
            // first non-premul pixel — already-premul buffers pay an O(N) scan with
            // no writes, which is fine at load time.
            bool needsPremul = false;
            for (int i = 0; i < count; ++i)
            {
                Color c = pixels[i];
                if (c.R > c.A || c.G > c.A || c.B > c.A)
                {
                    needsPremul = true;
                    break;
                }
            }
            if (!needsPremul)
                return;

            MultiplyAlpha(pixels, count);
        }

        // premultiplies every pixel, for pixels known to be straight
        public static void MultiplyAlpha(Color[] pixels, int count)
        {
            for (int i = 0; i < count; ++i)
            {
                Color c = pixels[i];
                if (c.A == 255) continue; // opaque: no change
                pixels[i] = new Color((byte)((c.R * c.A) / 255),
                                      (byte)((c.G * c.A) / 255),
                                      (byte)((c.B * c.A) / 255),
                                      c.A);
            }
        }

        // undoes a premultiply as closely as the rounding allows; a fully transparent pixel stays black
        public static void UnpremultiplyAlpha(Color[] pixels, int count)
        {
            for (int i = 0; i < count; ++i)
            {
                Color c = pixels[i];
                if (c.A == 255 || c.A == 0) continue;
                int half = c.A / 2;
                pixels[i] = new Color((byte)Math.Min(255, (c.R * 255 + half) / c.A),
                                      (byte)Math.Min(255, (c.G * 255 + half) / c.A),
                                      (byte)Math.Min(255, (c.B * 255 + half) / c.A),
                                      c.A);
            }
        }

        [DllImport("SDNative.dll")]
        static extern unsafe IntPtr SaveImageAsPNG(
            [MarshalAs(UnmanagedType.LPStr)] string filename, int width, int height, Color* rgbaImage);

        public static unsafe void SaveAsPng(string filename, int width, int height, Color[] rgbaImage)
        {
            fixed (Color* pColor = rgbaImage)
            {
                IntPtr error = SaveImageAsPNG(filename, width, height, pColor);
                if (error != IntPtr.Zero)
                {
                    string message = Marshal.PtrToStringAnsi(error);
                    Log.Error($"Save PNG {filename} failed: {message}");
                }
            }
        }


        [DllImport("SDNative.dll")]
        static extern unsafe IntPtr SaveImageAsDDS(
            [MarshalAs(UnmanagedType.LPStr)] string filename, int width, int height, Color* rgbaImage, DDSFlags flags);

        public static unsafe void ConvertToDDS(string filename, int width, int height, Color[] rgbaImage, DDSFlags flags)
        {
            if (width == 0 || height == 0)
                throw new ArgumentException($"DDS Width/Height cannot be zero: {width}x{height}");

            fixed (Color* pColor = rgbaImage)
            {
                IntPtr error = SaveImageAsDDS(filename, width, height, pColor, flags);
                if (error != IntPtr.Zero)
                {
                    string message = Marshal.PtrToStringAnsi(error);
                    Log.Error($"Save DDS {filename} failed: {message}");
                }
            }
        }

        // Write a DDS file containing already-compressed DXT1 or DXT5 blocks.
        // Used to round-trip an in-memory compressed Texture2D back to disk
        // without re-encoding. MonoGame removed XNA 3.1's
        // Texture2D.Save(path, ImageFileFormat.Dds); without this writer the
        // fallback was Texture2D.SaveAsPng (decode DXT -> RGBA -> PNG-encode),
        // ~300ms per nopack texture. This path is sub-millisecond per file.
        // DDS spec: https://learn.microsoft.com/en-us/windows/win32/direct3ddds/dds-header
        public static void WriteCompressedDds(string filename, int width, int height,
                                              byte[] blocks, bool isDxt5)
        {
            if (width == 0 || height == 0)
                throw new ArgumentException($"DDS Width/Height cannot be zero: {width}x{height}");

            int blockBytes = isDxt5 ? 16 : 8;
            int blocksWide = Math.Max(1, (width + 3) / 4);
            int blocksHigh = Math.Max(1, (height + 3) / 4);
            int linearSize = blocksWide * blocksHigh * blockBytes;
            if (blocks.Length < linearSize)
                throw new ArgumentException(
                    $"DDS block buffer too small for {width}x{height} {(isDxt5 ? "DXT5" : "DXT1")}: have {blocks.Length}, need {linearSize}");

            const uint MAGIC            = 0x20534444; // 'DDS '
            const uint DDSD_CAPS        = 0x1;
            const uint DDSD_HEIGHT      = 0x2;
            const uint DDSD_WIDTH       = 0x4;
            const uint DDSD_PIXELFORMAT = 0x1000;
            const uint DDSD_LINEARSIZE  = 0x80000;
            const uint DDPF_FOURCC      = 0x4;
            const uint DDSCAPS_TEXTURE  = 0x1000;
            const uint FOURCC_DXT1      = 0x31545844;
            const uint FOURCC_DXT5      = 0x35545844;

            uint flags  = DDSD_CAPS | DDSD_HEIGHT | DDSD_WIDTH | DDSD_PIXELFORMAT | DDSD_LINEARSIZE;
            uint fourCC = isDxt5 ? FOURCC_DXT5 : FOURCC_DXT1;

            using FileStream fs = File.Create(filename);
            using BinaryWriter bw = new(fs);

            bw.Write(MAGIC);

            // DDS_HEADER (124 bytes)
            bw.Write(124u);             // dwSize
            bw.Write(flags);            // dwFlags
            bw.Write((uint)height);     // dwHeight
            bw.Write((uint)width);      // dwWidth
            bw.Write((uint)linearSize); // dwPitchOrLinearSize
            bw.Write(0u);               // dwDepth
            bw.Write(0u);               // dwMipMapCount
            for (int i = 0; i < 11; ++i)
                bw.Write(0u);           // dwReserved1[11]

            // DDS_PIXELFORMAT (32 bytes)
            bw.Write(32u);              // dwSize
            bw.Write(DDPF_FOURCC);      // dwFlags
            bw.Write(fourCC);           // dwFourCC
            bw.Write(0u);               // dwRGBBitCount
            bw.Write(0u);               // dwRBitMask
            bw.Write(0u);               // dwGBitMask
            bw.Write(0u);               // dwBBitMask
            bw.Write(0u);               // dwABitMask

            // Caps + reserved
            bw.Write(DDSCAPS_TEXTURE);  // dwCaps
            bw.Write(0u);               // dwCaps2
            bw.Write(0u);               // dwCaps3
            bw.Write(0u);               // dwCaps4
            bw.Write(0u);               // dwReserved2

            // Compressed blocks
            bw.Write(blocks, 0, linearSize);
        }


        // Phase 2.3: managed replacement for SDNative's CopyPixelsPadded. The native
        // version takes Image-by-value structs (dst, src) which use the x86 stack-passing
        // ABI; in x64 the ABI passes 16-byte structs by hidden pointer in RCX, so the
        // C#→C++ argument shape no longer matches and the C++ side dereferences pixel
        // data as a struct pointer (AccessViolationException). Atlas-build-time only,
        // perf cost negligible. Same semantics as the C++ version: copy src rect to
        // dst[x,y] PLUS replicate edge pixels into a 1-pixel padding gutter so atlas
        // sampling at rect boundaries doesn't bleed.
        public static void CopyPixelsWithPadding(Color[] dst, int dstWidth, int dstHeight,
                                                 int x, int y, Color[] src, int w, int h)
        {
            // Main rect: src(0..w, 0..h) -> dst(x..x+w, y..y+h)
            for (int sy = 0; sy < h; ++sy)
                Array.Copy(src, sy * w, dst, (y + sy) * dstWidth + x, w);

            // 1px padding gutter (replicates edge pixels of src into a border around the dst rect).
            bool padTop    = y > 0;
            bool padBottom = (y + h) < dstHeight;
            bool padLeft   = x > 0;
            bool padRight  = (x + w) < dstWidth;

            if (padTop)    Array.Copy(src, 0,           dst, (y - 1) * dstWidth + x, w);
            if (padBottom) Array.Copy(src, (h - 1) * w, dst, (y + h) * dstWidth + x, w);
            if (padLeft)
                for (int sy = 0; sy < h; ++sy)
                    dst[(y + sy) * dstWidth + (x - 1)] = src[sy * w];
            if (padRight)
                for (int sy = 0; sy < h; ++sy)
                    dst[(y + sy) * dstWidth + (x + w)] = src[sy * w + (w - 1)];

            // 4 corner pixels
            if (padTop    && padLeft)  dst[(y - 1) * dstWidth + (x - 1)] = src[0];
            if (padTop    && padRight) dst[(y - 1) * dstWidth + (x + w)] = src[w - 1];
            if (padBottom && padLeft)  dst[(y + h) * dstWidth + (x - 1)] = src[(h - 1) * w];
            if (padBottom && padRight) dst[(y + h) * dstWidth + (x + w)] = src[(h - 1) * w + (w - 1)];
        }

        // Fills pixels with an uniform color. Managed replacement for SDNative's
        // FillPixels (same x64-ABI bug as CopyPixelsPadded). Bounds-clamped per the
        // C++ semantics (endX/endY clamp to dst dimensions).
        public static void FillPixels(Color[] dst, int dstWidth, int dstHeight,
                                      int x, int y, Color color, int w, int h)
        {
            int endX = Math.Min(x + w - 1, dstWidth  - 1);
            int endY = Math.Min(y + h - 1, dstHeight - 1);
            for (int iy = y; iy <= endY; ++iy)
                for (int ix = x; ix <= endX; ++ix)
                    dst[iy * dstWidth + ix] = color;
        }

        // Draws a hollow rectangle (purely for debugging)
        public static void DrawRectangle(Color[] image, int width, int height, Rectangle r, Color color)
        {
            if (r.Height == 0) { Log.Error("DrawRectangle r.Height cannot be 0"); return; }
            if (r.Width == 0)  { Log.Error("DrawRectangle r.Width  cannot be 0"); return; }

            int x = r.X;
            int y = r.Y;
            int endX = x + (r.Width - 1);
            if (endX >= width) endX = width - 1;
            int endY = y + (r.Height - 1);
            if (endY >= height) endY = height - 1;

            for (int ix = x; ix <= endX; ++ix) // top and bottom ----
            {
                image[(y * width) + ix] = color;
                image[(endY * width) + ix] = color;
            }
            for (int iy = y; iy <= endY; ++iy) // | left and right |
            {
                image[(iy * width) + x] = color;
                image[(iy * width) + endX] = color;
            }
        }

        // @return TRUE if image has at least 1 transparent pixel (A != 255).
        // Phase 2.3: managed replacement for SDNative's HasTransparentPixels (same
        // x64-ABI bug as CopyPixelsPadded — Image-by-value mismatch with C# pointer
        // signature). Atlas-build-time path; perf cost negligible.
        public static bool HasTransparentPixels(Color[] img, int width, int height)
        {
            int n = Math.Min(img.Length, width * height);
            for (int i = 0; i < n; ++i)
                if (img[i].A != 255) return true;
            return false;
        }

        /// <summary>
        /// Converts the supplied 32-bit BGRA map into a non-multiplied OR pre-multiplied alpha map,
        /// from RGB Luminosity: A = (B + G + R)/3
        /// </summary>
        /// <param name="toPreMultipliedAlpha">If true, pixel=[A,A,A,A] if false, pixel=[255,255,255,A]</param>
        public static unsafe void ConvertToAlphaMap(Texture2D rgbMap, bool toPreMultipliedAlpha)
        {
            if (rgbMap.Format == SurfaceFormat.Color)
            {
                int numPixels = rgbMap.Width * rgbMap.Height * 4;
                var pixels = new byte[numPixels];
                rgbMap.GetData(pixels);

                fixed (byte* pPixels = pixels)
                {
                    if (toPreMultipliedAlpha)
                    {
                        for (int i = 0; i < numPixels; i += 4)
                        {
                            byte* pixel = pPixels + i; // note: XNA uses BGR
                            byte b = pixel[0];
                            byte g = pixel[1];
                            byte r = pixel[2];
                            byte a = (byte)((b + g + r) / 3);
                            pixel[0] = a; // B := A
                            pixel[1] = a; // G := A
                            pixel[2] = a; // R := A
                            pixel[3] = a; // A := A
                        }
                    }
                    else
                    {
                        for (int i = 0; i < numPixels; i += 4)
                        {
                            byte* pixel = pPixels + i; // note: XNA uses BGR
                            byte b = pixel[0];
                            byte g = pixel[1];
                            byte r = pixel[2];
                            byte a = (byte)((b + g + r) / 3);
                            pixel[0] = 255;
                            pixel[1] = 255;
                            pixel[2] = 255;
                            pixel[3] = a; // A := A
                        }
                    }
                }

                rgbMap.SetData(pixels);
            }
            else
            {
                throw new Exception("ConvertRGBToRGBAlphaMap failed: Texture is not an RGB Color texture");
            }
        }
    }
}

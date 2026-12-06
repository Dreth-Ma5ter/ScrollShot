using System;
using System.Linq;
using ScrollShot.Engine;
using ScrollShot.Themes;

class Program
{
    static PixelBuffer MakeRichDocument(int w, int h)
    {
        byte[] buf = new byte[w * h * 4];
        for (int y = 0; y < h; y++)
        {
            byte bgR = (byte)(240 - (y * 30 / h));
            byte bgG = (byte)(242 - (y * 20 / h));
            byte bgB = (byte)(248 - (y * 10 / h));
            bool isCardBand = (y % 180) >= 20 && (y % 180) < 140;
            bool isTextLine = isCardBand && ((y % 24) >= 6 && (y % 24) < 14);

            for (int x = 0; x < w; x++)
            {
                int idx = (y * w + x) * 4;
                byte r = bgR, g = bgG, b = bgB;

                if (isCardBand && x >= 40 && x < w - 50)
                {
                    r = 255; g = 255; b = 255;
                    if (isTextLine && x >= 70 && x < w - 90 && ((x + y * 3) % 7 < 4))
                    {
                        r = (byte)(30 + (y % 90));
                        g = (byte)(40 + ((x * 5) % 120));
                        b = (byte)(80 + ((y * 7) % 150));
                    }
                }

                if (x >= 12 && x < 32)
                {
                    r = (byte)((y * 3) % 256);
                    g = (byte)((y * 7 + 50) % 256);
                    b = (byte)((y * 11 + 120) % 256);
                }

                buf[idx] = b;
                buf[idx + 1] = g;
                buf[idx + 2] = r;
                buf[idx + 3] = 255;
            }
        }
        return new PixelBuffer(w, h, buf);
    }

    static PixelBuffer SliceFrame(PixelBuffer doc, int scrollY, int viewH, int stickyTop, int stickyBottom, int scrollbarThumbY)
    {
        int w = doc.Width;
        byte[] frame = new byte[w * viewH * 4];
        int stride = doc.Stride;

        for (int y = stickyTop; y < viewH - stickyBottom; y++)
        {
            int srcY = scrollY + (y - stickyTop);
            Buffer.BlockCopy(doc.Bgra, srcY * stride, frame, y * stride, stride);
        }

        for (int y = 0; y < stickyTop; y++)
        {
            for (int x = 0; x < w; x++)
            {
                int idx = (y * w + x) * 4;
                bool isLogo = x >= 20 && x < 160 && y >= 15 && y < 45;
                frame[idx] = isLogo ? (byte)255 : (byte)45;
                frame[idx + 1] = isLogo ? (byte)90 : (byte)25;
                frame[idx + 2] = isLogo ? (byte)180 : (byte)30;
                frame[idx + 3] = 255;
            }
        }

        for (int y = viewH - stickyBottom; y < viewH; y++)
        {
            for (int x = 0; x < w; x++)
            {
                int idx = (y * w + x) * 4;
                bool isText = x >= 30 && x < 240;
                frame[idx] = isText ? (byte)220 : (byte)24;
                frame[idx + 1] = isText ? (byte)220 : (byte)20;
                frame[idx + 2] = isText ? (byte)220 : (byte)26;
                frame[idx + 3] = 255;
            }
        }

        for (int y = stickyTop; y < viewH - stickyBottom; y++)
        {
            bool inThumb = y >= scrollbarThumbY && y < scrollbarThumbY + 80;
            for (int x = w - 16; x < w; x++)
            {
                int idx = (y * w + x) * 4;
                byte c = inThumb ? (byte)120 : (byte)230;
                frame[idx] = c; frame[idx + 1] = c; frame[idx + 2] = c; frame[idx + 3] = 255;
            }
        }

        return new PixelBuffer(w, viewH, frame);
    }

    static void Main()
    {
        // Test 1: Sticky Header + Footer + Scrollbar
        {
            int w = 800, viewH = 700, stickyTop = 60, stickyBottom = 40;
            int bodyViewH = viewH - stickyTop - stickyBottom;
            int docH = 2150;
            PixelBuffer doc = MakeRichDocument(w, docH);

            ImageStitcher stitcher = new ImageStitcher();
            int[] scrollPositions = { 0, 260, 580, 810, 1140, 1420, 1550, 1550 };
            bool sawDuplicate = false;

            foreach (int sy in scrollPositions)
            {
                int thumbY = stickyTop + (sy * (bodyViewH - 80)) / (docH - bodyViewH);
                PixelBuffer frame = SliceFrame(doc, sy, viewH, stickyTop, stickyBottom, thumbY);
                bool dup;
                bool added = stitcher.TryAddFrame(frame, out dup);
                if (dup) sawDuplicate = true;
                Console.WriteLine(string.Format("[Sticky Test] scrollY={0} added={1} dup={2} frames={3}", sy, added, dup, stitcher.FrameCount));
            }

            StitchResult res = stitcher.BuildFinalImage();
            int expectedTotalH = stickyTop + docH + stickyBottom;
            Console.WriteLine(string.Format("[Sticky Test] Final={0}x{1} (expected {2}x{3}), stickyTop={4}, stickyBottom={5}, unmatched={6}, dupDetected={7}",
                res.Image.Width, res.Image.Height, w, expectedTotalH, res.StickyHeaderHeight, res.StickyFooterHeight, res.UnmatchedJumps, sawDuplicate));

            if (!sawDuplicate) throw new Exception("Failed to detect duplicate frame at scroll bottom!");
            if (res.StickyHeaderHeight != stickyTop) throw new Exception("Sticky top mismatch");
            if (res.StickyFooterHeight != stickyBottom) throw new Exception("Sticky bottom mismatch");
            if (res.UnmatchedJumps != 0) throw new Exception("Unexpected unmatched jumps");
            if (res.Image.Height != expectedTotalH) throw new Exception("Height mismatch");

            int mismatches = 0;
            for (int y = 0; y < docH; y++)
            {
                int outY = stickyTop + y;
                for (int x = 0; x < w - 18; x++)
                {
                    int si = (y * w + x) * 4;
                    int oi = (outY * w + x) * 4;
                    if (doc.Bgra[si] != res.Image.Bgra[oi] ||
                        doc.Bgra[si + 1] != res.Image.Bgra[oi + 1] ||
                        doc.Bgra[si + 2] != res.Image.Bgra[oi + 2])
                    {
                        mismatches++;
                    }
                }
            }
            Console.WriteLine("[Sticky Test] Pixel mismatches in stitched body: " + mismatches);
            if (mismatches != 0) throw new Exception("Found pixel mismatches!");
        }

        // Test 2: Plain document
        {
            int w = 720, viewH = 600, docH = 1650;
            PixelBuffer doc = MakeRichDocument(w, docH);
            ImageStitcher stitcher = new ImageStitcher();
            int[] scrollPositions = { 0, 290, 610, 920, 1050 };

            foreach (int sy in scrollPositions)
            {
                PixelBuffer frame = SliceFrame(doc, sy, viewH, 0, 0, 40 + sy / 4);
                bool unused;
                stitcher.TryAddFrame(frame, out unused);
            }

            StitchResult res = stitcher.BuildFinalImage();
            Console.WriteLine(string.Format("[Plain Test] Final={0}x{1} (expected {2}x{3}), stickyTop={4}, stickyBottom={5}, unmatched={6}",
                res.Image.Width, res.Image.Height, w, docH, res.StickyHeaderHeight, res.StickyFooterHeight, res.UnmatchedJumps));
            if (res.Image.Height != docH || res.StickyHeaderHeight != 0 || res.StickyFooterHeight != 0 || res.UnmatchedJumps != 0)
                throw new Exception("Plain document stitch mismatch!");
        }

        // Test 3: Themes
        string[] expectedThemes = { "GTA 6", "GTA V", "Fallout", "RDR2", "Dark", "Light" };
        foreach (string name in expectedThemes)
        {
            if (!ThemeManager.Themes.Any(t => t.Name == name))
                throw new Exception("Missing theme: " + name);
        }
        Console.WriteLine("[Theme Test] All 6 themes verified: " + string.Join(", ", ThemeManager.Themes.Select(t => t.Name)));

        // Test 4: Window border + floating side-tab seam regression test
        // Ensures 1px top/bottom window borders never bake horizontal lines into internal seams!
        {
            int w = 900, viewH = 650, docH = 1900;
            PixelBuffer doc = MakeRichDocument(w, docH);
            ImageStitcher stitcher = new ImageStitcher();
            int[] scrollPositions = { 0, 260, 520, 790, 1080, 1250 };

            foreach (int sy in scrollPositions)
            {
                PixelBuffer frame = SliceFrame(doc, sy, viewH, 0, 0, 40 + sy / 5);
                // Paint a 2px bright-red window border at top & bottom of every frame,
                // plus a 32px floating tab on the right side (x = w - 34 .. w - 1)
                for (int x = 0; x < w; x++)
                {
                    for (int by = 0; by < 2; by++)
                    {
                        int topIdx = (by * w + x) * 4;
                        int botIdx = ((viewH - 1 - by) * w + x) * 4;
                        frame.Bgra[topIdx] = 0; frame.Bgra[topIdx + 1] = 0; frame.Bgra[topIdx + 2] = 255;
                        frame.Bgra[botIdx] = 0; frame.Bgra[botIdx + 1] = 0; frame.Bgra[botIdx + 2] = 255;
                    }
                }
                for (int y = 260; y < 340; y++)
                {
                    for (int x = w - 34; x < w; x++)
                    {
                        int idx = (y * w + x) * 4;
                        frame.Bgra[idx] = 220; frame.Bgra[idx + 1] = 120; frame.Bgra[idx + 2] = 190;
                    }
                }
                bool unused;
                stitcher.TryAddFrame(frame, out unused);
            }

            StitchResult res = stitcher.BuildFinalImage();
            int internalRedLines = 0;
            for (int y = 10; y < res.Image.Height - 10; y++)
            {
                int idx = (y * w + 100) * 4;
                if (res.Image.Bgra[idx] == 0 && res.Image.Bgra[idx + 1] == 0 && res.Image.Bgra[idx + 2] == 255)
                    internalRedLines++;
            }
            Console.WriteLine(string.Format("[Seam Regression Test] Final={0}x{1}, unmatched={2}, internalBorderLines={3}",
                res.Image.Width, res.Image.Height, res.UnmatchedJumps, internalRedLines));
            if (res.Image.Height != docH || res.UnmatchedJumps != 0 || internalRedLines != 0)
                throw new Exception("Internal seam border line leaked into stitched output!");
        }

        // Test 5: Hotkeys
        HotkeyBinding reg = CaptureSettings.DefaultRegionHotkey();
        HotkeyBinding win = CaptureSettings.DefaultWindowHotkey();
        HotkeyBinding stop = CaptureSettings.DefaultStopHotkey();
        if (reg.FormatDisplay() != "Ctrl+Shift+S") throw new Exception("Unexpected region hotkey");
        if (win.FormatDisplay() != "Ctrl+Shift+W") throw new Exception("Unexpected window hotkey");
        if (stop.FormatDisplay() != "Esc") throw new Exception("Unexpected stop hotkey");
        HotkeyBinding disabled = new HotkeyBinding(0, 0);
        if (disabled.IsEnabled || disabled.FormatDisplay() != "None") throw new Exception("Disabled hotkey check failed!");
        Console.WriteLine(string.Format("[Hotkey Test] Verified: Region={0}, Window={1}, Stop={2}",
            reg.FormatDisplay(), win.FormatDisplay(), stop.FormatDisplay()));

        Console.WriteLine("ALL TESTS PASSED!");
    }
}

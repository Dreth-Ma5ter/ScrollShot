using System;
using System.Threading;
using System.Threading.Tasks;
using ScrollShot.Native;

namespace ScrollShot.Engine
{
    public sealed class CaptureProgress
    {
        public int FrameCount { get; private set; }
        public int TotalHeight { get; private set; }
        public string Status { get; private set; }

        public CaptureProgress(int frameCount, int totalHeight, string status)
        {
            FrameCount = frameCount;
            TotalHeight = totalHeight;
            Status = status;
        }
    }

    public sealed class CaptureSession
    {
        private readonly ScreenRect _region;
        private readonly IntPtr _targetHwnd;
        private readonly CaptureSettings _settings;

        public CaptureSession(ScreenRect region, IntPtr targetHwnd, CaptureSettings settings)
        {
            _region = region;
            _targetHwnd = targetHwnd;
            _settings = settings;
        }

        public async Task<StitchResult> RunAsync(
            IProgress<CaptureProgress> progress,
            CancellationToken cancellationToken)
        {
            if (_targetHwnd != IntPtr.Zero)
            {
                Win32.BringWindowToFront(_targetHwnd);
                await Task.Delay(180, cancellationToken);
            }

            if (_settings.StartDelaySeconds > 0)
            {
                for (int s = _settings.StartDelaySeconds; s > 0; s--)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    progress.Report(new CaptureProgress(0, 0, string.Format("Starting in {0}s...", s)));
                    await Task.Delay(1000, cancellationToken);
                }
            }

            int cursorX = _region.X + _region.Width / 2;
            int cursorY = _region.Y + _region.Height / 2;
            Win32.MoveCursor(cursorX, cursorY);
            await Task.Delay(80, cancellationToken);

            if (_settings.ScrollToTopFirst)
            {
                progress.Report(new CaptureProgress(0, 0, "Scrolling to top..."));
                await ScrollToTopAsync(cursorX, cursorY, cancellationToken);
            }

            ImageStitcher stitcher = new ImageStitcher();
            int notches, settleMs;
            GetScrollParameters(_settings.ScrollSpeed, out notches, out settleMs);

            PixelBuffer first = Win32.CaptureScreenRect(_region);
            bool dummyDup;
            stitcher.TryAddFrame(first, out dummyDup);
            progress.Report(new CaptureProgress(1, first.Height, "Capturing..."));

            int consecutiveDuplicates = 0;

            for (int step = 1; step < _settings.MaxFrames; step++)
            {
                if (cancellationToken.IsCancellationRequested)
                    break;

                Win32.MoveCursor(cursorX, cursorY);

                if (_settings.ScrollInput == ScrollInputMode.PageDown)
                    Win32.SendKeyPress(Win32.VK_NEXT);
                else
                    Win32.SendScrollWheel(-120 * notches);

                try
                {
                    await Task.Delay(settleMs, cancellationToken);
                }
                catch (OperationCanceledException)
                {
                    break;
                }

                PixelBuffer frame = await CaptureStableFrameAsync(cancellationToken);
                if (frame == null) break;

                bool isDuplicate;
                bool added = stitcher.TryAddFrame(frame, out isDuplicate);

                if (!added && isDuplicate)
                {
                    consecutiveDuplicates++;
                    if (consecutiveDuplicates == 1)
                    {
                        try
                        {
                            await Task.Delay(180, cancellationToken);
                        }
                        catch (OperationCanceledException)
                        {
                            break;
                        }

                        PixelBuffer retryFrame = Win32.CaptureScreenRect(_region);
                        added = stitcher.TryAddFrame(retryFrame, out isDuplicate);
                        if (!added && isDuplicate)
                        {
                            progress.Report(new CaptureProgress(stitcher.FrameCount, stitcher.TotalHeight, "Bottom reached. Stitching..."));
                            break;
                        }
                        consecutiveDuplicates = 0;
                    }
                    else
                    {
                        break;
                    }
                }
                else
                {
                    consecutiveDuplicates = 0;
                }

                progress.Report(new CaptureProgress(stitcher.FrameCount, stitcher.TotalHeight, "Scrolling & capturing..."));
            }

            progress.Report(new CaptureProgress(stitcher.FrameCount, stitcher.TotalHeight, "Finalizing stitch..."));
            return await Task.Run(() => stitcher.BuildFinalImage());
        }

        private async Task<PixelBuffer> CaptureStableFrameAsync(CancellationToken ct)
        {
            PixelBuffer prev = Win32.CaptureScreenRect(_region);
            for (int i = 0; i < 4; i++)
            {
                try
                {
                    await Task.Delay(65, ct);
                }
                catch (OperationCanceledException)
                {
                    return prev;
                }

                PixelBuffer next = Win32.CaptureScreenRect(_region);
                if (ImageStitcher.AreFramesEqual(prev, next))
                    return next;
                prev = next;
            }
            return prev;
        }

        private async Task ScrollToTopAsync(int cursorX, int cursorY, CancellationToken ct)
        {
            PixelBuffer prev = Win32.CaptureScreenRect(_region);
            for (int i = 0; i < 14 && !ct.IsCancellationRequested; i++)
            {
                Win32.MoveCursor(cursorX, cursorY);
                Win32.SendScrollWheel(120 * 10);
                await Task.Delay(140, ct);
                PixelBuffer curr = Win32.CaptureScreenRect(_region);
                ImageStitcher test = new ImageStitcher();
                bool unused;
                test.TryAddFrame(prev, out unused);
                bool same;
                test.TryAddFrame(curr, out same);
                if (same) break;
                prev = curr;
            }
            await Task.Delay(120, ct);
        }

        private static void GetScrollParameters(ScrollSpeedPreset preset, out int notches, out int settleMs)
        {
            if (preset == ScrollSpeedPreset.Slow)
            {
                notches = 3;
                settleMs = 340;
            }
            else if (preset == ScrollSpeedPreset.Fast)
            {
                notches = 6;
                settleMs = 175;
            }
            else
            {
                notches = 4;
                settleMs = 245;
            }
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;

namespace ScrollShot.Engine
{
    public sealed class StitchResult
    {
        public PixelBuffer Image { get; set; }
        public int FrameCount { get; set; }
        public int UnmatchedJumps { get; set; }
        public int StickyHeaderHeight { get; set; }
        public int StickyFooterHeight { get; set; }
    }

    public sealed class ImageStitcher
    {
        private struct CandidateScore
        {
            public int Dy;
            public double Score;
        }

        private readonly List<byte[]> _strips = new List<byte[]>();
        private readonly List<int> _recentSteps = new List<int>();

        private PixelBuffer _firstFrame;
        private PixelBuffer _lastFrame;
        private int _width;
        private int _stickyTop;
        private int _stickyBottom;
        private int _seamMargin;
        private int _totalHeight;
        private int _frameCount;
        private int _unmatchedJumps;
        private bool _stickyFinalized;

        public int FrameCount { get { return _frameCount; } }
        public int TotalHeight { get { return _totalHeight + _seamMargin + _stickyBottom; } }

        public bool TryAddFrame(PixelBuffer frame, out bool isDuplicateOfLast)
        {
            isDuplicateOfLast = false;

            if (_firstFrame == null)
            {
                _firstFrame = frame;
                _lastFrame = frame;
                _width = frame.Width;
                _frameCount = 1;
                return true;
            }

            if (frame.Width != _width || frame.Height != _lastFrame.Height)
                return false;

            if (AreFramesIdentical(_lastFrame, frame))
            {
                isDuplicateOfLast = true;
                return false;
            }

            if (!_stickyFinalized)
            {
                DetectStickyRegions(_firstFrame, frame, out _stickyTop, out _stickyBottom);
                int activeH = _firstFrame.Height - _stickyTop - _stickyBottom;
                int minOverlap = Math.Max(28, activeH / 7);
                _seamMargin = Math.Min(24, Math.Max(4, minOverlap / 2));

                int cutY = _firstFrame.Height - _stickyBottom - _seamMargin;
                AppendSlice(_firstFrame, 0, cutY);
                _stickyFinalized = true;
            }

            int activeTop = _stickyTop;
            int activeBottom = frame.Height - _stickyBottom;
            int cutRow = activeBottom - _seamMargin;
            int expectedStep = _recentSteps.Count > 0 ? GetMedianStep() : Math.Max(40, (activeBottom - activeTop) / 2);

            bool matched;
            int dy = FindVerticalShift(_lastFrame, frame, activeTop, activeBottom, _seamMargin, expectedStep, out matched);
            if (!matched)
            {
                _unmatchedJumps++;
                dy = cutRow - activeTop;
            }
            else
            {
                _recentSteps.Add(dy);
                if (_recentSteps.Count > 12) _recentSteps.RemoveAt(0);
            }

            if (dy <= 0)
            {
                isDuplicateOfLast = true;
                return false;
            }

            // Cut inside the clean interior (seamMargin rows above activeBottom) so bottom window
            // borders, rounded corners, or status bars never bake a horizontal line into the stitch.
            int srcStartRow = Math.Max(activeTop, cutRow - dy);
            int rowsToAdd = cutRow - srcStartRow;
            if (rowsToAdd <= 0)
            {
                isDuplicateOfLast = true;
                return false;
            }

            AppendSlice(frame, srcStartRow, rowsToAdd);

            _lastFrame = frame;
            _frameCount++;
            return true;
        }

        public StitchResult BuildFinalImage()
        {
            if (_firstFrame == null)
                throw new InvalidOperationException("No frames were captured.");

            if (!_stickyFinalized)
            {
                return new StitchResult
                {
                    Image = _firstFrame,
                    FrameCount = 1,
                    UnmatchedJumps = 0,
                    StickyHeaderHeight = 0,
                    StickyFooterHeight = 0
                };
            }

            // Append remaining interior margin + sticky footer from the final frame
            if (_lastFrame != null)
            {
                int finalCutRow = _lastFrame.Height - _stickyBottom - _seamMargin;
                int remainingRows = _lastFrame.Height - finalCutRow;
                if (remainingRows > 0)
                    AppendSlice(_lastFrame, finalCutRow, remainingRows);
            }

            int stride = _width * 4;
            byte[] output = new byte[_totalHeight * stride];
            int offset = 0;

            foreach (byte[] strip in _strips)
            {
                Buffer.BlockCopy(strip, 0, output, offset, strip.Length);
                offset += strip.Length;
            }

            return new StitchResult
            {
                Image = new PixelBuffer(_width, _totalHeight, output),
                FrameCount = _frameCount,
                UnmatchedJumps = _unmatchedJumps,
                StickyHeaderHeight = _stickyTop,
                StickyFooterHeight = _stickyBottom
            };
        }

        private void AppendSlice(PixelBuffer src, int startRow, int rowCount)
        {
            if (rowCount <= 0) return;
            int stride = src.Stride;
            int byteCount = rowCount * stride;
            byte[] slice = new byte[byteCount];
            Buffer.BlockCopy(src.Bgra, startRow * stride, slice, 0, byteCount);
            _strips.Add(slice);
            _totalHeight += rowCount;
        }

        private int GetMedianStep()
        {
            int[] sorted = _recentSteps.ToArray();
            Array.Sort(sorted);
            return sorted[sorted.Length / 2];
        }

        private static void GetCompareXRange(int width, out int xStart, out int xEnd)
        {
            xStart = width > 40 ? 4 : 0;
            int rawEnd = width > 200 ? width - 38 : (width > 140 ? width - 24 : (width > 40 ? width - 4 : width));
            xEnd = Math.Max(xStart + 8, rawEnd);
        }

        public static bool AreFramesEqual(PixelBuffer a, PixelBuffer b)
        {
            if (a == null || b == null || a.Width != b.Width || a.Height != b.Height)
                return false;
            return AreFramesIdentical(a, b);
        }

        private static unsafe bool AreFramesIdentical(PixelBuffer a, PixelBuffer b)
        {
            int w = a.Width;
            int h = a.Height;
            int xStart, xEnd;
            GetCompareXRange(w, out xStart, out xEnd);
            int stride = a.Stride;

            long diffSum = 0;
            int changedPixels = 0;
            int sampledPixels = 0;

            fixed (byte* pA = a.Bgra, pB = b.Bgra)
            {
                for (int y = 2; y < h - 2; y += 2)
                {
                    byte* rowA = pA + y * stride;
                    byte* rowB = pB + y * stride;
                    for (int x = xStart; x < xEnd; x += 3)
                    {
                        int idx = x * 4;
                        int d = Math.Abs(rowA[idx] - rowB[idx])
                              + Math.Abs(rowA[idx + 1] - rowB[idx + 1])
                              + Math.Abs(rowA[idx + 2] - rowB[idx + 2]);
                        diffSum += d;
                        if (d > 18) changedPixels++;
                        sampledPixels++;
                    }
                }
            }

            if (sampledPixels == 0) return true;
            double meanDiff = diffSum / (sampledPixels * 3.0);
            double changedRatio = (double)changedPixels / sampledPixels;
            return meanDiff < 0.7 && changedRatio < 0.003;
        }

        private static unsafe void DetectStickyRegions(PixelBuffer a, PixelBuffer b, out int stickyTop, out int stickyBottom)
        {
            stickyTop = 0;
            stickyBottom = 0;

            int h = a.Height;
            int w = a.Width;
            if (h < 180) return;

            int xStart, xEnd;
            GetCompareXRange(w, out xStart, out xEnd);
            int stride = a.Stride;
            int maxTop = (int)(h * 0.32);
            int maxBottom = (int)(h * 0.25);

            fixed (byte* pA = a.Bgra, pB = b.Bgra)
            {
                int topRun = 0;
                bool topHasTexture = false;
                for (int y = 0; y < maxTop; y++)
                {
                    bool textured;
                    if (!IsRowIdenticalAndCheckTexture(pA + y * stride, pB + y * stride, xStart, xEnd, out textured))
                        break;
                    topRun++;
                    if (textured) topHasTexture = true;
                }
                if (topRun >= 16 && topHasTexture)
                    stickyTop = topRun;

                int bottomRun = 0;
                bool bottomHasTexture = false;
                for (int y = h - 1; y >= h - maxBottom && y > stickyTop + 100; y--)
                {
                    bool textured;
                    if (!IsRowIdenticalAndCheckTexture(pA + y * stride, pB + y * stride, xStart, xEnd, out textured))
                        break;
                    bottomRun++;
                    if (textured) bottomHasTexture = true;
                }
                if (bottomRun >= 12 && bottomHasTexture)
                    stickyBottom = bottomRun;
            }
        }

        private static unsafe bool IsRowIdenticalAndCheckTexture(byte* rowA, byte* rowB, int xStart, int xEnd, out bool textured)
        {
            int diffSum = 0;
            int changedCount = 0;
            int count = 0;
            int minLum = 255;
            int maxLum = 0;

            for (int x = xStart; x < xEnd; x += 2)
            {
                int idx = x * 4;
                int b0 = rowA[idx], g0 = rowA[idx + 1], r0 = rowA[idx + 2];
                int b1 = rowB[idx], g1 = rowB[idx + 1], r1 = rowB[idx + 2];

                int pxDiff = Math.Abs(b0 - b1) + Math.Abs(g0 - g1) + Math.Abs(r0 - r1);
                diffSum += pxDiff;
                if (pxDiff > 18) changedCount++;
                int lum = (r0 * 3 + g0 * 6 + b0) / 10;
                if (lum < minLum) minLum = lum;
                if (lum > maxLum) maxLum = lum;
                count++;
            }

            textured = (maxLum - minLum) > 18;
            if (count == 0) return true;
            return (diffSum / (count * 3.0)) < 1.5 && (changedCount / (double)count) < 0.01;
        }

        private static unsafe int FindVerticalShift(
            PixelBuffer prev,
            PixelBuffer curr,
            int activeTop,
            int activeBottom,
            int seamMargin,
            int expectedStep,
            out bool matched)
        {
            matched = false;
            int cleanTop = activeTop + 4;
            int cleanBottom = activeBottom - seamMargin;
            int activeH = cleanBottom - cleanTop;
            if (activeH < 60)
            {
                cleanTop = activeTop;
                cleanBottom = activeBottom;
                activeH = cleanBottom - cleanTop;
            }
            if (activeH < 60) return activeH;

            int minStep = 4;
            int minOverlap = Math.Max(28, activeH / 7);
            int maxStep = activeH - minOverlap;
            if (maxStep <= minStep) return activeH;

            int xStart, xEnd;
            GetCompareXRange(prev.Width, out xStart, out xEnd);
            const int Samples = 32;
            int[] sampleX = new int[Samples];
            int span = xEnd - xStart;
            for (int i = 0; i < Samples; i++)
            {
                sampleX[i] = xStart + (i * span) / Samples;
            }

            byte[] sigPrev = BuildRowSignatures(prev, cleanTop, activeH, sampleX);
            byte[] sigCurr = BuildRowSignatures(curr, cleanTop, activeH, sampleX);
            int sigRowLen = Samples * 3;

            CandidateScore[] candidates = new CandidateScore[maxStep - minStep + 1];
            int candIdx = 0;

            fixed (byte* pSigA = sigPrev, pSigB = sigCurr)
            {
                for (int dy = minStep; dy <= maxStep; dy++)
                {
                    int ovH = activeH - dy;
                    int probeRows = Math.Min(44, ovH);
                    long err = 0;

                    for (int k = 0; k < probeRows; k++)
                    {
                        int r = (k * (ovH - 1)) / Math.Max(1, probeRows - 1);
                        byte* rA = pSigA + (dy + r) * sigRowLen;
                        byte* rB = pSigB + r * sigRowLen;

                        int rowErr = 0;
                        for (int s = 0; s < sigRowLen; s++)
                            rowErr += Math.Abs(rA[s] - rB[s]);
                        err += rowErr;
                    }

                    double meanErr = err / (double)(probeRows * sigRowLen);
                    candidates[candIdx++] = new CandidateScore { Dy = dy, Score = meanErr };
                }
            }

            Array.Sort(candidates, delegate(CandidateScore x, CandidateScore y)
            {
                return x.Score.CompareTo(y.Score);
            });

            int bestDy = -1;
            double bestMad = double.MaxValue;
            double bestTexBonusScore = double.MaxValue;
            List<int> tested = new List<int>(10);

            for (int i = 0; i < candidates.Length && tested.Count < 10; i++)
            {
                int dy = candidates[i].Dy;
                if (tested.Any(t => Math.Abs(t - dy) <= 2)) continue;
                tested.Add(dy);

                double textureScore;
                double mad = ComputeFullOverlapMad(prev, curr, cleanTop, cleanBottom, dy, xStart, xEnd, out textureScore);
                double stepPenalty = Math.Abs(dy - expectedStep) * 0.002;
                double combined = mad + stepPenalty - Math.Min(0.4, textureScore * 0.01);

                if (mad < 11.0 && combined < bestTexBonusScore)
                {
                    bestTexBonusScore = combined;
                    bestMad = mad;
                    bestDy = dy;
                }
            }

            if (bestDy > 0 && bestMad < 11.0)
            {
                int refinedDy = bestDy;
                double refinedMad = bestMad;
                for (int delta = -2; delta <= 2; delta++)
                {
                    int d = bestDy + delta;
                    if (d < minStep || d > maxStep || d == bestDy) continue;
                    double unused;
                    double m = ComputeFullOverlapMad(prev, curr, cleanTop, cleanBottom, d, xStart, xEnd, out unused);
                    if (m < refinedMad)
                    {
                        refinedMad = m;
                        refinedDy = d;
                    }
                }

                matched = true;
                return refinedDy;
            }

            return activeH;
        }

        private static unsafe byte[] BuildRowSignatures(PixelBuffer buf, int activeTop, int activeH, int[] sampleX)
        {
            int sCount = sampleX.Length;
            byte[] sig = new byte[activeH * sCount * 3];
            int stride = buf.Stride;

            fixed (byte* pSrc = buf.Bgra, pDst = sig)
            {
                for (int r = 0; r < activeH; r++)
                {
                    byte* row = pSrc + (activeTop + r) * stride;
                    byte* dst = pDst + r * sCount * 3;
                    for (int i = 0; i < sCount; i++)
                    {
                        int px = sampleX[i] * 4;
                        dst[i * 3] = row[px];
                        dst[i * 3 + 1] = row[px + 1];
                        dst[i * 3 + 2] = row[px + 2];
                    }
                }
            }

            return sig;
        }

        private static unsafe double ComputeFullOverlapMad(
            PixelBuffer prev,
            PixelBuffer curr,
            int activeTop,
            int activeBottom,
            int dy,
            int xStart,
            int xEnd,
            out double textureScore)
        {
            int ovH = activeBottom - activeTop - dy;
            int stride = prev.Stride;
            int yStep = ovH > 300 ? 2 : 1;
            int xStep = (xEnd - xStart) > 400 ? 3 : 2;

            long err = 0;
            long tex = 0;
            long count = 0;

            fixed (byte* pA = prev.Bgra, pB = curr.Bgra)
            {
                for (int r = 0; r < ovH; r += yStep)
                {
                    byte* rowA = pA + (activeTop + dy + r) * stride;
                    byte* rowB = pB + (activeTop + r) * stride;
                    int prevLum = -1;

                    for (int x = xStart; x < xEnd; x += xStep)
                    {
                        int idx = x * 4;
                        int b0 = rowA[idx], g0 = rowA[idx + 1], r0 = rowA[idx + 2];
                        int b1 = rowB[idx], g1 = rowB[idx + 1], r1 = rowB[idx + 2];

                        err += Math.Abs(b0 - b1) + Math.Abs(g0 - g1) + Math.Abs(r0 - r1);
                        int lum = (r0 * 3 + g0 * 6 + b0) / 10;
                        if (prevLum >= 0) tex += Math.Abs(lum - prevLum);
                        prevLum = lum;
                        count++;
                    }
                }
            }

            if (count == 0)
            {
                textureScore = 0;
                return 255.0;
            }

            textureScore = tex / (double)count;
            return err / (count * 3.0);
        }
    }
}

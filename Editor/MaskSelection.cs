using System;
using System.Collections.Generic;
using UnityEngine;

namespace Yuwanovo.MaskPainter
{
    /// <summary>
    /// 选区算法：魔棒（容差 + 连续/全图 + 抗锯齿边缘）、快速选择（种子聚类 + 连续 BFS）、
    /// 钢笔多边形扫描线填充、自由套索多边形光栅化（抗锯齿 + 羽化）。
    /// 选区用 byte[width * height] 表示，值 0..255 为像素覆盖度（255=完整选中）。
    /// </summary>
    public static class MaskSelection
    {
        public static byte[] MagicWand(Color32[] colors, int width, int height, int seedX, int seedY, int tolerance, bool contiguous, bool antiAlias, out int selectedCount)
        {
            selectedCount = 0;
            if (colors == null || width <= 0 || height <= 0 || colors.Length != width * height) return null;
            seedX = Mathf.Clamp(seedX, 0, width - 1);
            seedY = Mathf.Clamp(seedY, 0, height - 1);
            int seedIndex = seedY * width + seedX;
            Color32 target = colors[seedIndex];
            int toleranceSq = tolerance * tolerance;
            var selection = new byte[width * height];

            if (contiguous)
            {
                var stack = new Stack<int>();
                selection[seedIndex] = 255;
                stack.Push(seedIndex);
                while (stack.Count > 0)
                {
                    int index = stack.Pop();
                    int x = index % width;
                    int y = index / width;
                    if (x > 0) TryVisit(index - 1, selection, colors, target, toleranceSq, stack);
                    if (x < width - 1) TryVisit(index + 1, selection, colors, target, toleranceSq, stack);
                    if (y > 0) TryVisit(index - width, selection, colors, target, toleranceSq, stack);
                    if (y < height - 1) TryVisit(index + width, selection, colors, target, toleranceSq, stack);
                }
            }
            else
            {
                for (int i = 0; i < selection.Length; i++)
                {
                    if (Similar(colors[i], target, toleranceSq)) selection[i] = 255;
                }
            }

            if (antiAlias && tolerance < 255)
            {
                selection = ApplyWandAntialias(selection, colors, width, height, target, tolerance);
            }
            selectedCount = CountSelected(selection);
            return selection;
        }

        private static void TryVisit(int index, byte[] selection, Color32[] colors, Color32 target, int toleranceSq, Stack<int> stack)
        {
            if (selection[index] != 0) return;
            if (!Similar(colors[index], target, toleranceSq)) return;
            selection[index] = 255;
            stack.Push(index);
        }

        private static int ColorDistanceSq(Color32 a, Color32 b)
        {
            int dr = a.r - b.r;
            int dg = a.g - b.g;
            int db = a.b - b.b;
            return dr * dr + dg * dg + db * db;
        }

        private static bool Similar(Color32 a, Color32 b, int toleranceSq)
        {
            int dr = a.r - b.r;
            int dg = a.g - b.g;
            int db = a.b - b.b;
            return dr * dr + dg * dg + db * db <= toleranceSq;
        }

        /// <summary>
        /// 抗锯齿只向"选区外侧、颜色刚好超出容差不多"的相邻像素加一条 1px 渐变边；
        /// 不改选区内侧像素，避免选区整体缩小或发虚（参考 photocraft 的边界抗锯齿思路）。
        /// </summary>
        private static byte[] ApplyWandAntialias(byte[] binary, Color32[] colors, int width, int height, Color32 target, int tolerance)
        {
            var result = (byte[])binary.Clone();
            int fringe = Mathf.Min(255, tolerance + 32);
            int toleranceSq = tolerance * tolerance;
            int fringeSq = fringe * fringe;
            if (fringeSq <= toleranceSq) return result;

            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    int idx = y * width + x;
                    if (binary[idx] != 0) continue;

                    bool adjacent = false;
                    for (int dy = -1; dy <= 1 && !adjacent; dy++)
                    {
                        int ny = y + dy;
                        if (ny < 0 || ny >= height) continue;
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            if (dx == 0 && dy == 0) continue;
                            int nx = x + dx;
                            if (nx < 0 || nx >= width) continue;
                            if (binary[ny * width + nx] != 0)
                            {
                                adjacent = true;
                                break;
                            }
                        }
                    }
                    if (!adjacent) continue;

                    int distanceSq = ColorDistanceSq(colors[idx], target);
                    if (distanceSq <= toleranceSq || distanceSq >= fringeSq) continue;
                    float ratio = 1f - (distanceSq - toleranceSq) / (float)(fringeSq - toleranceSq);
                    int coverage = Mathf.Clamp(Mathf.RoundToInt(ratio * 254f), 1, 254);
                    result[idx] = (byte)coverage;
                }
            }
            return result;
        }

        private const int QuickSelectMaxRepresentatives = 3;
        private const int QuickSelectSeedThreshold = 128;
        private const int QuickSelectLloydIterations = 3;
        private const int QuickSelectFringeMargin = 32;

        /// <summary>
        /// 快速选择（PS 式）：seeds 是画笔种子覆盖度（&gt;=128 视为种子）；先从种子颜色聚类出最多 3 个代表色
        /// （最远点初始化 + 3 轮 Lloyd），再从所有种子像素出发做 4 邻域连续 BFS：
        /// 邻域像素颜色与任一代表色距离 &lt;= tolerance 时纳入选区（255）并继续扩散，得到连续选区。
        /// 种子像素自身总是纳入选区（即使颜色与代表色有偏差）。autoEnhance=true 时在选区外缘 1px 加部分覆盖度
        /// （fringe = tolerance + 32，按最近代表色距离比例给 1..254；多代表色取最小距离，与魔棒抗锯齿同一思路）。
        /// 无种子/参数无效返回 null；selectedCount 为覆盖度面积（CountSelected）。
        /// </summary>
        public static byte[] QuickSelect(Color32[] colors, int width, int height, byte[] seeds, int tolerance, bool autoEnhance, out int selectedCount)
        {
            selectedCount = 0;
            if (colors == null || seeds == null || width <= 0 || height <= 0) return null;
            int total = width * height;
            if (colors.Length != total || seeds.Length != total) return null;
            tolerance = Mathf.Clamp(tolerance, 0, 255);

            // 1) 收集种子像素（索引只分配一次）并求种子均值。
            int seedCount = 0;
            for (int i = 0; i < total; i++)
            {
                if (seeds[i] >= QuickSelectSeedThreshold) seedCount++;
            }
            if (seedCount <= 0) return null;

            var seedIndices = new int[seedCount];
            long sumR = 0;
            long sumG = 0;
            long sumB = 0;
            int cursor = 0;
            for (int i = 0; i < total; i++)
            {
                if (seeds[i] < QuickSelectSeedThreshold) continue;
                seedIndices[cursor++] = i;
                Color32 c = colors[i];
                sumR += c.r;
                sumG += c.g;
                sumB += c.b;
            }
            Color32 mean = new Color32(
                (byte)Mathf.Clamp(Mathf.RoundToInt(sumR / (float)seedCount), 0, 255),
                (byte)Mathf.Clamp(Mathf.RoundToInt(sumG / (float)seedCount), 0, 255),
                (byte)Mathf.Clamp(Mathf.RoundToInt(sumB / (float)seedCount), 0, 255),
                255);

            // 2) 代表色：rep0=离均值最近的种子色；rep1=离 rep0 最远的种子色；rep2=到已有代表色最小距离最大的种子色。
            int maxReps = Mathf.Min(QuickSelectMaxRepresentatives, seedCount);
            var reps = new Color32[QuickSelectMaxRepresentatives];
            int rep0Index = seedIndices[0];
            int rep0Best = int.MaxValue;
            for (int k = 0; k < seedCount; k++)
            {
                int index = seedIndices[k];
                int distance = ColorDistanceSq(colors[index], mean);
                if (distance < rep0Best)
                {
                    rep0Best = distance;
                    rep0Index = index;
                }
            }
            reps[0] = colors[rep0Index];
            int repCount = 1;

            if (maxReps >= 2)
            {
                int rep1Index = -1;
                int farthest = 0;
                for (int k = 0; k < seedCount; k++)
                {
                    int index = seedIndices[k];
                    int distance = ColorDistanceSq(colors[index], reps[0]);
                    if (distance > farthest)
                    {
                        farthest = distance;
                        rep1Index = index;
                    }
                }
                if (rep1Index >= 0)
                {
                    reps[1] = colors[rep1Index];
                    repCount = 2;
                }
            }

            if (maxReps >= 3 && repCount == 2)
            {
                int rep2Index = -1;
                int farthestMin = 0;
                for (int k = 0; k < seedCount; k++)
                {
                    int index = seedIndices[k];
                    Color32 c = colors[index];
                    int d0 = ColorDistanceSq(c, reps[0]);
                    int d1 = ColorDistanceSq(c, reps[1]);
                    int distance = d0 < d1 ? d0 : d1;
                    if (distance > farthestMin)
                    {
                        farthestMin = distance;
                        rep2Index = index;
                    }
                }
                if (rep2Index >= 0)
                {
                    reps[2] = colors[rep2Index];
                    repCount = 3;
                }
            }

            // 单色种子直接用均值作唯一代表色；多代表色做几轮 Lloyd 把代表色收敛到各簇均值。
            if (repCount == 1)
            {
                reps[0] = mean;
            }
            else
            {
                var sumRepR = new long[repCount];
                var sumRepG = new long[repCount];
                var sumRepB = new long[repCount];
                var counts = new int[repCount];
                for (int iteration = 0; iteration < QuickSelectLloydIterations; iteration++)
                {
                    for (int r = 0; r < repCount; r++)
                    {
                        sumRepR[r] = 0;
                        sumRepG[r] = 0;
                        sumRepB[r] = 0;
                        counts[r] = 0;
                    }
                    for (int k = 0; k < seedCount; k++)
                    {
                        Color32 c = colors[seedIndices[k]];
                        int bestRep = 0;
                        int bestDistance = int.MaxValue;
                        for (int r = 0; r < repCount; r++)
                        {
                            int distance = ColorDistanceSq(c, reps[r]);
                            if (distance < bestDistance)
                            {
                                bestDistance = distance;
                                bestRep = r;
                            }
                        }
                        sumRepR[bestRep] += c.r;
                        sumRepG[bestRep] += c.g;
                        sumRepB[bestRep] += c.b;
                        counts[bestRep]++;
                    }
                    bool changed = false;
                    for (int r = 0; r < repCount; r++)
                    {
                        if (counts[r] == 0) continue;
                        Color32 updated = new Color32(
                            (byte)Mathf.Clamp(Mathf.RoundToInt(sumRepR[r] / (float)counts[r]), 0, 255),
                            (byte)Mathf.Clamp(Mathf.RoundToInt(sumRepG[r] / (float)counts[r]), 0, 255),
                            (byte)Mathf.Clamp(Mathf.RoundToInt(sumRepB[r] / (float)counts[r]), 0, 255),
                            255);
                        if (updated.r != reps[r].r || updated.g != reps[r].g || updated.b != reps[r].b)
                        {
                            reps[r] = updated;
                            changed = true;
                        }
                    }
                    if (!changed) break;
                }
            }

            // 3) 连续 BFS：所有种子像素入队（总选中）；邻域颜色匹配任一代表色才纳入并继续扩散。
            int toleranceSq = tolerance * tolerance;
            var selection = new byte[total];
            var queue = new int[total];
            int head = 0;
            int tail = 0;
            for (int k = 0; k < seedCount; k++)
            {
                int index = seedIndices[k];
                if (selection[index] != 0) continue;
                selection[index] = 255;
                queue[tail++] = index;
            }
            while (head < tail)
            {
                int index = queue[head++];
                int x = index % width;
                int y = index / width;
                if (x > 0) TryVisitQuick(index - 1, selection, colors, reps, repCount, toleranceSq, queue, ref tail);
                if (x < width - 1) TryVisitQuick(index + 1, selection, colors, reps, repCount, toleranceSq, queue, ref tail);
                if (y > 0) TryVisitQuick(index - width, selection, colors, reps, repCount, toleranceSq, queue, ref tail);
                if (y < height - 1) TryVisitQuick(index + width, selection, colors, reps, repCount, toleranceSq, queue, ref tail);
            }

            // 4) 抗锯齿外缘：只给选区外侧、紧邻选区的 1px 像素按最近代表色距离比例加部分覆盖度。
            if (autoEnhance && tolerance < 255)
            {
                int fringe = Mathf.Min(255, tolerance + QuickSelectFringeMargin);
                int fringeSq = fringe * fringe;
                if (fringeSq > toleranceSq)
                {
                    var enhanced = (byte[])selection.Clone();
                    for (int y = 0; y < height; y++)
                    {
                        for (int x = 0; x < width; x++)
                        {
                            int index = y * width + x;
                            if (selection[index] != 0) continue;
                            bool adjacent = false;
                            for (int dy = -1; dy <= 1 && !adjacent; dy++)
                            {
                                int ny = y + dy;
                                if (ny < 0 || ny >= height) continue;
                                for (int dx = -1; dx <= 1; dx++)
                                {
                                    if (dx == 0 && dy == 0) continue;
                                    int nx = x + dx;
                                    if (nx < 0 || nx >= width) continue;
                                    if (selection[ny * width + nx] != 0)
                                    {
                                        adjacent = true;
                                        break;
                                    }
                                }
                            }
                            if (!adjacent) continue;
                            int distanceSq = MinRepDistanceSq(colors[index], reps, repCount);
                            if (distanceSq <= toleranceSq || distanceSq >= fringeSq) continue;
                            float ratio = 1f - (distanceSq - toleranceSq) / (float)(fringeSq - toleranceSq);
                            int coverage = Mathf.Clamp(Mathf.RoundToInt(ratio * 254f), 1, 254);
                            enhanced[index] = (byte)coverage;
                        }
                    }
                    selection = enhanced;
                }
            }

            selectedCount = CountSelected(selection);
            return selection;
        }

        private static void TryVisitQuick(int index, byte[] selection, Color32[] colors, Color32[] reps, int repCount, int toleranceSq, int[] queue, ref int tail)
        {
            if (selection[index] != 0) return;
            if (MinRepDistanceSq(colors[index], reps, repCount) > toleranceSq) return;
            selection[index] = 255;
            queue[tail++] = index;
        }

        private static int MinRepDistanceSq(Color32 color, Color32[] reps, int repCount)
        {
            int best = int.MaxValue;
            for (int r = 0; r < repCount; r++)
            {
                int distance = ColorDistanceSq(color, reps[r]);
                if (distance < best) best = distance;
            }
            return best;
        }

        /// <summary>把 UV 多边形按扫描线填入选区（并集，不处理孔洞）。</summary>
        public static void FillPolygon(byte[] selection, int width, int height, IList<Vector2> polygonUv)
        {
            if (selection == null || polygonUv == null || polygonUv.Count < 3) return;
            int count = polygonUv.Count;
            var pts = new Vector2[count];
            float minY = float.MaxValue;
            float maxY = float.MinValue;
            for (int i = 0; i < count; i++)
            {
                Vector2 p = polygonUv[i];
                float x = p.x * width;
                float y = p.y * height;
                pts[i] = new Vector2(x, y);
                if (y < minY) minY = y;
                if (y > maxY) maxY = y;
            }
            int yStart = Mathf.Max(0, Mathf.FloorToInt(minY));
            int yEnd = Mathf.Min(height - 1, Mathf.CeilToInt(maxY));
            var crossings = new List<float>(count);
            for (int y = yStart; y <= yEnd; y++)
            {
                float sy = y + 0.5f;
                crossings.Clear();
                for (int i = 0, j = count - 1; i < count; j = i++)
                {
                    Vector2 a = pts[j];
                    Vector2 b = pts[i];
                    if ((a.y <= sy && b.y > sy) || (b.y <= sy && a.y > sy))
                    {
                        float t = (sy - a.y) / (b.y - a.y);
                        crossings.Add(a.x + t * (b.x - a.x));
                    }
                }
                if (crossings.Count < 2) continue;
                crossings.Sort();
                for (int k = 0; k + 1 < crossings.Count; k += 2)
                {
                    int x0 = Mathf.Clamp(Mathf.CeilToInt(crossings[k] - 0.5f), 0, width - 1);
                    int x1 = Mathf.Clamp(Mathf.FloorToInt(crossings[k + 1] - 0.5f), 0, width - 1);
                    for (int x = x0; x <= x1; x++)
                    {
                        selection[y * width + x] = 255;
                    }
                }
            }
        }

        private const int LassoSubScanlines = 4;
        private const int FeatherMaxRadius = 256;

        /// <summary>
        /// 自由套索多边形光栅化：UV 多边形 → 新 byte[w*h] 覆盖度（不修改 existing 选区，不改变 FillPolygon 行为）。
        /// 坐标映射与 FillPolygon 一致：像素坐标 = uv * (width, height)，像素 (x,y) 覆盖 [x,x+1]×[y,y+1]。
        /// antiAlias=true 时每行用 4 条子扫描线做子像素覆盖（水平解析重合），边缘得到 0..255 覆盖度；
        /// antiAlias=false 时按像素中心是否落在多边形内做二进制（内部 255，无部分值）。
        /// featherPx&gt;0 时再做可分离盒式羽化（半径≈featherPx 像素，零填充边界，边缘向外/内平滑，总覆盖度基本守恒）。
        /// 少于 3 个点/参数无效返回 null；selectedCount 为覆盖度面积（CountSelected）。
        /// </summary>
        public static byte[] RasterizePolygon(IList<Vector2> polygonUv, int width, int height, bool antiAlias, float featherPx, out int selectedCount)
        {
            selectedCount = 0;
            if (polygonUv == null || polygonUv.Count < 3 || width <= 0 || height <= 0) return null;
            int count = polygonUv.Count;
            var pts = new Vector2[count];
            float minY = float.MaxValue;
            float maxY = float.MinValue;
            for (int i = 0; i < count; i++)
            {
                Vector2 p = polygonUv[i];
                if (float.IsNaN(p.x) || float.IsNaN(p.y) || float.IsInfinity(p.x) || float.IsInfinity(p.y)) return null;
                float x = p.x * width;
                float y = p.y * height;
                pts[i] = new Vector2(x, y);
                if (y < minY) minY = y;
                if (y > maxY) maxY = y;
            }

            var selection = new byte[width * height];
            int yStart = Mathf.Max(0, Mathf.FloorToInt(minY));
            int yEnd = Mathf.Min(height - 1, Mathf.CeilToInt(maxY));
            var crossings = new List<float>(count);

            if (antiAlias)
            {
                var rowCoverage = new float[width];
                for (int y = yStart; y <= yEnd; y++)
                {
                    System.Array.Clear(rowCoverage, 0, width);
                    for (int s = 0; s < LassoSubScanlines; s++)
                    {
                        float sy = y + (s + 0.5f) / LassoSubScanlines;
                        CollectCrossings(pts, sy, crossings);
                        if (crossings.Count < 2) continue;
                        crossings.Sort();
                        for (int k = 0; k + 1 < crossings.Count; k += 2)
                        {
                            float xa = Mathf.Max(0f, crossings[k]);
                            float xb = Mathf.Min(width, crossings[k + 1]);
                            if (xb <= xa) continue;
                            int x0 = Mathf.Clamp(Mathf.FloorToInt(xa), 0, width - 1);
                            int x1 = Mathf.Clamp(Mathf.CeilToInt(xb) - 1, 0, width - 1);
                            for (int x = x0; x <= x1; x++)
                            {
                                float overlap = Mathf.Min(xb, x + 1f) - Mathf.Max(xa, (float)x);
                                if (overlap > 0f) rowCoverage[x] += overlap;
                            }
                        }
                    }
                    int row = y * width;
                    for (int x = 0; x < width; x++)
                    {
                        float coverage = rowCoverage[x] * (255f / LassoSubScanlines);
                        selection[row + x] = (byte)Mathf.Clamp(Mathf.RoundToInt(coverage), 0, 255);
                    }
                }
            }
            else
            {
                for (int y = yStart; y <= yEnd; y++)
                {
                    float sy = y + 0.5f;
                    CollectCrossings(pts, sy, crossings);
                    if (crossings.Count < 2) continue;
                    crossings.Sort();
                    for (int k = 0; k + 1 < crossings.Count; k += 2)
                    {
                        float xa = crossings[k];
                        float xb = crossings[k + 1];
                        if (xb <= 0f || xa >= width) continue;
                        int x0 = Mathf.Max(0, Mathf.CeilToInt(xa - 0.5f));
                        int x1 = Mathf.Min(width - 1, Mathf.FloorToInt(xb - 0.5f));
                        for (int x = x0; x <= x1; x++) selection[y * width + x] = 255;
                    }
                }
            }

            if (featherPx > 0f)
            {
                int radius = Mathf.Clamp(Mathf.RoundToInt(Mathf.Min(featherPx, FeatherMaxRadius)), 1, FeatherMaxRadius);
                selection = FeatherSelection(selection, width, height, radius);
            }

            selectedCount = CountSelected(selection);
            return selection;
        }

        private static void CollectCrossings(Vector2[] pts, float sy, List<float> crossings)
        {
            crossings.Clear();
            int count = pts.Length;
            for (int i = 0, j = count - 1; i < count; j = i++)
            {
                Vector2 a = pts[j];
                Vector2 b = pts[i];
                if ((a.y <= sy && b.y > sy) || (b.y <= sy && a.y > sy))
                {
                    float t = (sy - a.y) / (b.y - a.y);
                    crossings.Add(a.x + t * (b.x - a.x));
                }
            }
        }

        /// <summary>
        /// 可分离盒式羽化（先水平后垂直，零填充边界）：半径 radius 像素，窗口 2*radius+1，总覆盖度基本守恒。
        /// radius 已由调用方钳制到 1..FeatherMaxRadius，int 累加不会溢出。
        /// </summary>
        private static byte[] FeatherSelection(byte[] selection, int width, int height, int radius)
        {
            int window = radius * 2 + 1;
            var horizontal = new int[width * height];
            for (int y = 0; y < height; y++)
            {
                int row = y * width;
                int sum = 0;
                int initEnd = Mathf.Min(width - 1, radius);
                for (int k = 0; k <= initEnd; k++) sum += selection[row + k];
                for (int x = 0; x < width; x++)
                {
                    horizontal[row + x] = sum;
                    int add = x + radius + 1;
                    if (add < width) sum += selection[row + add];
                    int sub = x - radius;
                    if (sub >= 0) sum -= selection[row + sub];
                }
            }

            var result = new byte[width * height];
            var columnSum = new int[width];
            int initBottom = Mathf.Min(height - 1, radius);
            for (int y = 0; y <= initBottom; y++)
            {
                int row = y * width;
                for (int x = 0; x < width; x++) columnSum[x] += horizontal[row + x];
            }
            int windowSq = window * window;
            for (int y = 0; y < height; y++)
            {
                int row = y * width;
                for (int x = 0; x < width; x++)
                {
                    result[row + x] = (byte)Mathf.Clamp(Mathf.RoundToInt(columnSum[x] / (float)windowSq), 0, 255);
                }
                int add = y + radius + 1;
                if (add < height)
                {
                    int addRow = add * width;
                    for (int x = 0; x < width; x++) columnSum[x] += horizontal[addRow + x];
                }
                int sub = y - radius;
                if (sub >= 0)
                {
                    int subRow = sub * width;
                    for (int x = 0; x < width; x++) columnSum[x] -= horizontal[subRow + x];
                }
            }
            return result;
        }

        /// <summary>覆盖度求和/255，得到约等于像素数的选区面积。</summary>
        public static int CountSelected(byte[] selection)
        {
            if (selection == null) return 0;
            long sum = 0;
            for (int i = 0; i < selection.Length; i++) sum += selection[i];
            return Mathf.RoundToInt(sum / 255f);
        }

        private const int MarqueeEllipseSubSamples = 8;

        /// <summary>
        /// 矩形/椭圆选框光栅化：UV 起终点（可任意顺序，自动取 min/max）→ 新 byte[w*h] 覆盖度。
        /// 坐标映射与 FillPolygon/RasterizePolygon 一致：像素坐标 = uv * (width, height)，像素 (x,y) 覆盖 [x,x+1]×[y,y+1]，数组行 y。
        /// - 矩形 antiAlias=true：解析面积覆盖（x 重叠 × y 重叠；整像素 255，边缘 0..255）；false：像素中心落在 [x0,x1)×[y0,y1) 内为 255。
        /// - 椭圆（以矩形为包围盒）：antiAlias=true 时内部 255、外部 0，边界像素用 8x8 子像素采样覆盖率；false：像素中心在椭圆内为 255。
        /// 零宽/零高/非有限坐标/无效尺寸返回 null；形状越界部分裁剪到画布；selectedCount 为覆盖度面积（CountSelected）。
        /// </summary>
        public static byte[] RasterizeMarquee(Vector2 uvA, Vector2 uvB, int width, int height, bool ellipse, bool antiAlias, out int selectedCount)
        {
            selectedCount = 0;
            if (width <= 0 || height <= 0) return null;
            long total = (long)width * height;
            if (total > int.MaxValue) return null;
            if (float.IsNaN(uvA.x) || float.IsNaN(uvA.y) || float.IsNaN(uvB.x) || float.IsNaN(uvB.y) ||
                float.IsInfinity(uvA.x) || float.IsInfinity(uvA.y) || float.IsInfinity(uvB.x) || float.IsInfinity(uvB.y)) return null;

            float x0 = Mathf.Min(uvA.x, uvB.x) * width;
            float x1 = Mathf.Max(uvA.x, uvB.x) * width;
            float y0 = Mathf.Min(uvA.y, uvB.y) * height;
            float y1 = Mathf.Max(uvA.y, uvB.y) * height;
            if (float.IsNaN(x0) || float.IsNaN(x1) || float.IsNaN(y0) || float.IsNaN(y1) ||
                float.IsInfinity(x0) || float.IsInfinity(x1) || float.IsInfinity(y0) || float.IsInfinity(y1)) return null;
            if (x1 - x0 <= 1e-5f || y1 - y0 <= 1e-5f) return null;

            var selection = new byte[(int)total];
            if (x1 <= 0f || x0 >= width || y1 <= 0f || y0 >= height)
            {
                selectedCount = 0;
                return selection;
            }

            int ix0 = (int)Mathf.Clamp(Mathf.Floor(x0), 0f, width - 1);
            int ix1 = (int)Mathf.Clamp(Mathf.Ceil(x1) - 1f, 0f, width - 1);
            int iy0 = (int)Mathf.Clamp(Mathf.Floor(y0), 0f, height - 1);
            int iy1 = (int)Mathf.Clamp(Mathf.Ceil(y1) - 1f, 0f, height - 1);

            if (!ellipse)
            {
                if (!antiAlias)
                {
                    // 二进制矩形：像素中心落在半开区间 [x0,x1)×[y0,y1) 内。
                    for (int y = iy0; y <= iy1; y++)
                    {
                        float cy = y + 0.5f;
                        if (cy < y0 || cy >= y1) continue;
                        int row = y * width;
                        for (int x = ix0; x <= ix1; x++)
                        {
                            float cx = x + 0.5f;
                            if (cx >= x0 && cx < x1) selection[row + x] = 255;
                        }
                    }
                }
                else
                {
                    // 解析面积覆盖：像素与矩形的 x/y 重叠长度相乘（整像素 = 1*1 -> 255）。
                    for (int y = iy0; y <= iy1; y++)
                    {
                        float oy = Mathf.Min(y + 1f, y1) - Mathf.Max((float)y, y0);
                        if (oy <= 0f) continue;
                        int row = y * width;
                        for (int x = ix0; x <= ix1; x++)
                        {
                            float ox = Mathf.Min(x + 1f, x1) - Mathf.Max((float)x, x0);
                            if (ox <= 0f) continue;
                            int cov = Mathf.Clamp(Mathf.RoundToInt(ox * oy * 255f), 0, 255);
                            if (cov > 0) selection[row + x] = (byte)cov;
                        }
                    }
                }
            }
            else
            {
                float ecx = x0 + (x1 - x0) * 0.5f;
                float ecy = y0 + (y1 - y0) * 0.5f;
                float rx = (x1 - x0) * 0.5f;
                float ry = (y1 - y0) * 0.5f;
                float invRx = 1f / rx;
                float invRy = 1f / ry;

                if (!antiAlias)
                {
                    // 二进制椭圆：像素中心在椭圆内（<= 1）为 255。
                    for (int y = iy0; y <= iy1; y++)
                    {
                        float fy = (y + 0.5f - ecy) * invRy;
                        float fy2 = fy * fy;
                        int row = y * width;
                        for (int x = ix0; x <= ix1; x++)
                        {
                            float fx = (x + 0.5f - ecx) * invRx;
                            if (fx * fx + fy2 <= 1f) selection[row + x] = 255;
                        }
                    }
                }
                else
                {
                    // 抗锯齿椭圆：先按像素方块内 f 的最小/最大值快速判定 全内=255 / 全外=0；
                    // 仅边界像素做 8x8 子像素采样（像素中心采样，落在椭圆内计数）。
                    const float invSub = 1f / MarqueeEllipseSubSamples;
                    float invRx2 = invRx * invRx;
                    float invRy2 = invRy * invRy;
                    int sub = MarqueeEllipseSubSamples;
                    for (int y = iy0; y <= iy1; y++)
                    {
                        int row = y * width;
                        float yLo = y;
                        float yHi = y + 1f;
                        float dyMax = Mathf.Max(Mathf.Abs(yLo - ecy), Mathf.Abs(yHi - ecy));
                        float dyMin = ecy < yLo ? (yLo - ecy) : (ecy > yHi ? (ecy - yHi) : 0f);
                        float maxY = dyMax * dyMax * invRy2;
                        float minY = dyMin * dyMin * invRy2;
                        for (int x = ix0; x <= ix1; x++)
                        {
                            float xLo = x;
                            float xHi = x + 1f;
                            float dxMax = Mathf.Max(Mathf.Abs(xLo - ecx), Mathf.Abs(xHi - ecx));
                            float dxMin = ecx < xLo ? (xLo - ecx) : (ecx > xHi ? (ecx - xHi) : 0f);
                            float maxF = dxMax * dxMax * invRx2 + maxY;
                            if (maxF <= 1f)
                            {
                                selection[row + x] = 255;
                                continue;
                            }
                            float minF = dxMin * dxMin * invRx2 + minY;
                            if (minF >= 1f) continue;
                            int inside = 0;
                            for (int sy = 0; sy < sub; sy++)
                            {
                                float fy = (y + (sy + 0.5f) * invSub - ecy) * invRy;
                                float fy2 = fy * fy;
                                if (fy2 >= 1f) continue;
                                for (int sx = 0; sx < sub; sx++)
                                {
                                    float fx = (x + (sx + 0.5f) * invSub - ecx) * invRx;
                                    if (fx * fx + fy2 <= 1f) inside++;
                                }
                            }
                            if (inside > 0)
                            {
                                int cov = Mathf.Clamp(Mathf.RoundToInt(inside * (255f / (sub * sub))), 0, 255);
                                if (cov > 0) selection[row + x] = (byte)cov;
                            }
                        }
                    }
                }
            }

            selectedCount = CountSelected(selection);
            return selection;
        }

        /// <summary>全选：返回全 255 的新选区；宽或高 &lt;= 0 返回 null。</summary>
        public static byte[] SelectAll(int width, int height)
        {
            if (width <= 0 || height <= 0) return null;
            long total = (long)width * height;
            if (total > int.MaxValue) return null;
            var selection = new byte[(int)total];
            for (int i = 0; i < selection.Length; i++) selection[i] = 255;
            return selection;
        }

        /// <summary>反选：返回新数组 255 - selection[i]（覆盖度取反），不修改入参；null 返回 null。</summary>
        public static byte[] InvertSelection(byte[] selection)
        {
            if (selection == null) return null;
            var inverted = new byte[selection.Length];
            for (int i = 0; i < selection.Length; i++) inverted[i] = (byte)(255 - selection[i]);
            return inverted;
        }

        /// <summary>加选：与原选区取覆盖度并集。</summary>
        public static byte[] CombineUnion(byte[] baseSelection, byte[] addSelection)
        {
            if (baseSelection == null) return addSelection;
            if (addSelection == null || baseSelection.Length != addSelection.Length) return baseSelection;
            for (int i = 0; i < baseSelection.Length; i++)
            {
                if (addSelection[i] > baseSelection[i]) baseSelection[i] = addSelection[i];
            }
            return baseSelection;
        }

        /// <summary>减选：按覆盖度从原选区中减去。</summary>
        public static byte[] CombineSubtract(byte[] baseSelection, byte[] subtractSelection)
        {
            if (baseSelection == null) return null;
            if (subtractSelection == null || baseSelection.Length != subtractSelection.Length) return baseSelection;
            for (int i = 0; i < baseSelection.Length; i++)
            {
                int sub = subtractSelection[i];
                if (sub == 0) continue;
                baseSelection[i] = (byte)Mathf.Clamp(Mathf.RoundToInt(baseSelection[i] * (1f - sub / 255f)), 0, 255);
            }
            return baseSelection;
        }

        /// <summary>
        /// 按选区覆盖度把指定颜色以 source-over 叠加到 RGBA 图层像素（与笔刷同一混合规则）。
        /// - 内部像素（cov=255）：填充后 A=255、RGB=color。
        /// - AA 边缘（叠在透明上时）：A=round(cov)、RGB=color。
        /// - cov=0 的像素跳过；color 只取 RGB，覆盖度由 selection 决定。
        /// </summary>
        public static void FillLayerSelection(Color32[] pixels, byte[] selection, Color32 color)
        {
            if (pixels == null || selection == null) return;
            if (pixels.Length != selection.Length) return;
            for (int i = 0; i < pixels.Length; i++)
            {
                int cov = selection[i];
                if (cov == 0) continue;
                pixels[i] = MaskPainterBrush.SourceOver(pixels[i], color, cov / 255f);
            }
        }

        // ------------------------------------------------------------
        // v0.12.4：UV 区域选择（按网格 UV 三角形 / UV 岛）
        // 坐标约定与插件一致：UV (0,0)=左下，像素坐标 = uv * (width,height)（行 y = uv.y*height）。
        // ------------------------------------------------------------

        /// <summary>UV 三角形（三个顶点为 UV 坐标）。</summary>
        public struct UvTri
        {
            public Vector2 a, b, c;
            public UvTri(Vector2 a, Vector2 b, Vector2 c) { this.a = a; this.b = b; this.c = c; }
        }

        /// <summary>点是否在三角形内（含边界；UV 坐标，适合点击命中）。</summary>
        public static bool PointInTriangle(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            float d1 = (p.x - b.x) * (a.y - b.y) - (a.x - b.x) * (p.y - b.y);
            float d2 = (p.x - c.x) * (b.y - c.y) - (b.x - c.x) * (p.y - c.y);
            float d3 = (p.x - a.x) * (c.y - a.y) - (c.x - a.x) * (p.y - a.y);
            bool neg = d1 < 0f || d2 < 0f || d3 < 0f;
            bool pos = d1 > 0f || d2 > 0f || d3 > 0f;
            return !(neg && pos);
        }

        private static bool PointInPixelTriangle(float px, float py, float ax, float ay, float bx, float by, float cx, float cy)
        {
            float d1 = (px - bx) * (ay - by) - (ax - bx) * (py - by);
            float d2 = (px - cx) * (by - cy) - (bx - cx) * (py - cy);
            float d3 = (px - ax) * (cy - ay) - (cx - ax) * (py - ay);
            bool neg = d1 < 0f || d2 < 0f || d3 < 0f;
            bool pos = d1 > 0f || d2 > 0f || d3 > 0f;
            return !(neg && pos);
        }

        /// <summary>点到三角形最近距离（像素单位，uv→像素 = uv*(width,height)）。</summary>
        public static float PointToTriangleDistancePx(Vector2 pUv, Vector2 aUv, Vector2 bUv, Vector2 cUv, int width, int height)
        {
            if (width <= 0 || height <= 0) return float.MaxValue;
            float px = pUv.x * width, py = pUv.y * height;
            float ax = aUv.x * width, ay = aUv.y * height;
            float bx = bUv.x * width, by = bUv.y * height;
            float cx = cUv.x * width, cy = cUv.y * height;
            if (PointInPixelTriangle(px, py, ax, ay, bx, by, cx, cy)) return 0f;
            float d = DistancePointSegment(px, py, ax, ay, bx, by);
            d = Mathf.Min(d, DistancePointSegment(px, py, bx, by, cx, cy));
            d = Mathf.Min(d, DistancePointSegment(px, py, cx, cy, ax, ay));
            return d;
        }

        private static float DistancePointSegment(float px, float py, float ax, float ay, float bx, float by)
        {
            float dx = bx - ax, dy = by - ay;
            float len2 = dx * dx + dy * dy;
            if (len2 <= 1e-12f) return Mathf.Sqrt((px - ax) * (px - ax) + (py - ay) * (py - ay));
            float t = Mathf.Clamp01(((px - ax) * dx + (py - ay) * dy) / len2);
            float qx = ax + dx * t, qy = ay + dy * t;
            return Mathf.Sqrt((px - qx) * (px - qx) + (py - qy) * (py - qy));
        }

        /// <summary>
        /// 把一组 UV 三角形光栅化为画布选区覆盖度（2×2 超采样并集，抗锯齿边缘；内部共享边不会漏缝）。
        /// 像素坐标 = uv*(width,height)；取 4 个子样本 (x+0.25/0.75, y+0.25/0.75)，覆盖率 0/64/128/191/255。
        /// 超出画布部分自动裁剪；退化三角形跳过；返回新 byte[width*height]（无覆盖返回全 0 数组）。
        /// </summary>
        public static byte[] RasterizeUvTriangles(IList<UvTri> tris, int width, int height, out int selectedCount)
        {
            selectedCount = 0;
            if (tris == null || width <= 0 || height <= 0) return null;
            long total = (long)width * height;
            if (total > int.MaxValue) return null;
            var cover = new byte[(int)total]; // 每像素 4 位（2×2 子样本并集）
            int covMinX = width, covMinY = height, covMaxX = -1, covMaxY = -1;
            for (int ti = 0; ti < tris.Count; ti++)
            {
                UvTri t = tris[ti];
                float ax = t.a.x * width, ay = t.a.y * height;
                float bx = t.b.x * width, by = t.b.y * height;
                float cx = t.c.x * width, cy = t.c.y * height;
                if (float.IsNaN(ax) || float.IsNaN(ay) || float.IsNaN(bx) || float.IsNaN(by) || float.IsNaN(cx) || float.IsNaN(cy)) continue;
                if (float.IsInfinity(ax) || float.IsInfinity(ay) || float.IsInfinity(bx) || float.IsInfinity(by) || float.IsInfinity(cx) || float.IsInfinity(cy)) continue;
                float area2 = (bx - ax) * (cy - ay) - (by - ay) * (cx - ax);
                if (Mathf.Abs(area2) <= 1e-6f) continue;
                float minXf = Mathf.Min(ax, Mathf.Min(bx, cx));
                float maxXf = Mathf.Max(ax, Mathf.Max(bx, cx));
                float minYf = Mathf.Min(ay, Mathf.Min(by, cy));
                float maxYf = Mathf.Max(ay, Mathf.Max(by, cy));
                if (maxXf <= 0f || minXf >= width || maxYf <= 0f || minYf >= height) continue;
                int x0 = Mathf.Clamp(Mathf.FloorToInt(minXf - 0.001f), 0, width - 1);
                int x1 = Mathf.Clamp(Mathf.CeilToInt(maxXf + 0.001f) - 1, 0, width - 1);
                int y0 = Mathf.Clamp(Mathf.FloorToInt(minYf - 0.001f), 0, height - 1);
                int y1 = Mathf.Clamp(Mathf.CeilToInt(maxYf + 0.001f) - 1, 0, height - 1);
                if (x0 > x1 || y0 > y1) continue;
                if (x0 < covMinX) covMinX = x0;
                if (x1 > covMaxX) covMaxX = x1;
                if (y0 < covMinY) covMinY = y0;
                if (y1 > covMaxY) covMaxY = y1;
                for (int y = y0; y <= y1; y++)
                {
                    int row = y * width;
                    for (int x = x0; x <= x1; x++)
                    {
                        int bits = 0;
                        // 2×2 子样本（覆盖像素 [x,x+1]×[y,y+1]）
                        if (PointInPixelTriangle(x + 0.25f, y + 0.25f, ax, ay, bx, by, cx, cy)) bits |= 1;
                        if (PointInPixelTriangle(x + 0.75f, y + 0.25f, ax, ay, bx, by, cx, cy)) bits |= 2;
                        if (PointInPixelTriangle(x + 0.25f, y + 0.75f, ax, ay, bx, by, cx, cy)) bits |= 4;
                        if (PointInPixelTriangle(x + 0.75f, y + 0.75f, ax, ay, bx, by, cx, cy)) bits |= 8;
                        if (bits != 0) cover[row + x] |= (byte)bits;
                    }
                }
            }
            long sum = 0;
            for (int i = 0; i < cover.Length; i++)
            {
                byte bits = cover[i];
                if (bits == 0) { cover[i] = 0; continue; }
                int pop = 0;
                if ((bits & 1) != 0) pop++;
                if ((bits & 2) != 0) pop++;
                if ((bits & 4) != 0) pop++;
                if ((bits & 8) != 0) pop++;
                byte v = (byte)((pop * 255 + 2) / 4);
                cover[i] = v;
                sum += v;
            }
            selectedCount = Mathf.RoundToInt(sum / 255f);
            // v0.12.6：UV 岛内部空隙补实（UV 接缝/小缺口导致的选择孔洞；只填被选区完全包围的 <128 像素，外部空隙不受影响）。
            if (covMaxX >= covMinX && covMaxY >= covMinY)
                FillEnclosedHoles(cover, width, height, covMinX, covMinY, covMaxX, covMaxY);
            selectedCount = CountSelected(cover);
            return cover;
        }

        /// <summary>
        /// v0.12.6：把选区内部被完全包围的孔洞（未达 128 覆盖度且无法从画布边缘 4-连通到达）填为 255。
        /// 仅填“内部孔洞”，不会外扩、不会连通相邻外部区域；用于消除 UV 岛内部小缺口/三角形接缝造成的漏空。
        /// 内存：位图 visited（1 bit/像素）+ 扫描线栈；线性时间。
        /// </summary>
        public static void FillEnclosedHoles(byte[] selection, int width, int height)
        {
            if (selection == null || width <= 0 || height <= 0 || selection.Length != width * height) return;
            FillEnclosedHoles(selection, width, height, 0, 0, width - 1, height - 1);
        }

        private static void FillEnclosedHoles(byte[] selection, int width, int height, int bx0, int by0, int bx1, int by1)
        {
            if (selection == null || width <= 0 || height <= 0 || selection.Length != width * height) return;
            bx0 = Mathf.Clamp(bx0, 0, width - 1); bx1 = Mathf.Clamp(bx1, 0, width - 1);
            by0 = Mathf.Clamp(by0, 0, height - 1); by1 = Mathf.Clamp(by1, 0, height - 1);
            if (bx0 > bx1 || by0 > by1) return;
            int len = selection.Length;
            var visited = new ulong[(len + 63) >> 6];
            var stack = new List<int>(256);
            Action<int> pushIfOutside = idx =>
            {
                if (selection[idx] < 128 && (visited[idx >> 6] & (1UL << (idx & 63))) == 0)
                    stack.Add(idx);
            };
            for (int x = bx0; x <= bx1; x++)
            {
                pushIfOutside(by0 * width + x);
                pushIfOutside(by1 * width + x);
            }
            for (int y = by0; y <= by1; y++)
            {
                pushIfOutside(y * width + bx0);
                pushIfOutside(y * width + bx1);
            }
            while (stack.Count > 0)
            {
                int seed = stack[stack.Count - 1];
                stack.RemoveAt(stack.Count - 1);
                if (selection[seed] >= 128 || (visited[seed >> 6] & (1UL << (seed & 63))) != 0) continue;
                int y = seed / width;
                int x = seed - y * width;
                int row = y * width;
                int x0 = x;
                while (x0 > bx0)
                {
                    int ni = row + x0 - 1;
                    if (selection[ni] >= 128 || (visited[ni >> 6] & (1UL << (ni & 63))) != 0) break;
                    x0--;
                }
                int x1 = x;
                while (x1 < bx1)
                {
                    int ni = row + x1 + 1;
                    if (selection[ni] >= 128 || (visited[ni >> 6] & (1UL << (ni & 63))) != 0) break;
                    x1++;
                }
                for (int xi = x0; xi <= x1; xi++)
                {
                    int idx = row + xi;
                    visited[idx >> 6] |= 1UL << (idx & 63);
                }
                for (int dir = -1; dir <= 1; dir += 2)
                {
                    int ny = y + dir;
                    if (ny < by0 || ny > by1) continue;
                    int nrow = ny * width;
                    int xi = x0;
                    while (xi <= x1)
                    {
                        while (xi <= x1)
                        {
                            int ni = nrow + xi;
                            if (selection[ni] < 128 && (visited[ni >> 6] & (1UL << (ni & 63))) == 0) break;
                            xi++;
                        }
                        if (xi > x1) break;
                        stack.Add(nrow + xi);
                        while (xi <= x1)
                        {
                            int ni = nrow + xi;
                            if (selection[ni] >= 128 || (visited[ni >> 6] & (1UL << (ni & 63))) != 0) break;
                            xi++;
                        }
                    }
                }
            }
            for (int y = by0; y <= by1; y++)
            {
                int row = y * width;
                for (int x = bx0; x <= bx1; x++)
                {
                    int i = row + x;
                    if (selection[i] >= 128) continue;
                    if ((visited[i >> 6] & (1UL << (i & 63))) == 0) selection[i] = 255;
                }
            }
        }

        /// <summary>
        /// v0.12.5：选区边缘拓补（向外扩展 radiusPx 像素，默认 0 返回原选区副本）。
        /// 用 3-4 chamfer 距离变换（O(N)，两遍扫描）+ 外缘抗锯齿覆盖度：原选区像素保持原覆盖度，
        /// 仅对原为 0 的外部像素按 distance 写 cov=clamp01(radius+1-distance)*255；radius=1 时紧邻环约 255、对角约 170。
        /// 内存：distance 数组 1 字节/像素；radius ≤ 32；坐标/数组无效返回 null 或入参副本。
        /// </summary>
        public static byte[] ExpandSelection(byte[] selection, int width, int height, int radiusPx)
        {
            if (selection == null) return null;
            if (width <= 0 || height <= 0 || selection.Length != width * height) return (byte[])selection.Clone();
            if (radiusPx <= 0) return (byte[])selection.Clone();
            radiusPx = Mathf.Min(radiusPx, 32);
            int len = selection.Length;
            int cap = Mathf.Min(250, (radiusPx + 2) * 3);
            var dist = new byte[len];
            for (int i = 0; i < len; i++) dist[i] = selection[i] != 0 ? (byte)0 : (byte)cap;
            // 前向：左、上、左上、右上
            for (int y = 0; y < height; y++)
            {
                int row = y * width;
                for (int x = 0; x < width; x++)
                {
                    int idx = row + x;
                    int d = dist[idx];
                    if (d == 0) continue;
                    if (x > 0) { int v = dist[idx - 1] + 3; if (v < d) d = v; }
                    if (y > 0)
                    {
                        int up = idx - width;
                        int v = dist[up] + 3; if (v < d) d = v;
                        if (x > 0) { v = dist[up - 1] + 4; if (v < d) d = v; }
                        if (x + 1 < width) { v = dist[up + 1] + 4; if (v < d) d = v; }
                    }
                    dist[idx] = (byte)(d > cap ? cap : d);
                }
            }
            // 后向：右、下、左下、右下
            for (int y = height - 1; y >= 0; y--)
            {
                int row = y * width;
                for (int x = width - 1; x >= 0; x--)
                {
                    int idx = row + x;
                    int d = dist[idx];
                    if (d == 0) continue;
                    if (x + 1 < width) { int v = dist[idx + 1] + 3; if (v < d) d = v; }
                    if (y + 1 < height)
                    {
                        int dn = idx + width;
                        int v = dist[dn] + 3; if (v < d) d = v;
                        if (x > 0) { v = dist[dn - 1] + 4; if (v < d) d = v; }
                        if (x + 1 < width) { v = dist[dn + 1] + 4; if (v < d) d = v; }
                    }
                    dist[idx] = (byte)(d > cap ? cap : d);
                }
            }
            var result = new byte[len];
            for (int i = 0; i < len; i++)
            {
                byte raw = selection[i];
                if (raw != 0) { result[i] = raw; continue; }
                int d3 = dist[i];
                if (d3 >= cap) continue;
                float distance = d3 / 3f;
                float cov = radiusPx + 1f - distance;
                if (cov <= 0f) continue;
                if (cov > 1f) cov = 1f;
                result[i] = (byte)Mathf.RoundToInt(cov * 255f);
            }
            return result;
        }
    }
}

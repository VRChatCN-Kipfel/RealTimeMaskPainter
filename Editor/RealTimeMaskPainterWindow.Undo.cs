using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Yuwanovo.MaskPainter
{
    // v0.12.0：100 步撤销目标 + 64×64 分块写时复制 + 内存上限（默认 512MB，超限淘汰最旧）+ 撤销下方内存警告。
    public sealed partial class RealTimeMaskPainterWindow
    {
        private const int UndoTileSize = 64;
        private const float UndoWarnRatio = 0.75f;
        private const float UndoDangerRatio = 0.95f;

        private sealed class UndoTile
        {
            public int x;
            public int y;
            public int w;
            public int h;
            public Color32[] pixels;
        }

        private long _undoMemoryBytes;
        private bool _undoMemoryEvicted;
        private double _lastUndoTrimTime;
        private UndoState _strokeUndoState;

        private long UndoBudgetBytes
        {
            get { return (long)Mathf.Clamp(MaskPainterSettings.UndoMemoryMB, 64, 8192) * 1024L * 1024L; }
        }

        private int UndoMaxSteps
        {
            get { return Mathf.Clamp(MaskPainterSettings.UndoSteps, 10, 200); }
        }

        private static string FmtMB(long bytes)
        {
            double mb = bytes / (1024.0 * 1024.0);
            if (mb >= 100.0) return mb.ToString("0") + " MB";
            if (mb >= 10.0) return mb.ToString("0.0") + " MB";
            return mb.ToString("0.0") + " MB";
        }

        private long EstimateUndoBytes(UndoState s)
        {
            if (s == null) return 0;
            long b = 128;
            if (s.pixels != null) b += (long)s.pixels.Length * 4 + 64;
            if (s.tiles != null)
            {
                for (int i = 0; i < s.tiles.Count; i++)
                {
                    UndoTile t = s.tiles[i];
                    if (t != null && t.pixels != null) b += (long)t.pixels.Length * 4 + 96;
                }
            }
            if (s.layerStructure != null)
            {
                int count = 0;
                CountStructureNodes(s.layerStructure.roots, ref count);
                b += count * 96L + 256;
            }
            if (s.createdLayer != null)
            {
                if (s.createdLayer.pixels != null) b += (long)s.createdLayer.pixels.Length * 4 + 96;
            }
            if (s.pixelSnapshots != null)
            {
                for (int i = 0; i < s.pixelSnapshots.Count; i++)
                {
                    TransformLayerSnapshot snap = s.pixelSnapshots[i];
                    if (snap != null && snap.pixels != null) b += (long)snap.pixels.Length * 4 + 128;
                }
            }
            if (s.penSnapshot)
            {
                if (s.selection != null) b += s.selection.Length;
                if (s.penContours != null) b += s.penContours.Count * 256L;
            }
            return b;
        }

        private static void CountStructureNodes(List<MaskLayerNode> nodes, ref int count)
        {
            if (nodes == null) return;
            for (int i = 0; i < nodes.Count; i++)
            {
                count++;
                if (nodes[i] != null && nodes[i].isGroup) CountStructureNodes(nodes[i].children, ref count);
            }
        }

        private void RecalculateUndoMemory()
        {
            long total = 0;
            for (int i = 0; i < _undoStack.Count; i++)
            {
                UndoState s = _undoStack[i];
                if (s == null) continue;
                if (s.estimatedBytes <= 0) s.estimatedBytes = EstimateUndoBytes(s);
                total += s.estimatedBytes;
            }
            _undoMemoryBytes = total;
        }

        private void AddUndoStateWithBudget(UndoState state)
        {
            if (state == null) return;
            _renameUndoPushed = false;
            _renameUndoNode = null;
            state.estimatedBytes = EstimateUndoBytes(state);
            _undoStack.Add(state);
            _undoMemoryBytes += state.estimatedBytes;
            TrimUndoToLimits();
        }

        private void TrimUndoToLimits()
        {
            int maxSteps = UndoMaxSteps;
            long budget = UndoBudgetBytes;
            bool evicted = false;
            while (_undoStack.Count > maxSteps)
            {
                UndoState s = _undoStack[0];
                _undoStack.RemoveAt(0);
                _undoMemoryBytes = Math.Max(0L, _undoMemoryBytes - (s != null ? s.estimatedBytes : 0));
                evicted = true;
            }
            while (_undoStack.Count > 1 && _undoMemoryBytes > budget)
            {
                UndoState s = _undoStack[0];
                _undoStack.RemoveAt(0);
                _undoMemoryBytes = Math.Max(0L, _undoMemoryBytes - (s != null ? s.estimatedBytes : 0));
                evicted = true;
            }
            if (evicted) _undoMemoryEvicted = true;
            // 以实际内容校准，避免累计误差。
            long actual = 0;
            for (int i = 0; i < _undoStack.Count; i++)
            {
                UndoState s = _undoStack[i];
                if (s != null) actual += s.estimatedBytes;
            }
            _undoMemoryBytes = actual;
            _lastUndoTrimTime = EditorApplication.timeSinceStartup;
        }

        private void TrimUndoIfSettingsChanged()
        {
            if (EditorApplication.timeSinceStartup - _lastUndoTrimTime < 2.0) return;
            _lastUndoTrimTime = EditorApplication.timeSinceStartup;
            if (_undoStack.Count == 0) { _undoMemoryBytes = 0; return; }
            if (_undoStack.Count > UndoMaxSteps || _undoMemoryBytes > UndoBudgetBytes) TrimUndoToLimits();
        }

        private bool ShouldShowUndoMemoryWarning(out bool red, out float ratio)
        {
            red = false;
            ratio = 0f;
            long budget = UndoBudgetBytes;
            if (budget <= 0 || _undoMemoryBytes <= 0) return false;
            ratio = _undoMemoryBytes / (float)budget;
            red = ratio >= UndoDangerRatio || _undoMemoryBytes > budget;
            return ratio >= UndoWarnRatio || _undoMemoryBytes > budget;
        }

        private void TrimOldUndoHalf()
        {
            if (_undoStack.Count <= 1) return;
            int targetCount = Mathf.Max(1, _undoStack.Count / 2);
            long softBudget = Math.Max(1L, UndoBudgetBytes / 2);
            int removed = 0;
            while (_undoStack.Count > targetCount && _undoStack.Count > 1)
            {
                UndoState s = _undoStack[0];
                _undoStack.RemoveAt(0);
                _undoMemoryBytes = Math.Max(0L, _undoMemoryBytes - (s != null ? s.estimatedBytes : 0));
                removed++;
            }
            while (_undoStack.Count > 1 && _undoMemoryBytes > softBudget)
            {
                UndoState s = _undoStack[0];
                _undoStack.RemoveAt(0);
                _undoMemoryBytes = Math.Max(0L, _undoMemoryBytes - (s != null ? s.estimatedBytes : 0));
                removed++;
            }
            RecalculateUndoMemory();
            _undoMemoryEvicted = _undoMemoryEvicted || removed > 0;
            SetStatus("已清理 " + removed + " 步较旧撤销；当前撤销 " + _undoStack.Count + "/" + UndoMaxSteps + " 步，占用 " + FmtMB(_undoMemoryBytes) + "。", MessageType.Info);
            Repaint();
        }

        // ------------------------------------------------------------
        // 捕获
        // ------------------------------------------------------------

        private void PushUndoForFullLayer(MaskLayerNode layer, string label)
        {
            if (layer == null || layer.isGroup || !HasLayerPixels(layer)) return;
            PushUndoState(new UndoState
            {
                layer = layer,
                layerId = layer.id,
                pixels = (Color32[])layer.pixels.Clone(),
                boundsX = layer.x,
                boundsY = layer.y,
                boundsW = layer.w,
                boundsH = layer.h,
                layerOpacity = layer.opacity,
                layerFill = layer.fill,
                layerBlend = layer.blendMode,
                label = string.IsNullOrEmpty(label) ? ("图层「" + ShortenName(layer.name, 10) + "」编辑") : label
            });
        }

        private void PushUndoForRegion(MaskLayerNode layer, int x0, int y0, int x1, int y1, string label)
        {
            if (layer == null || layer.isGroup || !HasLayerPixels(layer)) return;
            // 区域覆盖整层 → 用整层快照（更简单、同样内存）。
            if (x0 <= layer.x && y0 <= layer.y && x1 >= layer.x + layer.w && y1 >= layer.y + layer.h)
            {
                PushUndoForFullLayer(layer, label);
                return;
            }
            var state = new UndoState
            {
                layer = layer,
                layerId = layer.id,
                tiles = new List<UndoTile>(),
                tileKeys = new HashSet<long>(),
                captureX = layer.x,
                captureY = layer.y,
                captureW = layer.w,
                captureH = layer.h,
                hasCaptureBounds = true,
                label = label
            };
            CaptureTilesForRect(state, layer, x0, y0, x1, y1);
            PushUndoState(state);
        }

        private void BeginStrokeUndo()
        {
            if (!HasValidMaskData() || _activeLayer == null || _activeLayer.isGroup || !HasLayerPixels(_activeLayer))
            {
                _strokeUndoState = null;
                return;
            }
            EnsureLayerCoversCanvas(_activeLayer);
            _strokeUndoState = new UndoState
            {
                layer = _activeLayer,
                layerId = _activeLayer.id,
                tiles = new List<UndoTile>(),
                tileKeys = new HashSet<long>(),
                label = _tool == MaskTool.Eraser ? "橡皮擦" : "画笔"
            };
            PushUndoState(_strokeUndoState);
        }

        private void CaptureStrokeTiles(Vector2 uvA, Vector2 uvB, bool hasSegment)
        {
            if (_strokeUndoState == null || _activeLayer == null) return;
            MaskBrushSettings s = GetEffectiveBrush(false);
            float r = Mathf.Max(0.5f, s.radiusPixels) + 2f;
            float ax = uvA.x * _maskW, ay = uvA.y * _maskH;
            float bx = uvB.x * _maskW, by = uvB.y * _maskH;
            float minX = hasSegment ? Mathf.Min(ax, bx) : bx;
            float minY = hasSegment ? Mathf.Min(ay, by) : by;
            float maxX = hasSegment ? Mathf.Max(ax, bx) : bx;
            float maxY = hasSegment ? Mathf.Max(ay, by) : by;
            int x0 = Mathf.FloorToInt(minX - r);
            int y0 = Mathf.FloorToInt(minY - r);
            int x1 = Mathf.CeilToInt(maxX + r);
            int y1 = Mathf.CeilToInt(maxY + r);
            // 画笔只作用于画布内
            x0 = Mathf.Max(0, x0); y0 = Mathf.Max(0, y0);
            x1 = Mathf.Min(_maskW, x1); y1 = Mathf.Min(_maskH, y1);
            if (x0 >= x1 || y0 >= y1) return;
            CaptureTilesForRect(_strokeUndoState, _activeLayer, x0, y0, x1, y1);
        }

        private void EndStrokeUndo()
        {
            UndoState s = _strokeUndoState;
            _strokeUndoState = null;
            if (s == null) return;
            long old = s.estimatedBytes;
            s.estimatedBytes = EstimateUndoBytes(s);
            _undoMemoryBytes = Math.Max(0L, _undoMemoryBytes - old + s.estimatedBytes);
            if (s.tiles == null || s.tiles.Count == 0)
            {
                _undoStack.Remove(s);
                _undoMemoryBytes = Math.Max(0L, _undoMemoryBytes - s.estimatedBytes);
            }
            TrimUndoToLimits();
            Repaint();
        }

        private void CaptureTilesForRect(UndoState state, MaskLayerNode layer, int x0, int y0, int x1, int y1)
        {
            if (state == null || state.tiles == null || layer == null || !HasLayerPixels(layer)) return;
            if (!state.hasCaptureBounds)
            {
                state.captureX = layer.x;
                state.captureY = layer.y;
                state.captureW = layer.w;
                state.captureH = layer.h;
                state.hasCaptureBounds = true;
            }
            int bx0 = layer.x, by0 = layer.y, bx1 = layer.x + layer.w, by1 = layer.y + layer.h;
            int rx0 = Mathf.Max(x0, bx0), ry0 = Mathf.Max(y0, by0);
            int rx1 = Mathf.Min(x1, bx1), ry1 = Mathf.Min(y1, by1);
            if (rx0 >= rx1 || ry0 >= ry1) return;
            if (state.tileKeys == null) state.tileKeys = new HashSet<long>();
            int tx0 = (rx0 - bx0) / UndoTileSize;
            int ty0 = (ry0 - by0) / UndoTileSize;
            int tx1 = (rx1 - 1 - bx0) / UndoTileSize;
            int ty1 = (ry1 - 1 - by0) / UndoTileSize;
            for (int ty = ty0; ty <= ty1; ty++)
            {
                for (int tx = tx0; tx <= tx1; tx++)
                {
                    long key = ((long)ty << 32) | (uint)tx;
                    if (!state.tileKeys.Add(key)) continue;
                    int tcx0 = bx0 + tx * UndoTileSize;
                    int tcy0 = by0 + ty * UndoTileSize;
                    int tcx1 = Mathf.Min(bx1, tcx0 + UndoTileSize);
                    int tcy1 = Mathf.Min(by1, tcy0 + UndoTileSize);
                    int tw = tcx1 - tcx0, th = tcy1 - tcy0;
                    if (tw <= 0 || th <= 0) continue;
                    var buf = new Color32[tw * th];
                    for (int ly = 0; ly < th; ly++)
                    {
                        int srcRow = (tcy0 + ly - by0) * layer.w + (tcx0 - bx0);
                        Array.Copy(layer.pixels, srcRow, buf, ly * tw, tw);
                    }
                    state.tiles.Add(new UndoTile { x = tcx0, y = tcy0, w = tw, h = th, pixels = buf });
                }
            }
            state.estimatedBytes = 0; // 延迟到入栈/裁剪时重算
        }

        private bool RestoreUndoTiles(UndoState state)
        {
            if (state == null || state.tiles == null || state.tiles.Count == 0) return false;
            MaskLayerNode layer = state.layer;
            if (layer == null || layer.isGroup || !ContainsNode(_layerRoots, layer)) layer = FindNodeById(_layerRoots, state.layerId);
            if (layer == null || layer.isGroup || !HasLayerPixels(layer)) return false;
            int restored = 0;
            for (int i = 0; i < state.tiles.Count; i++)
            {
                UndoTile t = state.tiles[i];
                if (t == null || t.pixels == null) continue;
                for (int ly = 0; ly < t.h; ly++)
                {
                    int cy = t.y + ly;
                    int dstRow = cy - layer.y;
                    if (dstRow < 0 || dstRow >= layer.h) continue;
                    for (int lx = 0; lx < t.w; lx++)
                    {
                        int cx = t.x + lx;
                        int dstCol = cx - layer.x;
                        if (dstCol < 0 || dstCol >= layer.w) continue;
                        layer.pixels[dstRow * layer.w + dstCol] = t.pixels[ly * t.w + lx];
                    }
                }
                restored++;
            }
            if (restored == 0) return false;
            layer.thumbnailDirty = true;
            layer.pixelVersion++;
            if (layer != _activeLayer)
            {
                _activeLayer = layer;
                SelectOnly(layer);
            }
            _dirty = true;
            UpdateMaskPreview();
            return true;
        }

        // ------------------------------------------------------------
        // 选区相关 helpers（调用方在 Push 前确保图层覆盖画布）
        // ------------------------------------------------------------

        private bool GetSelectionBounds(byte[] sel, out int x0, out int y0, out int x1, out int y1)
        {
            x0 = _maskW; y0 = _maskH; x1 = -1; y1 = -1;
            if (sel == null || sel.Length != _maskW * _maskH) return false;
            for (int y = 0; y < _maskH; y++)
            {
                int row = y * _maskW;
                for (int x = 0; x < _maskW; x++)
                {
                    if (sel[row + x] == 0) continue;
                    if (x < x0) x0 = x;
                    if (x > x1) x1 = x;
                    if (y < y0) y0 = y;
                    if (y > y1) y1 = y;
                }
            }
            if (x1 < 0 || y1 < 0) return false;
            x1++; y1++;
            return true;
        }

        /// <summary>为当前图层的填充/反相/清空/载入建立撤销：有选区仅捕获选区范围；无选区整层快照。</summary>
        private void PushUndoForCurrentOperation(byte[] sel, string label)
        {
            if (!HasValidMaskData() || _activeLayer == null || _activeLayer.isGroup) return;
            if (sel != null && sel.Length == _maskW * _maskH)
            {
                EnsureLayerCoversCanvas(_activeLayer);
                int x0, y0, x1, y1;
                if (GetSelectionBounds(sel, out x0, out y0, out x1, out y1))
                {
                    PushUndoForRegion(_activeLayer, x0, y0, x1, y1, label);
                    return;
                }
            }
            PushUndoForFullLayer(_activeLayer, label);
        }

        // ------------------------------------------------------------
        // 撤销按钮下方内存警告条
        // ------------------------------------------------------------

        private void DrawUndoMemoryWarning(Rect rect)
        {
            bool red;
            float ratio;
            if (!ShouldShowUndoMemoryWarning(out red, out ratio)) return;
            if (Event.current.type == EventType.Repaint)
            {
                Color bg = red ? new Color(0.34f, 0.12f, 0.10f, 0.96f) : new Color(0.28f, 0.21f, 0.08f, 0.96f);
                EditorGUI.DrawRect(rect, bg);
                EditorGUI.DrawRect(new Rect(rect.x, rect.y, 2f, rect.height), red ? new Color(1f, 0.35f, 0.3f, 1f) : new Color(1f, 0.75f, 0.3f, 1f));
                EditorGUI.DrawRect(new Rect(rect.x, rect.yMax - 1f, rect.width, 1f), new Color(0f, 0f, 0f, 0.35f));
            }
            string txt = "⚠ 内存占用偏高：撤销 " + FmtMB(_undoMemoryBytes) + " / 上限 " + FmtMB(UndoBudgetBytes) + "（撤销 " + _undoStack.Count + "/" + UndoMaxSteps +
                         " 步" + (_undoMemoryEvicted ? "，已自动淘汰较旧历史" : "") + "），建议先保存；必要时清理旧撤销，避免崩溃。";
            GUILayout.BeginArea(new Rect(rect.x + 8f, rect.y + 2f, rect.width - 12f, rect.height - 3f));
            using (new EditorGUILayout.HorizontalScope())
            {
                Color old = GUI.contentColor;
                GUI.contentColor = red ? new Color(1f, 0.72f, 0.66f) : new Color(1f, 0.86f, 0.52f);
                GUILayout.Label(new GUIContent(txt, "撤销内存占用达到上限的 75% 以上；达到上限时系统会自动淘汰最旧历史。可点右侧『清理旧撤销』释放较旧历史，或先在设置里降低撤销步数/提高上限。"), EditorStyles.miniLabel, GUILayout.ExpandWidth(true));
                GUI.contentColor = old;
                if (GUILayout.Button(new GUIContent("清理旧撤销", "从最旧历史开始清理，释放约一半撤销内存（保留最新步骤）"), EditorStyles.miniButton, GUILayout.Width(66f), GUILayout.Height(18f)))
                {
                    TrimOldUndoHalf();
                }
            }
            GUILayout.EndArea();
        }

        // ------------------------------------------------------------
        // v0.12.9：撤销 / 重做（统一的逆状态捕获）
        // ------------------------------------------------------------

        /// <summary>清空撤销与重做历史（切换/新建/加载文档等）。</summary>
        private void ClearUndoRedoHistory()
        {
            _undoStack.Clear();
            _undoMemoryBytes = 0;
            ClearRedoHistory();
        }

        private void ClearRedoHistory()
        {
            _redoStack.Clear();
            _redoMemoryBytes = 0;
        }

        private void PushRedoState(UndoState state)
        {
            if (state == null) return;
            state.estimatedBytes = EstimateUndoBytes(state);
            _redoStack.Add(state);
            _redoMemoryBytes += state.estimatedBytes;
            int maxSteps = UndoMaxSteps;
            long budget = UndoBudgetBytes;
            while (_redoStack.Count > maxSteps || (_redoStack.Count > 1 && _redoMemoryBytes > budget))
            {
                UndoState old = _redoStack[0];
                _redoStack.RemoveAt(0);
                _redoMemoryBytes = Math.Max(0L, _redoMemoryBytes - (old != null ? old.estimatedBytes : 0));
            }
        }

        /// <summary>
        /// 撤销/重做前捕获“当前状态”，作为反方向的一步：
        /// 结构/属性 → 当前图层结构快照；像素/分块 → 当前图层整层快照；变换 → 当前各层变换快照；钢笔 → 当前钢笔+选区快照。
        /// </summary>
        private UndoState CaptureOppositeState(UndoState reference)
        {
            if (reference == null) return null;
            string label = reference.label;
            var s = new UndoState { label = label };
            bool any = false;
            if (reference.layerStructure != null || reference.createdLayer != null)
            {
                s.layerStructure = CaptureLayerStructure();
                any = true;
            }
            if (reference.pixels != null || (reference.tiles != null && reference.tiles.Count > 0))
            {
                MaskLayerNode target = reference.layer;
                if (target == null || target.isGroup || target.pixels == null || !ContainsNode(_layerRoots, target)) target = _activeLayer;
                if (target != null && !target.isGroup && target.pixels != null)
                {
                    s.layer = target;
                    s.layerId = target.id;
                    s.pixels = (Color32[])target.pixels.Clone();
                    s.boundsX = target.x;
                    s.boundsY = target.y;
                    s.boundsW = target.w;
                    s.boundsH = target.h;
                    s.layerOpacity = target.opacity;
                    s.layerFill = target.fill;
                    s.layerBlend = target.blendMode;
                    any = true;
                }
            }
            if (reference.pixelSnapshots != null && reference.pixelSnapshots.Count > 0)
            {
                s.pixelSnapshots = new List<TransformLayerSnapshot>();
                for (int i = 0; i < reference.pixelSnapshots.Count; i++)
                {
                    TransformLayerSnapshot snap = reference.pixelSnapshots[i];
                    if (snap != null && snap.layer != null && ContainsNode(_layerRoots, snap.layer))
                        s.pixelSnapshots.Add(CaptureTransformSnapshot(snap.layer));
                }
                if (s.pixelSnapshots.Count > 0) any = true;
            }
            if (reference.penSnapshot)
            {
                UndoState pen = BuildPenUndoState(label);
                s.penSnapshot = true;
                s.penContours = pen.penContours;
                s.penCurrent = pen.penCurrent;
                s.selection = pen.selection;
                s.hasSelection = pen.hasSelection;
                s.selectionCount = pen.selectionCount;
                any = true;
            }
            return any ? s : null;
        }

        private void UndoLast()
        {
            if (_undoStack.Count == 0) return;
            int last = _undoStack.Count - 1;
            UndoState state = _undoStack[last];
            _undoStack.RemoveAt(last);
            if (state == null) return;
            if (state.estimatedBytes <= 0) state.estimatedBytes = EstimateUndoBytes(state);
            _undoMemoryBytes = Math.Max(0L, _undoMemoryBytes - state.estimatedBytes);
            UndoState redo = CaptureOppositeState(state);
            bool changed = ApplyUndoState(state);
            if (!changed) return;
            if (redo != null) PushRedoState(redo);
            SetStatus("已撤销：" + (string.IsNullOrEmpty(state.label) ? "上一步" : state.label), MessageType.Info);
            Repaint();
        }

        private void RedoLast()
        {
            if (_redoStack.Count == 0) return;
            int last = _redoStack.Count - 1;
            UndoState state = _redoStack[last];
            _redoStack.RemoveAt(last);
            if (state == null) return;
            if (state.estimatedBytes <= 0) state.estimatedBytes = EstimateUndoBytes(state);
            _redoMemoryBytes = Math.Max(0L, _redoMemoryBytes - state.estimatedBytes);
            UndoState undo = CaptureOppositeState(state);
            bool changed = ApplyUndoState(state);
            if (!changed) return;
            if (undo != null)
            {
                undo.estimatedBytes = EstimateUndoBytes(undo);
                AddUndoStateWithBudget(undo);
            }
            SetStatus("已重做：" + (string.IsNullOrEmpty(state.label) ? "上一步" : state.label), MessageType.Info);
            Repaint();
        }

        /// <summary>窗口内 Ctrl+Shift+Z / Ctrl+Y 可能重复到达：50ms 内只执行一次。</summary>
        private void RedoFromShortcut()
        {
            double now = EditorApplication.timeSinceStartup;
            if (now - _lastRedoShortcutTime < 0.05) return;
            _lastRedoShortcutTime = now;
            RedoLast();
        }
    }
}

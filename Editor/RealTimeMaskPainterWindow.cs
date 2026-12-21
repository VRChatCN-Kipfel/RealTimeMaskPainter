using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Yuwanovo.MaskPainter
{
    /// <summary>
    /// 实时蒙版绘制 v0.12.13（PSD 16/32-bit（Lr16/Lr32、ZIP 预测/RLE）导入与明确失败原因 + 快捷键焦点修复（点击清焦点；文本编辑时不让普通键但放行 Ctrl+T/Ctrl+Enter 等）+ 图层面板滚轮方向修复/滚动条+拖动回归 + 向下剪贴（Ctrl+Alt+G；CPU 合成、撤销、工程/PSD）+ 移动工具（V；移动图层/移动组）+ 选框 Shift 等边正方形 + 设置面板分组排版；保留 v0.12.12 自适应 1:1 预览/GPU 负原点修复/实时预览 4096 与既有 PSD/图层/保存/图片/WIC 能力）
    /// 布局：左侧窄栏（扫描当前场景贴图 + 画笔 + 保存），右侧大画布（原图上实时画黑白蒙版）。
    /// - 贴图从"当前场景里被材质引用的 Texture2D"扫描列表里选
    /// - 黑白蒙版：RGB=黑白值，Alpha=绘制覆盖度（仅预览用，保存时输出不透明 PNG）
    /// - 网格开关显示当前贴图对应网格的 UV0 线框（不是方格）
    /// - 只新增蒙版 PNG；原贴图只读，不会被覆盖
    /// </summary>
    public sealed partial class RealTimeMaskPainterWindow : EditorWindow
    {
        private const string WindowTitle = "实时蒙版绘制";
        private const string MenuRoot = "实时蒙版绘制";
        private const int PreviewSize = 768;
        // v0.12.12：画布预览不再固定 768；按当前缩放所需的屏幕采样率生成（至少 768 长边，最高不超源像素 1:1，长边上限 4096）。
        private const int PreviewMaxDim = 4096;
        private const int UvWireframeSize = 1024;
        private const int MaxMaskSize = 8192;
        private const float ToolbarHeight = 28f;
        private const float MinZoom = 0.02f;
        private const float MaxZoom = 64f;
        private const int MaxUvEdges = 250000;

        private struct UvSubmeshRef
        {
            public Mesh mesh;
            public int submesh;
        }

        [MenuItem(MenuRoot + "/打开面板", false, 1)]
        public static void Open()
        {
            var existing = Resources.FindObjectsOfTypeAll<RealTimeMaskPainterWindow>();
            for (int i = 0; i < existing.Length; i++)
            {
                if (existing[i] != null)
                {
                    existing[i].Show();
                    existing[i].Focus();
                    return;
                }
            }
            CreateFloatingWindow();
        }

        [MenuItem(MenuRoot + "/重置窗口位置", false, 3)]
        public static void ResetWindowFloating()
        {
            var all = Resources.FindObjectsOfTypeAll<RealTimeMaskPainterWindow>();
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] != null) all[i].Close();
            }
            CreateFloatingWindow();
        }

        // Unity 菜单级快捷键：Alt+Z。即使焦点落到下层 Unity 窗口，也能由菜单快捷键路由到插件撤销。
        [MenuItem(MenuRoot + "/撤销 &z", false, 4)]
        private static void UndoFromMenu()
        {
            var windows = Resources.FindObjectsOfTypeAll<RealTimeMaskPainterWindow>();
            for (int i = 0; i < windows.Length; i++)
            {
                if (windows[i] != null && windows[i]._undoStack.Count > 0)
                {
                    windows[i].UndoFromShortcut();
                    return;
                }
            }
        }

        [MenuItem(MenuRoot + "/重做", false, 5)]
        private static void RedoFromMenu()
        {
            var windows = Resources.FindObjectsOfTypeAll<RealTimeMaskPainterWindow>();
            for (int i = 0; i < windows.Length; i++)
            {
                if (windows[i] != null && windows[i]._redoStack.Count > 0)
                {
                    windows[i].RedoFromShortcut();
                    return;
                }
            }
        }

        [MenuItem("Tools/实时蒙版绘制", false, 100)]
        public static void OpenFromToolsMenu()
        {
            Open();
        }

        [MenuItem("yuwanovo/实时蒙版绘制", false, 10)]
        public static void OpenFromYuwanovoMenu()
        {
            Open();
        }

        private static void CreateFloatingWindow()
        {
            var window = CreateInstance<RealTimeMaskPainterWindow>();
            window.titleContent = new GUIContent(WindowTitle);
            // 中央画布 + 左侧信息栏 + 右侧调色/图层面板；最小宽度需保证画布工具栏与两侧面板不被裁切。
            window.minSize = new Vector2(1440f, 640f);
            // EditorWindow.position 使用逻辑像素；Screen.currentResolution 在 125%/150% 缩放下是物理像素。
            float pp = Mathf.Max(1f, EditorGUIUtility.pixelsPerPoint);
            float physicalWidth = Screen.currentResolution.width;
            float physicalHeight = Screen.currentResolution.height;
#if UNITY_EDITOR_WIN
            // 远程桌面/切换显示器后，Screen.currentResolution 可能仍是主显示器分辨率（如 2560x1440），
            // 而当前会话实际工作区只有 1920x1040；直接按前者开窗会被 Windows 裁小，但 position.width 仍按原值布局，
            // 右侧面板就会被挤出窗口。这里优先用 Win32 的实际工作区。
            try
            {
                NativeRect workArea = new NativeRect();
                if (SystemParametersInfo(0x0030, 0, ref workArea, 0) && workArea.right > workArea.left && workArea.bottom > workArea.top)
                {
                    physicalWidth = workArea.right - workArea.left;
                    physicalHeight = workArea.bottom - workArea.top;
                }
            }
            catch
            {
                // 保持 Screen.currentResolution 回退。
            }
#endif
            float logicalWidth = physicalWidth / pp;
            float logicalHeight = physicalHeight / pp;
            // Screen.currentResolution 可能报告主显示器分辨率（例如远程桌面/切换显示器后与实际工作区不一致），
            // 导致窗口被 Windows 裁到工作区而 position.width 仍是原值，右侧面板被挤出窗口。优先用主窗口所在显示器的工作区。
            try
            {
                DisplayInfo display = Screen.mainWindowDisplayInfo;
                if (display.workArea.width > 0 && display.workArea.height > 0)
                {
                    physicalWidth = display.workArea.width;
                    physicalHeight = display.workArea.height;
                    logicalWidth = physicalWidth / pp;
                    logicalHeight = physicalHeight / pp;
                }
            }
            catch
            {
                // 个别平台/版本不支持 mainWindowDisplayInfo 时回退到 currentResolution。
            }
            float width = Mathf.Clamp(logicalWidth * 0.88f, 1320f, 1800f);
            float height = Mathf.Clamp(logicalHeight * 0.84f, 640f, 1000f);
            width = Mathf.Min(width, Mathf.Max(1440f, logicalWidth - 24f));
            height = Mathf.Min(height, Mathf.Max(640f, logicalHeight - 24f));
            window.ShowUtility();
            window.position = new Rect((logicalWidth - width) * 0.5f, (logicalHeight - height) * 0.5f, width, height);
            window.Focus();
        }

#if UNITY_EDITOR_WIN
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        private struct NativeRect
        {
            public int left;
            public int top;
            public int right;
            public int bottom;
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool SystemParametersInfo(uint uiAction, uint uiParam, ref NativeRect pvParam, uint fWinIni);

        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        private static extern IntPtr FindWindow(string className, string windowName);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool GetClientRect(IntPtr hWnd, out NativeRect rect);
#endif

        /// <summary>
        /// 取本窗口实际客户区的逻辑尺寸。正常情况下与 position.width/height 一致；
        /// 当 Windows 因工作区/远程桌面把窗口裁小、而 Unity 的 position 仍停留在请求值时，用它兜底避免右侧面板被挤出窗口。
        /// </summary>
        private static Vector2 GetActualClientSize()
        {
#if UNITY_EDITOR_WIN
            try
            {
                IntPtr hwnd = FindWindow(null, WindowTitle);
                if (hwnd != IntPtr.Zero)
                {
                    NativeRect r;
                    if (GetClientRect(hwnd, out r) && r.right > 0 && r.bottom > 0)
                    {
                        float pp = Mathf.Max(1f, EditorGUIUtility.pixelsPerPoint);
                        return new Vector2(r.right / pp, r.bottom / pp);
                    }
                }
            }
            catch
            {
                // 非 Windows 或 API 不可用时回退到 position。
            }
#endif
            return Vector2.zero;
        }

        private Texture2D _targetTexture;

        private Texture2D _maskPreview;
        private Texture2D _cursorRing;
        // v0.12.9：画布透明棋盘格（仅 OnGUI 观察用；不进入预览/合成/导出/工程）
        private Texture2D _checkerTex;
        private Color32[] _previewPixels;
        // v0.12.12：预览分辨率自适应（显示像素/画布像素；实际预览像素/画布像素）
        private float _viewDisplayScale;
        private float _previewScale;
        private bool _previewViewDirty;
        private bool _previewViewRefreshScheduled;
        private double _previewViewChangedAt = -10.0;
        private int _maskW;
        private int _maskH;
        /// <summary>一步撤销：可能是蒙版像素快照，也可能是钢笔/选区状态快照。</summary>
        private sealed class UndoState
        {
            public Color32[] pixels;
            public MaskLayerNode layer;
            // v0.12.0：分块写时复制（64×64 tiles）；tiles 与 pixels 二选一。
            public List<UndoTile> tiles;
            public HashSet<long> tileKeys;
            public int layerId;
            public int captureX, captureY, captureW, captureH;
            public bool hasCaptureBounds;
            public long estimatedBytes;
            // v0.12.0：可变图层边界的整层快照（分块撤销在后续版本替换；此字段保证画布外像素可撤销）。
            public int boundsX;
            public int boundsY;
            public int boundsW;
            public int boundsH;
            public int layerOpacity = 255;
            public int layerFill = 255;
            public string layerBlend = MaskBlend.Normal;
            public bool penSnapshot;
            public List<List<PenAnchor>> penContours;
            public List<PenAnchor> penCurrent;
            public byte[] selection;
            public bool hasSelection;
            public int selectionCount;
            public string label;
            // 渐变工具“新建图层”这类结构性一步撤销：移除该层并恢复之前的图层选择/当前层。
            public MaskLayerNode createdLayer;
            public MaskLayerNode restoreActive;
            public MaskLayerNode restoreSelected;
            public List<MaskLayerNode> restoreSelectedNodes;
            public MaskLayerNode restoreAnchor;
            public int restoreGradientNumber;
            // v0.10.0：图层结构快照（增删/移动/编组/解组/显隐/重命名/拖拽）。
            public LayerStructureSnapshot layerStructure;
            // v0.12.1：多图层自由变换/图片作为底图的一次性像素快照（每项含层、像素、bounds、不透明度、混合）。
            public List<TransformLayerSnapshot> pixelSnapshots;
        }

        private readonly List<UndoState> _undoStack = new List<UndoState>();
        // v0.12.9：重做栈（撤销时捕获“撤销前→当前”的逆状态；新操作清空；与撤销同预算上限）
        private readonly List<UndoState> _redoStack = new List<UndoState>();
        private long _redoMemoryBytes;
        private double _lastUndoShortcutTime = -10.0;
        private double _lastRedoShortcutTime = -10.0;
        private bool _dirty;

        private readonly List<Texture2D> _sceneTextures = new List<Texture2D>();
        private readonly Dictionary<Texture2D, List<UvSubmeshRef>> _uvRefs = new Dictionary<Texture2D, List<UvSubmeshRef>>();
        private readonly Dictionary<Texture2D, Texture2D> _thumbnails = new Dictionary<Texture2D, Texture2D>();
        private Vector2 _textureListScroll;
        private string _scanLabel = "";
        private Texture2D _uvWireframe;
        private bool _showUvWireframe = true;

        private string _status = "";
        private MessageType _statusType = MessageType.None;
        private string _lastSavedPath = "";
        private Vector2 _leftScroll;
        private float _layoutHeightForLeft = 900f;

        private readonly MaskBrushSettings _brush = new MaskBrushSettings();
        private MaskBrushSettings _effectiveBrush;
        private float _overlayOpacity = 0.5f;

        private bool _strokeActive;
        private bool _hasLastUv;
        private Vector2 _lastUv;
        private bool _panning;
        private bool _spaceHeld;
        private Vector2 _lastPanMouse;
        private float _zoom = 1f;
        private Vector2 _pan;
        private int _displayMode; // 0=在原图上绘制 1=半透明蒙板 2=仅黑白蒙版 3=仅彩色图层

        private bool _hoverInCanvas;
        private Vector2 _hoverMouse;
        private Rect _drawRect;

        private void OnEnable()
        {
            titleContent = new GUIContent(WindowTitle);
            wantsMouseMove = true;
            EnsureCursorRing();
            ClearMask();
            InitializeTools();
            RegisterRealtimePreviewHooks();
            InitializeColorDefaults();
            _hudLine = "";
            _hudNextSampleAt = 0;
            MaskSceneSaveLock.OnWindowEnable(MaskPainterSettings.LockSceneSave);
            _currentRecoveryPath = "";
            ScanRecoveries();
            if (Selection.activeGameObject != null)
            {
                ScanSelectedObject();
            }
            else
            {
                _sceneTextures.Clear();
                _uvRefs.Clear();
                _scanLabel = "";
                SetStatus("请先在 Hierarchy 选中模型后点『扫描选中物体』，或点『扫描整个场景』。", MessageType.Info);
            }
        }

        private void OnDisable()
        {
            wantsMouseMove = false;
            WriteRecoveryOnDisableIfNeeded();
            MaskSceneSaveLock.OnWindowDisable();
            DisposeHud();
            MaskGpuCompositor.Dispose();
            UnregisterRealtimePreviewHooks();
            RestoreRealtimePreview(false);
            CleanupTools();
            DestroyThumbnails();
            DestroyCheckerTexture();
            if (_maskPreview != null) { DestroyImmediate(_maskPreview); _maskPreview = null; }
            if (_cursorRing != null) { DestroyImmediate(_cursorRing); _cursorRing = null; }
            if (_uvWireframe != null) { DestroyImmediate(_uvWireframe); _uvWireframe = null; }
            DestroyColorTextures();
            DestroyAllLayerThumbnails();
            ClearDocumentCache();
            ClearLayerState();
            _previewPixels = null;
            ClearUndoRedoHistory();
        }

        // ------------------------------------------------------------
        // 当前场景贴图扫描 / UV 线框
        // ------------------------------------------------------------

        private void ScanSelectedObject()
        {
            GameObject go = Selection.activeGameObject;
            if (go == null)
            {
                SetStatus("当前没有选中场景物体。", MessageType.Warning);
                return;
            }
            ScanTextures(new[] { go }, "选中物体「" + go.name + "」");
        }

        private void ScanWholeScene()
        {
            Scene scene = SceneManager.GetActiveScene();
            if (!scene.IsValid())
            {
                SetStatus("当前没有有效场景。", MessageType.Warning);
                return;
            }
            ScanTextures(scene.GetRootGameObjects(), "整个场景「" + scene.name + "」");
        }

        private void ScanTextures(GameObject[] roots, string scopeLabel)
        {
            _sceneTextures.Clear();
            _uvRefs.Clear();
            DestroyThumbnails();
            _scanLabel = scopeLabel ?? "";
            var found = new Dictionary<Texture2D, Dictionary<long, UvSubmeshRef>>();

            if (roots != null)
            {
                for (int r = 0; r < roots.Length; r++)
                {
                    GameObject root = roots[r];
                    if (root == null) continue;
                    Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
                    for (int ri = 0; ri < renderers.Length; ri++)
                    {
                        Renderer renderer = renderers[ri];
                        if (renderer == null) continue;
                        Material[] materials = renderer.sharedMaterials;
                        if (materials == null || materials.Length == 0) continue;
                        Mesh mesh = null;
                        SkinnedMeshRenderer smr = renderer as SkinnedMeshRenderer;
                        if (smr != null)
                        {
                            mesh = smr.sharedMesh;
                        }
                        else
                        {
                            MeshFilter mf = renderer.GetComponent<MeshFilter>();
                            if (mf != null) mesh = mf.sharedMesh;
                        }
                        int meshSubCount = mesh != null ? mesh.subMeshCount : 0;
                        // 贴图收集不依赖网格；只有能对上子网格时才记录 UV 线框引用。
                        for (int sub = 0; sub < materials.Length; sub++)
                        {
                            Material mat = materials[sub];
                            if (mat == null) continue;
                            string[] props = mat.GetTexturePropertyNames();
                            for (int pi = 0; pi < props.Length; pi++)
                            {
                                Texture2D tex = mat.GetTexture(props[pi]) as Texture2D;
                                if (tex == null) continue;
                                Dictionary<long, UvSubmeshRef> map;
                                if (!found.TryGetValue(tex, out map))
                                {
                                    map = new Dictionary<long, UvSubmeshRef>();
                                    found[tex] = map;
                                }
                                if (mesh != null && sub < meshSubCount)
                                {
                                    long key = ((long)mesh.GetInstanceID() << 32) | (uint)sub;
                                    if (!map.ContainsKey(key))
                                    {
                                        map[key] = new UvSubmeshRef { mesh = mesh, submesh = sub };
                                    }
                                }
                            }
                        }
                    }
                }
            }

            foreach (KeyValuePair<Texture2D, Dictionary<long, UvSubmeshRef>> pair in found)
            {
                _sceneTextures.Add(pair.Key);
                _uvRefs[pair.Key] = new List<UvSubmeshRef>(pair.Value.Values);
            }
            _sceneTextures.Sort(CompareTextures);

            if (_targetTexture != null)
            {
                BuildUvWireframe(_targetTexture);
            }
            SetStatus("扫描" + _scanLabel + "：找到 " + _sceneTextures.Count + " 张贴图。", MessageType.Info);
            Repaint();
        }

        private static int CompareTextures(Texture2D a, Texture2D b)
        {
            if (a == b) return 0;
            if (a == null) return 1;
            if (b == null) return -1;
            int c = string.Compare(a.name, b.name, StringComparison.OrdinalIgnoreCase);
            if (c != 0) return c;
            return string.Compare(AssetDatabase.GetAssetPath(a), AssetDatabase.GetAssetPath(b), StringComparison.OrdinalIgnoreCase);
        }

        private void BuildUvWireframe(Texture2D texture)
        {
            InvalidateUvIslandSet();
            if (_uvWireframe != null)
            {
                DestroyImmediate(_uvWireframe);
                _uvWireframe = null;
            }
            if (texture == null) return;
            List<UvSubmeshRef> refs;
            if (!_uvRefs.TryGetValue(texture, out refs) || refs.Count == 0) return;

            var edges = new HashSet<long>();
            for (int r = 0; r < refs.Count; r++)
            {
                Mesh mesh = refs[r].mesh;
                if (mesh == null) continue;
                Vector2[] uvs;
                try { uvs = mesh.uv; }
                catch (Exception) { continue; }
                if (uvs == null || uvs.Length == 0) continue;
                int[] triangles;
                try { triangles = mesh.GetTriangles(refs[r].submesh); }
                catch (Exception) { continue; }
                if (triangles == null) continue;

                for (int i = 0; i + 2 < triangles.Length; i += 3)
                {
                    int a = triangles[i];
                    int b = triangles[i + 1];
                    int c = triangles[i + 2];
                    if (a >= uvs.Length || b >= uvs.Length || c >= uvs.Length) continue;
                    AddUvEdge(uvs[a], uvs[b], edges);
                    AddUvEdge(uvs[b], uvs[c], edges);
                    AddUvEdge(uvs[c], uvs[a], edges);
                    if (edges.Count >= MaxUvEdges) break;
                }
                if (edges.Count >= MaxUvEdges) break;
            }
            if (edges.Count == 0) return;

            int size = UvWireframeSize;
            var pixels = new Color32[size * size];
            foreach (long key in edges)
            {
                int q0 = (int)((key >> 24) & 0xFFFFFF);
                int q1 = (int)(key & 0xFFFFFF);
                int x0 = Mathf.Clamp(Mathf.RoundToInt((q0 >> 12) * (size - 1f) / 4095f), 0, size - 1);
                int y0 = Mathf.Clamp(Mathf.RoundToInt((q0 & 0xFFF) * (size - 1f) / 4095f), 0, size - 1);
                int x1 = Mathf.Clamp(Mathf.RoundToInt((q1 >> 12) * (size - 1f) / 4095f), 0, size - 1);
                int y1 = Mathf.Clamp(Mathf.RoundToInt((q1 & 0xFFF) * (size - 1f) / 4095f), 0, size - 1);
                DrawWireframeLine(pixels, size, x0, y0, x1, y1);
            }

            Texture2D wire = new Texture2D(size, size, TextureFormat.RGBA32, false, false);
            wire.hideFlags = HideFlags.HideAndDontSave;
            wire.wrapMode = TextureWrapMode.Clamp;
            wire.filterMode = FilterMode.Bilinear;
            wire.SetPixels32(pixels);
            wire.Apply(false);
            _uvWireframe = wire;
        }

        private static bool TryQuantizeUv(Vector2 uv, out int id)
        {
            id = 0;
            if (float.IsNaN(uv.x) || float.IsNaN(uv.y) || float.IsInfinity(uv.x) || float.IsInfinity(uv.y)) return false;
            if (uv.x < -0.05f || uv.x > 1.05f || uv.y < -0.05f || uv.y > 1.05f) return false;
            int qx = Mathf.Clamp(Mathf.RoundToInt(Mathf.Clamp01(uv.x) * 4095f), 0, 4095);
            int qy = Mathf.Clamp(Mathf.RoundToInt(Mathf.Clamp01(uv.y) * 4095f), 0, 4095);
            id = (qx << 12) | qy;
            return true;
        }

        private static void AddUvEdge(Vector2 a, Vector2 b, HashSet<long> edges)
        {
            if (edges.Count >= MaxUvEdges) return;
            int qa;
            int qb;
            if (!TryQuantizeUv(a, out qa) || !TryQuantizeUv(b, out qb) || qa == qb) return;
            int lo = Mathf.Min(qa, qb);
            int hi = Mathf.Max(qa, qb);
            edges.Add(((long)lo << 24) | (uint)hi);
        }

        private static void DrawWireframeLine(Color32[] pixels, int size, int x0, int y0, int x1, int y1)
        {
            int dx = Mathf.Abs(x1 - x0);
            int sx = x0 < x1 ? 1 : -1;
            int dy = -Mathf.Abs(y1 - y0);
            int sy = y0 < y1 ? 1 : -1;
            int err = dx + dy;
            while (true)
            {
                // 细的青色半透明线：亮/暗贴图上都能看见，又不会把原图糊满
                PlotWirePixel(pixels, size, x0, y0, new Color32(80, 255, 255, 105));
                if (x0 == x1 && y0 == y1) break;
                int e2 = 2 * err;
                if (e2 >= dy)
                {
                    err += dy;
                    x0 += sx;
                }
                if (e2 <= dx)
                {
                    err += dx;
                    y0 += sy;
                }
            }
        }

        private static void PlotWirePixel(Color32[] pixels, int size, int x, int y, Color32 c)
        {
            if (x < 0 || y < 0 || x >= size || y >= size) return;
            int index = y * size + x;
            Color32 old = pixels[index];
            if (c.a >= old.a) pixels[index] = c;
        }

        private string GetTextureTooltip(Texture2D texture)
        {
            List<UvSubmeshRef> refs;
            int count = _uvRefs.TryGetValue(texture, out refs) ? refs.Count : 0;
            return GetAssetDisplayPath(texture) + "\n" + texture.width + "×" + texture.height + " · " + count + " 个子网格引用";
        }

        private void DestroyThumbnails()
        {
            foreach (KeyValuePair<Texture2D, Texture2D> pair in _thumbnails)
            {
                if (pair.Value != null) DestroyImmediate(pair.Value);
            }
            _thumbnails.Clear();
        }

        private Texture2D GetTextureThumbnail(Texture2D texture)
        {
            if (texture == null) return null;
            Texture2D thumbnail;
            if (_thumbnails.TryGetValue(texture, out thumbnail) && thumbnail != null) return thumbnail;
            const int maxSize = 48;
            int srcW = Mathf.Max(1, texture.width);
            int srcH = Mathf.Max(1, texture.height);
            int tw;
            int th;
            if (srcW >= srcH)
            {
                tw = maxSize;
                th = Mathf.Clamp(Mathf.RoundToInt(maxSize * (float)srcH / srcW), 1, maxSize);
            }
            else
            {
                th = maxSize;
                tw = Mathf.Clamp(Mathf.RoundToInt(maxSize * (float)srcW / srcH), 1, maxSize);
            }
            // 缩略图用于界面显示：用 sRGB 读写保留原始观感，避免比真实贴图偏暗。
            RenderTexture rt = RenderTexture.GetTemporary(tw, th, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            RenderTexture previous = RenderTexture.active;
            try
            {
                Graphics.Blit(texture, rt);
                RenderTexture.active = rt;
                thumbnail = new Texture2D(tw, th, TextureFormat.RGBA32, false, false);
                thumbnail.hideFlags = HideFlags.HideAndDontSave;
                thumbnail.wrapMode = TextureWrapMode.Clamp;
                thumbnail.filterMode = FilterMode.Bilinear;
                thumbnail.ReadPixels(new Rect(0, 0, tw, th), 0, 0, false);
                thumbnail.Apply(false);
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(rt);
            }
            _thumbnails[texture] = thumbnail;
            return thumbnail;
        }

        private void DrawTextureRow(Texture2D texture)
        {
            bool isTarget = texture == _targetTexture;
            Rect row = GUILayoutUtility.GetRect(0f, 44f, GUILayout.ExpandWidth(true));
            if (Event.current.type == EventType.Repaint)
            {
                EditorGUI.DrawRect(row, isTarget ? new Color(0.24f, 0.48f, 0.8f, 0.55f) : new Color(0f, 0f, 0f, 0.10f));
                Texture2D thumbnail = GetTextureThumbnail(texture);
                if (thumbnail != null)
                {
                    GUI.DrawTexture(new Rect(row.x + 2f, row.y + 3f, 38f, 38f), thumbnail, ScaleMode.ScaleToFit, true);
                }
                GUI.Label(new Rect(row.x + 46f, row.y + 3f, row.width - 48f, 18f), texture.name, EditorStyles.miniBoldLabel);
                GUI.Label(new Rect(row.x + 46f, row.y + 21f, row.width - 48f, 16f), texture.width + " × " + texture.height, EditorStyles.miniLabel);
            }
            if (GUI.Button(row, new GUIContent(string.Empty, GetTextureTooltip(texture)), GUIStyle.none))
            {
                SetTargetTexture(texture);
            }
        }

        // ------------------------------------------------------------
        // 原始贴图 / 蒙版副本
        // ------------------------------------------------------------

        private void SetTargetTexture(Texture2D texture)
        {
            if (texture == _targetTexture)
            {
                // v0.12.3：再次选择当前贴图时，确保“默认底图层”= 所选贴图（旧工程/旧缓存自动迁移；已有底图层不覆盖用户编辑）。
                if (texture != null && _maskW > 0 && _maskH > 0 && HasValidMaskData())
                {
                    bool changed = EnsureSelectedTextureAsDefaultLayer(texture);
                    if (changed)
                    {
                        SetStatus("已把所选贴图作为默认底图层：" + GetAssetDisplayPath(texture) + "（图层 " + CountLeafLayers() + "，当前：" + ShortenName(_activeLayer.name, 14) + "）。", MessageType.Info);
                        Repaint();
                    }
                }
                return;
            }
            if (_maskW > 0 && HasValidMaskData() && _dirty && texture != null)
            {
                if (!ConfirmSaveBeforeLeave("切换贴图")) return;
            }
            // 切图前先恢复旧贴图带来的场景材质预览，避免把旧预览留在模型上。
            RestoreRealtimePreview(false);
            CacheCurrentDocument();
            _targetTexture = texture;
            // v0.12.3：选贴图 = 以所选贴图为默认底图层（内容层）；此标志在恢复/新建后由 EnsureSelectedTextureAsDefaultLayer 置位。
            _baseSource = BaseSourceKind.TargetTexture;
            _baseIsLayer = false;
            InvalidateBasePixels();
            ResetFileSaveState();
            _zoom = 1f;
            _pan = Vector2.zero;
            _strokeActive = false;
            _panning = false;
            _hasLastUv = false;
            _hoverInCanvas = false;
            if (_targetTexture == null)
            {
                ClearMask();
                SetStatus("请在左侧场景贴图列表中选择原始贴图。", MessageType.Info);
                return;
            }

            int w = Mathf.Min(_targetTexture.width, MaxMaskSize);
            int h = Mathf.Min(_targetTexture.height, MaxMaskSize);
            _docName = string.IsNullOrEmpty(_targetTexture.name) ? "场景贴图" : _targetTexture.name;
            _docKey = "tex:" + _targetTexture.GetInstanceID();
            if (TryRestoreCachedDocument(_targetTexture, w, h))
            {
                _baseSource = BaseSourceKind.TargetTexture;
                _docName = string.IsNullOrEmpty(_targetTexture.name) ? "场景贴图" : _targetTexture.name;
                _docKey = "tex:" + _targetTexture.GetInstanceID();
                BuildUvWireframe(_targetTexture);
                // 参考底图按当前贴图重建（仅作吸管/魔棒/快速选择参考，不参与合成）。
                if (_basePixels == null || _basePixels.Length != _maskW * _maskH || _basePixelsFor != _targetTexture)
                {
                    InvalidateBasePixels();
                    EnsureBasePixels();
                }
                bool wasBaseLayer = _baseIsLayer && FindBaseLayer() != null;
                if (!wasBaseLayer)
                {
                    _baseIsLayer = false;
                    EnsureSelectedTextureAsDefaultLayer(_targetTexture);
                }
                else
                {
                    UpdateMaskPreview();
                }
                ApplyRealtimePreviewIfNeeded();
                string restored = "已恢复该贴图的图层文档：" + GetAssetDisplayPath(_targetTexture) + "（图层 " + CountLeafLayers() + "，当前：" + ShortenName(_activeLayer.name, 14) + "；默认底图层=所选贴图，可直接编辑）。";
                if (_uvWireframe == null) restored += "（未找到 UV 线框）";
                restored += RealtimePreviewSummary();
                SetStatus(restored, MessageType.Info);
                Repaint();
                return;
            }
            CreateMask(w, h);
            _baseSource = BaseSourceKind.TargetTexture;
            _docName = string.IsNullOrEmpty(_targetTexture.name) ? "场景贴图" : _targetTexture.name;
            _docKey = "tex:" + _targetTexture.GetInstanceID();
            BuildUvWireframe(_targetTexture);
            EnsureSelectedTextureAsDefaultLayer(_targetTexture);
            _dirty = false; // 新贴图文档：默认图层由所选贴图生成，不算未保存更改
            ApplyRealtimePreviewIfNeeded();
            string msg = "已载入贴图：" + GetAssetDisplayPath(_targetTexture) + "；默认底图层「" + _activeLayer.name + "」= 所选贴图，可直接画/擦/变换（" + w + "×" + h + "；其它图层可叠加其上）。";
            if (_targetTexture.width > MaxMaskSize || _targetTexture.height > MaxMaskSize)
            {
                msg += "（贴图超过 " + MaxMaskSize + "，按上限处理）";
            }
            if (_uvWireframe == null)
            {
                msg += "（未找到 UV 线框）";
            }
            msg += RealtimePreviewSummary();
            SetStatus(msg, MessageType.Info);
        }

        private void LoadMaskCopy(Texture2D source)
        {
            if (source == null) return;
            if (_maskW <= 0 || _maskH <= 0)
            {
                SetStatus("先选择贴图、打开工程或拖入图片，再载入蒙版。", MessageType.Warning);
                return;
            }
            if (!HasValidMaskData()) CreateMask(_maskW, _maskH);
            if (!HasValidMaskData()) return;
            if (_transformActive) ConfirmTransform();
            MaskLayerNode target = _activeLayer != null && !_activeLayer.isGroup ? _activeLayer : FirstSelectedLayer();
            if (target == null || target.isGroup)
            {
                SetStatus("载入蒙版/图片：请先在图层列表选中一个像素图层（分组请先展开并选中子层）。", MessageType.Warning);
                return;
            }
            _activeLayer = target;
            SelectOnly(target);
            var loaded = new Color32[_maskW * _maskH];
            CopyTexturePixels(source, loaded, _maskW, _maskH);
            byte[] sel = ActiveSelectionMask();
            if (sel != null) EnsureLayerCoversCanvas(target);
            PushUndoForCurrentOperation(sel, "载入蒙版/图片");
            LoadCanvasPixelsIntoLayer(target, loaded, sel);
            target.name = "载入_" + (string.IsNullOrEmpty(source.name) ? "图片" : source.name);
            SelectOnly(target);
            MarkEdited();
            SetStatus("已把蒙版/图片载入" + (sel != null ? "选区内的" : "") + "当前选中图层「" + target.name + "」：" + GetAssetDisplayPath(source) + "；其它图层不动，可继续绘制/自由变换。", MessageType.Info);
        }

        private void CreateMask(int width, int height)
        {
            if (_transformActive) EndTransformState();
            ResetSelectionAndPen();
            InvalidateBasePixels();
            _baseSource = _targetTexture != null ? BaseSourceKind.TargetTexture : BaseSourceKind.None;
            _baseIsLayer = false;
            InvalidatePreviewBBox();
            _maskW = Mathf.Clamp(width, 1, MaxMaskSize);
            _maskH = Mathf.Clamp(height, 1, MaxMaskSize);
            // 每个贴图建立独立图层栈；新图层像素全透明（未绘制）。
            InitializeLayersForNewMask();

            ClearUndoRedoHistory();
            _dirty = false;
            _lastSavedPath = string.Empty;
            _strokeActive = false;
            _hasLastUv = false;
            _panning = false;
            _zoom = 1f;
            _pan = Vector2.zero;
            _hoverInCanvas = false;
            UpdateMaskPreview();
            Repaint();
        }

        private void ClearMask()
        {
            RestoreRealtimePreview(false);
            if (_transformActive) EndTransformState();
            ResetSelectionAndPen();
            InvalidateBasePixels();
            MaskGpuCompositor.ResetCache();
            if (_maskPreview != null) { DestroyImmediate(_maskPreview); _maskPreview = null; }
            if (_uvWireframe != null) { DestroyImmediate(_uvWireframe); _uvWireframe = null; }
            InvalidateUvIslandSet();
            ClearLayerState();
            _previewPixels = null;
            _maskW = 0;
            _maskH = 0;
            _targetTexture = null;
            _baseSource = BaseSourceKind.None;
            _baseIsLayer = false;
            _docName = "";
            _docKey = "";
            InvalidatePreviewBBox();
            ClearUndoRedoHistory();
            _dirty = false;
            ResetFileSaveState();
            _strokeActive = false;
            _panning = false;
            _hasLastUv = false;
            _hoverInCanvas = false;
            Repaint();
        }

        private static void CopyTexturePixels(Texture source, Color32[] destination, int width, int height)
        {
            if (source == null || destination == null) return;
            var texture2D = source as Texture2D;
            if (texture2D != null && texture2D.isReadable && texture2D.width == width && texture2D.height == height &&
                destination.Length == width * height)
            {
                var sourcePixels = texture2D.GetPixels32();
                if (sourcePixels != null && sourcePixels.Length == destination.Length)
                {
                    Array.Copy(sourcePixels, destination, destination.Length);
                    return;
                }
            }
            // 不可读贴图（常见于未勾选 Read/Write 的素材贴图）：必须在 sRGB 下读回，
            // 否则 Linear 色彩空间工程里线性化的字节会被当成 sRGB 使用（取色/魔棒/快速选择/实时预览底色都会偏暗）。
            RenderTexture rt = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            RenderTexture previous = RenderTexture.active;
            try
            {
                Graphics.Blit(source, rt);
                RenderTexture.active = rt;
                Texture2D temp = new Texture2D(width, height, TextureFormat.RGBA32, false, false);
                try
                {
                    temp.ReadPixels(new Rect(0, 0, width, height), 0, 0, false);
                    temp.Apply(false);
                    var pixels = temp.GetPixels32();
                    if (pixels != null)
                    {
                        Array.Copy(pixels, destination, Mathf.Min(pixels.Length, destination.Length));
                    }
                }
                finally
                {
                    DestroyImmediate(temp);
                }
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(rt);
            }
        }

        // ------------------------------------------------------------
        // 实时预览 / 光标
        // ------------------------------------------------------------

        private void EnsureCursorRing()
        {
            if (_cursorRing != null) return;
            const int n = 64;
            _cursorRing = new Texture2D(n, n, TextureFormat.RGBA32, false, false);
            _cursorRing.hideFlags = HideFlags.HideAndDontSave;
            _cursorRing.wrapMode = TextureWrapMode.Clamp;
            var px = new Color32[n * n];
            Vector2 c = new Vector2((n - 1) * 0.5f, (n - 1) * 0.5f);
            for (int y = 0; y < n; y++)
            {
                for (int x = 0; x < n; x++)
                {
                    float d = Vector2.Distance(new Vector2(x, y), c);
                    if (Mathf.Abs(d - 27f) <= 2.2f)
                        px[y * n + x] = new Color32(255, 255, 255, 255);
                    else
                        px[y * n + x] = new Color32(255, 255, 255, 0);
                }
            }
            _cursorRing.SetPixels32(px);
            _cursorRing.Apply(false);
        }

        private void UpdateMaskPreview()
        {
            if (!HasValidMaskData())
            {
                if (_targetTexture != null || _layerRoots.Count > 0 || _maskW > 0 || _maskH > 0)
                {
                    ClearMask();
                    SetStatus("蒙版数据状态异常，已重置，请重新选择贴图。", MessageType.Warning);
                }
                return;
            }
            UpdateMaskPreviewFromLayers();
            UpdateRealtimePreviewTexture();
        }

        /// <summary>
        /// v0.12.12：按当前预览 bounds 与屏幕采样率计算预览比例。
        /// viewScale = 当前画布显示比例 × EditorGUIUtility.pixelsPerPoint（GUI 点→物理像素）；
        /// 目标：1 预览像素 ≈ 1 物理屏幕像素，不低于 768 长边（性能下限），不超过源像素 1:1 与 PreviewMaxDim。
        /// </summary>
        private float ComputePreviewTargetScale(int bw, int bh)
        {
            float maxDim = Mathf.Max(1f, Mathf.Max(bw, bh));
            float minScale = Mathf.Min(1f, PreviewSize / maxDim);
            float viewScale = _viewDisplayScale > 0f ? _viewDisplayScale * EditorGUIUtility.pixelsPerPoint : 0f;
            float s = viewScale > 0f ? Mathf.Clamp(viewScale, minScale, 1f) : minScale;
            if (maxDim * s > PreviewMaxDim) s = PreviewMaxDim / maxDim;
            return s;
        }

        /// <summary>缩放/窗口尺寸变化后，防抖刷新预览分辨率（滚轮连续缩放期间先保持旧纹理，停 100ms 后按新比例重建）。</summary>
        private void SchedulePreviewViewRefresh()
        {
            _previewViewDirty = true;
            _previewViewChangedAt = EditorApplication.timeSinceStartup;
            if (_previewViewRefreshScheduled) return;
            _previewViewRefreshScheduled = true;
            EditorApplication.delayCall += FlushPreviewViewRefresh;
        }

        private void FlushPreviewViewRefresh()
        {
            _previewViewRefreshScheduled = false;
            if (this == null || !_previewViewDirty) return;
            if (EditorApplication.timeSinceStartup - _previewViewChangedAt < 0.10)
            {
                _previewViewRefreshScheduled = true;
                EditorApplication.delayCall += FlushPreviewViewRefresh;
                return;
            }
            _previewViewDirty = false;
            if (!HasValidMaskData()) return;
            UpdateMaskPreviewFromLayers();
            Repaint();
        }

        /// <summary>预览被 4096 上限/分辨率下限限制时的显式提示（不静默降级）；正常缩放时返回空串。</summary>
        private string PreviewQualitySuffix()
        {
            string s = "";
            if (_viewDisplayScale > 0f && _previewScale > 0f && HasValidMaskData())
            {
                float needed = Mathf.Min(1f, _viewDisplayScale * EditorGUIUtility.pixelsPerPoint);
                if (needed > 1e-4f && _previewScale + 0.01f < needed)
                    s += " · 预览降采样 " + (_previewScale / needed).ToString("0.00") + "×（上限 " + PreviewMaxDim + "）";
            }
            if (_realtimePreviewEnabled && _targetTexture != null && Mathf.Max(_targetTexture.width, _targetTexture.height) > RealtimePreviewMaxDim)
                s += " · 实时预览降采样（≤" + RealtimePreviewMaxDim + "）";
            return s;
        }

        /// <summary>蒙版尺寸与像素数组必须一致，避免 OnGUI 中越界或写入错位。</summary>
        private bool HasValidMaskData()
        {
            return _maskW > 0 && _maskH > 0 && _layerRoots.Count > 0 &&
                   _activeLayer != null && !_activeLayer.isGroup && HasLayerPixels(_activeLayer);
        }

        // ------------------------------------------------------------
        // OnGUI：左侧信息栏 + 竖排工具列 + 中央画布 + 右侧调色/图层面板
        // ------------------------------------------------------------

        private void OnGUI()
        {
            // v0.12.13：点击窗口内任意位置（画布/图层/按钮）时先结束文本编辑并释放键盘焦点。
            // 旧行为：点击画布不会清掉图层名称 TextField 的 keyboardControl，EditorGUIUtility.editingTextField
            // 一直为 true，导致 ProcessWindowHotkeys 全部提前 return（Ctrl+T / Ctrl+Enter / B/E/M... 失效）。
            if (Event.current != null && Event.current.type == EventType.MouseDown && Event.current.button == 0)
                BlurTextFocus();
            if (HandleFileDragAndDrop()) return;
            HandleWindowHotkeys();

            // position 是 Unity 记录的逻辑尺寸；窗口被系统裁小时它可能仍是旧值。用实际客户区尺寸做上限，
            // 保证左栏/画布/右侧调色与图层面板始终落在可见窗口内。
            Vector2 clientSize = GetActualClientSize();
            float layoutWidth = clientSize.x > 1f ? Mathf.Min(position.width, clientSize.x) : position.width;
            float layoutHeight = clientSize.y > 1f ? Mathf.Min(position.height, clientSize.y) : position.height;
            _layoutHeightForLeft = layoutHeight;
            float leftWidth = Mathf.Clamp(layoutWidth * 0.18f, 200f, 260f);
            float fullHeight = layoutHeight - 16f;
            Rect leftRect = new Rect(8f, 8f, leftWidth, fullHeight);
            Rect toolColumnRect = new Rect(leftRect.xMax + 6f, 8f, 64f, fullHeight);
            Rect rightPanelRect = new Rect(layoutWidth - 8f - RightPanelWidth, 8f, RightPanelWidth, fullHeight);
            Rect rightRect = new Rect(toolColumnRect.xMax + 6f, 8f, Mathf.Max(120f, rightPanelRect.x - 8f - (toolColumnRect.xMax + 6f)), fullHeight);
            Rect canvasBarRect = new Rect(rightRect.x, rightRect.y, rightRect.width, ToolbarHeight);
            GUILayout.BeginArea(canvasBarRect);
            DrawCanvasToolbar();
            GUILayout.EndArea();
            bool undoWarn = ShouldShowUndoMemoryWarning(out bool undoWarnRed, out float undoWarnRatio);
            float undoWarnHeight = undoWarn ? 22f : 0f;
            if (undoWarn)
            {
                DrawUndoMemoryWarning(new Rect(rightRect.x, rightRect.y + ToolbarHeight, rightRect.width, undoWarnHeight));
            }
            float canvasTop = rightRect.y + ToolbarHeight + 6f + undoWarnHeight;
            Rect canvasRect = new Rect(rightRect.x, canvasTop, rightRect.width, rightRect.yMax - canvasTop);

            float oldLabelWidth = EditorGUIUtility.labelWidth;
            EditorGUIUtility.labelWidth = 66f;
            // 保存/导出固定在左栏底部，不随内容滚动，随时可点；其余内容在上方滚动区。
                const float saveFooterHeight = 198f;
            float leftScrollHeight = Mathf.Max(80f, fullHeight - saveFooterHeight - 4f);
            Rect leftScrollRect = new Rect(leftRect.x, leftRect.y, leftRect.width, leftScrollHeight);
            Rect saveFooterRect = new Rect(leftRect.x, leftRect.yMax - saveFooterHeight, leftRect.width, saveFooterHeight);
            GUILayout.BeginArea(leftScrollRect);
            _leftScroll = EditorGUILayout.BeginScrollView(_leftScroll, GUILayout.Width(leftWidth - 2f), GUILayout.Height(leftScrollHeight - 2f));
            DrawLeftPanel();
            EditorGUILayout.EndScrollView();
            GUILayout.EndArea();
            DrawSaveFooter(saveFooterRect);
            EditorGUIUtility.labelWidth = oldLabelWidth;

            GUILayout.BeginArea(toolColumnRect);
            DrawVerticalToolColumn();
            GUILayout.EndArea();

            DrawRightPanel(rightPanelRect);

            if (_maskW <= 0 || _maskH <= 0 || !HasValidMaskData())
            {
                if (Event.current.type == EventType.Repaint)
                {
                    EditorGUI.HelpBox(canvasRect, "在左侧扫描并选择一张贴图，\n或拖入图片/PSD/打开工程，然后在中央画布绘制；右侧调色与图层。", MessageType.Info);
                }
                DrawDropOverlay();
                return;
            }

            DrawCanvas(canvasRect);
            if (_transformActive) DrawTransformBar(canvasRect);
            DrawDropOverlay();
        }

        private void DrawLeftPanel()
        {
            EditorGUILayout.Space(4f);
            GUILayout.Label("实时蒙版绘制 v" + AppVersionLabel, EditorStyles.boldLabel);
            EditorGUILayout.LabelField("选贴图 → 建立选区 → 绘制/渐变 → 右侧调色与图层 → 底部保存。", EditorStyles.wordWrappedMiniLabel);
            if (!string.IsNullOrEmpty(_status))
            {
                if (_statusType == MessageType.Info)
                    EditorGUILayout.LabelField(_status, EditorStyles.wordWrappedMiniLabel);
                else
                    EditorGUILayout.HelpBox(_status, _statusType);
            }

            DrawSectionHeader("贴图（" + _sceneTextures.Count + "）");
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(Selection.activeGameObject == null))
                {
                    if (GUILayout.Button(new GUIContent("扫描选中物体", "扫描当前选中的场景物体（含其子物体）的全部材质贴图"), GUILayout.Height(22f)))
                    {
                        ScanSelectedObject();
                    }
                }
                if (GUILayout.Button(new GUIContent("扫描整个场景", "扫描当前激活场景里所有 Renderer 材质的贴图"), GUILayout.Height(22f)))
                {
                    ScanWholeScene();
                }
            }
            if (!string.IsNullOrEmpty(_scanLabel))
            {
                EditorGUILayout.LabelField("扫描范围：" + _scanLabel, EditorStyles.wordWrappedMiniLabel);
            }
            if (_sceneTextures.Count == 0)
            {
                EditorGUILayout.LabelField("还没有扫描结果：先选中模型后点『扫描选中物体』，或点『扫描整个场景』。", EditorStyles.wordWrappedMiniLabel);
            }
            else
            {
                // 窗高较小时压缩贴图列表，让“选区 / 工具选项”尽量在首屏可见；保存栏始终固定在底部。
                float maxListHeight = Mathf.Clamp(_layoutHeightForLeft - 500f, 110f, 200f);
                float listHeight = Mathf.Clamp(_sceneTextures.Count * 46f + 4f, 50f, maxListHeight);
                _textureListScroll = EditorGUILayout.BeginScrollView(_textureListScroll, GUILayout.Height(listHeight));
                for (int i = 0; i < _sceneTextures.Count; i++)
                {
                    Texture2D tex = _sceneTextures[i];
                    if (tex == null) continue;
                    DrawTextureRow(tex);
                }
                EditorGUILayout.EndScrollView();
            }
            if (_targetTexture != null)
            {
                EditorGUILayout.LabelField("当前：" + _targetTexture.name + "  →  画布 " + _maskW + "×" + _maskH + " · 图层 " + CountLeafLayers(), EditorStyles.wordWrappedMiniLabel);
                if (_targetTexture.width > MaxMaskSize || _targetTexture.height > MaxMaskSize)
                {
                    EditorGUILayout.LabelField("贴图超过 " + MaxMaskSize + "，蒙版按上限处理。", EditorStyles.wordWrappedMiniLabel);
                }
            }
            else if (_maskW > 0 && _maskH > 0)
            {
                EditorGUILayout.LabelField("当前：" + DocumentDisplayName() + "  →  画布 " + _maskW + "×" + _maskH + " · 图层 " + CountLeafLayers(), EditorStyles.wordWrappedMiniLabel);
            }

            DrawSectionHeader("图片 / PSD（拖入或添加）");
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(new GUIContent("添加图片…", "PNG/JPG/TGA/BMP：已有文档且选中像素图层→图片作为该图层底图并进入自由变换（其他图层不动；原内容保留在上层）；空文档→图片作为默认底图层新建工程（可编辑）"), GUILayout.Height(22f)))
                    AddImageDialog(false);
                if (GUILayout.Button(new GUIContent("设为底图…", "用任意图片作底图：新建工程（推荐）或替换当前默认底图层并调整画布（图片作为可编辑底图层；其它图层保留）"), GUILayout.Height(22f)))
                    AddImageDialog(true);
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(new GUIContent("添加 PSD…", "分层导入：保留组/层名/顺序/显隐；文字/形状/智能对象用缓存像素栅格化；调整/效果烘焙；导入前提示强制栅格化"), GUILayout.Height(22f)))
                    AddPsdDialog();
            }
            EditorGUILayout.LabelField("图片/PSD 可拖入窗口（或点上方按钮）；空文档→默认底图层；已有文档→当前层底图；文件按哈希去重。", EditorStyles.wordWrappedMiniLabel);

            if (!HasValidMaskData()) return;

            DrawSectionHeader("实时预览（场景模型）");
            if (_targetTexture != null) DrawRealtimePreviewOptions();
            else EditorGUILayout.LabelField("当前文档未关联场景贴图，实时预览不可用；场景贴图文档/同尺寸关联后可预览。", EditorStyles.wordWrappedMiniLabel);

            DrawSectionHeader("选区");
            DrawSelectionActionsRow();
            if (_hasSelection)
            EditorGUILayout.LabelField("当前选区：" + _selectionCount + " 像素 · 画笔/填充/反相/清空/渐变只作用于选区内", EditorStyles.wordWrappedMiniLabel);
            else
                EditorGUILayout.LabelField("无选区：绘画作用于整层；Shift/Alt 加选/减选，Ctrl+A 全选。", EditorStyles.wordWrappedMiniLabel);

            EditorGUILayout.Space(6f);
            if (_tool == MaskTool.Move)
            {
                DrawMoveToolOptions();
            }
            else if (_tool == MaskTool.QuickSelection)
            {
                DrawQuickSelectionToolOptions();
            }
            else if (_tool == MaskTool.Lasso)
            {
                DrawLassoToolOptions();
            }
            else if (_tool == MaskTool.Marquee)
            {
                DrawMarqueeToolOptions();
            }
            else if (_tool == MaskTool.Gradient)
            {
                DrawGradientToolOptions();
            }
            else if (_tool == MaskTool.MagicWand)
            {
                DrawMagicWandToolOptions();
            }
            else if (_tool == MaskTool.Pen)
            {
                DrawPenToolOptions();
            }
            else if (_tool == MaskTool.Eyedropper)
            {
                DrawEyedropperToolOptions();
            }
            else
            {
                DrawBrushToolOptions(_tool == MaskTool.Eraser);
            }

            DrawSectionHeader("画布");
            float opacity = EditorGUILayout.Slider("半透明叠加", _overlayOpacity, 0f, 1f);
            if (!Mathf.Approximately(opacity, _overlayOpacity))
            {
                _overlayOpacity = opacity;
                UpdateMaskPreview();
                Repaint();
            }
            EditorGUILayout.LabelField("UV 线框：场景网格 UV0 · " + (_uvWireframe != null ? "已加载（UV 区域可点选发撮）" : "未生成"), EditorStyles.miniLabel);
            _showShortcutHelp = EditorGUILayout.Foldout(_showShortcutHelp, "快捷键与操作提示", true);
            if (_showShortcutHelp)
            {
                EditorGUILayout.LabelField(
                    "工具：B 画笔 · E 橡皮 · Q 快速选择 · L 套索 · M 选框 · G 渐变 · W 魔棒 · P 钢笔 · I 吸管\n" +
                    "选区：Shift/Alt 加选/减选 · Ctrl+A 全选 · Ctrl+Shift+I 反选 · Ctrl+D 取消 · Esc 取消当前拖动/套索/选框/渐变\n" +
                    "绘制：左键前景 · Shift 左键背景（画笔） · Alt 左键吸色（画笔/橡皮） · [ ] 笔刷 · X 交换 · D 默认黑白 · Alt+Del 填前景 · Ctrl+Del 填背景\n" +
                    "图层：+图层/+分组 · 拖动排序/拖入分组 · Ctrl+J 复制所选层/组 · 图层面板不透明度/填充/混合模式（单选像素层）\n" +
                    "画布：滚轮缩放（上放大/下缩小）· 中键平移 · −/= 缩放 · U UV 网格\n" +
                    "移动 V（工具选项：移动图层/移动组；Shift 拖动=水平/垂直）· 选框 Shift 拖拽=等边正方形\n" +
                    "向下剪切（剪贴蒙版）Ctrl+Alt+G · 变换 Ctrl+T · 钢笔转选区 Ctrl+Enter\n" +
                    "撤销/重做：Alt+Z 撤销 · Ctrl+Shift+Z 或 Ctrl+Y 重做（含像素、钢笔、渐变新层、图层增删/移动/编组/解组/显隐/重命名、不透明度/填充/混合模式）· 顶部撤销/重做按钮\n" +
                    "打开：Ctrl+O / 保存栏“打开…”可选 .mpmask 工程或 .psd/.psb（PSD 8/16/32-bit RGB/灰度；16/32-bit 转为 8-bit 并以警告/状态注明）",
                    EditorStyles.wordWrappedMiniLabel);
            }
        }

        // 画布正上方工具栏：显示模式 / UV网格 / 适应窗口 / 缩放 / 撤销 / 填充与选区；右侧留空给后续扩展。
        private void DrawCanvasToolbar()
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                int mode = EditorGUILayout.Popup(_displayMode, new[] { "在原图上绘制", "半透明蒙板", "仅黑白蒙版", "仅彩色图层" }, GUILayout.Width(154f));
                if (mode != _displayMode)
                {
                    _displayMode = mode;
                    UpdateMaskPreview();
                    Repaint();
                }
                Color previousGridBackground = GUI.backgroundColor;
                if (_showUvWireframe) GUI.backgroundColor = new Color(0.25f, 0.55f, 0.95f, 1f);
                if (GUILayout.Button(new GUIContent("UV网格", "快捷键 U：显示当前贴图对应网格的 UV0 线框"), GUILayout.Width(56f), GUILayout.Height(22f)))
                {
                    _showUvWireframe = !_showUvWireframe;
                    Repaint();
                }
                GUI.backgroundColor = previousGridBackground;
                if (GUILayout.Button("适应窗口", GUILayout.Width(64f), GUILayout.Height(22f)))
                {
                    _zoom = 1f;
                    _pan = Vector2.zero;
                    Repaint();
                }
                if (GUILayout.Button(new GUIContent("−", "缩小（- 或 Ctrl+-，或滚轮向下）"), GUILayout.Width(24f), GUILayout.Height(22f)))
                {
                    ZoomBy(1f / 1.25f);
                }
                if (GUILayout.Button(new GUIContent("+", "放大（= 或 Ctrl+=，或滚轮向上）"), GUILayout.Width(24f), GUILayout.Height(22f)))
                {
                    ZoomBy(1.25f);
                }
                GUILayout.Label(new GUIContent("缩放 " + Mathf.RoundToInt(_zoom * 100f) + "%" + (_dirty ? " · 未保存" : "") + PreviewQualitySuffix(), "滚轮缩放（2%–6400%）/ 中键或空格平移；也可用 − / + 按钮或键盘 - / =；Ctrl+0 适应窗口 / Ctrl+1 100%。画布预览按当前缩放以屏幕物理像素采样（长边 ≥768、≤4096，100% 时 1:1）；若因 >" + PreviewMaxDim + " 上限被降采样，此处显示倍率。"), EditorStyles.miniLabel);
                GUILayout.Space(8f);
                using (new EditorGUI.DisabledScope(_undoStack.Count == 0))
                {
                    int maxUndo = UndoMaxSteps;
                    string undoLabel = _undoStack.Count > 0 ? "撤销 ×" + _undoStack.Count + "/" + maxUndo : "撤销 0/" + maxUndo;
                    if (GUILayout.Button(new GUIContent(undoLabel, "撤销上一步（Alt+Z）；目标 " + maxUndo + " 步，内存上限 " + MaskPainterSettings.UndoMemoryMB + "MB；当前占用 " + FmtMB(_undoMemoryBytes) + "。像素用 64×64 分块写时复制；结构与钢笔为轻量快照。"), GUILayout.Width(96f), GUILayout.Height(22f)))
                    {
                        UndoLast();
                    }
                }
                GUILayout.Space(3f);
                using (new EditorGUI.DisabledScope(_redoStack.Count == 0))
                {
                    string redoLabel = _redoStack.Count > 0 ? "重做 ×" + _redoStack.Count : "重做";
                    if (GUILayout.Button(new GUIContent(redoLabel, "重做（Ctrl+Shift+Z / Ctrl+Y）；可重做 " + _redoStack.Count + " 步；撤销前的反向状态快照，内存上限与撤销共用设置。"), GUILayout.Width(66f), GUILayout.Height(22f)))
                    {
                        RedoLast();
                    }
                }
                GUILayout.Space(4f);
                using (new EditorGUI.DisabledScope(!HasValidMaskData()))
                {
                if (GUILayout.Button(new GUIContent(_transformActive ? "确认变换" : "自由变换", "Ctrl+T：PS 式自由变换（四角/边缩放、角外侧旋转、框内移动；Enter 确认 / Esc 取消）；可多选图层/分组同时变换；变换中画布与场景实时预览；仅变换选中项，其他图层不动"), GUILayout.Width(72f), GUILayout.Height(22f)))
                    {
                        ToggleTransform();
                    }
                }
                GUILayout.Space(4f);
                using (new EditorGUI.DisabledScope(!_hasSelection))
                {
                    if (GUILayout.Button(new GUIContent("填充前景", "Alt+Delete：用前景色填充选区"), GUILayout.Width(64f), GUILayout.Height(22f)))
                    {
                        FillSelection(true);
                    }
                    if (GUILayout.Button(new GUIContent("填充背景", "Ctrl+Delete：用背景色填充选区"), GUILayout.Width(64f), GUILayout.Height(22f)))
                    {
                        FillSelection(false);
                    }
                    if (GUILayout.Button(new GUIContent("取消选区", "Ctrl+D"), GUILayout.Width(68f), GUILayout.Height(22f)))
                    {
                        DeselectSelection();
                    }
                }
                if (_hasSelection) GUILayout.Label("选区 " + _selectionCount + " 像素", EditorStyles.miniLabel);
                GUILayout.FlexibleSpace();
                // v0.12.7：设置入口从底部保存栏移到顶部工具栏右端（不占编辑区，工具条内自适应）。
                if (GUILayout.Button(new GUIContent("设置", "保存格式、自动保存、场景保存锁定、撤销/内存、GPU、HUD 等"), GUILayout.Width(44f), GUILayout.Height(22f)))
                {
                    OpenSettingsDialog();
                }
                GUILayout.Space(8f);
            }
        }

        /// <summary>v0.12.9：透明棋盘格纹理（32×32，16px 单元；白 #FFFFFF / 浅灰 #CCCCCC；仅屏幕显示）。</summary>
        private void EnsureCheckerTexture()
        {
            if (_checkerTex != null) return;
            const int size = 32;
            const int cell = 16;
            _checkerTex = new Texture2D(size, size, TextureFormat.RGBA32, false, false);
            _checkerTex.hideFlags = HideFlags.HideAndDontSave;
            _checkerTex.wrapMode = TextureWrapMode.Repeat;
            _checkerTex.filterMode = FilterMode.Point;
            var px = new Color32[size * size];
            Color32 light = new Color32(255, 255, 255, 255);
            Color32 shade = new Color32(204, 204, 204, 255);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    px[y * size + x] = (((x / cell) + (y / cell)) & 1) == 0 ? light : shade;
                }
            }
            _checkerTex.SetPixels32(px);
            _checkerTex.Apply(false);
        }

        private void DestroyCheckerTexture()
        {
            if (_checkerTex != null)
            {
                DestroyImmediate(_checkerTex);
                _checkerTex = null;
            }
        }

        /// <summary>
        /// v0.12.9：在文档范围（localCanvas）内先画棋盘格，再把带 alpha 的预览纹理叠在其上。
        /// 只影响屏幕观察；纹理不参与图层合成、蒙版/选区、导出或工程保存；屏幕固定 8px 单元、锚定文档左上角，
        /// 随画布平移/缩放裁剪，不会越出文档边界或错位。
        /// </summary>
        private void DrawTransparencyCheckerboard(Rect localCanvas)
        {
            if (localCanvas.width < 1f || localCanvas.height < 1f) return;
            EnsureCheckerTexture();
            if (_checkerTex == null) return;
            GUI.BeginClip(localCanvas);
            // 纹理 32px 含 2×2 个 16px 单元；UV 每 16 屏幕像素重复一次 → 每格 8px。
            Rect uv = new Rect(0f, 0f, localCanvas.width / 16f, localCanvas.height / 16f);
            GUI.DrawTextureWithTexCoords(new Rect(0f, 0f, localCanvas.width, localCanvas.height), _checkerTex, uv, false);
            GUI.EndClip();
        }

        private void DrawCanvas(Rect rect)
        {
            EnsureCursorRing();
            if (_maskPreview == null) UpdateMaskPreviewFromLayers();

            float fit = Mathf.Min((rect.width - 8f) / Mathf.Max(1, _maskW),
                                  (rect.height - 8f) / Mathf.Max(1, _maskH));
            if (fit <= 0f) fit = 0.0001f;
            float displayScale = fit * _zoom;
            float dispW = _maskW * displayScale;
            float dispH = _maskH * displayScale;
            Vector2 center = rect.center + _pan;
            Rect drawRect = new Rect(center.x - dispW * 0.5f, center.y - dispH * 0.5f, dispW, dispH);
            _drawRect = drawRect;
            // v0.12.12：记录当前显示比例（GUI 像素/画布像素）；缩放或窗口尺寸变化后防抖重建预览分辨率。
            if (Mathf.Abs(displayScale - _viewDisplayScale) > 1e-3f)
            {
                _viewDisplayScale = displayScale;
                if (_maskPreview != null) SchedulePreviewViewRefresh();
            }

            if (_transformActive) ProcessTransformEvent(Event.current, rect, drawRect, displayScale);
            else HandleCanvasEvents(rect, drawRect);

            if (Event.current.type != EventType.Repaint) return;
            EditorGUI.DrawRect(rect, new Color(0.10f, 0.10f, 0.10f, 1f));
            GUI.BeginClip(rect);
            Rect localCanvas = new Rect(drawRect.x - rect.x, drawRect.y - rect.y, drawRect.width, drawRect.height);
            // v0.12.9：透明/半透明区域显示白/浅灰棋盘格（仅显示；不参与合成/导出/保存）
            DrawTransparencyCheckerboard(localCanvas);
            // 预览纹理覆盖「画布 ∪ 可见图层 bounds」：pasteboard 上也能看到画布外像素（变暗显示）。
            int pMinX = _previewW > 0 ? _previewMinX : 0;
            int pMinY = _previewH > 0 ? _previewMinY : 0;
            int pW = _previewW > 0 ? _previewW : _maskW;
            int pH = _previewH > 0 ? _previewH : _maskH;
            Rect bboxRect = new Rect(
                drawRect.x + pMinX * displayScale,
                drawRect.yMax - (pMinY + pH) * displayScale,
                pW * displayScale,
                pH * displayScale);
            Rect localBBox = new Rect(bboxRect.x - rect.x, bboxRect.y - rect.y, bboxRect.width, bboxRect.height);
            if (_maskPreview != null)
            {
                GUI.DrawTexture(localBBox, _maskPreview, ScaleMode.StretchToFill, true);
            }
            // 画布外（pasteboard）压暗，突出文档边界。
            Color dim = new Color(0.06f, 0.06f, 0.07f, 0.52f);
            if (localBBox.x < localCanvas.x)
                EditorGUI.DrawRect(new Rect(localBBox.x, localBBox.y, Mathf.Max(0f, localCanvas.x - localBBox.x), localBBox.height), dim);
            if (localBBox.xMax > localCanvas.xMax)
                EditorGUI.DrawRect(new Rect(localCanvas.xMax, localBBox.y, Mathf.Max(0f, localBBox.xMax - localCanvas.xMax), localBBox.height), dim);
            if (localBBox.y < localCanvas.y)
                EditorGUI.DrawRect(new Rect(localBBox.x, localBBox.y, localBBox.width, Mathf.Max(0f, localCanvas.y - localBBox.y)), dim);
            if (localBBox.yMax > localCanvas.yMax)
                EditorGUI.DrawRect(new Rect(localBBox.x, localCanvas.yMax, localBBox.width, Mathf.Max(0f, localBBox.yMax - localCanvas.yMax)), dim);

            if (_transformActive)
            {
                DrawTransformLayerAndHandles(rect, drawRect, displayScale);
            }
            if (_gradientDragging && _gradientPreview != null)
            {
                GUI.DrawTexture(localCanvas, _gradientPreview, ScaleMode.StretchToFill, true);
            }
            if (_showUvWireframe && _uvWireframe != null)
            {
                GUI.DrawTexture(localCanvas, _uvWireframe, ScaleMode.StretchToFill, true);
            }
            if (_hasSelection && _selectionOverlay != null)
            {
                GUI.DrawTexture(localCanvas, _selectionOverlay, ScaleMode.StretchToFill, true);
            }
            if (_penOverlay != null)
            {
                GUI.DrawTexture(localCanvas, _penOverlay, ScaleMode.StretchToFill, true);
            }
            if (_lassoOverlay != null)
            {
                GUI.DrawTexture(localCanvas, _lassoOverlay, ScaleMode.StretchToFill, true);
            }
            if (_marqueeActive) DrawMarqueeGuide(rect, drawRect);
            if (_gradientDragging) DrawGradientGuide(rect, drawRect);
            if (!_transformActive && _hoverInCanvas && _tool == MaskTool.QuickSelection && IsUvQuickPointerMode())
            {
                DrawUvQuickCursor(new Rect(0f, 0f, rect.width, rect.height), new Vector2(_hoverMouse.x - rect.x, _hoverMouse.y - rect.y));
            }
            else if (!_transformActive && (_tool == MaskTool.Brush || _tool == MaskTool.Eraser || _tool == MaskTool.QuickSelection) && _hoverInCanvas && _cursorRing != null)
            {
                float maskScale = drawRect.width / Mathf.Max(1, _maskW);
                bool quick = _tool == MaskTool.QuickSelection;
                bool eraser = _tool == MaskTool.Eraser;
                float radiusPx = quick ? _quickRadiusPx : _brush.radiusPixels;
                float r = Mathf.Max(3f, radiusPx * maskScale);
                Vector2 localMouse = new Vector2(_hoverMouse.x - rect.x, _hoverMouse.y - rect.y);
                Color previous = GUI.color;
                GUI.color = quick ? new Color(0.35f, 0.8f, 1f, 0.95f)
                    : eraser ? new Color(1f, 0.5f, 0.82f, 0.95f)
                    : new Color(1f, 0.6f, 0.25f, 0.95f);
                GUI.DrawTexture(new Rect(localMouse.x - r, localMouse.y - r, r * 2f, r * 2f), _cursorRing, ScaleMode.StretchToFill, true);
                GUI.color = previous;
            }
            if (!_transformActive && _tool == MaskTool.Eyedropper && _hoverInCanvas)
            {
                DrawEyedropperCursor(rect, drawRect);
            }
            GUI.EndClip();

            // 画布边界（文档范围）细框：pasteboard 与画布的分界。
            if (drawRect.xMax > rect.x && drawRect.x < rect.xMax && drawRect.yMax > rect.y && drawRect.y < rect.yMax)
            {
                Color imgBorder = new Color(1f, 1f, 1f, 0.34f);
                EditorGUI.DrawRect(new Rect(drawRect.x, drawRect.y, drawRect.width, 1f), imgBorder);
                EditorGUI.DrawRect(new Rect(drawRect.x, drawRect.yMax - 1f, drawRect.width, 1f), imgBorder);
                EditorGUI.DrawRect(new Rect(drawRect.x, drawRect.y, 1f, drawRect.height), imgBorder);
                EditorGUI.DrawRect(new Rect(drawRect.xMax - 1f, drawRect.y, 1f, drawRect.height), imgBorder);
            }

            Color border = new Color(1f, 1f, 1f, 0.18f);
            EditorGUI.DrawRect(new Rect(rect.x, rect.y, rect.width, 1f), border);
            EditorGUI.DrawRect(new Rect(rect.x, rect.yMax - 1f, rect.width, 1f), border);
            EditorGUI.DrawRect(new Rect(rect.x, rect.y, 1f, rect.height), border);
            EditorGUI.DrawRect(new Rect(rect.xMax - 1f, rect.y, 1f, rect.height), border);
            DrawHudOverlay(rect);
        }

        private void HandleCanvasEvents(Rect canvas, Rect draw)
        {
            ProcessCanvasEvent(Event.current, canvas, draw);
        }

        /// <summary>画布输入处理；拆出 Event 参数便于用合成事件做输入路径自动化验证。</summary>
        private void ProcessCanvasEvent(Event e, Rect canvas, Rect draw)
        {
            if (e == null) return;

            if (e.type == EventType.MouseMove || e.type == EventType.MouseDrag || e.type == EventType.MouseDown ||
                e.type == EventType.MouseUp || e.type == EventType.ScrollWheel)
            {
                _hoverMouse = e.mousePosition;
                _hoverInCanvas = canvas.Contains(e.mousePosition) && draw.Contains(e.mousePosition);
            }

            if (e.type == EventType.ScrollWheel && canvas.Contains(e.mousePosition))
            {
                // Unity ScrollWheel 的 delta.y：滚轮向上为负、向下为正（实机确认，v0.9.0 曾把符号写反）。
                // 取负指数：向上滚放大、向下滚缩小；允许缩小到 10%，可一览全局。
                ZoomAtPoint(e.mousePosition, Mathf.Pow(1.15f, -e.delta.y));
                e.Use();
                Repaint();
                return;
            }

            if (e.type == EventType.MouseDown && canvas.Contains(e.mousePosition))
            {
                if (e.button == 0 && _spaceHeld)
                {
                    _panning = true;
                    _lastPanMouse = e.mousePosition;
                    e.Use();
                    return;
                }
                if (e.button == 0)
                {
                    Vector2 uv;
                    if (TryGetUv(draw, e.mousePosition, out uv))
                    {
                        if ((_tool == MaskTool.Brush || _tool == MaskTool.Eraser) && e.alt)
                        {
                            // PS 习惯：画笔/橡皮擦下 Alt+左键临时吸色（前景色）。
                            SampleColorAt(uv, false);
                            e.Use();
                            Repaint();
                        }
                        else if (_tool == MaskTool.Brush || _tool == MaskTool.Eraser)
                        {
                            _strokeActive = true;
                            _hasLastUv = false;
                            BeginStrokeUndo();
                            PaintAt(uv, e.shift);
                            e.Use();
                            Repaint();
                        }
                        else if (_tool == MaskTool.Move)
                        {
                            HandleMoveMouseDown(e);
                            e.Use();
                            Repaint();
                        }
                        else if (_tool == MaskTool.QuickSelection)
                        {
                            HandleQuickSelectionMouseDown(MouseToUvClamped(draw, e.mousePosition), e);
                            e.Use();
                            Repaint();
                        }
                        else if (_tool == MaskTool.Lasso)
                        {
                            HandleLassoToolMouseDown(MouseToUvClamped(draw, e.mousePosition), e);
                            e.Use();
                            Repaint();
                        }
                        else if (_tool == MaskTool.Marquee)
                        {
                            HandleMarqueeMouseDown(MouseToUvClamped(draw, e.mousePosition), e);
                            e.Use();
                            Repaint();
                        }
                        else if (_tool == MaskTool.Gradient)
                        {
                            HandleGradientMouseDown(MouseToUvClamped(draw, e.mousePosition));
                            e.Use();
                            Repaint();
                        }
                        else if (_tool == MaskTool.Eyedropper)
                        {
                            HandleEyedropperMouseDown(uv, e);
                            e.Use();
                            Repaint();
                        }
                        else if (_tool == MaskTool.MagicWand)
                        {
                            MagicWandSelectAt(uv, e.shift, e.alt);
                            e.Use();
                            Repaint();
                        }
                        else if (_tool == MaskTool.Pen)
                        {
                            HandlePenMouseDown(uv, e.mousePosition, draw, e.alt, e.control || e.command);
                            e.Use();
                            Repaint();
                        }
                    }
                }
                else if (e.button == 2)
                {
                    _panning = true;
                    _lastPanMouse = e.mousePosition;
                    e.Use();
                }
            }
            else if (e.type == EventType.MouseDrag)
            {
                if (_panning && (e.button == 0 || e.button == 2))
                {
                    _pan += e.mousePosition - _lastPanMouse;
                    _lastPanMouse = e.mousePosition;
                    e.Use();
                    Repaint();
                }
                else if (_tool == MaskTool.Move && _moveCandidate && e.button == 0)
                {
                    HandleMoveMouseDrag(e.mousePosition, Mathf.Max(1e-4f, draw.width / Mathf.Max(1, _maskW)), e.shift);
                    e.Use();
                    Repaint();
                }
                else if (_tool == MaskTool.Pen && IsPenDragging() && e.button == 0)
                {
                    Vector2 uv = MouseToUvClamped(draw, e.mousePosition);
                    HandlePenMouseDrag(uv, e.alt);
                    e.Use();
                    Repaint();
                }
                else if (_tool == MaskTool.QuickSelection && _quickStrokeActive && e.button == 0)
                {
                    HandleQuickSelectionMouseDrag(MouseToUvClamped(draw, e.mousePosition));
                    e.Use();
                    Repaint();
                }
                else if (_tool == MaskTool.Lasso && _lassoActive && e.button == 0)
                {
                    HandleLassoToolMouseDrag(MouseToUvClamped(draw, e.mousePosition));
                    e.Use();
                    Repaint();
                }
                else if (_tool == MaskTool.Marquee && _marqueeActive && e.button == 0)
                {
                    HandleMarqueeMouseDrag(MouseToUvClamped(draw, e.mousePosition), e.shift);
                    e.Use();
                    Repaint();
                }
                else if (_tool == MaskTool.Gradient && _gradientDragging && e.button == 0)
                {
                    HandleGradientMouseDrag(MouseToUvClamped(draw, e.mousePosition), e.shift);
                    e.Use();
                    Repaint();
                }
                else if (_strokeActive && e.button == 0)
                {
                    Vector2 uv;
                    if (TryGetUv(draw, e.mousePosition, out uv))
                    {
                        PaintAt(uv, e.shift);
                    }
                    else
                    {
                        _hasLastUv = false;
                    }
                    e.Use();
                    Repaint();
                }
                else if (_panning && e.button == 2)
                {
                    _pan += e.mousePosition - _lastPanMouse;
                    _lastPanMouse = e.mousePosition;
                    e.Use();
                    Repaint();
                }
            }
            else if (e.type == EventType.MouseUp)
            {
                if (_panning && (e.button == 0 || e.button == 2))
                {
                    _panning = false;
                    e.Use();
                    Repaint();
                }
                else if (_tool == MaskTool.Move && _moveCandidate && e.button == 0)
                {
                    HandleMoveMouseUp();
                    e.Use();
                    Repaint();
                }
                else if (_tool == MaskTool.Pen && IsPenDragging() && e.button == 0)
                {
                    HandlePenMouseUp();
                    e.Use();
                    Repaint();
                }
                else if (_tool == MaskTool.QuickSelection && _quickStrokeActive && e.button == 0)
                {
                    HandleQuickSelectionMouseUp(MouseToUvClamped(draw, e.mousePosition));
                    e.Use();
                    Repaint();
                }
                else if (_tool == MaskTool.Lasso && _lassoActive && e.button == 0)
                {
                    HandleLassoToolMouseUp(MouseToUvClamped(draw, e.mousePosition));
                    e.Use();
                    Repaint();
                }
                else if (_tool == MaskTool.Marquee && _marqueeActive && e.button == 0)
                {
                    HandleMarqueeMouseUp(MouseToUvClamped(draw, e.mousePosition), e.shift);
                    e.Use();
                    Repaint();
                }
                else if (_tool == MaskTool.Gradient && _gradientDragging && e.button == 0)
                {
                    HandleGradientMouseUp(MouseToUvClamped(draw, e.mousePosition), e.shift);
                    e.Use();
                    Repaint();
                }
                else if (_strokeActive && e.button == 0)
                {
                    _strokeActive = false;
                    _hasLastUv = false;
                    EndStrokeUndo();
                    OnStrokeEnded();
                    e.Use();
                    Repaint();
                }
                else if (_panning && e.button == 2)
                {
                    _panning = false;
                    e.Use();
                    Repaint();
                }
            }
            else if (e.type == EventType.MouseMove)
            {
                Repaint();
            }
        }

        private static bool TryGetUv(Rect draw, Vector2 mouse, out Vector2 uv)
        {
            uv = Vector2.zero;
            if (draw.width <= 0f || draw.height <= 0f) return false;
            float u = (mouse.x - draw.x) / draw.width;
            float v = 1f - (mouse.y - draw.y) / draw.height;
            if (u < 0f || u > 1f || v < 0f || v > 1f) return false;
            uv = new Vector2(u, v);
            return true;
        }

        private void PaintAt(Vector2 uv, bool invertColor)
        {
            if (!HasValidMaskData() || _activeLayer == null || _activeLayer.isGroup) return;
            Vector2 prevUv = _lastUv;
            bool hasPrev = _hasLastUv;
            EnsureLayerCoversCanvas(_activeLayer);
            CaptureStrokeTiles(_lastUv, uv, _hasLastUv);
            MaskBrushSettings settings = GetEffectiveBrush(invertColor);
            MaskPainterBrush.PaintUV(_activeLayer.pixels, _activeLayer.w, _activeLayer.h, _activeLayer.x, _activeLayer.y,
                _maskW, _maskH, _lastUv, uv, _hasLastUv, settings);
            _activeLayer.pixelVersion++;
            _lastUv = uv;
            _hasLastUv = true;
            _dirty = true;
            if (_activeLayer != null) _activeLayer.thumbnailDirty = true;
            if (_strokeActive) UpdateStrokePreviewIncremental(prevUv, uv, hasPrev);
            else UpdateMaskPreview();
            Repaint();
        }

        private MaskBrushSettings GetEffectiveBrush(bool invertColor)
        {
            if (_effectiveBrush == null) _effectiveBrush = new MaskBrushSettings();
            MaskBrushSettings s = _effectiveBrush;
            s.radiusPixels = _brush.radiusPixels;
            s.strength = _brush.strength;
            s.hardness = _brush.hardness;
            s.color = BrushColor(invertColor);
            s.selectionMask = ActiveSelectionMask();
            s.erase = _tool == MaskTool.Eraser;
            return s;
        }

        private void HandleWindowHotkeys()
        {
            ProcessWindowHotkeys(Event.current);
        }

        /// <summary>结束当前文本编辑并释放 IMGUI 键盘焦点（点画布/图层/工具栏或执行文档级快捷键时调用）。</summary>
        private void BlurTextFocus()
        {
            if (GUIUtility.keyboardControl == 0 && !EditorGUIUtility.editingTextField) return;
            GUIUtility.keyboardControl = 0;
            GUI.FocusControl(null);
            EditorGUIUtility.editingTextField = false;
        }

        /// <summary>窗口级快捷键；拆出 Event 参数便于用合成按键事件验证键位映射。</summary>
        private void ProcessWindowHotkeys(Event e)
        {
            if (e == null) return;
            if (e.type == EventType.KeyUp && e.keyCode == KeyCode.Space)
            {
                _spaceHeld = false;
                e.Use();
                return;
            }
            if (e.type != EventType.KeyDown) return;
            // 在图层/分组名称等文本框中输入时，把普通字符与文本框自己的组合键留给 TextField；
            // 但 Ctrl+T / Ctrl+Enter / Ctrl+Alt+G / 保存/打开/缩放等文档级组合键仍应生效（先结束编辑）。
            bool editingText = EditorGUIUtility.editingTextField;
            if (editingText)
            {
                bool mod = e.control || e.command;
                if (!mod) return;
                if (!e.alt && !e.shift && (e.keyCode == KeyCode.A || e.keyCode == KeyCode.C || e.keyCode == KeyCode.V || e.keyCode == KeyCode.X || e.keyCode == KeyCode.Z || e.keyCode == KeyCode.Y)) return;
                BlurTextFocus();
            }
            bool ctrl = e.control || e.command;
            if (!ctrl && !e.alt && !e.shift && e.keyCode == KeyCode.Space)
            {
                _spaceHeld = true;
                e.Use();
                return;
            }
            if (ctrl && !e.alt && e.keyCode == KeyCode.Alpha0)
            {
                ResetViewFit();
                e.Use();
                return;
            }
            if (ctrl && !e.alt && e.keyCode == KeyCode.Alpha1)
            {
                SetViewZoom100();
                e.Use();
                return;
            }
            if (ctrl && e.alt && e.keyCode == KeyCode.S)
            {
                OpenSaveAsDialog();
                e.Use();
                return;
            }
            if (ctrl && e.alt && e.keyCode == KeyCode.G)
            {
                ToggleClippingSelected();
                e.Use();
                return;
            }
            if (ctrl && e.keyCode == KeyCode.S)
            {
                if (e.shift) OpenSaveAsDialog();
                else SaveCurrent();
                e.Use();
                return;
            }
            if (ctrl && !e.alt && e.keyCode == KeyCode.O)
            {
                OpenProjectDialog();
                e.Use();
                return;
            }
            if (_transformActive)
            {
                if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter)
                {
                    ConfirmTransform();
                    e.Use();
                    return;
                }
                if (e.keyCode == KeyCode.Escape)
                {
                    CancelTransform();
                    e.Use();
                    return;
                }
                return; // 变换期间屏蔽其它工具快捷键
            }
            if (ctrl && !e.alt && e.keyCode == KeyCode.T)
            {
                ToggleTransform();
                e.Use();
                return;
            }
            // v0.12.9：重做 Ctrl+Shift+Z / Ctrl+Y（撤销仍为 Alt+Z）
            if (ctrl && !e.alt && e.keyCode == KeyCode.Z && e.shift)
            {
                RedoFromShortcut();
                e.Use();
                return;
            }
            if (ctrl && !e.alt && e.keyCode == KeyCode.Y)
            {
                RedoFromShortcut();
                e.Use();
                return;
            }
            if (e.alt && e.keyCode == KeyCode.Z)
            {
                UndoFromShortcut();
                e.Use();
            }
            else if (e.keyCode == KeyCode.LeftBracket)
            {
                AdjustBrushSize(1f / 1.2f);
                e.Use();
            }
            else if (e.keyCode == KeyCode.RightBracket)
            {
                AdjustBrushSize(1.2f);
                e.Use();
            }
            else if (!e.alt && (e.keyCode == KeyCode.Minus || e.keyCode == KeyCode.KeypadMinus))
            {
                ZoomBy(1f / 1.25f);
                e.Use();
            }
            else if (!e.alt && (e.keyCode == KeyCode.Equals || e.keyCode == KeyCode.KeypadPlus))
            {
                ZoomBy(1.25f);
                e.Use();
            }
            else if (e.keyCode == KeyCode.Escape)
            {
                CancelMoveGesture();
                if (CancelPenEdit() || CancelQuickSelectionEdit() || CancelLassoEdit() || CancelMarqueeEdit() || CancelGradientDrag()) e.Use();
            }
            else if (!e.control && !e.command && !e.alt && e.keyCode == KeyCode.V)
            {
                SelectTool(MaskTool.Move);
                e.Use();
            }
            else if (!e.control && !e.command && !e.alt && e.keyCode == KeyCode.B)
            {
                SelectTool(MaskTool.Brush);
                e.Use();
            }
            else if (!e.control && !e.command && !e.alt && e.keyCode == KeyCode.E)
            {
                SelectTool(MaskTool.Eraser);
                e.Use();
            }
            else if (!e.control && !e.command && !e.alt && e.keyCode == KeyCode.Q)
            {
                SelectTool(MaskTool.QuickSelection);
                e.Use();
            }
            else if (!e.control && !e.command && !e.alt && e.keyCode == KeyCode.L)
            {
                SelectTool(MaskTool.Lasso);
                e.Use();
            }
            else if (!e.control && !e.command && !e.alt && e.keyCode == KeyCode.M)
            {
                SelectTool(MaskTool.Marquee);
                e.Use();
            }
            else if (!e.control && !e.command && !e.alt && e.keyCode == KeyCode.G)
            {
                SelectTool(MaskTool.Gradient);
                e.Use();
            }
            else if (!e.control && !e.command && !e.alt && e.keyCode == KeyCode.W)
            {
                SelectTool(MaskTool.MagicWand);
                e.Use();
            }
            else if (!e.control && !e.command && !e.alt && e.keyCode == KeyCode.P)
            {
                SelectTool(MaskTool.Pen);
                e.Use();
            }
            else if (!e.control && !e.command && !e.alt && e.keyCode == KeyCode.I)
            {
                SelectTool(MaskTool.Eyedropper);
                e.Use();
            }
            else if (!e.control && !e.command && !e.alt && e.keyCode == KeyCode.U)
            {
                _showUvWireframe = !_showUvWireframe;
                e.Use();
                Repaint();
            }
            else if (!e.control && !e.command && !e.alt && e.keyCode == KeyCode.X)
            {
                SwapColors();
                e.Use();
            }
            else if (!e.control && !e.command && !e.alt && e.keyCode == KeyCode.D)
            {
                ResetColors();
                e.Use();
            }
            else if ((e.control || e.command) && (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter))
            {
                ConvertPenPathToSelection();
                e.Use();
            }
            else if ((e.control || e.command) && !e.alt && e.keyCode == KeyCode.J)
            {
                DuplicateSelected();
                e.Use();
            }
            else if ((e.control || e.command) && !e.alt && e.keyCode == KeyCode.A)
            {
                SelectAllPixels();
                e.Use();
            }
            else if ((e.control || e.command) && e.shift && !e.alt && e.keyCode == KeyCode.I)
            {
                InvertPixelSelection();
                e.Use();
            }
            else if ((e.control || e.command) && e.keyCode == KeyCode.D)
            {
                DeselectSelection();
                e.Use();
            }
            else if ((e.keyCode == KeyCode.Delete || e.keyCode == KeyCode.KeypadPeriod) && (e.alt || e.control || e.command))
            {
                if (e.alt) FillSelection(true);
                else FillSelection(false);
                e.Use();
            }
        }

        private static string GetAssetDisplayPath(Texture texture)
        {
            if (texture == null) return "（空）";
            string path = AssetDatabase.GetAssetPath(texture);
            return string.IsNullOrEmpty(path) ? texture.name + "（非资产）" : path;
        }

        private void SetStatus(string message, MessageType type)
        {
            _status = message;
            _statusType = type;
            Repaint();
        }

        // ------------------------------------------------------------
        // 撤销 / 编辑操作
        // ------------------------------------------------------------

        private void PushUndoState(UndoState state)
        {
            if (state == null) return;
            // v0.12.9：新的可撤销操作会清空重做历史
            ClearRedoHistory();
            AddUndoStateWithBudget(state);
        }

        private void PushUndo()
        {
            if (!HasValidMaskData() || _activeLayer == null || _activeLayer.isGroup || !HasLayerPixels(_activeLayer)) return;
            PushUndoForFullLayer(_activeLayer, "图层「" + ShortenName(_activeLayer.name, 10) + "」编辑");
        }

        /// <summary>应用一个撤销/重做状态（不管理栈/内存/状态栏）；由 UndoLast / RedoLast 调用。</summary>
        private bool ApplyUndoState(UndoState state)
        {
            if (state == null) return false;
            bool changed = false;
            if (state.layerStructure != null)
            {
                if (RestoreLayerStructure(state.layerStructure)) changed = true;
            }
            if (state.createdLayer != null)
            {
                MaskLayerNode created = state.createdLayer;
                if (ContainsNode(_layerRoots, created))
                {
                    DestroyNodeThumbnailsRecursive(created);
                    if (FindParentAndIndex(created, out List<MaskLayerNode> parent, out int idx)) parent.RemoveAt(idx);
                    PruneUndoForDeletedNode(created);
                }
                _selectedNodes.Clear();
                if (state.restoreSelectedNodes != null)
                {
                    for (int i = 0; i < state.restoreSelectedNodes.Count; i++)
                    {
                        MaskLayerNode n = state.restoreSelectedNodes[i];
                        if (n != null && ContainsNode(_layerRoots, n)) _selectedNodes.Add(n);
                    }
                }
                if (_selectedNodes.Count == 0 && state.restoreActive != null && ContainsNode(_layerRoots, state.restoreActive)) _selectedNodes.Add(state.restoreActive);
                if (_selectedNodes.Count == 0)
                {
                    MaskLayerNode leaf = FirstLeaf(_layerRoots);
                    if (leaf != null) _selectedNodes.Add(leaf);
                }
                _selectedNode = (state.restoreSelected != null && ContainsNode(_layerRoots, state.restoreSelected)) ? state.restoreSelected : null;
                if (_selectedNode == null || !_selectedNodes.Contains(_selectedNode))
                {
                    foreach (MaskLayerNode n in _selectedNodes) { _selectedNode = n; break; }
                }
                _selectionAnchor = (state.restoreAnchor != null && ContainsNode(_layerRoots, state.restoreAnchor)) ? state.restoreAnchor : _selectedNode;
                _activeLayer = (state.restoreActive != null && !state.restoreActive.isGroup && ContainsNode(_layerRoots, state.restoreActive)) ? state.restoreActive : FirstLeaf(_layerRoots);
                if (state.restoreGradientNumber > 0) _nextGradientNumber = state.restoreGradientNumber;
                if (_activeLayer == null)
                {
                    MaskLayerNode layer = CreateLayerNode("图层 " + _nextLayerNumber, false);
                    _nextLayerNumber++;
                    _layerRoots.Insert(0, layer);
                    _activeLayer = layer;
                    SelectOnly(layer);
                }
                MarkEdited();
                changed = true;
            }
            if (state.pixels != null)
            {
                MaskLayerNode target = state.layer;
                if (target == null || target.isGroup || !ContainsNode(_layerRoots, target)) target = _activeLayer;
                if (target != null && target.pixels != null && state.boundsW > 0 && state.boundsH > 0 &&
                    state.pixels.Length == state.boundsW * state.boundsH)
                {
                    target.pixels = state.pixels;
                    target.x = state.boundsX;
                    target.y = state.boundsY;
                    target.w = state.boundsW;
                    target.h = state.boundsH;
                    target.opacity = state.layerOpacity;
                    target.fill = state.layerFill;
                    target.blendMode = state.layerBlend;
                    target.thumbnailDirty = true;
                    target.pixelVersion++;
                    if (target != _activeLayer)
                    {
                        _activeLayer = target;
                        SelectOnly(target);
                    }
                    _dirty = true;
                    UpdateMaskPreview();
                    changed = true;
                }
            }
            if (state.tiles != null && state.tiles.Count > 0)
            {
                if (RestoreUndoTiles(state))
                {
                    changed = true;
                }
            }
            if (state.pixelSnapshots != null && state.pixelSnapshots.Count > 0)
            {
                int restored = 0;
                for (int i = 0; i < state.pixelSnapshots.Count; i++)
                {
                    TransformLayerSnapshot snap = state.pixelSnapshots[i];
                    if (snap == null) continue;
                    if (RestoreTransformSnapshot(snap)) restored++;
                }
                if (restored > 0)
                {
                    if (_activeLayer == null || !ContainsNode(_layerRoots, _activeLayer))
                        _activeLayer = FirstLeaf(_layerRoots);
                    _dirty = true;
                    UpdateMaskPreview();
                    changed = true;
                }
            }
            if (state.penSnapshot)
            {
                RestorePenUndoState(state);
                changed = true;
            }
            return changed;
        }

        /// <summary>窗口内 Alt+Z 与菜单级 Alt+Z 可能在同一帧同时到达：快捷键入口 50ms 内只执行一次；按钮直接走 UndoLast。</summary>
        private void UndoFromShortcut()
        {
            double now = EditorApplication.timeSinceStartup;
            if (now - _lastUndoShortcutTime < 0.05) return;
            _lastUndoShortcutTime = now;
            UndoLast();
        }

        private void AdjustBrushSize(float factor)
        {
            if (_tool == MaskTool.QuickSelection)
            {
                _quickRadiusPx = Mathf.Clamp(_quickRadiusPx * factor, 4f, 512f);
                Repaint();
                return;
            }
            float maxBrush = Mathf.Clamp(Mathf.Min(Mathf.Max(1, _maskW), Mathf.Max(1, _maskH)), 2f, 512f);
            _brush.radiusPixels = Mathf.Clamp(_brush.radiusPixels * factor, 1f, maxBrush);
            Repaint();
        }

        /// <summary>以画布中心为锚点缩放（工具栏 −/+ 与键盘 -/= 用）。</summary>
        private void ZoomBy(float factor)
        {
            if (_maskW <= 0 || _maskH <= 0 || _drawRect.width <= 0f || _drawRect.height <= 0f) return;
            ZoomAtPoint(_drawRect.center, factor);
        }

        private void ResetViewFit()
        {
            _zoom = 1f;
            _pan = Vector2.zero;
            Repaint();
        }

        /// <summary>Ctrl+1：画布 1 像素 = 屏幕 1 点（100%）。</summary>
        private void SetViewZoom100()
        {
            if (_maskW <= 0 || _maskH <= 0) return;
            if (_drawRect.width <= 0f || _zoom <= 1e-5f)
            {
                _zoom = 1f;
                _pan = Vector2.zero;
                Repaint();
                return;
            }
            float fit = _drawRect.width / Mathf.Max(1, _maskW) / _zoom;
            if (fit <= 1e-5f)
            {
                _zoom = 1f;
            }
            else
            {
                _zoom = Mathf.Clamp(1f / fit, MinZoom, MaxZoom);
            }
            _pan = Vector2.zero;
            Repaint();
        }

        /// <summary>以窗口坐标 anchor 为锚点缩放；_zoom 相对“适应窗口”=1，允许 10%–1600%。</summary>
        private void ZoomAtPoint(Vector2 anchor, float factor)
        {
            if (_maskW <= 0 || _maskH <= 0 || _drawRect.width <= 0f || _drawRect.height <= 0f) return;
            float oldZoom = _zoom;
            float nextZoom = Mathf.Clamp(oldZoom * factor, MinZoom, MaxZoom);
            if (Mathf.Abs(nextZoom - oldZoom) < 1e-5f) return;
            float actual = nextZoom / oldZoom;
            Vector2 c = _drawRect.center;
            _pan += anchor + (c - anchor) * actual - c;
            _zoom = nextZoom;
            Repaint();
        }

        private void FillMask(bool foreground)
        {
            if (!HasValidMaskData() || _activeLayer == null) return;
            Color32 color = BrushColor(!foreground);
            byte[] sel = ActiveSelectionMask();
            if (sel != null) EnsureLayerCoversCanvas(_activeLayer);
            PushUndoForCurrentOperation(sel, "填充" + (foreground ? "前景" : "背景") + (sel != null ? "选区" : "图层") + "「" + ShortenName(_activeLayer.name, 10) + "」");
            FillLayerPixels(_activeLayer, color, sel);
            MarkEdited();
            SetStatus("已用" + (foreground ? "前景色" : "背景色") + (sel != null ? "填充选区内" : "填充当前图层") + "「" + ShortenName(_activeLayer.name, 12) + "」。", MessageType.Info);
        }

        private void InvertMask()
        {
            if (!HasValidMaskData() || _activeLayer == null) return;
            byte[] sel = ActiveSelectionMask();
            if (sel != null) EnsureLayerCoversCanvas(_activeLayer);
            PushUndoForCurrentOperation(sel, "反相" + (sel != null ? "选区" : "图层") + "「" + ShortenName(_activeLayer.name, 10) + "」");
            InvertLayerPixels(_activeLayer, sel);
            MarkEdited();
            SetStatus("已反相" + (sel != null ? "选区内" : "当前图层") + "「" + ShortenName(_activeLayer.name, 12) + "」的已绘制像素（保持透明度）。", MessageType.Info);
        }

        private void ClearMaskContent()
        {
            if (!HasValidMaskData() || _activeLayer == null) return;
            byte[] sel = ActiveSelectionMask();
            if (sel != null) EnsureLayerCoversCanvas(_activeLayer);
            PushUndoForCurrentOperation(sel, "清空" + (sel != null ? "选区" : "图层") + "「" + ShortenName(_activeLayer.name, 10) + "」");
            ClearLayerPixels(_activeLayer, sel);
            MarkEdited();
            SetStatus((sel != null ? "已清空选区内" : "已清空当前图层") + "「" + ShortenName(_activeLayer.name, 12) + "」（其它图层保留）。", MessageType.Info);
        }

        private void MarkEdited()
        {
            _dirty = true;
            if (_activeLayer != null) _activeLayer.thumbnailDirty = true;
            UpdateMaskPreview();
            Repaint();
        }

        private void SaveMask()
        {
            if (!HasValidMaskData()) return;
            bool color = _exportMode == 1;
            Color32[] pixels = BuildExportPixels(color);
            if (pixels == null)
            {
                SetStatus("保存失败：图层合成数据无效。", MessageType.Error);
                return;
            }
            Texture2D saved;
            string baseName = DocumentDisplayName();
            if (string.IsNullOrEmpty(baseName)) baseName = "Mask";
            string path = color
                ? MaskPainterStorage.SaveNewColorLayer(pixels, _maskW, _maskH, baseName, out saved)
                : MaskPainterStorage.SaveNewGrayscaleMask(pixels, _maskW, _maskH, baseName, out saved);
            if (string.IsNullOrEmpty(path) || saved == null)
            {
                SetStatus("保存失败：未能生成 PNG。", MessageType.Error);
                return;
            }
            _lastSavedPath = path;
            _dirty = false;
            MaskPainterStorage.AppendAudit("SAVE type=" + (color ? "color" : "mask") + " path=" + path + " source=" + (_targetTexture != null ? AssetDatabase.GetAssetPath(_targetTexture) : baseName) +
                " maskSize=" + _maskW + "x" + _maskH + " layers=" + CountLeafLayers() + " visibleLayers=" + GetVisibleLayersBottomToTop().Count +
                " fg=" + ColorHex(_fgColor) + " bg=" + ColorHex(_bgColor));
            SetStatus("已另存" + (color ? "彩色图层" : "黑白蒙版") + "：" + path, MessageType.Info);
            EditorGUIUtility.PingObject(saved);
        }
    }
}

using Godot;
using System;
using System.Collections.Generic;

// M32.4 (düzeltme): Mini harita artık kendi CanvasLayer'ında (Layer=50) sabit
// boyutlu bir Control olarak durur. Kullanıcı şikayetleri ve çözümleri:
//  1. "Minimap dünya nodunun altında / harita ortasında" → CanvasLayer harita
//     çiziminden tamamen bağımsız; kök FullRect, yüzey sağalta sabitlenir.
//  2. "Kamerayla birlikte kayıyor" → CanvasLayer kamera etkilemez.
//  3. "Pencere boyutu değişince bozuluyor" → BottomRight preset + sabit offset,
//     resize'da anchor sistemi konumu korur.
//  4. Kamera dikdörtgeni minimap SINIRLARI İÇİNDE kıpraştırılır
//     ((kamera görüşü / harita boyutu) * minimap boyutu).
//  5. Tıklama VE sürükle ile kamera kaydırma (daha önce yalnızca tıklama vardı).
// Updated for WorldMapHoI4 (Map v6) compatibility.
public partial class MiniMapPanel : CanvasLayer
{
    // Modal panellerin (Layer=100) üstünde DEĞİL: harita üstünde, modal altında.
    public const int LayerId = 50;

    private const float PanelSize = 210f;
    private const float Inset = 12f;       // ekran kenarından boşluk (px)
    private const float MapInset = 6f;     // panel içinde harita alanı payı
    private const float BtnSize = 26f;

    private MiniMapSurface _surface;

    private Rect2 _mapRect = new Rect2(MapInset, MapInset, PanelSize - MapInset * 2f, PanelSize - MapInset * 2f);
    private Rect2 _cameraRectScreen;

    // Ülke/province poligonlarını minimap ölçeğinde BİR KEZ hesaplayıp tutarız.
    private List<(Vector2[] Points, Color[] Colors)> _cachedPolys;
    private int _cachedPolyCount = -1;

    // Gereksiz yeniden çizimi önlemek için son bilinen kamera durumu.
    private Vector2 _lastCamPos = new(float.NaN, float.NaN);
    private float _lastZoom = float.NaN;
    private Vector2I _lastViewport = new(-1, -1);
    private bool _dirty = true;

    // Reference to the active map (WorldMapHoI4 for Map v6)
    private IMinimapProvider _mapProvider;

    public interface IMinimapProvider
    {
        Vector2 TextureSize { get; }
        Camera2D Camera { get; }
        IReadOnlyDictionary<string, MinimapCountryData> Countries { get; }
        void UpdateCameraLimits();
        void ClampCamera();
    }

    public class MinimapCountryData
    {
        public List<Vector2[]> CachedExteriors { get; set; } = new();
        public Color FillColor { get; set; }
    }

    private bool _isInitialized = false;

    public override void _Ready()
    {
        Layer = LayerId;

        // Try to get WorldMapHoI4 instance (Map v6)
        var mapHoI4 = WorldMapHoI4.Instance;
        if (mapHoI4 != null)
        {
            _mapProvider = new WorldMapHoI4Adapter(mapHoI4);
            GD.Print("[MiniMapPanel] Using WorldMapHoI4 (Map v6) provider");
        }
        else
        {
            GD.Print("[MiniMapPanel] No MapViewHOI4 provider available (world_map may be active). MiniMap disabled.");
            ProcessMode = ProcessModeEnum.Disabled;
            Visible = false;
            return;
        }

        _isInitialized = true;

        // Kök: pencereyi kaplayan, girdiyi geçiren katman (sürüklemenin kaybolmaması için).
        var root = new Control
        {
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Name = "MiniMapRoot"
        };
        root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(root);

        // Yüzey: sağ-alt köşede sabit boyut (BottomRight preset + sabit offset).
        _surface = new MiniMapSurface(this) { Name = "MiniMapSurface" };
        _surface.SetAnchorsPreset(Control.LayoutPreset.BottomRight);
        _surface.OffsetLeft = -PanelSize - Inset;
        _surface.OffsetTop = -PanelSize - Inset;
        _surface.OffsetRight = -Inset;
        _surface.OffsetBottom = -Inset;
        root.AddChild(_surface);

        var frame = new PanelContainer
        {
            MouseFilter = Control.MouseFilterEnum.Ignore, // girdi yüzeyde toplanır
        };
        frame.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _surface.AddChild(frame);

        // Zoom butonları: üst-sağ köşede üst üste (TopRight preset + farklı tepe ofseti).
        _surface.AddChild(MakeZoomButton("+", 1.15f, MapInset));
        _surface.AddChild(MakeZoomButton("-", 1f / 1.15f, MapInset + 28f));

        // Pencere boyutu değişirse kırpılmış kamera dikdörtgeni değişebilir.
        GetTree().Root.SizeChanged += MarkDirty;
    }

    public override void _ExitTree()
    {
        if (!_isInitialized) return;
        GetTree().Root.SizeChanged -= MarkDirty;
    }

    private Button MakeZoomButton(string text, float factor, float top)
    {
        var btn = new Button
        {
            Text = text,
            CustomMinimumSize = new Vector2(BtnSize, 22),
            FocusMode = Control.FocusModeEnum.None,
            MouseFilter = Control.MouseFilterEnum.Stop
        };
        btn.SetAnchorsPreset(Control.LayoutPreset.TopRight);
        btn.OffsetLeft = -BtnSize - MapInset;
        btn.OffsetTop = top;
        btn.OffsetRight = -MapInset;
        btn.OffsetBottom = top + 22f;
        btn.Pressed += () => ZoomFactor(factor);
        return btn;
    }

    private void MarkDirty()
    {
        _dirty = true;
        _surface?.QueueRedraw();
    }

    public override void _Process(double delta)
    {
        if (!_isInitialized) return;

        // Yalnızca kamera/zoom/pencere değiştiğinde yeniden çiz (eskiden her kare).
        var wm = WorldMapV5.Instance;
        var cam = wm?.Camera;
        if (wm == null || cam == null) return;

        bool changed = _dirty
            || !_lastCamPos.IsEqualApprox(cam.Position)
            || !Mathf.IsEqualApprox(_lastZoom, cam.Zoom.X)
            || _lastViewport != _surface.GetViewportRect().Size;
        if (!changed) return;

        _lastCamPos = cam.Position;
        _lastZoom = cam.Zoom.X;
        _lastViewport = (Vector2I)_surface.GetViewportRect().Size;
        _dirty = false;
        _surface.QueueRedraw();
    }

    // Çizim yüzeyde (Control) yapılır: CanvasLayer kendisi çizilebilir CanvasItem değildir.
    private void DrawSurface(MiniMapSurface c)
    {
        var wm = WorldMapV5.Instance;
        if (wm == null) return;

        // Check if viewport is ready (avoid issues in screenshot test/windowed mode)
        var vp = c.GetViewportRect().Size;
        if (vp.X <= 0f || vp.Y <= 0f) return;

        float sx = _mapRect.Size.X / wm.TextureSize.X;
        float sy = _mapRect.Size.Y / wm.TextureSize.Y;

        // Ülke poligonları: minimap ölçeğinde bir kez hesaplanır, önbellekte tutulur.
        // Ülke sayısı değiştiyse (yeni harita yüklendi) önbellek yenilenir.
        if (_cachedPolys == null || _cachedPolyCount != wm.Countries.Count)
        {
            _cachedPolyCount = wm.Countries.Count;
            var list = new List<(Vector2[], Color[])>(1024);
            foreach (var kvp in wm.Countries)
            {
                var country = kvp.Value;
                foreach (var exterior in new[] { country.WorldPoly })
                {
                    // Sıfır/nötr alanlı poligonu atla — DrawPolygon triüleyemez.
                    if (exterior.Length < 3 || Mathf.Abs(PolygonSignedArea(exterior)) < 1.0f) continue;
                    var pts = new Vector2[exterior.Length];
                    for (int i = 0; i < exterior.Length; i++)
                        pts[i] = _mapRect.Position + new Vector2(exterior[i].X * sx, exterior[i].Y * sy);
                    // Ekran alanında çok küçük / bozuk poligonu da atla.
                    if (Mathf.Abs(PolygonSignedArea(pts)) < 0.5f) continue;
                    // Minimap ölçeğinde sadeleştir (Ramer-Douglas-Peucker):
                    //  - iki kez üst üste binen ve aynı doğru üzerindeki köşeler
                    //    Godot triüleyicisini "Invalid polygon data" ile düşürür,
                    //  - minimap çok küçük olduğu 때문에 görsel fark yok,
                    //  - çizim maliyeti de düşer.
                    var cleaned = SimplifyRdp(pts, 0.7f);
                    if (cleaned.Count < 3) continue;
                    if (Mathf.Abs(PolygonSignedArea(cleaned.ToArray())) < 0.5f) continue;
                    var cols = new Color[cleaned.Count];
                    for (int i = 0; i < cols.Length; i++) cols[i] = country.FillColor;
                    list.Add((cleaned.ToArray(), cols));
                }
            }
            _cachedPolys = list;
            GD.Print($"MiniMapPanel: {list.Count} ülke poligonu önbelleğe alındı (minimap)");
        }

        foreach (var poly in _cachedPolys)
            c.DrawPolygon(poly.Points, poly.Colors);

        var cam = wm.Camera;
        if (cam == null) return;

        // Kamera dikdörtgeni — minimap SINIRLARI İÇİNDE kıpraştırılır.
        float z = cam.Zoom.X;
        if (vp.X <= 0f || vp.Y <= 0f || z <= 0f) return;

        float viewW = vp.X / z;
        float viewH = vp.Y / z;
        Vector2 camTopLeft = cam.Position - new Vector2(viewW, viewH) / 2f;
        _cameraRectScreen = new Rect2(
            _mapRect.Position + camTopLeft * new Vector2(sx, sy),
            new Vector2(viewW * sx, viewH * sy));

        var clamped = _cameraRectScreen;
        // Boyut sınırlara sığmıyorsa sınırlara sabitle.
        if (clamped.Size.X > _mapRect.Size.X || clamped.Size.Y > _mapRect.Size.Y)
        {
            clamped.Size = new Vector2(Mathf.Min(clamped.Size.X, _mapRect.Size.X),
                                       Mathf.Min(clamped.Size.Y, _mapRect.Size.Y));
        }
        // Clamp position to stay within map rect
        float minX = _mapRect.Position.X;
        float maxX = _mapRect.End.X - clamped.Size.X;
        float minY = _mapRect.Position.Y;
        float maxY = _mapRect.End.Y - clamped.Size.Y;
        // Ensure min <= max (in case camera rect is larger than map rect)
        if (minX > maxX) { var tmp = minX; minX = maxX; maxX = tmp; }
        if (minY > maxY) { var tmp = minY; minY = maxY; maxY = tmp; }
        clamped.Position = new Vector2(
            Mathf.Clamp(clamped.Position.X, minX, maxX),
            Mathf.Clamp(clamped.Position.Y, minY, maxY));

        c.DrawRect(clamped, new Color(1f, 1f, 0.2f, 0.15f), true);
        c.DrawRect(clamped, new Color(1f, 0.9f, 0.2f, 0.95f), false);
    }

    // Tıklama ve sürükle: minimap yüzeyinde basılı tut + hareket → kamera kaydır.
    private void OnSurfaceInput(InputEvent e)
    {
        var wm = WorldMapV5.Instance;
        var cam = wm?.Camera;
        if (wm == null || cam == null) return;

        if (e is InputEventMouseButton mb && mb.Pressed && mb.ButtonIndex == MouseButton.Left)
        {
            JumpTo(mb.Position);
            _surface.GetViewport().SetInputAsHandled();
        }
        else if (e is InputEventMouseMotion mm && (mm.ButtonMask & Godot.MouseButtonMask.Left) != 0)
        {
            JumpTo(mm.Position);
            _surface.GetViewport().SetInputAsHandled();
        }
    }

    // Minimap yerel koordinatını dünya koordinatına çevirip kamerayı oraya sabitler.
    private void JumpTo(Vector2 localPos)
    {
        var wm = WorldMapV5.Instance;
        var cam = wm?.Camera;
        if (wm == null || cam == null) return;

        var local = localPos - _mapRect.Position;
        float wx = wm.TextureSize.X / _mapRect.Size.X;
        float wy = wm.TextureSize.Y / _mapRect.Size.Y;
        var worldPos = new Vector2(local.X * wx, local.Y * wy);

        // Clamp to valid camera range
        var vp = _surface.GetViewportRect().Size;
        float viewW = vp.X / cam.Zoom.X;
        float viewH = vp.Y / cam.Zoom.X;
        float halfW = viewW / 2f;
        float halfH = viewH / 2f;
        worldPos.X = Mathf.Clamp(worldPos.X, halfW, wm.TextureSize.X - halfW);
        worldPos.Y = Mathf.Clamp(worldPos.Y, halfH, wm.TextureSize.Y - halfH);

        cam.Position = worldPos;
        MarkDirty();
    }

    private void ZoomFactor(float factor)
    {
        var wm = WorldMapV5.Instance;
        var cam = wm?.Camera;
        if (wm == null || cam == null) return;
        float z = Mathf.Clamp(cam.Zoom.X * factor, MinZoom, MaxZoom);
        if (Mathf.IsEqualApprox(z, cam.Zoom.X)) return;
        cam.Zoom = new Vector2(z, z);
        // Update camera limits after zoom
        wm.UpdateCameraLimits();
        wm.ClampCamera();
        MarkDirty();
    }

    private const float MinZoom = 0.25f;
    private const float MaxZoom = 6f;

    // Ramer-Douglas-Peucker (kapalı halka): aynı doğru üzerindeki / çok yakın
    // köşeleri atar. Uç noktalar korunur, şekil eps toleransı içinde kalır.
    // Godot'nun DrawPolygon triüleyicisi üst üste binen ve collinear köşeleri
    // "Invalid polygon data" ile reddeder; minimap ölçeğinde bu fark edilmez.
    private static List<Vector2> SimplifyRdp(IReadOnlyList<Vector2> pts, float eps)
    {
        if (pts.Count < 4) return new List<Vector2>(pts);

        int n = pts.Count;
        int a = 0;
        float best = -1f;
        for (int i = 1; i < n; i++)
        {
            float d = pts[0].DistanceSquaredTo(pts[i]);
            if (d > best) { best = d; a = i; }
        }
        int b = (a + 1) % n;

        var keep = new bool[n];
        keep[0] = true; keep[a] = true; keep[b] = true;
        RdpRec(pts, 0, a, eps, keep);
        RdpRec(pts, a, b, eps, keep);
        if (a != n - 1) RdpRec(pts, b, 0, eps, keep);

        var result = new List<Vector2>(n);
        for (int i = 0; i < n; i++) if (keep[i]) result.Add(pts[i]);
        return result;
    }

    private static void RdpRec(IReadOnlyList<Vector2> pts, int start, int end, float eps, bool[] keep)
    {
        if (start == end) return;
        int n = pts.Count;
        var a = pts[start];
        var b = pts[end];
        var ab = b - a;
        float abLen = ab.Length();

        float worst = -1f;
        int worstIdx = -1;
        int i = (start + 1) % n;
        while (i != end)
        {
            var p = pts[i];
            float dist = abLen < 0.0001f
                ? p.DistanceTo(a)
                : Mathf.Abs((p - a).Cross(ab) / abLen);
            if (dist > worst) { worst = dist; worstIdx = i; }
            i = (i + 1) % n;
        }

        if (worstIdx < 0 || worst <= eps) return;
        keep[worstIdx] = true;
        RdpRec(pts, start, worstIdx, eps, keep);
        RdpRec(pts, worstIdx, end, eps, keep);
    }

    // İmzalı poligon alanı (shoelace). Sıfır/nötr alan → DrawPolygon triüleyemez.
    private static float PolygonSignedArea(Vector2[] pts)
    {
        float area = 0f;
        for (int i = 0; i < pts.Length; i++)
        {
            int j = (i + 1) % pts.Length;
            area += pts[i].X * pts[j].Y - pts[j].X * pts[i].Y;
        }
        return area * 0.5f;
    }

    // Adapter for WorldMapHoI4 (Map v6)
    private class WorldMapHoI4Adapter : IMinimapProvider
    {
        private readonly WorldMapHoI4 _map;

        public WorldMapHoI4Adapter(WorldMapHoI4 map) => _map = map;

        public Vector2 TextureSize => new Vector2(WorldMapHoI4.WORLD_WIDTH, WorldMapHoI4.WORLD_HEIGHT);

        public Camera2D Camera => _map.GetCamera();

        public IReadOnlyDictionary<string, MinimapCountryData> Countries =>
            _map.GetMinimapCountries();

        public void UpdateCameraLimits() => _map.UpdateCameraLimits();

        public void ClampCamera() => _map.ClampCamera();
    }

    // Çizim + girdi yüzeyi. Control olmak zorunda: CanvasLayer'in kendi _Draw/_GuiInput'u yoktur.
    private sealed partial class MiniMapSurface : Control
    {
        private readonly MiniMapPanel _owner;

        public MiniMapSurface(MiniMapPanel owner)
        {
            _owner = owner;
            MouseFilter = Control.MouseFilterEnum.Stop;
        }

        public override void _Draw() => _owner.DrawSurface(this);

        public override void _GuiInput(InputEvent e) => _owner.OnSurfaceInput(e);
    }
}
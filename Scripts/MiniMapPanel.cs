using Godot;
using System;
using System.Collections.Generic;

// M32.4: Mini harita artık kendi CanvasLayer'ında (Layer=50) sabit
// boyutlu bir Control olarak durur. Kullanıcı şikayetleri ve çözümleri:
//  1. "Minimap dünya nodunun altında / harita ortasında" → CanvasLayer harita
//     çiziminden tamamen bağımsız; kök FullRect, yüzey sağalta sabitlenir.
//  2. "Kamerayla birlikte kayıyor" → CanvasLayer kamera etkilemez.
//  3. "Pencere boyutu değişince bozuluyor" → BottomRight preset + sabit offset,
//     resize'da anchor sistemi konumu korur.
//  4. Kamera dikdörtgeni minimap SINIRLARI İÇİNDE kıpraştırılır
//     ((kamera görüşü / harita boyutu) * minimap boyutu).
//  5. Tıklama VE sürükle ile kamera kaydırma (daha önce yalnızca tıklama vardı).
// Updated for world_map.gd (3D Node3D) compatibility.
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

    // Ülke poligonlarını minimap ölçeğinde BİR KEZ hesaplayıp tutarız.
    private List<(Vector2[] Points, Color[] Colors)> _cachedPolys;
    private int _cachedPolyCount = -1;

    // Gereksiz yeniden çizimi önlemek için son bilinen kamera durumu.
    private Vector2 _lastCamPos = new(float.NaN, float.NaN);
    private float _lastZoom = float.NaN;
    private Vector2I _lastViewport = new(-1, -1);
    private bool _dirty = true;

    private bool _isInitialized = false;
    private Node3D _worldMap;

    public interface IMinimapProvider
    {
        Vector2 TextureSize { get; }
        Camera3D Camera { get; }
        IReadOnlyDictionary<string, MinimapCountryData> Countries { get; }
        void UpdateCameraLimits();
        void ClampCamera();
    }

    public class MinimapCountryData
    {
        public List<Vector2[]> CachedExteriors { get; set; } = new();
        public Color FillColor { get; set; }
    }

    public override void _Ready()
    {
        Layer = LayerId;

        // Get world_map reference from WorldMap.Instance
        var wm = WorldMap.Instance;
        if (wm != null && wm.WorldMapNode != null)
        {
            _worldMap = wm.WorldMapNode;
            GD.Print("[MiniMapPanel] Using world_map.gd provider");
        }
        else
        {
            GD.Print("[MiniMapPanel] world_map not available. MiniMap disabled.");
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
        if (!_isInitialized || _worldMap == null) return;

        // Yalnızca kamera/zoom/pencere değiştiğinde yeniden çiz (eskiden her kare).
        var cam = GetCamera3D();
        if (cam == null) return;

        bool changed = _dirty
            || !_lastCamPos.IsEqualApprox(new Vector2(cam.Position.X, cam.Position.Z))
            || !Mathf.IsEqualApprox(_lastZoom, cam.Position.Y) // Y is distance in 3D camera
            || _lastViewport != _surface.GetViewportRect().Size;
        if (!changed) return;

        _lastCamPos = new Vector2(cam.Position.X, cam.Position.Z);
        _lastZoom = cam.Position.Y;
        _lastViewport = (Vector2I)_surface.GetViewportRect().Size;
        _dirty = false;
        _surface.QueueRedraw();
    }

    private Camera3D GetCamera3D()
    {
        if (_worldMap == null) return null;
        return (Camera3D)_worldMap.Call("get_camera");
    }

    // Çizim yüzeyde (Control) yapılır: CanvasLayer kendisi çizilebilir CanvasItem değildir.
    private void DrawSurface(MiniMapSurface c)
    {
        if (_worldMap == null) return;

        // Check if viewport is ready (avoid issues in screenshot test/windowed mode)
        var vp = c.GetViewportRect().Size;
        if (vp.X <= 0f || vp.Y <= 0f) return;

        // Get world map bounds from world_map.gd
        var worldSize = (Vector2)_worldMap.Call("get_world_size");
        if (worldSize == Vector2.Zero) return;

        float sx = _mapRect.Size.X / worldSize.X;
        float sy = _mapRect.Size.Y / worldSize.Y;

        // Ülke poligonları: minimap ölçeğinde bir kez hesaplanır, önbellekte tutulur.
        // Ülke sayısı değiştiyse (yeni harita yüklendi) önbellek yenilenir.
        int countryCount = (int)_worldMap.Call("get_country_count");
        if (_cachedPolys == null || _cachedPolyCount != countryCount)
        {
            _cachedPolyCount = countryCount;
            var list = new List<(Vector2[], Color[])>(1024);

            // Get country data from world_map.gd
            for (int i = 0; i < countryCount; i++)
            {
                var country = (Godot.Collections.Dictionary)_worldMap.Call("get_country", i);
                if (country.Count == 0) continue;

                string name = (string)country["name"];
                Color fillColor = WorldMap.Instance?.ColorForCountry(name) ?? Colors.Gray;

                // Get label position for country center
                var label = (Godot.Collections.Array)country["label"];
                if (label != null && label.Count >= 2)
                {
                    // Use label as approximate center for minimap
                    var pts = new Vector2[4];
                    float halfSize = 20f * sx;
                    float cx = (float)label[0] * sx + _mapRect.Position.X;
                    float cy = (float)label[1] * sy + _mapRect.Position.Y;
                    pts[0] = new Vector2(cx - halfSize, cy - halfSize);
                    pts[1] = new Vector2(cx + halfSize, cy - halfSize);
                    pts[2] = new Vector2(cx + halfSize, cy + halfSize);
                    pts[3] = new Vector2(cx - halfSize, cy + halfSize);

                    var cols = new Color[4];
                    for (int j = 0; j < cols.Length; j++) cols[j] = fillColor;
                    list.Add((pts, cols));
                }
            }
            _cachedPolys = list;
            GD.Print($"MiniMapPanel: {list.Count} ülke poligonu önbelleğe alındı (minimap)");
        }

        foreach (var poly in _cachedPolys)
            c.DrawPolygon(poly.Points, poly.Colors);

        var cam = GetCamera3D();
        if (cam == null) return;

        // Kamera dikdörtgeni — minimap SINIRLARI İÇİNDE kıpraştırılır.
        // In 3D camera, distance (Y) determines zoom
        float z = cam.Position.Y;
        if (vp.X <= 0f || vp.Y <= 0f || z <= 0f) return;

        // Calculate view bounds based on camera distance and FOV
        float fov = cam.Fov;
        float aspect = vp.X / vp.Y;
        float viewH = 2f * z * Mathf.Tan(Mathf.DegToRad(fov / 2f));
        float viewW = viewH * aspect;

        Vector2 camTopLeft = new Vector2(cam.Position.X - viewW / 2f, cam.Position.Z - viewH / 2f);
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
        if (_worldMap == null) return;

        var cam = GetCamera3D();
        if (cam == null) return;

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
        if (_worldMap == null) return;

        var cam = GetCamera3D();
        if (cam == null) return;

        var local = localPos - _mapRect.Position;
        var worldSize = (Vector2)_worldMap.Call("get_world_size");
        if (worldSize == Vector2.Zero) return;

        float wx = worldSize.X / _mapRect.Size.X;
        float wz = worldSize.Y / _mapRect.Size.Y;
        var worldPos = new Vector3(local.X * wx, cam.Position.Y, local.Y * wz);

        // Focus camera on position
        _worldMap.Call("focus_on", worldPos);
        MarkDirty();
    }

    private void ZoomFactor(float factor)
    {
        if (_worldMap == null) return;

        var cam = GetCamera3D();
        if (cam == null) return;

        // In 3D, zoom is distance. Multiply distance by factor (inverse for zoom in/out).
        float newDist = Mathf.Clamp(cam.Position.Y * factor, 20f, 200f);
        if (Mathf.IsEqualApprox(newDist, cam.Position.Y)) return;

        var pos = cam.Position;
        pos.Y = newDist;
        cam.Position = pos;

        MarkDirty();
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

    // Public method to refresh map data
    public void UpdateMap()
    {
        _cachedPolys = null;
        _cachedPolyCount = -1;
        _dirty = true;
        _surface?.QueueRedraw();
    }

    public void SetWorldMap(Node3D worldMap)
    {
        _worldMap = worldMap;
        UpdateMap();
    }
}
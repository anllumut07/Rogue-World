using Godot;
using System.Collections.Generic;

/// <summary>
/// V5WaterBodySelectionOutline — Tek bir Line2D node ile seçili su vücudunun tüm ring'lerini
/// parlak altın renkte, ekranda 2.5 px kalınlıkta çizer.
/// Dolguların ve normal sınırların ÜSTÜNDE (ZIndex = 10).
/// Kalınlık = 2.5 / zoom (ekranda sabit 2.5 px).
/// </summary>
public partial class V5WaterBodySelectionOutline : Node2D
{
    private Line2D _line;
    private WorldMapV5 _map;
    private float _lastZoom = -1f;

    /// <summary>
    /// Internal Line2D for direct access (debug/test)
    /// </summary>
    public Line2D Line => _line;

    public void Initialize(WorldMapV5 map)
    {
        _map = map;

        _line = new Line2D();
        _line.Name = "WaterBodySelectionOutline";
        _line.DefaultColor = new Color("#FFD700"); // Parlak altın (same as country selection)
        _line.Width = 2.5f; // Base width, will scale with zoom
        _line.Antialiased = true;
        _line.ZIndex = 10; // Dolgular (0), sınırlar (1) üzeri
        _line.Visible = false;
        AddChild(_line);

        GD.Print("[V5WaterBodySelectionOutline] Initialized");
    }

    /// <summary>
    /// Seçili su vücudu değiştiğinde çağrılır. (Stub - water bodies not in new map package)
    /// </summary>
    public void UpdateSelection(string selectedWaterBodyId)
    {
        if (_line == null) return;

        // Water bodies not implemented in new map package
        _line.Visible = false;
    }

    /// <summary>
    /// Zoom değiştiğinde kalınlığı günceller: ekranda 2.5 px = world'da 2.5/zoom.
    /// </summary>
    public void UpdateZoom(float zoom)
    {
        if (_line == null) return;
        if (Mathf.Abs(zoom - _lastZoom) < 0.001f) return;

        _lastZoom = zoom;
        float worldWidth = 2.5f / zoom;
        _line.Width = worldWidth;
    }
}
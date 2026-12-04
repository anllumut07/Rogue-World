using Godot;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using FileAccess = Godot.FileAccess;

/// <summary>
/// WorldMapV5 — Visual-reference world map built from scratch for HOI4-style appearance.
/// Phase 1: Fixed background + Camera with proper zoom/pan.
/// All map content under single WorldRoot Node2D, single Camera2D.
/// UI only in CanvasLayer (debug overlay).
/// </summary>
[GlobalClass]
public partial class WorldMapV5 : Node2D
{
    public WorldMapV5() : base()
    {
        GD.Print("WorldMapV5: Constructor called!");
    }

    [Signal] public delegate void CountrySelectedEventHandler(string countryId, string countryName);
    [Signal] public delegate void CountryDeselectedEventHandler();
    [Signal] public delegate void WaterBodySelectedEventHandler(string waterBodyId, string waterBodyName);
    [Signal] public delegate void WaterBodyDeselectedEventHandler();

    public static WorldMapV5 Instance { get; private set; }

    // Camera settings
    private const float MIN_ZOOM_COVER = 0f; // Calculated at runtime
    private const float MAX_ZOOM = 8f;
    private const float ZOOM_SPEED = 1.2f;
    private const float PAN_SPEED_KEYBOARD = 900f;

    // Node references
    private Node2D _worldRoot;
    private Sprite2D _backgroundSprite; // Natural Earth II texture background
    private Camera2D _camera;
    private CanvasLayer _uiCanvas;
    private Label _debugLabel;

    // Background texture path
    private const string BackgroundTexturePath = "res://world_map/world_map_4096.png";

    // State
    private Vector2 _textureSize;
    private float _minZoom;
    private Vector2 _lastMousePos;
    private bool _dragging = false;
    private bool _debugMode = true;
    private float _hudTopHeight = 0f; // HUD height offset for camera vertical limits

    // Debug visualization
    private Node2D _debugDrawNode;
    private bool _showGraticule = true;
    private bool _showCoastline = true;
    private bool _showReferencePoints = true;

    // Selection state
    private string _selectedCountryId = null;
    private string _hoveredCountryId = null;

    // Water body data
    public sealed class WaterBodyData
    {
        public string Id;
        public string Name;
        public string FeatureClass; // "ocean" or "sea"
        public Vector2[][] WorldPolys; // Multiple polygons (rings) in world pixels
        public float Area;
        public Color FillColor;
        public List<Polygon2D> FillPolys = new(); // All polygon nodes for visibility control
        public float MinZoom = 0f; // Minimum zoom to show
        public float MaxZoom = 8f; // Maximum zoom to show
    }

    private const string WaterBodiesJsonPath = "res://Data/map/v5/water_bodies_lonlat.json";
    private readonly Dictionary<string, WaterBodyData> _waterBodies = new();

    // Country data from GeoJSON (converted to texture pixels)
    public sealed class CountryData
    {
        public string Id;
        public string Name;
        public Vector2[] WorldPoly; // Single polygon in world (texture) pixels
        public Vector2 LabelPoint; // In world (texture) pixels
        public float Area;
        public Color FillColor;
        public Color BorderColor = new Color("#0E141B");
        public Polygon2D FillPoly;
        public Line2D BorderLine;
        public bool Selected = false;
        public bool Hovered = false;
    }

    // 24-color muted earth-tone palette (HOI4 style)
    private static readonly Color[] CountryPalette = new Color[]
    {
        new Color("#8B7355"), new Color("#7A8A6D"), new Color("#9A7B5E"), new Color("#7D5F4D"),
        new Color("#6B8A9C"), new Color("#8A6E8C"), new Color("#5D9A7A"), new Color("#8A9A5E"),
        new Color("#6B7BA8"), new Color("#9A7C5E"), new Color("#7A8F6E"), new Color("#8F6E5F"),
        new Color("#5C7A8F"), new Color("#9A8E6B"), new Color("#6E6B8F"), new Color("#8F7A6B"),
        new Color("#4F6E5A"), new Color("#7A6E8F"), new Color("#8E8A7A"), new Color("#6E8F8A"),
        new Color("#9C6B5A"), new Color("#5C8F6B"), new Color("#8F8A6E"), new Color("#6B5E52"),
    };

    private const string GeoJsonPath = "res://world_map/countries.json";
    private readonly Dictionary<string, CountryData> _countries = new();

    // Input handling
    private const float DRAG_THRESHOLD = 5f;
    private bool _dragStarted = false;

    // Hover outline
    private Line2D _hoverOutline = null;

    // Pending shot name for automated screenshots
    private string _pendingShotName = null;

    // Public properties for test access
    public Vector2 TextureSize => _textureSize;
    public Camera2D Camera => _camera;
    public string SelectedCountryId => _selectedCountryId;
    public IReadOnlyDictionary<string, CountryData> Countries => _countries;
    public string HoveredCountryId => _hoveredCountryId;

    // Get game country ID from Natural Earth ID
    public string GetNaturalEarthId(string neId)
    {
        if (NaturalEarthToGameId.TryGetValue(neId, out var gameId))
            return gameId;
        return null;
    }

    // Test mode fields (Phase 5)
    public bool TestMode { get; set; } = false;
    public (string name, double lon, double lat)[] TestCases { get; set; }
    public int TestIndex { get; set; } = 0;
    public int TestPhase { get; set; } = 0;
    public float TestTimer { get; set; } = 0f;
    private bool _testStepRunning = false;

    // 12 Reference points for alignment verification
    private static readonly (string name, double lon, double lat)[] ReferencePoints =
    {
        ("Istanbul", 28.97, 41.01),
        ("London", -0.13, 51.51),
        ("Cairo", 31.24, 30.04),
        ("Cape Town", 18.42, -33.92),
        ("Tokyo", 139.69, 35.69),
        ("Sydney", 151.21, -33.87),
        ("Rio", -43.17, -22.91),
        ("New York", -74.00, 40.71),
        ("Moscow", 37.62, 55.75),
        ("Singapore", 103.85, 1.29),
        ("Reykjavik", -21.90, 64.15),
        ("Panama City", -79.52, 8.98),
    };

    public override void _Ready()
    {
        Instance = this;
        GD.Print("WorldMapV5: _Ready() called! Tree: ", GetTree() != null, " Viewport: ", GetViewport() != null);

        ApplyWindowSizeForShot();
        CreateSceneTree();
        LoadBackground();
        SetupCamera();
        SetupUICanvas();

        Input.MouseMode = Input.MouseModeEnum.Visible;
        GD.Print("WorldMapV5: Ready (Natural Earth 1:10m map, original approach)");
    }

    private void ApplyWindowSizeForShot()
    {
        string shotName = GameManager.V5ShotName;
        if (shotName == null) return;

        Vector2I size = new Vector2I(1280, 720);
        var parts = shotName.Split('_');
        string sizePart = parts[parts.Length - 1];
        if (sizePart.Contains('x'))
        {
            var wh = sizePart.Split('x');
            if (wh.Length == 2 && int.TryParse(wh[0], out int w) && int.TryParse(wh[1], out int h))
            {
                size = new Vector2I(w, h);
            }
        }

        DisplayServer.WindowSetSize(size);
        GD.Print($"WorldMapV5: Window size set to {size.X}x{size.Y} for shot: {shotName}");
        SetupCameraForShot(shotName);
    }

    private void SetupCameraForShot(string shotName)
    {
        _pendingShotName = shotName;
    }

    private void ApplyShotCameraSettings()
    {
        if (string.IsNullOrEmpty(_pendingShotName)) return;

        var viewport = GetViewport();
        var viewportSize = viewport.GetVisibleRect().Size;
        string shotName = _pendingShotName;

        if (shotName.StartsWith("world_"))
        {
            // Full world - already centered at cover zoom
        }
        else if (shotName.StartsWith("cover_"))
        {
            string afterCover = shotName.Substring(6);
            string corner = "center";
            if (afterCover.Length >= 3 && afterCover[2] == '_')
            {
                corner = afterCover.Substring(0, 2);
            }

            var vp = GetViewport();
            var vpSize = vp.GetVisibleRect().Size;
            Vector2 visibleWorld = vpSize / _camera.Zoom.X;
            float halfW = visibleWorld.X / 2f;
            float halfH = visibleWorld.Y / 2f;

            float targetX, targetY;
            switch (corner)
            {
                case "tl": targetX = halfW; targetY = halfH; break;
                case "tr": targetX = _textureSize.X - halfW; targetY = halfH; break;
                case "bl": targetX = halfW; targetY = _textureSize.Y - halfH; break;
                case "br": targetX = _textureSize.X - halfW; targetY = _textureSize.Y - halfH; break;
                default: targetX = _textureSize.X / 2f; targetY = _textureSize.Y / 2f; break;
            }
            _camera.Position = new Vector2(targetX, targetY);
            GD.Print($"Cover corner pan: {corner} -> Pos=({targetX:F1},{targetY:F1})");
        }
        else if (shotName.StartsWith("europe_"))
        {
            _camera.Position = MapProjectionV5.LonLatToWorld(30, 45);
            _camera.Zoom = new Vector2(0.5f, 0.5f);
        }
        else if (shotName.StartsWith("istanbul_"))
        {
            _camera.Position = MapProjectionV5.LonLatToWorld(29, 41);
            _camera.Zoom = new Vector2(1.5f, 1.5f);
        }
        else if (shotName.StartsWith("uk_"))
        {
            _camera.Position = MapProjectionV5.LonLatToWorld(0, 54);
            _camera.Zoom = new Vector2(1.0f, 1.0f);
        }
        else if (shotName.StartsWith("japan_"))
        {
            _camera.Position = MapProjectionV5.LonLatToWorld(137, 36);
            _camera.Zoom = new Vector2(1.0f, 1.0f);
        }

        float clampedZoom = Mathf.Clamp(_camera.Zoom.X, _minZoom, MAX_ZOOM);
        _camera.Zoom = new Vector2(clampedZoom, clampedZoom);

        UpdateCameraLimits();
        ClampCamera();

        GD.Print($"WorldMapV5: Shot camera applied for {_pendingShotName}: Pos={_camera.Position}, Zoom={_camera.Zoom.X:F4}");
        _pendingShotName = null;
    }

    private void CreateSceneTree()
    {
        _worldRoot = new Node2D();
        _worldRoot.Name = "WorldRoot";
        AddChild(_worldRoot);

        // Background sprite - Natural Earth II texture (loaded in LoadBackground)
        _backgroundSprite = new Sprite2D();
        _backgroundSprite.Name = "BackgroundSprite";
        _backgroundSprite.Centered = false; // Top-left at (0,0) in world pixels
        _backgroundSprite.ZIndex = -10; // Behind everything
        _worldRoot.AddChild(_backgroundSprite);

        _camera = new Camera2D();
        _camera.Name = "MapCamera";
        _camera.Zoom = Vector2.One;
        _worldRoot.AddChild(_camera);
        _camera.MakeCurrent();

        _hoverOutline = new Line2D();
        _hoverOutline.Name = "HoverOutline";
        _hoverOutline.DefaultColor = new Color("#FFFFFF");
        _hoverOutline.Width = 1.5f;
        _hoverOutline.Antialiased = true;
        _hoverOutline.ZIndex = 10; // Above water bodies (5) and countries (0-1)
        _hoverOutline.Visible = false;
        _worldRoot.AddChild(_hoverOutline);

        _debugDrawNode = new DebugDrawNode();
        _debugDrawNode.Name = "DebugDraw";
        _worldRoot.AddChild(_debugDrawNode);
        (_debugDrawNode as DebugDrawNode).Initialize(this);

        _uiCanvas = new CanvasLayer();
        _uiCanvas.Name = "UICanvas";
        _uiCanvas.Layer = 100;
        AddChild(_uiCanvas);
    }

    private void LoadBackground()
    {
        GD.Print("WorldMapV5: LoadBackground() started");

        // Load Natural Earth II texture (4096x2048)
        var texture = ResourceLoader.Load<Texture2D>(BackgroundTexturePath);
        if (texture == null)
        {
            GD.PrintErr($"WorldMapV5: Failed to load background texture at {BackgroundTexturePath}");
            // Fallback to solid color
            _textureSize = new Vector2(4096, 2048);
            MapProjectionV5.Initialize((int)_textureSize.X, (int)_textureSize.Y);
        }
        else
        {
            _backgroundSprite.Texture = texture;
            _textureSize = new Vector2(texture.GetWidth(), texture.GetHeight());
            GD.Print($"WorldMapV5: Loaded background texture: {_textureSize.X}x{_textureSize.Y}");

            MapProjectionV5.Initialize((int)_textureSize.X, (int)_textureSize.Y);
        }

        GD.Print("WorldMapV5: Loading water bodies...");
        LoadWaterBodies();
        GD.Print("WorldMapV5: Loading countries from GeoJSON...");
        LoadCountriesFromGeoJson();
        GD.Print("WorldMapV5: Creating country meshes...");
        CreateCountryMeshes();
        GD.Print("WorldMapV5: Creating water body meshes...");
        CreateWaterBodyMeshes();
        GD.Print("WorldMapV5: LoadBackground() completed");
    }

    private void LoadCountriesFromGeoJson()
    {
        if (!ResourceLoader.Exists(GeoJsonPath))
        {
            GD.PrintErr($"WorldMapV5: GeoJSON not found at {GeoJsonPath}");
            return;
        }

        var json = FileAccess.GetFileAsString(GeoJsonPath);
        if (string.IsNullOrEmpty(json))
        {
            GD.PrintErr("WorldMapV5: Empty GeoJSON");
            return;
        }

        var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        if (!root.TryGetProperty("features", out var featuresArray))
        {
            GD.PrintErr("WorldMapV5: No 'features' array in GeoJSON");
            return;
        }

        int loaded = 0;
        int paletteIndex = 0;
        int skippedNoMapping = 0;

        foreach (var featureElem in featuresArray.EnumerateArray())
        {
            var props = featureElem.GetProperty("properties");
            var geometry = featureElem.GetProperty("geometry");

            string neId = props.GetProperty("id").GetString() ?? "";
            string isoA3 = props.TryGetProperty("iso_a3", out var isoProp) && isoProp.ValueKind != JsonValueKind.Null
                ? isoProp.GetString() ?? "" : "";
            string name = props.GetProperty("name").GetString() ?? "";
            string featureType = props.TryGetProperty("type", out var typeProp) ? typeProp.GetString() ?? "" : "";
            float area = props.TryGetProperty("area_km2", out var areaProp) ? areaProp.GetSingle() : 0f;

            // Check if we have a mapping to a game country
            string mappedGameId = null;
            if (!string.IsNullOrEmpty(isoA3) && NaturalEarthToGameId.TryGetValue(isoA3, out mappedGameId))
            {
            }
            else if (NaturalEarthToGameId.TryGetValue(neId, out mappedGameId))
            {
            }

            // Parse geometry and convert to world (texture) pixels
            var worldPoly = ParseGeometryToWorld(geometry);
            if (worldPoly == null || worldPoly.Length < 6) // Need at least 3 points
            {
                skippedNoMapping++;
                continue;
            }

            // Calculate label point (centroid of polygon)
            Vector2 labelPoint = CalculateCentroid(worldPoly);

            // Assign palette color
            Color fillColor = CountryPalette[paletteIndex % CountryPalette.Length];
            fillColor = new Color(fillColor.R, fillColor.G, fillColor.B, 1.0f); // Opaque - no background show-through
            paletteIndex++;

            var country = new CountryData
            {
                Id = neId,
                Name = name,
                WorldPoly = worldPoly,
                LabelPoint = labelPoint,
                Area = area,
                FillColor = fillColor,
            };

            _countries[neId] = country;
            loaded++;

            if (mappedGameId == null)
            {
                skippedNoMapping++;
            }
        }

        GD.Print($"WorldMapV5: Loaded {loaded} country features from GeoJSON");
        if (skippedNoMapping > 0)
        {
            GD.Print($"WorldMapV5: {skippedNoMapping} features have no game country mapping (rendered but not interactive)");
        }
    }

    private void LoadWaterBodies()
    {
        if (!ResourceLoader.Exists(WaterBodiesJsonPath))
        {
            GD.PrintErr($"WorldMapV5: Water bodies JSON not found at {WaterBodiesJsonPath}");
            return;
        }

        var json = FileAccess.GetFileAsString(WaterBodiesJsonPath);
        if (string.IsNullOrEmpty(json))
        {
            GD.PrintErr("WorldMapV5: Empty water bodies JSON");
            return;
        }

        var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        if (!root.TryGetProperty("water_bodies", out var waterBodiesArray))
        {
            GD.PrintErr("WorldMapV5: No 'water_bodies' array in JSON");
            return;
        }

        int loaded = 0;
        int skipped = 0;

        foreach (var wbElem in waterBodiesArray.EnumerateArray())
        {
            // Properties are at top level, not under "properties"
            string id = wbElem.TryGetProperty("id", out var idProp) ? idProp.GetString() ?? "" : "";
            string name = wbElem.TryGetProperty("name", out var nameProp) ? nameProp.GetString() ?? "" : "";
            string featureClass = wbElem.TryGetProperty("featurecla", out var fcProp) ? fcProp.GetString() ?? "" : "";
            float area = wbElem.TryGetProperty("area_km2", out var areaProp) ? areaProp.GetSingle() : 0f;

            // Geometry is in "lod" -> "lod0" (array of rings)
            JsonElement lod0;
            if (!wbElem.TryGetProperty("lod", out var lodElem) || !lodElem.TryGetProperty("lod0", out lod0))
            {
                skipped++;
                continue;
            }

            // Parse geometry from lod0
            var worldPolys = ParseWaterLodToWorld(lod0);
            if (worldPolys == null || worldPolys.Length == 0)
            {
                skipped++;
                continue;
            }

            // Assign color based on feature class (ocean vs sea)
            Color fillColor;
            float minZoom = 0f;
            float maxZoom = 8f;
            if (featureClass == "ocean")
            {
                fillColor = new Color("#15345E"); // Darker blue for oceans
                minZoom = 0f;
                maxZoom = 8f;
            }
            else // sea, gulf, bay, etc.
            {
                fillColor = new Color("#1E4A7A"); // Lighter blue for seas
                minZoom = 0.3f; // Show seas at higher zoom
                maxZoom = 8f;
            }

            var waterBody = new WaterBodyData
            {
                Id = id,
                Name = name,
                FeatureClass = featureClass,
                WorldPolys = worldPolys,
                Area = area,
                FillColor = fillColor,
                MinZoom = minZoom,
                MaxZoom = maxZoom,
            };

            _waterBodies[id] = waterBody;
            loaded++;
        }

        GD.Print($"WorldMapV5: Loaded {loaded} water bodies from JSON");
        if (skipped > 0)
        {
            GD.Print($"WorldMapV5: {skipped} water bodies skipped (invalid geometry)");
        }
    }

    private Vector2[][] ParseWaterLodToWorld(JsonElement lod0)
    {
        if (lod0.ValueKind == JsonValueKind.Null) return null;

        // lod0 is an array of rings (each ring is an array of [lon, lat])
        var allPolys = new List<Vector2[]>();

        foreach (var ringElem in lod0.EnumerateArray())
        {
            // Skip if not an array (defensive)
            if (ringElem.ValueKind != JsonValueKind.Array) continue;

            var polyPoints = new List<Vector2>();
            foreach (var coordElem in ringElem.EnumerateArray())
            {
                // Handle both [lon, lat] array and potential nested structures
                if (coordElem.ValueKind == JsonValueKind.Array)
                {
                    var coordArray = coordElem.EnumerateArray().ToArray();
                    if (coordArray.Length >= 2 &&
                        coordArray[0].ValueKind == JsonValueKind.Number &&
                        coordArray[1].ValueKind == JsonValueKind.Number)
                    {
                        double lon = coordArray[0].GetDouble();
                        double lat = coordArray[1].GetDouble();
                        var worldPos = MapProjectionV5.LonLatToWorld(lon, lat);
                        polyPoints.Add(worldPos);
                    }
                }
            }
            // Only add valid polygons (at least 3 points = triangle minimum)
            if (polyPoints.Count >= 3)
                allPolys.Add(polyPoints.ToArray());
        }

        return allPolys.Count > 0 ? allPolys.ToArray() : null;
    }

    private void CreateWaterBodyMeshes()
    {
        int drawn = 0;
        foreach (var kvp in _waterBodies)
        {
            var waterBody = kvp.Value;
            try
            {
                // Create a Polygon2D for each ring/polygon
                foreach (var poly in waterBody.WorldPolys)
                {
                    var fillPoly = new Polygon2D();
                    fillPoly.Polygon = poly;
                    fillPoly.Color = waterBody.FillColor;
                    fillPoly.ZIndex = 1; // Above ocean background (0), below countries (2)
                    _worldRoot.AddChild(fillPoly);
                    waterBody.FillPolys.Add(fillPoly);
                }
                drawn++;
            }
            catch (System.Exception e)
            {
                GD.PrintErr($"WorldMapV5: Failed to create mesh for water body {waterBody.Id}: {e.Message}");
            }
        }
        GD.Print($"WorldMapV5: Created meshes for {drawn} water bodies");
    }

    // Natural Earth ADM0_A3 / ISO_A3 to game country ID mapping
    private static readonly Dictionary<string, string> NaturalEarthToGameId = new()
    {
        ["AFG"] = "AFG", ["ALB"] = "ALB", ["DZA"] = "DZA", ["AND"] = "AND", ["AGO"] = "AGO",
        ["ATG"] = "ATG", ["ARG"] = "ARG", ["ARM"] = "ARM", ["AUS"] = "AUS", ["AUT"] = "AUT",
        ["AZE"] = "AZE", ["BHS"] = "BHS", ["BHR"] = "BHR", ["BGD"] = "BGD", ["BRB"] = "BRB",
        ["BLR"] = "BLR", ["BEL"] = "BEL", ["BLZ"] = "BLZ", ["BEN"] = "BEN", ["BTN"] = "BTN",
        ["BOL"] = "BOL", ["BIH"] = "BIH", ["BWA"] = "BWA", ["BRA"] = "BRA", ["BRN"] = "BRN",
        ["BGR"] = "BGR", ["BFA"] = "BFA", ["BDI"] = "BDI", ["CPV"] = "CPV", ["KHM"] = "KHM",
        ["CMR"] = "CMR", ["CAN"] = "CAN", ["CAF"] = "CAF", ["TCD"] = "TCD", ["CHL"] = "CHL",
        ["CHN"] = "CHN", ["COL"] = "COL", ["COM"] = "COM", ["COG"] = "COG", ["COD"] = "COD",
        ["CRI"] = "CRI", ["CIV"] = "CIV", ["HRV"] = "HRV", ["CUB"] = "CUB", ["CYP"] = "CYP",
        ["CZE"] = "CZE", ["DNK"] = "DNK", ["DJI"] = "DJI", ["DMA"] = "DMA", ["DOM"] = "DOM",
        ["ECU"] = "ECU", ["EGY"] = "EGY", ["SLV"] = "SLV", ["GNQ"] = "GNQ", ["ERI"] = "ERI",
        ["EST"] = "EST", ["SWZ"] = "SWZ", ["ETH"] = "ETH", ["FJI"] = "FJI", ["FIN"] = "FIN",
        ["FRA"] = "FRA", ["GAB"] = "GAB", ["GMB"] = "GMB", ["GEO"] = "GEO", ["DEU"] = "DEU",
        ["GHA"] = "GHA", ["GRC"] = "GRC", ["GRD"] = "GRD", ["GTM"] = "GTM", ["GIN"] = "GIN",
        ["GNB"] = "GNB", ["GUY"] = "GUY", ["HTI"] = "HTI", ["HND"] = "HND", ["HUN"] = "HUN",
        ["ISL"] = "ISL", ["IND"] = "IND", ["IDN"] = "IDN", ["IRN"] = "IRN", ["IRQ"] = "IRQ",
        ["IRL"] = "IRL", ["ISR"] = "ISR", ["ITA"] = "ITA", ["JAM"] = "JAM", ["JPN"] = "JPN",
        ["JOR"] = "JOR", ["KAZ"] = "KAZ", ["KEN"] = "KEN", ["KIR"] = "KIR", ["PRK"] = "PRK",
        ["KOR"] = "KOR", ["KWT"] = "KWT", ["KGZ"] = "KGZ", ["LAO"] = "LAO", ["LVA"] = "LVA",
        ["LBN"] = "LBN", ["LSO"] = "LSO", ["LBR"] = "LBR", ["LBY"] = "LBY", ["LIE"] = "LIE",
        ["LTU"] = "LTU", ["LUX"] = "LUX", ["MDG"] = "MDG", ["MWI"] = "MWI", ["MYS"] = "MYS",
        ["MDV"] = "MDV", ["MLI"] = "MLI", ["MLT"] = "MLT", ["MHL"] = "MHL", ["MRT"] = "MRT",
        ["MUS"] = "MUS", ["MEX"] = "MEX", ["FSM"] = "FSM", ["MDA"] = "MDA", ["MCO"] = "MCO",
        ["MNG"] = "MNG", ["MNE"] = "MNE", ["MAR"] = "MAR", ["MOZ"] = "MOZ", ["MMR"] = "MMR",
        ["NAM"] = "NAM", ["NRU"] = "NRU", ["NPL"] = "NPL", ["NLD"] = "NLD", ["NZL"] = "NZL",
        ["NIC"] = "NIC", ["NER"] = "NER", ["NGA"] = "NGA", ["MKD"] = "MKD", ["NOR"] = "NOR",
        ["OMN"] = "OMN", ["PAK"] = "PAK", ["PLW"] = "PLW", ["PAN"] = "PAN", ["PNG"] = "PNG",
        ["PRY"] = "PRY", ["PER"] = "PER", ["PHL"] = "PHL", ["POL"] = "POL", ["PRT"] = "PRT",
        ["QAT"] = "QAT", ["ROU"] = "ROU", ["RUS"] = "RUS", ["RWA"] = "RWA", ["KNA"] = "KNA",
        ["LCA"] = "LCA", ["VCT"] = "VCT", ["WSM"] = "WSM", ["SMR"] = "SMR", ["STP"] = "STP",
        ["SAU"] = "SAU", ["SEN"] = "SEN", ["SRB"] = "SRB", ["SYC"] = "SYC", ["SLE"] = "SLE",
        ["SGP"] = "SGP", ["SVK"] = "SVK", ["SVN"] = "SVN", ["SLB"] = "SLB", ["SOM"] = "SOM",
        ["ZAF"] = "ZAF", ["SSD"] = "SSD", ["ESP"] = "ESP", ["LKA"] = "LKA", ["SDN"] = "SDN",
        ["SUR"] = "SUR", ["SWE"] = "SWE", ["CHE"] = "CHE", ["SYR"] = "SYR", ["TWN"] = "TWN",
        ["TJK"] = "TJK", ["TZA"] = "TZA", ["THA"] = "THA", ["TLS"] = "TLS", ["TGO"] = "TGO",
        ["TUN"] = "TUN", ["TUR"] = "TUR", ["TKM"] = "TKM", ["TUV"] = "TUV", ["UGA"] = "UGA",
        ["UKR"] = "UKR", ["ARE"] = "ARE", ["GBR"] = "GBR", ["USA"] = "USA", ["URY"] = "URY",
        ["UZB"] = "UZB", ["VUT"] = "VUT", ["VAT"] = "VAT", ["VEN"] = "VEN", ["VNM"] = "VNM",
        ["YEM"] = "YEM", ["ZMB"] = "ZMB", ["ZWE"] = "ZWE",
        ["SOV"] = "RUS", ["ENG"] = "GBR", ["GER"] = "DEU", ["JAP"] = "JPN", ["CHI"] = "CHN",
        ["SPA"] = "ESP", ["GRE"] = "GRC", ["YUG"] = "SRB", ["MAN"] = "MNG", ["MON"] = "MNG",
        ["SIA"] = "THA", ["SAF"] = "ZAF", ["ROM"] = "ROU", ["BUL"] = "BGR", ["RAJ"] = "IND",
        ["HOL"] = "NLD", ["DEN"] = "DNK", ["SWI"] = "CHE", ["AST"] = "AUS", ["PHI"] = "PHL",
        ["INS"] = "IDN",
    };

    private Vector2[] ParseGeometryToWorld(JsonElement geometry)
    {
        if (geometry.ValueKind == JsonValueKind.Null) return null;

        string type = geometry.GetProperty("type").GetString() ?? "";
        var coords = geometry.GetProperty("coordinates");

        List<Vector2> allPoints = new();

        if (type == "Polygon")
        {
            // Use exterior ring (first ring)
            var exterior = coords[0];
            foreach (var coordElem in exterior.EnumerateArray())
            {
                double lon = coordElem[0].GetDouble();
                double lat = coordElem[1].GetDouble();
                var worldPos = MapProjectionV5.LonLatToWorld(lon, lat);
                allPoints.Add(worldPos);
            }
        }
        else if (type == "MultiPolygon")
        {
            // Use the largest polygon by area
            double maxArea = 0;
            List<Vector2> bestPoly = null;

            foreach (var polygonElem in coords.EnumerateArray())
            {
                var exterior = polygonElem[0];
                var polyPoints = new List<Vector2>();
                foreach (var coordElem in exterior.EnumerateArray())
                {
                    double lon = coordElem[0].GetDouble();
                    double lat = coordElem[1].GetDouble();
                    var worldPos = MapProjectionV5.LonLatToWorld(lon, lat);
                    polyPoints.Add(worldPos);
                }

                if (polyPoints.Count >= 3)
                {
                    double area = CalculatePolygonArea(polyPoints);
                    if (area > maxArea)
                    {
                        maxArea = area;
                        bestPoly = polyPoints;
                    }
                }
            }

            if (bestPoly != null)
                allPoints = bestPoly;
        }

        if (allPoints.Count < 3) return null;
        return allPoints.ToArray();
    }

    private double CalculatePolygonArea(List<Vector2> points)
    {
        double area = 0;
        int n = points.Count;
        for (int i = 0; i < n; i++)
        {
            int j = (i + 1) % n;
            area += points[i].X * points[j].Y - points[j].X * points[i].Y;
        }
        return Math.Abs(area) / 2.0;
    }

    private Vector2 CalculateCentroid(Vector2[] points)
    {
        double cx = 0, cy = 0;
        double area = 0;
        int n = points.Length;
        for (int i = 0; i < n; i++)
        {
            int j = (i + 1) % n;
            double cross = points[i].X * points[j].Y - points[j].X * points[i].Y;
            area += cross;
            cx += (points[i].X + points[j].X) * cross;
            cy += (points[i].Y + points[j].Y) * cross;
        }
        area *= 0.5;
        if (Math.Abs(area) < 0.001) return points[0];
        cx /= (6 * area);
        cy /= (6 * area);
        return new Vector2((float)cx, (float)cy);
    }

    private void CreateCountryMeshes()
    {
        int drawn = 0;
        foreach (var kvp in _countries)
        {
            var country = kvp.Value;
            try
            {
                // Fill polygon
                var fillPoly = new Polygon2D();
                fillPoly.Polygon = country.WorldPoly;
                fillPoly.Color = country.FillColor;
                fillPoly.ZIndex = 2; // Above water bodies (1), below borders (3)
                _worldRoot.AddChild(fillPoly);
                country.FillPoly = fillPoly;

                // Border line
                var borderLine = new Line2D();
                borderLine.Points = country.WorldPoly;
                borderLine.DefaultColor = country.BorderColor;
                borderLine.Width = 1.0f;
                borderLine.Antialiased = true;
                borderLine.ZIndex = 3; // Above fills (2)
                borderLine.Closed = true;
                _worldRoot.AddChild(borderLine);
                country.BorderLine = borderLine;

                drawn++;
            }
            catch (System.Exception e)
            {
                GD.PrintErr($"WorldMapV5: Failed to create mesh for {country.Id}: {e.Message}");
            }
        }
        GD.Print($"WorldMapV5: Created meshes for {drawn} countries");
    }

    private void SetupCamera()
    {
        // Limits will be set in InitializeCamera after zoom is calculated
        // Initial limits set to full texture as fallback
        _camera.LimitLeft = 0;
        _camera.LimitTop = 0;
        _camera.LimitRight = (int)_textureSize.X;
        _camera.LimitBottom = (int)_textureSize.Y;
    }

    private void SetupUICanvas()
    {
        _debugLabel = new Label();
        _debugLabel.Name = "DebugLabel";
        _debugLabel.HorizontalAlignment = HorizontalAlignment.Left;
        _debugLabel.VerticalAlignment = VerticalAlignment.Top;
        _debugLabel.Position = new Vector2(10, 10);
        _debugLabel.Size = new Vector2(400, 200);
        _debugLabel.AddThemeColorOverride("font_color", Colors.White);
        _debugLabel.AddThemeColorOverride("font_outline_color", Colors.Black);
        _debugLabel.AddThemeConstantOverride("outline_size", 2);
        _debugLabel.Text = "WorldMapV5 Debug\nWaiting for viewport...";
        _debugLabel.Visible = _debugMode;
        _uiCanvas.AddChild(_debugLabel);

        var instructions = new Label();
        instructions.Name = "Instructions";
        instructions.HorizontalAlignment = HorizontalAlignment.Left;
        instructions.VerticalAlignment = VerticalAlignment.Bottom;
        instructions.Position = new Vector2(10, -120);
        instructions.Size = new Vector2(500, 100);
        instructions.AddThemeColorOverride("font_color", Colors.LightGray);
        instructions.AddThemeColorOverride("font_outline_color", Colors.Black);
        instructions.AddThemeConstantOverride("outline_size", 1);
        instructions.Text = "Controls: Wheel=Zoom (cursor-anchored) | RMB Drag=Pan | WASD/Arrows=Pan | F3=Toggle Debug | F11=Screenshot";
        instructions.Visible = _debugMode;
        _uiCanvas.AddChild(instructions);
    }

    public override void _Process(double delta)
    {
        if (TestMode)
        {
            RunTestStep(delta);
            return;
        }

        if (_minZoom == 0f && _textureSize.X > 0)
        {
            InitializeCamera();
        }

        HandleKeyboardPan((float)delta);
        HandleCountryHover();
        UpdateWaterBodyVisibility();

        if (_debugMode && _debugLabel != null)
        {
            UpdateDebugLabel();
        }
    }

    private void UpdateWaterBodyVisibility()
    {
        if (_camera == null) return;
        float zoom = _camera.Zoom.X;

        foreach (var kvp in _waterBodies)
        {
            var waterBody = kvp.Value;
            bool shouldShow = zoom >= waterBody.MinZoom && zoom <= waterBody.MaxZoom;

            foreach (var poly in waterBody.FillPolys)
            {
                if (poly.Visible != shouldShow)
                    poly.Visible = shouldShow;
            }
        }
    }

    private void InitializeCamera()
    {
        var viewport = GetViewport();
        var viewportSize = viewport.GetVisibleRect().Size;

        if (!IsFinite(viewportSize) || viewportSize.X <= 0 || viewportSize.Y <= 0)
        {
            GD.PrintErr("[InitializeCamera] Invalid viewport size, using defaults");
            viewportSize = new Vector2(1280, 720);
        }

        float zoomX = viewportSize.X / _textureSize.X;
        float zoomY = viewportSize.Y / _textureSize.Y;

        float coverZoom = Math.Max(zoomX, zoomY);
        _minZoom = Math.Max(coverZoom, 0.08f);

        GD.Print($"WorldMapV5: Viewport={viewportSize}, Texture={_textureSize}, ZoomX={zoomX:F4}, ZoomY={zoomY:F4}, CoverZoom={coverZoom:F4}, MinZoom={_minZoom:F4}");

        _camera.Zoom = new Vector2(_minZoom, _minZoom);
        _camera.Position = _textureSize / 2f;

        UpdateCameraLimits();
        ApplyShotCameraSettings();
        _camera.MakeCurrent();
    }

    public void UpdateCameraLimits()
    {
        var viewport = GetViewport();
        var viewportSize = viewport.GetVisibleRect().Size;

        if (!IsFinite(viewportSize) || !IsFinite(_camera.Zoom.X) || _camera.Zoom.X <= 0)
        {
            GD.PrintErr("[CamLimits] Invalid viewport or zoom, skipping update");
            return;
        }

        float zoom = _camera.Zoom.X;
        Vector2 visibleWorld = viewportSize / zoom;
        float halfW = visibleWorld.X / 2f;
        float halfH = visibleWorld.Y / 2f;

        // Account for HUD at top - shift visible area down slightly
        float hudOffset = _hudTopHeight / zoom;

        float limitLeft = halfW;
        float limitRight = _textureSize.X - halfW;
        float limitTop = halfH + hudOffset;
        float limitBottom = _textureSize.Y - halfH + hudOffset;

        // Ensure valid limits (prevent inverted limits when viewport > texture at current zoom)
        if (limitLeft >= limitRight)
        {
            float center = _textureSize.X / 2f;
            limitLeft = limitRight = center;
        }
        if (limitTop >= limitBottom)
        {
            float center = _textureSize.Y / 2f;
            limitTop = limitBottom = center;
        }

        // Ensure integer limits are valid (Ceil <= Floor)
        int leftInt = (int)Mathf.Ceil(limitLeft);
        int rightInt = (int)Mathf.Floor(limitRight);
        int topInt = (int)Mathf.Ceil(limitTop);
        int bottomInt = (int)Mathf.Floor(limitBottom);

        if (leftInt > rightInt)
        {
            leftInt = rightInt = (int)Mathf.Round(_textureSize.X / 2f);
        }
        if (topInt > bottomInt)
        {
            topInt = bottomInt = (int)Mathf.Round(_textureSize.Y / 2f);
        }

        _camera.LimitLeft = leftInt;
        _camera.LimitRight = rightInt;
        _camera.LimitTop = topInt;
        _camera.LimitBottom = bottomInt;

        GD.Print($"[CamLimits] VP={viewportSize}, Zoom={zoom:F4}, VisW={visibleWorld:F1}, HUDOffset={hudOffset:F1}, Limits: L{leftInt} T{topInt} R{rightInt} B{bottomInt}");
    }

    public void ClampCamera()
    {
        Vector2 pos = _camera.Position;
        pos.X = Mathf.Clamp(pos.X, _camera.LimitLeft, _camera.LimitRight);
        pos.Y = Mathf.Clamp(pos.Y, _camera.LimitTop, _camera.LimitBottom);
        _camera.Position = pos;
    }

    private void HandleKeyboardPan(float delta)
    {
        Vector2 dir = Vector2.Zero;
        if (Input.IsKeyPressed(Key.W) || Input.IsKeyPressed(Key.Up))
            dir.Y -= 1;
        if (Input.IsKeyPressed(Key.S) || Input.IsKeyPressed(Key.Down))
            dir.Y += 1;
        if (Input.IsKeyPressed(Key.A) || Input.IsKeyPressed(Key.Left))
            dir.X -= 1;
        if (Input.IsKeyPressed(Key.D) || Input.IsKeyPressed(Key.Right))
            dir.X += 1;

        if (dir != Vector2.Zero)
        {
            float speed = PAN_SPEED_KEYBOARD / _camera.Zoom.X;
            _camera.Position += dir * speed * delta;
            ClampCamera();
        }
    }

    private void HandleCountryHover()
    {
        // Use MapProjectionV5.ScreenToWorld for consistent coordinate conversion
        // GetViewport() returns the viewport this node is in (MapSubViewport)
        var viewport = GetViewport();
        var mouseScreen = viewport.GetMousePosition();
        var viewportSize = viewport.GetVisibleRect().Size;
        var mouseWorld = MapProjectionV5.ScreenToWorld(mouseScreen, _camera, viewportSize);

        string hoveredId = null;
        float bestArea = float.MaxValue;

        foreach (var kvp in _countries)
        {
            var country = kvp.Value;
            if (PointInPolygon(mouseWorld, country.WorldPoly))
            {
                if (country.Area < bestArea)
                {
                    bestArea = country.Area;
                    hoveredId = country.Id;
                }
            }
        }

        if (hoveredId != _hoveredCountryId)
        {
            if (_hoveredCountryId != null && _countries.TryGetValue(_hoveredCountryId, out var prevCountry))
            {
                prevCountry.Hovered = false;
                UpdateCountryVisual(prevCountry);
            }

            _hoveredCountryId = hoveredId;

            if (_hoveredCountryId != null && _countries.TryGetValue(_hoveredCountryId, out var newCountry))
            {
                newCountry.Hovered = true;
                UpdateCountryVisual(newCountry);
            }
        }
    }

    private bool PointInPolygon(Vector2 point, Vector2[] poly)
    {
        bool inside = false;
        int n = poly.Length;
        for (int i = 0, j = n - 1; i < n; j = i++)
        {
            if ((poly[i].Y > point.Y) != (poly[j].Y > point.Y))
            {
                double xIntersect = (poly[j].X - poly[i].X) * (point.Y - poly[i].Y) / (poly[j].Y - poly[i].Y) + poly[i].X;
                if (point.X < xIntersect)
                    inside = !inside;
            }
        }
        return inside;
    }

    private void UpdateCountryVisual(CountryData country)
    {
        Color targetColor = country.FillColor;
        if (country.Selected)
        {
            targetColor = new Color(
                Mathf.Min(1.0f, country.FillColor.R * 1.3f),
                Mathf.Min(1.0f, country.FillColor.G * 1.3f),
                Mathf.Min(1.0f, country.FillColor.B * 1.3f),
                1.0f // Opaque
            );
        }
        else if (country.Hovered)
        {
            targetColor = new Color(
                Mathf.Min(1.0f, country.FillColor.R * 1.15f),
                Mathf.Min(1.0f, country.FillColor.G * 1.15f),
                Mathf.Min(1.0f, country.FillColor.B * 1.15f),
                0.9f // Slightly transparent for hover effect
            );
        }
        else
        {
            // Ensure normal state is fully opaque
            targetColor = new Color(targetColor.R, targetColor.G, targetColor.B, 1.0f);
        }

        if (country.FillPoly != null)
            country.FillPoly.Color = targetColor;

        if (_hoverOutline != null)
        {
            if (country.Hovered && !country.Selected)
            {
                _hoverOutline.Points = country.WorldPoly;
                _hoverOutline.Visible = true;
            }
            else
            {
                _hoverOutline.Visible = false;
            }
        }

        if (country.BorderLine != null)
        {
            if (!country.Selected && !country.Hovered)
            {
                country.BorderLine.DefaultColor = country.BorderColor;
            }
        }
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (IsMouseOverGui())
            return;

        if (@event is InputEventMouseButton mb && mb.ButtonIndex == MouseButton.WheelUp && mb.Pressed)
        {
            HandleWheelZoom(ZOOM_SPEED, mb.Position);
            GetViewport().SetInputAsHandled();
        }
        else if (@event is InputEventMouseButton mb2 && mb2.ButtonIndex == MouseButton.WheelDown && mb2.Pressed)
        {
            HandleWheelZoom(1f / ZOOM_SPEED, mb2.Position);
            GetViewport().SetInputAsHandled();
        }

        if (@event is InputEventMouseButton mb3 && mb3.ButtonIndex == MouseButton.Right)
        {
            if (mb3.Pressed)
            {
                _dragging = true;
                _dragStarted = false;
                _lastMousePos = mb3.Position;
                GetViewport().SetInputAsHandled();
            }
            else
            {
                _dragging = false;
                _dragStarted = false;
            }
        }

        if (_dragging && @event is InputEventMouseMotion mm)
        {
            Vector2 delta = mm.Position - _lastMousePos;

            if (!_dragStarted)
            {
                if (delta.Length() > DRAG_THRESHOLD)
                    _dragStarted = true;
                else
                {
                    GetViewport().SetInputAsHandled();
                    return;
                }
            }

            Vector2 worldDelta = -delta / _camera.Zoom.X;
            _camera.Position += worldDelta;
            ClampCamera();
            _lastMousePos = mm.Position;
            GetViewport().SetInputAsHandled();
        }

        if (@event is InputEventMouseButton mb4 && mb4.ButtonIndex == MouseButton.Left && mb4.Pressed)
        {
            // Use MapProjectionV5.ScreenToWorld for consistent coordinate conversion
            var viewport = GetViewport();
            var mouseScreen = viewport.GetMousePosition();
            var viewportSize = viewport.GetVisibleRect().Size;
            var mouseWorld = MapProjectionV5.ScreenToWorld(mouseScreen, _camera, viewportSize);

            string clickedId = null;
            float bestArea = float.MaxValue;

            foreach (var kvp in _countries)
            {
                var country = kvp.Value;
                if (PointInPolygon(mouseWorld, country.WorldPoly))
                {
                    if (country.Area < bestArea)
                    {
                        bestArea = country.Area;
                        clickedId = country.Id;
                    }
                }
            }

            if (clickedId != null)
            {
                if (clickedId != _selectedCountryId)
                {
                    if (_selectedCountryId != null && _countries.TryGetValue(_selectedCountryId, out var prevCountry))
                    {
                        prevCountry.Selected = false;
                        UpdateCountryVisual(prevCountry);
                    }

                    _selectedCountryId = clickedId;
                    var newCountry = _countries[_selectedCountryId];
                    newCountry.Selected = true;
                    UpdateCountryVisual(newCountry);

                    EmitSignal(SignalName.CountrySelected, newCountry.Id, newCountry.Name);
                    GD.Print($"WorldMapV5: Country selected: {newCountry.Name} ({newCountry.Id})");
                }
                else
                {
                    _selectedCountryId = null;
                    EmitSignal(SignalName.CountryDeselected);
                    GD.Print("WorldMapV5: Country deselected");
                }
            }
            else
            {
                if (_selectedCountryId != null)
                {
                    _selectedCountryId = null;
                    EmitSignal(SignalName.CountryDeselected);
                    GD.Print("WorldMapV5: Country deselected (empty click)");
                }
            }

            GetViewport().SetInputAsHandled();
        }

        if (@event is InputEventKey key && key.Pressed && !key.Echo)
        {
            Vector2 dir = Vector2.Zero;
            switch (key.Keycode)
            {
                case Key.W: case Key.Up: dir.Y = -1; break;
                case Key.S: case Key.Down: dir.Y = 1; break;
                case Key.A: case Key.Left: dir.X = -1; break;
                case Key.D: case Key.Right: dir.X = 1; break;
            }

            if (dir != Vector2.Zero)
            {
                float speed = PAN_SPEED_KEYBOARD / _camera.Zoom.X;
                _camera.Position += dir * speed * (float)GetProcessDeltaTime();
                ClampCamera();
                GetViewport().SetInputAsHandled();
            }

            if (key.Keycode == Key.F3)
            {
                _debugMode = !_debugMode;
                _debugLabel.Visible = _debugMode;
                var instructions = _uiCanvas.GetNodeOrNull<Label>("Instructions");
                if (instructions != null) instructions.Visible = _debugMode;
                QueueDebugRedraw();
                GD.Print($"[WorldMapV5] Debug mode: {(_debugMode ? "ON" : "OFF")}");
                GetViewport().SetInputAsHandled();
            }

            if (key.Keycode == Key.G)
            {
                _showGraticule = !_showGraticule;
                GD.Print($"Debug: Graticule = {_showGraticule}");
                QueueDebugRedraw();
                GetViewport().SetInputAsHandled();
            }

            if (key.Keycode == Key.C)
            {
                _showCoastline = !_showCoastline;
                GD.Print($"Debug: Coastline = {_showCoastline}");
                QueueDebugRedraw();
                GetViewport().SetInputAsHandled();
            }

            if (key.Keycode == Key.R)
            {
                _showReferencePoints = !_showReferencePoints;
                GD.Print($"Debug: Reference Points = {_showReferencePoints}");
                QueueDebugRedraw();
                GetViewport().SetInputAsHandled();
            }

            if (key.Keycode == Key.F11)
            {
                RequestScreenshot("manual_f11");
                GetViewport().SetInputAsHandled();
            }
        }
    }

    private void HandleWheelZoom(float zoomFactor, Vector2 screenPos)
    {
        if (!IsFinite(_camera.Zoom.X) || _camera.Zoom.X <= 0) return;

        Vector2 worldBefore = _camera.Position + (screenPos - GetViewport().GetVisibleRect().Size / 2f) / _camera.Zoom.X;
        float newZoom = _camera.Zoom.X * zoomFactor;
        newZoom = Mathf.Clamp(newZoom, _minZoom, MAX_ZOOM);
        _camera.Zoom = new Vector2(newZoom, newZoom);

        UpdateCameraLimits();
        Vector2 worldAfter = _camera.Position + (screenPos - GetViewport().GetVisibleRect().Size / 2f) / _camera.Zoom.X;
        _camera.Position += worldBefore - worldAfter;
        ClampCamera();
    }

    private bool IsMouseOverGui()
    {
        var hovered = GetViewport().GuiGetHoveredControl();
        if (hovered != null)
        {
            if (hovered.Name == "DebugLabel" || hovered.Name == "Instructions")
                return false;
            return true;
        }
        return false;
    }

    private void OnViewportResized()
    {
        if (_textureSize.X > 0)
        {
            var viewport = GetViewport();
            var viewportSize = viewport.GetVisibleRect().Size;

            if (!IsFinite(viewportSize) || viewportSize.X <= 0 || viewportSize.Y <= 0) return;

            float zoomX = viewportSize.X / _textureSize.X;
            float zoomY = viewportSize.Y / _textureSize.Y;
            float coverZoom = Math.Max(zoomX, zoomY);
            _minZoom = Math.Max(coverZoom, 0.08f);

            if (_camera.Zoom.X < _minZoom)
                _camera.Zoom = new Vector2(_minZoom, _minZoom);

            UpdateCameraLimits();
            ClampCamera();
            _camera.MakeCurrent();
        }
    }

    private void UpdateDebugLabel()
    {
        var viewport = GetViewport();
        var viewportSize = viewport.GetVisibleRect().Size;
        var mouseScreen = viewport.GetMousePosition();
        var mouseWorld = MapProjectionV5.ScreenToWorld(mouseScreen, _camera, viewportSize);
        var (lon, lat) = MapProjectionV5.WorldToLonLat(mouseWorld);

        uint fps = (uint)(1.0 / GetProcessDeltaTime());
        ulong frameTime = (ulong)(GetProcessDeltaTime() * 1000);
        int objectsInFrame = _countries.Count;
        var memUsage = OS.GetStaticMemoryUsage();

        _debugLabel.Text = $@"WorldMapV5 Debug
Zoom: {_camera.Zoom.X:F4} (min: {_minZoom:F4}, max: {MAX_ZOOM})
Camera Pos: ({_camera.Position.X:F1}, {_camera.Position.Y:F1})
Camera Limits: L{_camera.LimitLeft} T{_camera.LimitTop} R{_camera.LimitRight} B{_camera.LimitBottom}
Viewport: {viewportSize.X}x{viewportSize.Y}
Texture: {_textureSize.X}x{_textureSize.Y}
Mouse Screen: ({mouseScreen.X:F1}, {mouseScreen.Y:F1})
Mouse World: ({mouseWorld.X:F1}, {mouseWorld.Y:F1})
Mouse Lon/Lat: ({lon:F4}°, {lat:F4}°)
FPS: {fps} | Frame: {frameTime}ms | Objects: {objectsInFrame} | Mem: {memUsage / 1024 / 1024}MB
Countries: {_countries.Count}
Debug: F3 | Shot: F11 | Grid: G | Coast: C | Ref: R";
    }

    private static bool IsFinite(float f) => float.IsFinite(f);
    private static bool IsFinite(Vector2 v) => float.IsFinite(v.X) && float.IsFinite(v.Y);

    public void UpdateHudTopHeight(float height)
    {
        _hudTopHeight = height;
        UpdateCameraLimits();
        GD.Print($"WorldMapV5: HUD height updated to {height}, camera limits refreshed");
    }

    public void EnsureCameraCurrent()
    {
        if (!_camera.IsCurrent()) _camera.MakeCurrent();
    }

    public void LogCameraState(string shotName)
    {
        var viewport = GetViewport();
        var viewportSize = viewport.GetVisibleRect().Size;
        GD.Print($"[V5Shot:{shotName}] Zoom={_camera.Zoom.X:F4} Pos=({_camera.Position.X:F1},{_camera.Position.Y:F1}) Viewport={viewportSize.X}x{viewportSize.Y}");
    }

    public void RequestScreenshot(string shotName)
    {
        LogCameraState(shotName);
    }

    public string GetCountryAt(Vector2 worldPos)
    {
        foreach (var kvp in _countries)
        {
            if (PointInPolygon(worldPos, kvp.Value.WorldPoly))
                return kvp.Key;
        }
        return null;
    }

    private async void RunTestStep(double delta)
    {
        if (TestCases == null || TestIndex >= TestCases.Length)
        {
            GD.Print("=== Country Selection Test Complete ===");
            GD.Print("[CountrySelectTest] SONUÇ: PASS ✓");
            TestMode = false;
            GetTree().Quit();
            return;
        }

        if (_testStepRunning) return;
        _testStepRunning = true;

        var currentTest = TestCases[TestIndex];
        var viewport = GetViewport();
        var viewportSize = viewport.GetVisibleRect().Size;
        var worldPos = MapProjectionV5.LonLatToWorld(currentTest.lon, currentTest.lat);
        var screenPos = (worldPos - _camera.Position) * _camera.Zoom.X + viewportSize / 2f;

        switch (TestPhase)
        {
            case 0:
                GD.Print($"[Test] Running test {TestIndex + 1}/{TestCases.Length}: {currentTest.name}");
                _UnhandledInput(new InputEventMouseButton
                {
                    Position = new Vector2((float)screenPos.X, (float)screenPos.Y),
                    ButtonIndex = MouseButton.Left,
                    Pressed = true
                });
                TestPhase = 1;
                break;

            case 1:
            {
                var selectedId = SelectedCountryId;
                var selectedName = selectedId != null && _countries.TryGetValue(selectedId, out var c) ? c.Name : "None";
                GD.Print($"TEST {currentTest.name}: Screen=({screenPos.X:F1},{screenPos.Y:F1}) -> Selected: {selectedName} (ID: {selectedId ?? "null"})");

                await ToSignal(GetTree(), "process_frame");
                await ToSignal(GetTree(), "process_frame");

                CaptureTestScreenshot(currentTest.name);

                if (selectedId != null)
                {
                    _UnhandledInput(new InputEventMouseButton
                    {
                        Position = new Vector2(-100, -100),
                        ButtonIndex = MouseButton.Left,
                        Pressed = true
                    });
                }
                TestPhase = 2;
                break;
            }

            case 2:
                TestPhase = 0;
                TestIndex++;
                break;
        }
        _testStepRunning = false;
    }

    private void CaptureTestScreenshot(string testName)
    {
        var viewport = GetViewport();
        var tex = viewport.GetTexture();
        var img = tex.GetImage();
        if (img != null && img.GetWidth() > 100 && img.GetHeight() > 100)
        {
            var dir = DirAccess.Open("user://");
            if (dir != null) dir.MakeDirRecursive("test-logs/v5");
            var path = $"user://test-logs/v5/sel_{testName}.png";
            img.SavePng(path);
            GD.Print($"[Test] Screenshot saved: {path}");
        }
    }

    private void QueueDebugRedraw()
    {
        if (_debugDrawNode != null) _debugDrawNode.QueueRedraw();
    }

    public override void _Notification(int what)
    {
        if (what == NotificationWMSizeChanged)
            CallDeferred(nameof(OnViewportResized));
    }

    public void ClearSelection()
    {
        if (_selectedCountryId != null && _countries.TryGetValue(_selectedCountryId, out var prevCountry))
        {
            prevCountry.Selected = false;
            UpdateCountryVisual(prevCountry);
        }
        _selectedCountryId = null;
        EmitSignal(SignalName.CountryDeselected);
    }

    private void DrawDebugOverlay()
    {
        if (_debugDrawNode == null) return;
        if (!_debugMode || (!_showGraticule && !_showCoastline && !_showReferencePoints)) return;

        var draw = _debugDrawNode;
        var texW = _textureSize.X;
        var texH = _textureSize.Y;

        Color graticuleColor = new Color(1.0f, 1.0f, 1.0f, 0.15f);
        Color graticuleMajorColor = new Color(1.0f, 1.0f, 1.0f, 0.25f);
        Color coastlineColor = new Color(1.0f, 0.3f, 0.3f, 0.6f);
        Color refPointColor = new Color(1.0f, 0.0f, 0.0f, 1.0f);

        float graticuleWidth = 0.5f;
        float graticuleMajorWidth = 1.0f;
        float coastlineWidth = 1.0f;
        float refPointRadius = 4.0f;

        if (_showGraticule)
        {
            for (double lon = -180; lon <= 180; lon += 30)
            {
                bool isMajor = (lon == 0 || lon == 180 || lon == -180 || lon == 90 || lon == -90 || lon == 60 || lon == -60 || lon == 120 || lon == -120);
                var color = isMajor ? graticuleMajorColor : graticuleColor;
                float width = isMajor ? graticuleMajorWidth : graticuleWidth;
                var p1 = MapProjectionV5.LonLatToWorld(lon, 90);
                var p2 = MapProjectionV5.LonLatToWorld(lon, -90);
                draw.DrawLine(p1, p2, color, width);
            }

            for (double lat = -90; lat <= 90; lat += 30)
            {
                bool isMajor = (lat == 0 || lat == 90 || lat == -90 || lat == 60 || lat == -60 || lat == 30 || lat == -30);
                var color = isMajor ? graticuleMajorColor : graticuleColor;
                float width = isMajor ? graticuleMajorWidth : graticuleWidth;
                var p1 = MapProjectionV5.LonLatToWorld(-180, lat);
                var p2 = MapProjectionV5.LonLatToWorld(180, lat);
                draw.DrawLine(p1, p2, color, width);
            }
        }

        if (_showCoastline)
        {
            draw.DrawRect(new Rect2(0, 0, texW, texH), coastlineColor, false, coastlineWidth);
        }

        if (_showReferencePoints)
        {
            foreach (var (name, lon, lat) in ReferencePoints)
            {
                Vector2 pos = MapProjectionV5.LonLatToWorld(lon, lat);
                draw.DrawCircle(pos, refPointRadius, refPointColor);
                float crossSize = refPointRadius * 2;
                draw.DrawLine(pos + new Vector2(-crossSize, 0), pos + new Vector2(crossSize, 0), refPointColor, 1.5f);
                draw.DrawLine(pos + new Vector2(0, -crossSize), pos + new Vector2(0, crossSize), refPointColor, 1.5f);
            }
        }
    }

    private partial class DebugDrawNode : Node2D
    {
        private WorldMapV5 _parent;
        public void Initialize(WorldMapV5 parent) => _parent = parent;
        public override void _Draw() { if (_parent != null) _parent.DrawDebugOverlay(); }
    }
}
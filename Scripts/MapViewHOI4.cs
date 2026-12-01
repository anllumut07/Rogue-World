using Godot;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using FileAccess = Godot.FileAccess;

/// <summary>
/// MapViewHOI4 - Full HOI4-style map system with province-based rendering
/// Features:
/// - Province bitmap (definition.csv + provinces.png) for pixel-perfect selection
/// - Terrain rendering with shaded relief (heightmap + colormap)
/// - Paper texture overlay (multiply blend)
/// - Province/country/state borders via Sobel edge detection
/// - Coastline glow
/// - Rivers overlay
/// - Map modes: Political, Terrain, Supply, Resources, Diplomatic, Construction, Weather
/// - Day/night terminator
/// - Fog of war
/// - Horizontal infinite wrap
/// - Smooth camera pan/zoom with lerp
/// - City markers, unit icons, army markers
/// </summary>
[GlobalClass]
public partial class MapViewHOI4 : Node2D
{
    // ============================================================
    // SIGNALS
    // ============================================================
    [Signal] public delegate void ProvinceSelectedEventHandler(int provinceId, string provinceName);
    [Signal] public delegate void ProvinceHoveredEventHandler(int provinceId, string provinceName);
    [Signal] public delegate void CountrySelectedEventHandler(string countryId, string countryName);
    [Signal] public delegate void CountryHoveredEventHandler(string countryId, string countryName);
    [Signal] public delegate void CountryDeselectedEventHandler();
    [Signal] public delegate void MapModeChangedEventHandler(int modeIndex);
    [Signal] public delegate void CameraMovedEventHandler(Vector2 position, float zoom);

    // ============================================================
    // CONSTANTS & CONFIGURATION
    // ============================================================
    
    // Map projection: equirectangular
    public const float MAP_WIDTH = 5632f;
    public const float MAP_HEIGHT = 2048f;
    
    // Camera settings
    private const float MIN_ZOOM = 0.15f;
    private const float MAX_ZOOM = 12f;
    private const float ZOOM_SPEED = 1.12f;
    private const float PAN_SPEED_KEYBOARD = 1000f;
    private const float PAN_SPEED_MOUSE = 1.0f;
    private const float CAMERA_LERP_SPEED = 12f;
    
    // Wrap settings
    private const float WRAP_MARGIN = 100f;
    
    // HUD height for vertical clamp
    private float _hudTopHeight = 64f;
    
    // ============================================================
    // NODE REFERENCES
    // ============================================================
    
    private Node2D _worldRoot;
    private Node2D _mapLayer;           // Main map (wraps horizontally)
    private Node2D _overlayLayer;       // Borders, rivers, labels (no wrap)
    private Node2D _markerLayer;        // Cities, units, armies (no wrap)
    private Camera2D _camera;
    private CanvasLayer _uiCanvas;      // Debug overlay, tooltips
    
    // Map textures (3 copies for horizontal wrap)
    private Sprite2D _mapCenter, _mapLeft, _mapRight;
    
    // Shader material
    private ShaderMaterial _mapShader;
    
    // Data
    private Dictionary<int, ProvinceData> _provinces = new();
    private Dictionary<string, CountryData> _countries = new();
    private Dictionary<int, StateData> _states = new();
    private Dictionary<int, StrategicRegionData> _strategicRegions = new();
    private Dictionary<int, List<int>> _adjacencies = new();
    
    // CPU-side ID map for hover/selection
    private Image _provinceIdImage;
    private Texture2D _provinceIdTexture;
    
    // Camera state
    private float _currentZoom = 1f;
    private float _targetZoom = 1f;
    private Vector2 _targetPosition = Vector2.Zero;
    private Vector2 _lastMousePos;
    private bool _dragging = false;
    private bool _isMouseOverHUD = false;

    // SubViewport reference for coordinate conversion
    private SubViewport _subViewport;
    
    // Hover/selection state
    private int _hoveredProvinceId = -1;
    private int _selectedProvinceId = -1;
    private string _hoveredCountryId = "";
    private string _selectedCountryId = "";
    
    // Map mode
    public enum MapMode { Political = 0, Terrain = 1, Base = 2 }
    private MapMode _currentMapMode = MapMode.Political;

    // Visual toggles
    private bool _showPaper = true;
    private bool _showBorders = true;
    private bool _showRivers = true;
    private bool _showGrid = false;
    
    // Performance
    private Label _debugLabel;
    private bool _debugMode = false;
    private double _lastPerfLog = 0;
    
    // City markers
    private List<CityMarker> _cityMarkers = new();
    
    // ============================================================
    // DATA CLASSES
    // ============================================================
    
    public class ProvinceData
    {
        public int Id;
        public string Name;
        public string CountryId;
        public int StateId;
        public int StrategicRegionId;
        public Vector2 Centroid;
        public List<int> Neighbors = new();
        public float Area;
        public bool IsCoastal;
        public bool IsWater;
    }
    
    public class CountryData
    {
        public string Id;
        public string Name;
        public Color Color;
        public List<int> Provinces = new();
        public List<int> States = new();
    }
    
    public class StateData
    {
        public int Id;
        public string Name;
        public string CountryId;
        public int CapitalProvinceId;
        public List<int> Provinces = new();
    }
    
    public class StrategicRegionData
    {
        public int Id;
        public string Name;
        public List<int> Provinces = new();
        public List<int> States = new();
    }
    
    public class CityMarker
    {
        public string Name;
        public Vector2 Position; // World coordinates
        public CityType Type;
        public string CountryId;
        public Sprite2D Sprite;
        public Label Label;
    }
    
    public enum CityType { Capital = 0, Major = 1, Minor = 2, Port = 3 }
    
    // ============================================================
    // PUBLIC PROPERTIES
    // ============================================================
    
    public static MapViewHOI4 Instance { get; private set; }
    public Camera2D Camera => _camera;
    public float CurrentZoom => _currentZoom;
    public MapMode CurrentMapMode => _currentMapMode;
    public int HoveredProvinceId => _hoveredProvinceId;
    public int SelectedProvinceId => _selectedProvinceId;
    public string HoveredCountryId => _hoveredCountryId;
    public string SelectedCountryId => _selectedCountryId;
    public IReadOnlyDictionary<int, ProvinceData> Provinces => _provinces;
    public IReadOnlyDictionary<string, CountryData> Countries => _countries;
    public IReadOnlyDictionary<int, StateData> States => _states;
    public IReadOnlyDictionary<int, StrategicRegionData> StrategicRegions => _strategicRegions;
    
    // ============================================================
    // LIFECYCLE
    // ============================================================
    
    public override void _Ready()
    {
        Instance = this;
        GD.Print("[MapViewHOI4] Initializing HOI4-style map system...");
        
        BuildSceneTree();
        SetupCamera();
        SetupUICanvas();
        LoadMapData();
        LoadMapTextures();
        SetupShader();
        BuildCityMarkers();
        
        // Start test if flag provided
        var args = OS.GetCmdlineUserArgs();
        if (Array.Exists(args, a => a == "--map-click-test"))
        {
            GD.Print("[MapViewHOI4] --map-click-test enabled");
        }
        
        GD.Print("[MapViewHOI4] Ready");
    }
    
    public override void _ExitTree()
    {
        if (Instance == this) Instance = null;
    }
    
    public override void _Process(double delta)
    {
        HandleInput((float)delta);
        UpdateCamera((float)delta);
        UpdateHover();
        UpdateShaderParams();
        UpdateCityMarkers();
        
        if (_debugMode)
            UpdateDebugLabel();
        
        // Periodic performance log
        if (Time.GetTicksMsec() - _lastPerfLog > 5000)
        {
            _lastPerfLog = Time.GetTicksMsec();
            GD.Print($"[PERF] MapViewHOI4: FPS={1.0/delta:F1}, Zoom={_currentZoom:F2}, Provinces={_provinces.Count}, Cities={_cityMarkers.Count}");
        }
    }
    
    public override void _Input(InputEvent @event)
    {
        // Update HUD hover state using event position (in SubViewport coordinates)
        if (@event is InputEventMouseButton mb)
        {
            UpdateHudHoverState(mb.Position);
            HandleMouseButton(mb);
        }
        else if (@event is InputEventMouseMotion mm)
        {
            UpdateHudHoverState(mm.Position);
            _lastMousePos = mm.Position;
        }
        else if (@event is InputEventKey key && key.Pressed)
        {
            HandleKey(key);
        }
        // Trackpad pinch zoom (macOS two-finger pinch)
        else if (@event is InputEventMagnifyGesture mag)
        {
            if (!_isMouseOverHUD)
            {
                float factor = 1f + (mag.Factor - 1f) * 0.5f; // Reduce sensitivity
                SetTargetZoom(_targetZoom * factor, mag.Position);
                GetViewport().SetInputAsHandled();
            }
        }
        // Trackpad two-finger pan (macOS)
        else if (@event is InputEventPanGesture pan)
        {
            if (!_isMouseOverHUD)
            {
                Vector2 delta = pan.Delta / _currentZoom;
                _targetPosition -= delta;
                _targetPosition = WrapPositionHorizontal(_targetPosition);
                GetViewport().SetInputAsHandled();
            }
        }
    }

    private void UpdateHudHoverState(Vector2 screenPos)
    {
        // screenPos is in SubViewport coordinates
        var vpSize = GetSubViewportSize();
        _isMouseOverHUD = screenPos.Y < _hudTopHeight;
    }
    
    // ============================================================
    // SCENE SETUP
    // ============================================================
    
    private void BuildSceneTree()
    {
        _worldRoot = new Node2D { Name = "WorldRoot" };
        AddChild(_worldRoot);
        
        // Map layer (wraps horizontally) - ZIndex -10
        _mapLayer = new Node2D { Name = "MapLayer", ZIndex = -10 };
        _worldRoot.AddChild(_mapLayer);
        
        // Overlay layer (borders, rivers - same world space, no wrap) - ZIndex 0
        _overlayLayer = new Node2D { Name = "OverlayLayer", ZIndex = 0 };
        _worldRoot.AddChild(_overlayLayer);
        
        // Marker layer (cities, units - no wrap) - ZIndex 10
        _markerLayer = new Node2D { Name = "MarkerLayer", ZIndex = 10 };
        _worldRoot.AddChild(_markerLayer);
        
        // Map texture sprites (3 copies for horizontal wrap)
        _mapCenter = CreateMapSprite("MapCenter", Vector2.Zero);
        _mapLeft = CreateMapSprite("MapLeft", new Vector2(-MAP_WIDTH, 0));
        _mapRight = CreateMapSprite("MapRight", new Vector2(MAP_WIDTH, 0));
        
        // Camera
        _camera = new Camera2D
        {
            Name = "MapCamera",
            Zoom = Vector2.One,
            AnchorMode = Camera2D.AnchorModeEnum.DragCenter
        };
        _worldRoot.AddChild(_camera);
        _camera.MakeCurrent();
        
        // UI Canvas (debug, tooltips)
        _uiCanvas = new CanvasLayer { Name = "UICanvas", Layer = 100 };
        AddChild(_uiCanvas);
    }
    
    private Sprite2D CreateMapSprite(string name, Vector2 position)
    {
        var sprite = new Sprite2D
        {
            Name = name,
            Centered = false,
            Position = position,
            Scale = Vector2.One,
            ZIndex = -5
        };
        _mapLayer.AddChild(sprite);
        return sprite;
    }
    
    private void SetupCamera()
    {
        _camera.Zoom = Vector2.One;
        _currentZoom = 1f;
        _targetZoom = 1f;
        _targetPosition = Vector2.Zero;
    }
    
    private void SetupUICanvas()
    {
        _debugLabel = new Label
        {
            Name = "DebugLabel",
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            Position = new Vector2(10, 10),
            Size = new Vector2(500, 500),
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            Visible = false
        };
        _debugLabel.AddThemeColorOverride("font_color", Colors.White);
        _debugLabel.AddThemeColorOverride("font_outline_color", Colors.Black);
        _debugLabel.AddThemeConstantOverride("outline_size", 2);
        _uiCanvas.AddChild(_debugLabel);
    }
    
    // ============================================================
    // DATA LOADING
    // ============================================================
    
    private void LoadMapData()
    {
        string dataDir = "res://Data/map/hoi4_style/";
        
        // Load definition.csv
        LoadDefinitions(dataDir + "definition.csv");
        
        // Load adjacencies
        LoadAdjacencies(dataDir + "adjacencies.csv");
        
        // Load states
        LoadStates(dataDir + "states/");
        
        // Load strategic regions
        LoadStrategicRegions(dataDir + "strategic_regions/");
        
        // Build country data from provinces
        BuildCountryData();
        
        GD.Print($"[MapViewHOI4] Loaded {_provinces.Count} provinces, {_countries.Count} countries, {_states.Count} states, {_strategicRegions.Count} strategic regions");
    }
    
    private void LoadDefinitions(string path)
    {
        if (!FileAccess.FileExists(path))
        {
            GD.PrintErr($"[MapViewHOI4] Definition file not found: {path}");
            return;
        }
        
        var text = FileAccess.GetFileAsString(path);
        var lines = text.Split('\n');
        
        foreach (var line in lines.Skip(1)) // Skip header
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            
            var parts = line.Split(';');
            if (parts.Length < 6) continue;
            
            if (!int.TryParse(parts[0], out int id)) continue;
            
            var province = new ProvinceData
            {
                Id = id,
                Name = parts[4].Trim(),
                IsWater = parts[5].Trim() == "1",
                IsCoastal = parts.Length > 6 && parts[6].Trim() == "1"
            };
            
            _provinces[id] = province;
        }
        
        GD.Print($"[MapViewHOI4] Loaded {_provinces.Count} province definitions");
    }
    
    private void LoadAdjacencies(string path)
    {
        if (!FileAccess.FileExists(path))
        {
            GD.PrintErr($"[MapViewHOI4] Adjacencies file not found: {path}");
            return;
        }
        
        var text = FileAccess.GetFileAsString(path);
        var lines = text.Split('\n');
        
        foreach (var line in lines.Skip(1))
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            
            var parts = line.Split(',');
            if (parts.Length < 2) continue;
            
            if (int.TryParse(parts[0], out int pid) && int.TryParse(parts[1], out int nid))
            {
                if (!_adjacencies.ContainsKey(pid))
                    _adjacencies[pid] = new List<int>();
                
                if (!_adjacencies[pid].Contains(nid))
                    _adjacencies[pid].Add(nid);
            }
        }
        
        // Assign to provinces
        foreach (var kvp in _adjacencies)
        {
            if (_provinces.TryGetValue(kvp.Key, out var prov))
            {
                prov.Neighbors = kvp.Value;
            }
        }
        
        GD.Print($"[MapViewHOI4] Loaded adjacencies for {_adjacencies.Count} provinces");
    }
    
    private void LoadStates(string dirPath)
    {
        var dir = DirAccess.Open(dirPath);
        if (dir == null)
        {
            GD.PrintErr($"[MapViewHOI4] States directory not found: {dirPath}");
            return;
        }
        
        dir.ListDirBegin();
        string file = dir.GetNext();
        while (file != "")
        {
            if (!file.EndsWith(".txt"))
            {
                file = dir.GetNext();
                continue;
            }
            
            var state = ParseStateFile(dirPath + file);
            if (state != null)
            {
                _states[state.Id] = state;
                
                // Assign state to provinces
                foreach (var pid in state.Provinces)
                {
                    if (_provinces.TryGetValue(pid, out var prov))
                        prov.StateId = state.Id;
                }
            }
            
            file = dir.GetNext();
        }
        
        GD.Print($"[MapViewHOI4] Loaded {_states.Count} states");
    }
    
    private StateData ParseStateFile(string path)
    {
        var text = FileAccess.GetFileAsString(path);
        var state = new StateData();
        
        foreach (var line in text.Split('\n'))
        {
            var trimmed = line.Trim();
            if (trimmed.StartsWith("id"))
                state.Id = int.Parse(trimmed.Split('=')[1].Trim());
            else if (trimmed.StartsWith("name"))
                state.Name = trimmed.Split('=')[1].Trim().Trim('"');
            else if (trimmed.StartsWith("owner"))
                state.CountryId = trimmed.Split('=')[1].Trim();
            else if (trimmed.StartsWith("capital"))
                state.CapitalProvinceId = int.Parse(trimmed.Split('=')[1].Trim());
            else if (trimmed.StartsWith("provinces"))
            {
                var provStr = trimmed.Split('{')[1].Split('}')[0].Trim();
                if (!string.IsNullOrWhiteSpace(provStr))
                {
                    state.Provinces = provStr.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                        .Select(int.Parse).ToList();
                }
            }
        }
        
        return state.Id > 0 ? state : null;
    }
    
    private void LoadStrategicRegions(string dirPath)
    {
        var dir = DirAccess.Open(dirPath);
        if (dir == null) return;
        
        dir.ListDirBegin();
        string file = dir.GetNext();
        int id = 1;
        while (file != "")
        {
            if (!file.EndsWith(".txt"))
            {
                file = dir.GetNext();
                continue;
            }
            
            var region = ParseStrategicRegionFile(dirPath + file, id++);
            if (region != null)
                _strategicRegions[region.Id] = region;
            
            file = dir.GetNext();
        }
        
        GD.Print($"[MapViewHOI4] Loaded {_strategicRegions.Count} strategic regions");
    }
    
    private StrategicRegionData ParseStrategicRegionFile(string path, int fallbackId)
    {
        var text = FileAccess.GetFileAsString(path);
        var region = new StrategicRegionData();
        
        foreach (var line in text.Split('\n'))
        {
            var trimmed = line.Trim();
            if (trimmed.StartsWith("id"))
                region.Id = int.Parse(trimmed.Split('=')[1].Trim());
            else if (trimmed.StartsWith("name"))
                region.Name = trimmed.Split('=')[1].Trim().Trim('"');
            else if (trimmed.StartsWith("provinces"))
            {
                var provStr = trimmed.Split('{')[1].Split('}')[0].Trim();
                if (!string.IsNullOrWhiteSpace(provStr))
                {
                    region.Provinces = provStr.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                        .Select(int.Parse).ToList();
                }
            }
            else if (trimmed.StartsWith("states"))
            {
                var stateStr = trimmed.Split('{')[1].Split('}')[0].Trim();
                if (!string.IsNullOrWhiteSpace(stateStr))
                {
                    region.States = stateStr.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                        .Select(int.Parse).ToList();
                }
            }
        }
        
        if (region.Id == 0) region.Id = fallbackId;
        return region.Id > 0 ? region : null;
    }
    
    private void BuildCountryData()
    {
        _countries.Clear();

        foreach (var prov in _provinces.Values)
        {
            // Skip ocean/water provinces or provinces without country
            if (string.IsNullOrEmpty(prov.CountryId) || prov.IsWater)
                continue;

            if (!_countries.TryGetValue(prov.CountryId, out var country))
            {
                country = new CountryData
                {
                    Id = prov.CountryId,
                    Name = prov.CountryId, // Will be overridden by country data
                    Color = GenerateCountryColor(prov.CountryId)
                };
                _countries[prov.CountryId] = country;
            }

            country.Provinces.Add(prov.Id);
            if (prov.StateId > 0 && !country.States.Contains(prov.StateId))
                country.States.Add(prov.StateId);
        }

        // Load proper country names from country database
        LoadCountryNames();
    }
    
    private void LoadCountryNames()
    {
        string path = "res://Data/map/countries.json";
        if (!FileAccess.FileExists(path)) return;
        
        var text = FileAccess.GetFileAsString(path);
        var json = Json.ParseString(text);
        var countries = json.AsGodotArray();
        
        foreach (var c in countries)
        {
            var dict = c.AsGodotDictionary();
            string iso3 = dict["iso3"].AsString();
            string name = dict["name"].AsString();
            
            if (_countries.TryGetValue(iso3, out var country))
            {
                country.Name = name;
            }
        }
    }
    
    private Color GenerateCountryColor(string countryId)
    {
        uint hash = 0;
        foreach (char c in countryId) hash = hash * 31 + (uint)c;
        
        ulong x = hash;
        x ^= x >> 12; x ^= x << 25; x ^= x >> 27; x *= 0x2545F4914F6CDD1DUL;
        float r = ((x >> 8) & 0xFF) / 255f;
        x ^= x >> 12; x ^= x << 25; x ^= x >> 27; x *= 0x2545F4914F6CDD1DUL;
        float g = ((x >> 8) & 0xFF) / 255f;
        x ^= x >> 12; x ^= x << 25; x ^= x >> 27; x *= 0x2545F4914F6CDD1DUL;
        float b = ((x >> 8) & 0xFF) / 255f;
        
        // Muted HOI4 palette
        r = 0.3f + r * 0.5f;
        g = 0.3f + g * 0.5f;
        b = 0.3f + b * 0.5f;
        
        return new Color(r, g, b, 1f);
    }
    
    // ============================================================
    // TEXTURE LOADING
    // ============================================================

    private void LoadMapTextures()
    {
        string texDir = "res://Data/map/hoi4_style/";

        // Load province ID map (for CPU-side hover/selection AND shader)
        LoadProvinceIdMap(texDir + "provinces.png");

        // Load base world map texture (pre-rendered, e.g., Natural Earth shaded relief)
        // Falls back to terrain.png if world_map_base.png doesn't exist
        string baseMapPath = texDir + "world_map_base.png";
        if (!FileAccess.FileExists(baseMapPath))
        {
            baseMapPath = texDir + "terrain.png";
            GD.Print("[MapViewHOI4] world_map_base.png not found, falling back to terrain.png");
        }

        _mapCenter.Texture = LoadTexture(baseMapPath);
        _mapLeft.Texture = _mapCenter.Texture;
        _mapRight.Texture = _mapCenter.Texture;

        // _provinceIdTexture is already set by LoadProvinceIdMap to provinces.png
        // DO NOT overwrite with terrain texture!

        GD.Print($"[MapViewHOI4] Textures loaded: baseMap={_mapCenter.Texture.GetWidth()}x{_mapCenter.Texture.GetHeight()}, provinceID={_provinceIdTexture.GetWidth()}x{_provinceIdTexture.GetHeight()}");
    }
    
    private Texture2D LoadTexture(string path)
    {
        if (!FileAccess.FileExists(path))
        {
            GD.PrintErr($"[MapViewHOI4] Texture not found: {path}");
            // Create fallback
            var img = Image.CreateEmpty((int)MAP_WIDTH, (int)MAP_HEIGHT, false, Image.Format.Rgba8);
            img.Fill(new Color(0.5f, 0.5f, 0.5f));
            return ImageTexture.CreateFromImage(img);
        }
        
        var texture = GD.Load<Texture2D>(path);
        if (texture == null)
        {
            GD.PrintErr($"[MapViewHOI4] Failed to load texture: {path}");
            var img = Image.CreateEmpty((int)MAP_WIDTH, (int)MAP_HEIGHT, false, Image.Format.Rgba8);
            img.Fill(new Color(0.5f, 0.5f, 0.5f));
            return ImageTexture.CreateFromImage(img);
        }
        
        return texture;
    }
    
    private void LoadProvinceIdMap(string path)
    {
        if (!FileAccess.FileExists(path))
        {
            GD.PrintErr($"[MapViewHOI4] Province ID map not found: {path}");
            _provinceIdImage = Image.CreateEmpty((int)MAP_WIDTH, (int)MAP_HEIGHT, false, Image.Format.Rgba8);
            return;
        }
        
        _provinceIdImage = Image.LoadFromFile(path);
        if (_provinceIdImage == null)
        {
            GD.PrintErr($"[MapViewHOI4] Failed to load province ID map");
            _provinceIdImage = Image.CreateEmpty((int)MAP_WIDTH, (int)MAP_HEIGHT, false, Image.Format.Rgba8);
            return;
        }
        
        _provinceIdTexture = ImageTexture.CreateFromImage(_provinceIdImage);
        GD.Print($"[MapViewHOI4] Province ID map loaded: {_provinceIdImage.GetWidth()}x{_provinceIdImage.GetHeight()}");
    }
    
    // ============================================================
    // SHADER SETUP
    // ============================================================

    private void SetupShader()
    {
        _mapShader = new ShaderMaterial();
        _mapShader.Shader = GD.Load<Shader>("res://Shaders/hoi4_map.gdshader");

        // Set default uniform values
        _mapShader.SetShaderParameter("map_width", MAP_WIDTH);
        _mapShader.SetShaderParameter("map_height", MAP_HEIGHT);
        _mapShader.SetShaderParameter("map_mode", (int)_currentMapMode);
        _mapShader.SetShaderParameter("show_borders", _showBorders);
        _mapShader.SetShaderParameter("show_rivers", _showRivers);
        _mapShader.SetShaderParameter("show_paper", _showPaper);
        _mapShader.SetShaderParameter("paper_intensity", 0.15f);
        _mapShader.SetShaderParameter("border_width", 1.0f);
        _mapShader.SetShaderParameter("zoom_level", _currentZoom);
        _mapShader.SetShaderParameter("highlight_uv", new Vector2(-1, -1));
        _mapShader.SetShaderParameter("highlight_pulse", 0f);
        _mapShader.SetShaderParameter("selected_uv", new Vector2(-1, -1));
        _mapShader.SetShaderParameter("selected_pulse", 0f);

        // Apply to map sprites
        _mapCenter.Material = _mapShader;
        _mapLeft.Material = _mapShader;
        _mapRight.Material = _mapShader;

        // Pass textures to shader
        _mapShader.SetShaderParameter("texture_base_map", _mapCenter.Texture);
        _mapShader.SetShaderParameter("texture_provinces", _provinceIdTexture);
        _mapShader.SetShaderParameter("texture_rivers", LoadTexture("res://Data/map/hoi4_style/rivers.png"));
        _mapShader.SetShaderParameter("texture_paper", LoadTexture("res://Data/map/hoi4_style/paper.png"));

        GD.Print("[MapViewHOI4] Shader configured (simplified)");
    }
    
    private void UpdateShaderParams()
    {
        if (_mapShader == null) return;

        _mapShader.SetShaderParameter("zoom_level", _currentZoom);
        _mapShader.SetShaderParameter("highlight_pulse", (float)(Time.GetTicksMsec() / 1000.0 * 3.0));
        _mapShader.SetShaderParameter("selected_pulse", (float)(Time.GetTicksMsec() / 1000.0 * 2.0));

        // Update highlight UV for hovered province
        if (_hoveredProvinceId > 0 && _provinces.TryGetValue(_hoveredProvinceId, out var hoverProv))
        {
            Vector2 pixel = LonLatToPixel(hoverProv.Centroid.X, hoverProv.Centroid.Y);
            Vector2 uv = new Vector2(pixel.X / MAP_WIDTH, pixel.Y / MAP_HEIGHT);
            _mapShader.SetShaderParameter("highlight_uv", uv);
        }
        else
        {
            _mapShader.SetShaderParameter("highlight_uv", new Vector2(-1, -1));
        }

        // Update selected UV for selected province
        if (_selectedProvinceId > 0 && _provinces.TryGetValue(_selectedProvinceId, out var selProv))
        {
            Vector2 pixel = LonLatToPixel(selProv.Centroid.X, selProv.Centroid.Y);
            Vector2 uv = new Vector2(pixel.X / MAP_WIDTH, pixel.Y / MAP_HEIGHT);
            _mapShader.SetShaderParameter("selected_uv", uv);
        }
        else
        {
            _mapShader.SetShaderParameter("selected_uv", new Vector2(-1, -1));
        }
    }
    
    // ============================================================
    // CITY MARKERS
    // ============================================================
    
    private void BuildCityMarkers()
    {
        string path = "res://Data/map/v5/cities_lonlat.json";
        if (!FileAccess.FileExists(path))
        {
            GD.Print("[MapViewHOI4] City data not found, skipping markers");
            return;
        }
        
        var text = FileAccess.GetFileAsString(path);
        var json = Json.ParseString(text);
        var cities = json.AsGodotArray();
        
        foreach (var c in cities)
        {
            var dict = c.AsGodotDictionary();
            string name = dict["name"].AsString();
            double lon = dict["lon"].AsDouble();
            double lat = dict["lat"].AsDouble();
            int pop = dict["population"].AsInt32();
            string country = dict["country"].AsString();
            bool isCapital = dict["is_capital"].AsBool();
            
            var marker = new CityMarker
            {
                Name = name,
                Position = LonLatToPixel(lon, lat),
                CountryId = country,
                Type = isCapital ? CityType.Capital : (pop > 5_000_000 ? CityType.Major : CityType.Minor)
            };
            
            // Create sprite
            marker.Sprite = CreateCitySprite(marker.Type);
            marker.Sprite.Position = marker.Position;
            _markerLayer.AddChild(marker.Sprite);
            
            // Create label (visible at higher zoom)
            marker.Label = new Label
            {
                Text = name,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Bottom,
                Position = new Vector2(0, -20),
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                Visible = false
            };
            marker.Label.AddThemeColorOverride("font_color", Colors.White);
            marker.Label.AddThemeColorOverride("font_outline_color", Colors.Black);
            marker.Label.AddThemeConstantOverride("outline_size", 1);
            marker.Sprite.AddChild(marker.Label);
            
            _cityMarkers.Add(marker);
        }
        
        GD.Print($"[MapViewHOI4] Created {_cityMarkers.Count} city markers");
    }
    
    private Sprite2D CreateCitySprite(CityType type)
    {
        var sprite = new Sprite2D();
        var img = new Image();
        
        Color color;
        Vector2I size;
        
        switch (type)
        {
            case CityType.Capital:
                color = Colors.Gold;
                size = new Vector2I(16, 16);
                break;
            case CityType.Major:
                color = Colors.White;
                size = new Vector2I(12, 12);
                break;
            case CityType.Minor:
                color = new Color(0.8f, 0.8f, 0.8f);
                size = new Vector2I(8, 8);
                break;
            default:
                color = Colors.White;
                size = new Vector2I(10, 10);
                break;
        }
        
        // Create procedural marker
        img = Image.CreateEmpty(size.X, size.Y, false, Image.Format.Rgba8);
        img.Fill(new Color(0, 0, 0, 0));
        
        // Draw circle/star
        var center = new Vector2I(size.X / 2, size.Y / 2);
        int radius = size.X / 2 - 1;
        
        for (int y = 0; y < size.Y; y++)
        {
            for (int x = 0; x < size.X; x++)
            {
                float dist = new Vector2(x, y).DistanceTo(center);
                if (dist <= radius)
                {
                    // Outline
                    if (dist > radius - 1.5f)
                        img.SetPixel(x, y, Colors.Black);
                    else
                        img.SetPixel(x, y, color);
                }
            }
        }
        
        if (type == CityType.Capital)
        {
            // Draw star for capital
            DrawStar(img, center, radius - 2, Colors.Black);
        }
        
        sprite.Texture = ImageTexture.CreateFromImage(img);
        sprite.Centered = true;
        return sprite;
    }
    
    private void DrawStar(Image img, Vector2I center, int radius, Color color)
    {
        // Simple 5-pointed star
        for (int i = 0; i < 5; i++)
        {
            float angle = -Mathf.Pi / 2 + i * 2 * Mathf.Pi / 5;
            float x1 = center.X + radius * Mathf.Cos(angle);
            float y1 = center.Y + radius * Mathf.Sin(angle);
            
            float angle2 = angle + Mathf.Pi / 5;
            float x2 = center.X + (radius / 2) * Mathf.Cos(angle2);
            float y2 = center.Y + (radius / 2) * Mathf.Sin(angle2);
            
            DrawLine(img, new Vector2(x1, y1), new Vector2(x2, y2), color);
        }
    }
    
    private void DrawLine(Image img, Vector2 p1, Vector2 p2, Color color)
    {
        int steps = (int)Mathf.Max(Mathf.Abs(p2.X - p1.X), Mathf.Abs(p2.Y - p1.Y)) + 1;
        for (int i = 0; i <= steps; i++)
        {
            float t = i / (float)steps;
            int x = (int)Mathf.Round(p1.X + (p2.X - p1.X) * t);
            int y = (int)Mathf.Round(p1.Y + (p2.Y - p1.Y) * t);
            if (x >= 0 && x < img.GetWidth() && y >= 0 && y < img.GetHeight())
                img.SetPixel(x, y, color);
        }
    }
    
    private void UpdateCityMarkers()
    {
        bool showLabels = _currentZoom > 2.5f;
        bool showMinor = _currentZoom > 4f;
        
        foreach (var marker in _cityMarkers)
        {
            bool visible = marker.Type != CityType.Minor || showMinor;
            marker.Sprite.Visible = visible;
            marker.Label.Visible = visible && showLabels;
            
            // Scale with zoom (inverse to maintain screen size)
            float scale = Mathf.Clamp(1.0f / _currentZoom, 0.3f, 2f);
            marker.Sprite.Scale = Vector2.One * scale;
        }
    }
    
    // ============================================================
    // INPUT HANDLING
    // ============================================================
    
    private void HandleInput(float delta)
    {
        // Keyboard panning
        Vector2 pan = Vector2.Zero;
        if (Input.IsKeyPressed(Key.W) || Input.IsKeyPressed(Key.Up))
            pan.Y -= 1;
        if (Input.IsKeyPressed(Key.S) || Input.IsKeyPressed(Key.Down))
            pan.Y += 1;
        if (Input.IsKeyPressed(Key.A) || Input.IsKeyPressed(Key.Left))
            pan.X -= 1;
        if (Input.IsKeyPressed(Key.D) || Input.IsKeyPressed(Key.Right))
            pan.X += 1;
        
        if (pan != Vector2.Zero)
        {
            pan = pan.Normalized() * PAN_SPEED_KEYBOARD * delta / _currentZoom;
            _targetPosition += pan;
        }
        
        // Mouse wheel zoom (handle in _Input instead)
    }
    
    private void HandleMouseButton(InputEventMouseButton mb)
    {
        // Right click drag panning
        if (mb.ButtonIndex == MouseButton.Right)
        {
            if (mb.Pressed && !_isMouseOverHUD)
            {
                _dragging = true;
                _lastMousePos = mb.Position;
            }
            else if (!mb.Pressed)
            {
                _dragging = false;
            }
        }
        
        // Left click selection
        if (mb.ButtonIndex == MouseButton.Left && mb.Pressed && !_isMouseOverHUD)
        {
            HandleLeftClick(mb.Position);
        }
        
        // Mouse wheel zoom
        if (mb is InputEventMouseButton wheel && (wheel.ButtonIndex == MouseButton.WheelUp || wheel.ButtonIndex == MouseButton.WheelDown))
        {
            float factor = wheel.ButtonIndex == MouseButton.WheelUp ? ZOOM_SPEED : 1f / ZOOM_SPEED;
            SetTargetZoom(_targetZoom * factor, wheel.Position);
        }
    }
    
    private void HandleLeftClick(Vector2 screenPos)
    {
        // Convert screen to world position
        Vector2 worldPos = ScreenToWorld(screenPos);
        Vector2 pixel = WorldToPixel(worldPos);
        
        // Get province at position
        int provinceId = GetProvinceAtPixel((int)pixel.X, (int)pixel.Y);
        
        if (provinceId > 0 && _provinces.TryGetValue(provinceId, out var prov))
        {
            _selectedProvinceId = provinceId;
            _selectedCountryId = prov.CountryId;
            
            EmitSignal(SignalName.ProvinceSelected, provinceId, prov.Name);
            EmitSignal(SignalName.CountrySelected, prov.CountryId, _countries[prov.CountryId].Name);
            
            GD.Print($"[MapViewHOI4] Selected province: {prov.Name} ({provinceId}), Country: {prov.CountryId}");
        }
        else
        {
            ClearSelection();
        }
    }
    
    private void HandleKey(InputEventKey key)
    {
        switch (key.Keycode)
        {
            case Key.F1:
                SetMapMode(MapMode.Political);
                break;
            case Key.F2:
                SetMapMode(MapMode.Terrain);
                break;
            case Key.F3:
                if (key.Pressed)
                {
                    _debugMode = !_debugMode;
                    _debugLabel.Visible = _debugMode;
                }
                break;
            case Key.F4:
                SetMapMode(MapMode.Base);
                break;
            case Key.P:
                _showPaper = !_showPaper;
                _mapShader.SetShaderParameter("show_paper", _showPaper);
                break;
            case Key.B:
                _showBorders = !_showBorders;
                _mapShader.SetShaderParameter("show_borders", _showBorders);
                break;
            case Key.R:
                _showRivers = !_showRivers;
                _mapShader.SetShaderParameter("show_rivers", _showRivers);
                break;
            case Key.G:
                _showGrid = !_showGrid;
                break;
            case Key.Plus:
            case Key.Equal: // + key (shift+= on some keyboards)
                SetTargetZoom(_targetZoom * ZOOM_SPEED);
                break;
            case Key.Minus:
                SetTargetZoom(_targetZoom / ZOOM_SPEED);
                break;
        }
    }
    
    // ============================================================
    // CAMERA & COORDINATE CONVERSION
    // ============================================================
    
    private void UpdateCamera(float delta)
    {
        // Smooth zoom
        _currentZoom = Mathf.Lerp(_currentZoom, _targetZoom, 1f - Mathf.Exp(-CAMERA_LERP_SPEED * delta));
        _camera.Zoom = Vector2.One * _currentZoom;
        
        // Smooth position
        _camera.Position = _camera.Position.Lerp(_targetPosition, 1f - Mathf.Exp(-CAMERA_LERP_SPEED * delta));
        
        // Clamp zoom
        _targetZoom = Mathf.Clamp(_targetZoom, MIN_ZOOM, MAX_ZOOM);
        _currentZoom = Mathf.Clamp(_currentZoom, MIN_ZOOM, MAX_ZOOM);
        
        // Clamp camera position (vertical)
        var vpSize = GetSubViewportSize();
        float viewportHeight = vpSize.Y / _currentZoom;
        float minY = _hudTopHeight + viewportHeight / 2;
        float maxY = MAP_HEIGHT - viewportHeight / 2;
        _targetPosition.Y = Mathf.Clamp(_targetPosition.Y, minY, maxY);
        
        // Horizontal wrap for target position
        _targetPosition = WrapPositionHorizontal(_targetPosition);
        _camera.Position = WrapPositionHorizontal(_camera.Position);
        
        // Update map sprite positions for wrap
        UpdateWrapSprites();
        
        // Handle mouse drag panning
        if (_dragging)
        {
            Vector2 currentMousePos = _subViewport != null ? _subViewport.GetMousePosition() : GetViewport().GetMousePosition();
            Vector2 deltaPos = _lastMousePos - currentMousePos;
            _targetPosition += deltaPos / _currentZoom;
            _targetPosition = WrapPositionHorizontal(_targetPosition);
        }
        
        EmitSignal(SignalName.CameraMoved, _camera.Position, _currentZoom);
    }
    
    private void SetTargetZoom(float zoom, Vector2? pivotScreen = null)
    {
        zoom = Mathf.Clamp(zoom, MIN_ZOOM, MAX_ZOOM);
        
        if (pivotScreen.HasValue)
        {
            // Zoom around mouse position
            Vector2 worldBefore = ScreenToWorld(pivotScreen.Value);
            _targetZoom = zoom;
            Vector2 worldAfter = ScreenToWorld(pivotScreen.Value);
            _targetPosition += worldBefore - worldAfter;
        }
        else
        {
            _targetZoom = zoom;
        }
    }
    
    private void UpdateWrapSprites()
    {
        float camX = _camera.Position.X;
        
        // Center sprite
        _mapCenter.Position = new Vector2(Mathf.Floor(camX / MAP_WIDTH) * MAP_WIDTH, 0);
        
        // Left sprite
        _mapLeft.Position = _mapCenter.Position - new Vector2(MAP_WIDTH, 0);
        
        // Right sprite
        _mapRight.Position = _mapCenter.Position + new Vector2(MAP_WIDTH, 0);
    }
    
    private Vector2 WrapPositionHorizontal(Vector2 pos)
    {
        // Allow some margin beyond edges
        if (pos.X < -WRAP_MARGIN)
            pos.X += MAP_WIDTH;
        else if (pos.X > MAP_WIDTH + WRAP_MARGIN)
            pos.X -= MAP_WIDTH;
        return pos;
    }
    
    private Vector2 ScreenToWorld(Vector2 screenPos)
    {
        var vpSize = GetSubViewportSize();
        return _camera.Position + (screenPos - vpSize / 2f) / _currentZoom;
    }

    private Vector2 WorldToScreen(Vector2 worldPos)
    {
        var vpSize = GetSubViewportSize();
        return vpSize / 2f + (worldPos - _camera.Position) * _currentZoom;
    }
    
    private Vector2 WorldToPixel(Vector2 worldPos)
    {
        // World position is in map coordinates (0 to MAP_WIDTH, 0 to MAP_HEIGHT)
        float x = Mathf.PosMod(worldPos.X, MAP_WIDTH);
        float y = Mathf.Clamp(worldPos.Y, 0, MAP_HEIGHT);
        return new Vector2(x, y);
    }
    
    private Vector2 LonLatToPixel(double lon, double lat)
    {
        float x = (float)((lon + 180.0) / 360.0 * MAP_WIDTH);
        float y = (float)((90.0 - lat) / 180.0 * MAP_HEIGHT);
        return new Vector2(Mathf.Clamp(x, 0, MAP_WIDTH - 1), Mathf.Clamp(y, 0, MAP_HEIGHT - 1));
    }
    
    private Vector2 PixelToLonLat(Vector2 pixel)
    {
        double lon = (pixel.X / MAP_WIDTH) * 360.0 - 180.0;
        double lat = 90.0 - (pixel.Y / MAP_HEIGHT) * 180.0;
        return new Vector2((float)lon, (float)lat);
    }
    
    // ============================================================
    // HOVER & SELECTION
    // ============================================================
    
    private void UpdateHover()
    {
        if (_isMouseOverHUD) return;

        // Get mouse position in SubViewport coordinates
        Vector2 mousePos = _subViewport != null ? _subViewport.GetMousePosition() : GetViewport().GetMousePosition();
        Vector2 worldPos = ScreenToWorld(mousePos);
        Vector2 pixel = WorldToPixel(worldPos);

        int provinceId = GetProvinceAtPixel((int)pixel.X, (int)pixel.Y);
        
        if (provinceId != _hoveredProvinceId)
        {
            _hoveredProvinceId = provinceId;
            
            if (provinceId > 0 && _provinces.TryGetValue(provinceId, out var prov))
            {
                _hoveredCountryId = prov.CountryId;
                EmitSignal(SignalName.ProvinceHovered, provinceId, prov.Name);
                EmitSignal(SignalName.CountryHovered, prov.CountryId, _countries[prov.CountryId].Name);
            }
            else
            {
                _hoveredCountryId = "";
                EmitSignal(SignalName.CountryHovered, "", "");
            }
        }
    }
    
    public int GetProvinceAtPixel(int x, int y)
    {
        if (_provinceIdImage == null) return -1;
        
        x = Mathf.Clamp(x, 0, _provinceIdImage.GetWidth() - 1);
        y = Mathf.Clamp(y, 0, _provinceIdImage.GetHeight() - 1);
        
        Color c = _provinceIdImage.GetPixel(x, y);
        
        // Ocean check
        if (c.R < 0.02f && c.G < 0.02f && c.B < 0.02f)
            return -1;
        
        // Find province by color (quantized)
        Color qc = new Color(
            Mathf.Round(c.R * 255) / 255f,
            Mathf.Round(c.G * 255) / 255f,
            Mathf.Round(c.B * 255) / 255f,
            1f
        );
        
        // Search provinces for matching color
        foreach (var prov in _provinces.Values)
        {
            Color provColor = GenerateProvinceColor(prov.Id);
            Color qp = new Color(
                Mathf.Round(provColor.R * 255) / 255f,
                Mathf.Round(provColor.G * 255) / 255f,
                Mathf.Round(provColor.B * 255) / 255f,
                1f
            );
            
            if (Mathf.Abs(qc.R - qp.R) < 0.01f && 
                Mathf.Abs(qc.G - qp.G) < 0.01f && 
                Mathf.Abs(qc.B - qp.B) < 0.01f)
            {
                return prov.Id;
            }
        }
        
        return -1;
    }
    
    private Color GenerateProvinceColor(int id)
    {
        uint hash = (uint)id * 1664525u + 1013904223u;
        hash = hash * 1664525u + 1013904223u;
        float r = ((hash >> 8) & 0xFF) / 255f;
        hash = hash * 1664525u + 1013904223u;
        float g = ((hash >> 8) & 0xFF) / 255f;
        hash = hash * 1664525u + 1013904223u;
        float b = ((hash >> 8) & 0xFF) / 255f;
        
        // Ensure not too dark
        r = 0.15f + r * 0.85f;
        g = 0.15f + g * 0.85f;
        b = 0.15f + b * 0.85f;
        
        return new Color(r, g, b, 1f);
    }
    
    public void ClearSelection()
    {
        _selectedProvinceId = -1;
        _selectedCountryId = "";
        EmitSignal(SignalName.CountryDeselected);
    }
    
    public void SetSelectedProvince(int provinceId)
    {
        if (_provinces.TryGetValue(provinceId, out var prov))
        {
            _selectedProvinceId = provinceId;
            _selectedCountryId = prov.CountryId;
            EmitSignal(SignalName.ProvinceSelected, provinceId, prov.Name);
        }
    }
    
    public void SetSelectedCountry(string countryId)
    {
        if (_countries.TryGetValue(countryId, out var country))
        {
            _selectedCountryId = countryId;
            if (country.Provinces.Count > 0)
            {
                _selectedProvinceId = country.Provinces[0];
            }
            EmitSignal(SignalName.CountrySelected, countryId, country.Name);
        }
    }
    
    public void SetHoveredCountry(string countryId)
    {
        _hoveredCountryId = countryId;
    }
    
    // ============================================================
    // MAP MODES
    // ============================================================
    
    public void SetMapMode(MapMode mode)
    {
        _currentMapMode = mode;
        _mapShader.SetShaderParameter("map_mode", (int)mode);
        EmitSignal(SignalName.MapModeChanged, (int)mode);
        GD.Print($"[MapViewHOI4] Map mode: {mode}");
    }
    
    public void ToggleMapMode()
    {
        int next = ((int)_currentMapMode + 1) % Enum.GetValues(typeof(MapMode)).Length;
        SetMapMode((MapMode)next);
    }
    
    // Visual toggles
    public void SetPaperVisible(bool visible) { _showPaper = visible; _mapShader.SetShaderParameter("show_paper", visible); }
    public void SetBordersVisible(bool visible) { _showBorders = visible; _mapShader.SetShaderParameter("show_borders", visible); }
    public void SetRiversVisible(bool visible) { _showRivers = visible; _mapShader.SetShaderParameter("show_rivers", visible); }
    
    public void SetHudTopHeight(float height)
    {
        _hudTopHeight = height;
    }

    /// <summary>
    /// Set the SubViewport reference for correct coordinate conversion.
    /// Call this from Game.cs after MapViewHOI4 is added to the SubViewport.
    /// </summary>
    public void SetSubViewport(SubViewport subViewport)
    {
        _subViewport = subViewport;
    }

    private Vector2 GetSubViewportSize()
    {
        if (_subViewport != null && _subViewport.Size.X > 0 && _subViewport.Size.Y > 0)
        {
            return new Vector2(_subViewport.Size.X, _subViewport.Size.Y);
        }
        // Fallback to root viewport
        return GetViewportRect().Size;
    }
    
    // ============================================================
    // DEBUG & UTILITIES
    // ============================================================
    
    private void UpdateDebugLabel()
    {
        var sb = new System.Text.StringBuilder();
        sb.AppendLine($"=== MapViewHOI4 Debug ===");
        sb.AppendLine($"Zoom: {_currentZoom:F2} (target: {_targetZoom:F2})");
        sb.AppendLine($"Camera: ({_camera.Position.X:F0}, {_camera.Position.Y:F0})");
        sb.AppendLine($"Map Mode: {_currentMapMode}");
        sb.AppendLine($"Provinces: {_provinces.Count}");
        sb.AppendLine($"Countries: {_countries.Count}");
        sb.AppendLine($"States: {_states.Count}");
        sb.AppendLine($"Cities: {_cityMarkers.Count}");
        sb.AppendLine($"Hovered Province: {(_hoveredProvinceId > 0 ? _provinces[_hoveredProvinceId].Name : "None")} ({_hoveredProvinceId})");
        sb.AppendLine($"Selected Province: {(_selectedProvinceId > 0 ? _provinces[_selectedProvinceId].Name : "None")} ({_selectedProvinceId})");
        sb.AppendLine($"Hovered Country: {_hoveredCountryId}");
        sb.AppendLine($"Selected Country: {_selectedCountryId}");
        sb.AppendLine($"Show Paper: {_showPaper}");
        sb.AppendLine($"Show Borders: {_showBorders}");
        sb.AppendLine($"Show Rivers: {_showRivers}");
        sb.AppendLine($"FPS: {Engine.GetFramesPerSecond()}");
        
        _debugLabel.Text = sb.ToString();
    }
    
    public void ToggleDebug()
    {
        _debugMode = !_debugMode;
        _debugLabel.Visible = _debugMode;
    }
    
    // ============================================================
    // PUBLIC API FOR OTHER SYSTEMS
    // ============================================================
    
    public ProvinceData GetProvince(int id)
    {
        _provinces.TryGetValue(id, out var prov);
        return prov;
    }
    
    public CountryData GetCountry(string id)
    {
        _countries.TryGetValue(id, out var country);
        return country;
    }
    
    public StateData GetState(int id)
    {
        _states.TryGetValue(id, out var state);
        return state;
    }
    
    public List<int> GetProvincesForCountry(string countryId)
    {
        if (_countries.TryGetValue(countryId, out var country))
            return country.Provinces;
        return new List<int>();
    }
    
    public List<int> GetProvincesForState(int stateId)
    {
        if (_states.TryGetValue(stateId, out var state))
            return state.Provinces;
        return new List<int>();
    }
    
    public List<int> GetNeighbors(int provinceId)
    {
        if (_provinces.TryGetValue(provinceId, out var prov))
            return prov.Neighbors;
        return new List<int>();
    }
    
    public Vector2 GetProvinceCentroid(int provinceId)
    {
        if (_provinces.TryGetValue(provinceId, out var prov))
            return prov.Centroid;
        return Vector2.Zero;
    }
    
    public Vector2 GetProvinceCentroidWorld(int provinceId)
    {
        if (_provinces.TryGetValue(provinceId, out var prov))
            return LonLatToPixel(prov.Centroid.X, prov.Centroid.Y);
        return Vector2.Zero;
    }
    
    public string GetCountryAtWorldPos(Vector2 worldPos)
    {
        Vector2 pixel = WorldToPixel(worldPos);
        int pid = GetProvinceAtPixel((int)pixel.X, (int)pixel.Y);
        if (pid > 0 && _provinces.TryGetValue(pid, out var prov))
            return prov.CountryId;
        return null;
    }
    
    public string GetCountryAtScreenPos(Vector2 screenPos)
    {
        Vector2 worldPos = ScreenToWorld(screenPos);
        return GetCountryAtWorldPos(worldPos);
    }
    
    // Save/Load support
    public Godot.Collections.Dictionary GetSaveData()
    {
        var data = new Godot.Collections.Dictionary
        {
            ["map_mode"] = (int)_currentMapMode,
            ["camera_x"] = _camera.Position.X,
            ["camera_y"] = _camera.Position.Y,
            ["zoom"] = _currentZoom,
            ["show_paper"] = _showPaper,
            ["show_borders"] = _showBorders,
            ["show_rivers"] = _showRivers,
            ["selected_province"] = _selectedProvinceId,
            ["selected_country"] = _selectedCountryId
        };
        return data;
    }

    public void LoadSaveData(Godot.Collections.Dictionary data)
    {
        if (data == null) return;

        if (data.ContainsKey("map_mode"))
            SetMapMode((MapMode)(int)data["map_mode"]);

        if (data.ContainsKey("camera_x") && data.ContainsKey("camera_y"))
            _targetPosition = new Vector2((float)data["camera_x"], (float)data["camera_y"]);

        if (data.ContainsKey("zoom"))
            SetTargetZoom((float)data["zoom"]);

        if (data.ContainsKey("show_paper"))
            SetPaperVisible((bool)data["show_paper"]);

        if (data.ContainsKey("show_borders"))
            SetBordersVisible((bool)data["show_borders"]);

        if (data.ContainsKey("show_rivers"))
            SetRiversVisible((bool)data["show_rivers"]);

        if (data.ContainsKey("selected_province"))
            SetSelectedProvince((int)data["selected_province"]);

        if (data.ContainsKey("selected_country"))
            SetSelectedCountry((string)data["selected_country"]);
    }

    public void ResetForNewGame()
    {
        _currentMapMode = MapMode.Political;
        _targetZoom = 1f;
        _currentZoom = 1f;
        _targetPosition = Vector2.Zero;
        _showPaper = true;
        _showBorders = true;
        _showRivers = true;
        _selectedProvinceId = -1;
        _selectedCountryId = "";
        _hoveredProvinceId = -1;
        _hoveredCountryId = "";

        SetupShader();
    }

    /// <summary>
    /// Log camera state for debugging/screenshots
    /// </summary>
    public void LogCameraState(string shotName)
    {
        GD.Print($"[{shotName}] Camera: pos=({_camera.Position.X:F1}, {_camera.Position.Y:F1}), zoom={_currentZoom:F2}, mode={_currentMapMode}");
    }
}

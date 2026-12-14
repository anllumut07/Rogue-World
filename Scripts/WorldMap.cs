using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

/// <summary>
/// WorldMap — Main map data provider and interface for game systems.
/// Wraps world_map.gd (3D Node3D) to provide province/country data access,
/// map mode state, and other utilities.
/// </summary>
[GlobalClass]
public partial class WorldMap : Node
{
    [Signal] public delegate void CountrySelectedEventHandler(string countryId, string countryName);
    [Signal] public delegate void CountryDeselectedEventHandler();
    [Signal] public delegate void ProvinceSelectionChangedEventHandler(string[] provinceIds);

    // Singleton instance for global access
    public static WorldMap Instance { get; private set; }

    // M39.2: Fast province access for naval invasion system
    public ProvinceData GetProvinceById(string id) => ProvinceDataCache.GetById(id);

    /// <summary>
    /// Returns all provinces belonging to a country.
    /// </summary>
    public List<ProvinceData> GetProvincesForCountry(string countryId)
    {
        if (string.IsNullOrEmpty(countryId)) return new List<ProvinceData>();
        return ProvinceDataCache.GetForCountry(countryId);
    }

    // Map view modes (delegated to world_map.gd)
    public enum MapMode { Political, Terrain, Supply, Factories, Resources, AirZones, Culture }
    public MapMode CurrentMapMode
    {
        get
        {
            if (_worldMap == null) return MapMode.Political;
            var result = _worldMap.Call("get_map_mode");
            return result.Obj != null ? (MapMode)(int)result : MapMode.Political;
        }
        set => _worldMap?.Call("set_map_mode", (int)value);
    }

    // Factories mode max factory count for brightness normalization
    private int _maxFactories = 1;
    public int MaxFactories
    {
        get => _maxFactories;
        set => _maxFactories = Math.Max(1, value);
    }

    // Visual settings
    private bool _terrainBandsVisible = false;
    private bool _terminatorVisible = false;
    private bool _vignetteVisible = false;

    public bool TerrainBandsVisible
    {
        get => _terrainBandsVisible;
        set { _terrainBandsVisible = value; GD.Print($"WorldMap: arazi bantları {(value ? "AÇIK" : "KAPALI")}"); }
    }

    public bool TerminatorVisible
    {
        get => _terminatorVisible;
        set { _terminatorVisible = value; GD.Print($"WorldMap: terminatör {(value ? "AÇIK" : "KAPALI")}"); }
    }

    public bool VignetteVisible
    {
        get => _vignetteVisible;
        set { _vignetteVisible = value; GD.Print($"WorldMap: vinyet {(value ? "AÇIK" : "KAPALI")}"); }
    }

    // Culture highlight
    public string CultureHighlight
    {
        get => (string)_worldMap?.Call("get_culture_highlight") ?? "";
        set => _worldMap?.Call("set_culture_highlight", value);
    }

    public void SetCultureHighlight(string culture)
    {
        _worldMap?.Call("set_culture_highlight", culture);
    }

    public void SetMapMode(MapMode mode)
    {
        CurrentMapMode = mode;
    }

    // Selected/hovered country (for compatibility)
    private string _selectedCountryId = "";
    private string _hoveredCountryId = "";

    public string SelectedCountryId => _selectedCountryId;
    public string HoveredCountryId => _hoveredCountryId;

    public void SetSelectedCountry(string countryId, string countryName = "")
    {
        _selectedCountryId = countryId ?? "";
        if (!string.IsNullOrEmpty(countryId))
            GD.Print($"WorldMap: Country selected: {countryName} ({countryId})");
        else
            GD.Print("WorldMap: Country deselected");
    }

    public void SetHoveredCountry(string countryId)
    {
        _hoveredCountryId = countryId ?? "";
    }

    // M18.3: Set provinces from procedural source
    private List<ProvinceData> _provinces = new();
    private Dictionary<string, ProvinceData> _provinceById = new();

    public IReadOnlyList<ProvinceData> Provinces => _provinces;

    public void SetProvinces(IReadOnlyList<ProvinceData> provinces)
    {
        _provinces = provinces?.ToList() ?? new List<ProvinceData>();
        _provinceById.Clear();
        if (_provinces != null)
        {
            foreach (var p in _provinces)
            {
                if (!string.IsNullOrEmpty(p.Id))
                    _provinceById[p.Id] = p;
            }
        }
        ProvinceDataCache.Rebuild(_provinces);
        GD.Print($"WorldMap: {_provinces.Count} provinces loaded");
    }

    // M19.2: Province selection
    private readonly HashSet<string> _selectedProvinceIds = new();

    public IReadOnlySet<string> SelectedProvinceIds => _selectedProvinceIds;

    public void SetSelectedProvinces(IEnumerable<string> provinceIds)
    {
        _selectedProvinceIds.Clear();
        if (provinceIds != null)
        {
            foreach (var id in provinceIds)
                _selectedProvinceIds.Add(id);
        }
        GD.Print($"WorldMap: Province selection changed - {_selectedProvinceIds.Count} selected");
    }

    // M19.6: Frontlines
    public void RebuildFrontlines() { }
    public void ClearFrontlines() { }

    // M7: Ownership colors refresh
    public void RefreshOwnershipColors()
    {
        // Delegate to world_map.gd if it has the method
        _worldMap?.Call("refresh_ownership_colors");
        GD.Print("WorldMap: RefreshOwnershipColors called");
    }

    // M46.3: Culture mismatch provinces
    private readonly HashSet<string> _cultureMismatchProvinces = new(StringComparer.Ordinal);

    public HashSet<string> CultureMismatchProvinces => _cultureMismatchProvinces;

    public void SetCultureMismatchProvinces(IEnumerable<string> provinceIds)
    {
        _cultureMismatchProvinces.Clear();
        if (provinceIds != null)
        {
            foreach (var id in provinceIds)
                _cultureMismatchProvinces.Add(id);
        }
    }

    // Apply saved map view state (mode + culture highlight)
    public void ApplyMapViewState()
    {
        GD.Print($"WorldMap: ApplyMapViewState - Mode={CurrentMapMode}, Highlight={CultureHighlight}");
    }

    // M39.2: Issue army move order (stub for CountryAI compatibility)
    public static void IssueArmyMoveOrder(object army, string targetProvinceId)
    {
        GD.Print($"WorldMap: IssueArmyMoveOrder called (stub) - army={army}, target={targetProvinceId}");
    }

    // HOI4-style muted country palette (for MiniMapPanel, CultureLegendPanel)
    private static readonly Color[] CountryPalette = new Color[]
    {
        new Color("#8F8259"), new Color("#7B8471"), new Color("#9C8862"), new Color("#7D5F49"),
        new Color("#6E7F8D"), new Color("#8C6E83"), new Color("#5F8F7A"), new Color("#8A9550"),
        new Color("#6B7B9C"), new Color("#9C7C5B"), new Color("#7A8F6E"), new Color("#8F6E5F"),
        new Color("#5C7A8F"), new Color("#99886B"), new Color("#6E6B8F"), new Color("#8F7A6B"),
        new Color("#4F6E5A"), new Color("#7A6E8F"), new Color("#8E8A7A"), new Color("#6E8F8A"),
        new Color("#9C6B5A"), new Color("#5C8F6B"), new Color("#8F8A6E"), new Color("#6B5E52"),
    };

    /// <summary>
    /// Returns a deterministic color for a country ID (for minimap, legend).
    /// </summary>
    public Color ColorForCountry(string countryId)
    {
        if (string.IsNullOrEmpty(countryId)) return Colors.Gray;
        ulong hash = DeterministicRNG.HashString(countryId);
        int index = (int)(hash % (ulong)CountryPalette.Length);
        return CountryPalette[index];
    }

    /// <summary>
    /// Returns a color for a culture name (for culture map mode, legend).
    /// </summary>
    public static Color ColorForCulture(string culture)
    {
        if (string.IsNullOrEmpty(culture)) return Colors.Gray;
        ulong hash = DeterministicRNG.HashString(culture);
        int index = (int)(hash % (ulong)CountryPalette.Length);
        return CountryPalette[index];
    }

    // Camera reference (for systems that need it)
    public Camera3D Camera => (Camera3D)_worldMap?.Call("get_camera");

    // Map size (for systems that reference it)
    public static Vector2 MapSize => new Vector2(2160, 1280);

    // Get world_map reference
    public Node3D WorldMapNode => _worldMap;

    // Forward province data access to world_map.gd
    public int GetProvinceCount()
    {
        return (int)(_worldMap?.Call("get_province_count") ?? 0);
    }

    public Godot.Collections.Dictionary GetProvince(int id)
    {
        return (Godot.Collections.Dictionary)_worldMap?.Call("get_province", id) ?? new Godot.Collections.Dictionary();
    }

    public Godot.Collections.Dictionary GetCountry(int id)
    {
        return (Godot.Collections.Dictionary)_worldMap?.Call("get_country", id) ?? new Godot.Collections.Dictionary();
    }

    public int GetCountryCount()
    {
        return (int)(_worldMap?.Call("get_country_count") ?? 0);
    }

    public int ProvinceAtWorld(Vector3 pos)
    {
        return (int)(_worldMap?.Call("province_at_world", pos) ?? 0);
    }

    public Vector3 ProvinceWorldPosition(int id)
    {
        return (Vector3)(_worldMap?.Call("province_world_position", id) ?? Vector3.Zero);
    }

    public Vector3 LonLatToWorld(double lon, double lat)
    {
        return (Vector3)(_worldMap?.Call("lonlat_to_world", lon, lat) ?? Vector3.Zero);
    }

    // Set world_map reference (called from Game.cs)
    public void SetWorldMap(Node3D worldMap)
    {
        _worldMap = worldMap;
    }

    private Node3D _worldMap;

    // Stub members for test compatibility (--map-mode-test, --culture-test, etc.)
    public Color ProvinceFillColor(string provinceId) => Colors.White;

    public void UpdateHover(Vector2 screenPos) { }

    public string HoveredProvinceId => "";

    public string CultureTipText => "";

    public bool IsCultureMismatchProvince(string provinceId) => false;

    public bool CultureTipVisible => false;

    public IReadOnlySet<string> CultureMismatchProvinceIds => new HashSet<string>();

    public Control.MouseFilterEnum CultureTipMouseFilter => Control.MouseFilterEnum.Ignore;

    public void SelectAt(Vector2 screenPos) { }

    public Rect2 GetViewportRect() => new Rect2(Vector2.Zero, MapSize);

    public override void _Ready()
    {
        Instance = this;
        GD.Print("WorldMap: Data provider ready (visual map is world_map.gd)");
    }

    public override void _ExitTree()
    {
        if (Instance == this) Instance = null;
    }
}

/// <summary>
/// ProvinceDataCache - Static cache for fast province lookups by ID and country.
/// Rebuilds when WorldMap.SetProvinces is called.
/// </summary>
public static class ProvinceDataCache
{
    private static Dictionary<string, ProvinceData> _byId = new();
    private static Dictionary<string, List<ProvinceData>> _byCountry = new();

    public static void Rebuild(List<ProvinceData> provinces)
    {
        _byId.Clear();
        _byCountry.Clear();

        if (provinces == null) return;

        foreach (var p in provinces)
        {
            if (!string.IsNullOrEmpty(p.Id))
                _byId[p.Id] = p;

            if (!string.IsNullOrEmpty(p.CountryId))
            {
                if (!_byCountry.TryGetValue(p.CountryId, out var list))
                    _byCountry[p.CountryId] = list = new List<ProvinceData>();
                list.Add(p);
            }
        }
    }

    public static ProvinceData GetById(string id)
    {
        if (string.IsNullOrEmpty(id)) return null;
        _byId.TryGetValue(id, out var result);
        return result;
    }

    public static List<ProvinceData> GetForCountry(string countryId)
    {
        if (string.IsNullOrEmpty(countryId)) return new List<ProvinceData>();
        if (_byCountry.TryGetValue(countryId, out var list))
            return list;
        return new List<ProvinceData>();
    }

    public static IReadOnlyDictionary<string, ProvinceData> AllById => _byId;
}
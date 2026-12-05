using Godot;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using SysFileAccess = System.IO.FileAccess;
using SysFileMode = System.IO.FileMode;
using SysFileStream = System.IO.FileStream;
using SysBinaryReader = System.IO.BinaryReader;
using SysSeekOrigin = System.IO.SeekOrigin;

/// <summary>
/// Loads HoI4 province bitmap (provinces.png/bmp) and builds RGB→ProvinceID lookup table.
/// Handles 5632×2048 province map with 242+ provinces.
/// </summary>
public static class ProvinceBitmapLoader
{
    // Map file path in the HoI4 mod - configurable, defaults to project's hoi4_style folder
    private static string _hoi4MapPath = "res://Data/map/hoi4_style";
    private static string _provincesMapPath; // Can be .png or .bmp
    private static string _definitionCsvPath;

    // Cache file for processed data (avoid re-parsing every startup)
    private const string CachePath = "user://hoi4_province_cache.json";

    public static int MapWidth { get; private set; } = 5632;
    public static int MapHeight { get; private set; } = 2048;
    public static int ProvinceCount { get; private set; }
    public static bool IsInitialized { get; private set; } = false;

    /// <summary>
    /// Set custom HoI4 map path (use before InitializeAsync). Use Godot resource path (res://) or absolute path.
    /// </summary>
    public static void SetHoI4MapPath(string path)
    {
        _hoi4MapPath = path;
        _provincesMapPath = null; // Will be recomputed on next InitializeAsync
        _definitionCsvPath = null;
        GD.Print($"[ProvinceBitmapLoader] HoI4 map path set to: {path}");
    }

    private static string GetProvincesMapPath()
    {
        if (_provincesMapPath != null) return _provincesMapPath;

        // Try PNG first (our actual file), then BMP (legacy HoI4 format)
        string pngPath, bmpPath;
        if (_hoi4MapPath.StartsWith("res://"))
        {
            pngPath = _hoi4MapPath + "/provinces.png";
            bmpPath = _hoi4MapPath + "/provinces.bmp";
        }
        else
        {
            pngPath = System.IO.Path.Combine(_hoi4MapPath, "provinces.png");
            bmpPath = System.IO.Path.Combine(_hoi4MapPath, "provinces.bmp");
        }

        if (File.Exists(pngPath))
        {
            _provincesMapPath = pngPath;
        }
        else if (File.Exists(bmpPath))
        {
            _provincesMapPath = bmpPath;
        }
        else
        {
            _provincesMapPath = pngPath; // Default to PNG for error message
        }
        return _provincesMapPath;
    }

    private static string GetDefinitionCsvPath()
    {
        if (_definitionCsvPath != null) return _definitionCsvPath;
        if (_hoi4MapPath.StartsWith("res://"))
        {
            _definitionCsvPath = _hoi4MapPath + "/definition.csv";
        }
        else
        {
            _definitionCsvPath = System.IO.Path.Combine(_hoi4MapPath, "definition.csv");
        }
        return _definitionCsvPath;
    }

    // RGB → ProvinceDefinition lookup (primary runtime structure)
    private static Dictionary<uint, ProvinceDefinition> _rgbToProvince = new();
    private static Dictionary<int, ProvinceDefinition> _idToProvince = new();

    // Province centroids for rendering/click detection
    private static Dictionary<int, Vector2> _provinceCentroids = new();

    // BMP pixel data (for terrain sampling if needed)
    private static byte[] _provinceBmpPixels; // R,G,B per pixel (width * height * 3)

    /// <summary>
    /// Initialize the province system - loads definition.csv and provinces.png/bmp
    /// </summary>
    public static async Task InitializeAsync()
    {
        GD.Print("[ProvinceBitmapLoader] Starting initialization...");

        // Try load from cache first
        if (TryLoadFromCache())
        {
            GD.Print($"[ProvinceBitmapLoader] Loaded from cache: {ProvinceCount} provinces");
            await ComputeCentroidsAsync();
            IsInitialized = true;
            return;
        }

        // Load definition.csv first (builds RGB→ID mapping)
        LoadDefinitionCsv();

        // Load provinces map (PNG or BMP) and build province data
        await LoadProvincesMapAsync();

        // Compute centroids for each province
        await ComputeCentroidsAsync();

        // Save to cache for next startup
        SaveToCache();

        IsInitialized = true;
        GD.Print($"[ProvinceBitmapLoader] Initialization complete: {ProvinceCount} provinces, Map={MapWidth}x{MapHeight}");
    }

    /// <summary>
    /// Load definition.csv - maps RGB colors to province IDs and metadata
    /// Actual format: id;red;green;blue;name;is_water;is_coastal
    /// </summary>
    private static void LoadDefinitionCsv()
    {
        var csvPath = GetDefinitionCsvPath();
        GD.Print($"[ProvinceBitmapLoader] Loading definition.csv from {csvPath}...");

        if (!File.Exists(csvPath))
        {
            GD.PrintErr($"[ProvinceBitmapLoader] definition.csv not found at {csvPath}");
            return;
        }

        int loaded = 0;
        using (var reader = new StreamReader(csvPath))
        {
            string line;
            bool isHeader = true;
            while ((line = reader.ReadLine()) != null)
            {
                if (string.IsNullOrWhiteSpace(line) || line.StartsWith("#"))
                    continue;

                // Skip header line
                if (isHeader)
                {
                    isHeader = false;
                    continue;
                }

                var parts = line.Split(';');
                if (parts.Length < 7)
                    continue;

                try
                {
                    int id = int.Parse(parts[0]);
                    byte r = byte.Parse(parts[1]);
                    byte g = byte.Parse(parts[2]);
                    byte b = byte.Parse(parts[3]);
                    string name = parts[4];
                    int isWater = int.Parse(parts[5]); // 0 or 1
                    int isCoastal = int.Parse(parts[6]); // 0 or 1

                    // Determine province type from is_water flag
                    ProvinceType type = isWater == 1 ? ProvinceType.Sea : ProvinceType.Land;

                    var prov = new ProvinceDefinition
                    {
                        Id = id,
                        R = r,
                        G = g,
                        B = b,
                        Type = type,
                        IsWater = isWater == 1,
                        TerrainCategory = name, // Store name in TerrainCategory for now
                        Unknown = isCoastal
                    };

                    prov.RgbColor = new Color(prov.R / 255f, prov.G / 255f, prov.B / 255f);

                    _rgbToProvince[prov.RgbKey] = prov;
                    _idToProvince[prov.Id] = prov;
                    loaded++;
                }
                catch (Exception e)
                {
                    GD.PrintErr($"[ProvinceBitmapLoader] Error parsing line: {line} - {e.Message}");
                }
            }
        }

        ProvinceCount = loaded;
        GD.Print($"[ProvinceBitmapLoader] Loaded {loaded} province definitions from CSV");
    }

    /// <summary>
    /// Load provinces map (PNG or BMP, 5632×2048) and associate pixels with province definitions
    /// </summary>
    private static async Task LoadProvincesMapAsync()
    {
        var mapPath = GetProvincesMapPath();
        GD.Print($"[ProvinceBitmapLoader] Loading province map from {mapPath}...");

        if (!File.Exists(mapPath))
        {
            GD.PrintErr($"[ProvinceBitmapLoader] Province map not found at {mapPath}");
            return;
        }

        // Use Godot's Image loader to handle both PNG and BMP
        var image = Image.LoadFromFile(mapPath);
        if (image == null)
        {
            GD.PrintErr($"[ProvinceBitmapLoader] Failed to load image from {mapPath}");
            return;
        }

        MapWidth = image.GetWidth();
        MapHeight = image.GetHeight();
        GD.Print($"[ProvinceBitmapLoader] Province map: {MapWidth}x{MapHeight}, Format={image.GetFormat()}");

        // Convert to RGB8 if needed
        if (image.GetFormat() != Image.Format.Rgb8 && image.GetFormat() != Image.Format.Rgba8)
        {
            image.Convert(Image.Format.Rgb8);
        }

        // Get pixel data
        byte[] pixelData = image.GetData();
        int channels = image.GetFormat() == Image.Format.Rgba8 ? 4 : 3;

        _provinceBmpPixels = new byte[MapWidth * MapHeight * 3];

        // Copy pixel data (Godot images are top-down, RGB/RGBA order)
        int pixelCount = MapWidth * MapHeight;
        for (int i = 0; i < pixelCount; i++)
        {
            int srcIdx = i * channels;
            int dstIdx = i * 3;
            _provinceBmpPixels[dstIdx + 0] = pixelData[srcIdx + 0]; // R
            _provinceBmpPixels[dstIdx + 1] = pixelData[srcIdx + 1]; // G
            _provinceBmpPixels[dstIdx + 2] = pixelData[srcIdx + 2]; // B
        }

        GD.Print($"[ProvinceBitmapLoader] Map pixel data loaded: {_provinceBmpPixels.Length / 3} pixels");

        // Validate: sample some pixels and check they map to known provinces
        ValidateBmpMapping();
    }

    private static void ValidateBmpMapping()
    {
        int matched = 0, total = 0;
        // Sample every 100th pixel
        for (int i = 0; i < _provinceBmpPixels.Length; i += 300)
        {
            if (i + 2 >= _provinceBmpPixels.Length) break;
            uint key = ((uint)_provinceBmpPixels[i] << 16) | ((uint)_provinceBmpPixels[i + 1] << 8) | (uint)_provinceBmpPixels[i + 2];
            if (_rgbToProvince.ContainsKey(key))
                matched++;
            total++;
        }
        GD.Print($"[ProvinceBitmapLoader] BMP validation: {matched}/{total} sampled pixels map to known provinces");
    }

    /// <summary>
    /// Compute centroid (center point) for each province by averaging its pixels
    /// </summary>
    private static async Task ComputeCentroidsAsync()
    {
        GD.Print("[ProvinceBitmapLoader] Computing province centroids...");

        // Accumulator for each province
        var sumX = new Dictionary<int, long>();
        var sumY = new Dictionary<int, long>();
        var count = new Dictionary<int, int>();

        // Scan all pixels and accumulate positions per province
        for (int y = 0; y < MapHeight; y++)
        {
            int rowOffset = y * MapWidth * 3;
            for (int x = 0; x < MapWidth; x++)
            {
                int pixelOffset = rowOffset + x * 3;
                uint key = ((uint)_provinceBmpPixels[pixelOffset] << 16) |
                          ((uint)_provinceBmpPixels[pixelOffset + 1] << 8) |
                          (uint)_provinceBmpPixels[pixelOffset + 2];

                if (_rgbToProvince.TryGetValue(key, out var prov))
                {
                    int id = prov.Id;
                    sumX[id] = sumX.GetValueOrDefault(id) + x;
                    sumY[id] = sumY.GetValueOrDefault(id) + y;
                    count[id] = count.GetValueOrDefault(id) + 1;
                }
            }

            // Yield every 128 rows
            if (y % 128 == 0)
                await Task.Yield();
        }

        // Calculate centroids
        int computed = 0;
        foreach (var kvp in count)
        {
            int id = kvp.Key;
            int c = kvp.Value;
            if (c > 0 && _idToProvince.TryGetValue(id, out var prov))
            {
                float cx = (float)sumX[id] / c;
                float cy = (float)sumY[id] / c;
                prov.Centroid = new Vector2(cx, cy);
                _provinceCentroids[id] = prov.Centroid;
                computed++;
            }
        }

        GD.Print($"[ProvinceBitmapLoader] Computed centroids for {computed} provinces");
    }

    /// <summary>
    /// Get province definition by RGB color (from mouse click on province map)
    /// </summary>
    public static ProvinceDefinition GetProvinceByRgb(byte r, byte g, byte b)
    {
        uint key = ((uint)r << 16) | ((uint)g << 8) | (uint)b;
        return _rgbToProvince.GetValueOrDefault(key);
    }

    /// <summary>
    /// Get province definition by ID
    /// </summary>
    public static ProvinceDefinition GetProvinceById(int id)
    {
        return _idToProvince.GetValueOrDefault(id);
    }

    /// <summary>
    /// Get province at world position (pixels)
    /// </summary>
    public static ProvinceDefinition GetProvinceAtWorldPos(Vector2 worldPos)
    {
        int x = Mathf.Clamp((int)worldPos.X, 0, MapWidth - 1);
        int y = Mathf.Clamp((int)worldPos.Y, 0, MapHeight - 1);

        int offset = (y * MapWidth + x) * 3;
        if (offset + 2 >= _provinceBmpPixels.Length)
            return null;

        uint key = ((uint)_provinceBmpPixels[offset] << 16) |
                  ((uint)_provinceBmpPixels[offset + 1] << 8) |
                  (uint)_provinceBmpPixels[offset + 2];

        return _rgbToProvince.GetValueOrDefault(key);
    }

    /// <summary>
    /// Get province centroid position
    /// </summary>
    public static Vector2 GetProvinceCentroid(int provinceId)
    {
        return _provinceCentroids.GetValueOrDefault(provinceId, Vector2.Zero);
    }

    /// <summary>
    /// Convert world position (pixels) to longitude/latitude
    /// Map is equirectangular: 5632px = 360°, 2048px = 180°
    /// </summary>
    public static Vector2 WorldToLonLat(Vector2 worldPos)
    {
        double lon = -180.0 + (worldPos.X / MapWidth) * 360.0;
        double lat = 90.0 - (worldPos.Y / MapHeight) * 180.0;
        return new Vector2((float)lon, (float)lat);
    }

    /// <summary>
    /// Convert longitude/latitude to world position (pixels)
    /// </summary>
    public static Vector2 LonLatToWorld(double lon, double lat)
    {
        float x = (float)((lon + 180.0) / 360.0 * MapWidth);
        float y = (float)((90.0 - lat) / 180.0 * MapHeight);
        return new Vector2(Mathf.Clamp(x, 0, MapWidth - 1), Mathf.Clamp(y, 0, MapHeight - 1));
    }

    /// <summary>
    /// Get all loaded provinces
    /// </summary>
    public static IReadOnlyDictionary<int, ProvinceDefinition> GetAllProvinces()
    {
        return _idToProvince;
    }

    /// <summary>
    /// Get all land provinces
    /// </summary>
    public static IEnumerable<ProvinceDefinition> GetLandProvinces()
    {
        return _idToProvince.Values.Where(p => p.Type == ProvinceType.Land);
    }

    /// <summary>
    /// Get all sea provinces
    /// </summary>
    public static IEnumerable<ProvinceDefinition> GetSeaProvinces()
    {
        return _idToProvince.Values.Where(p => p.Type == ProvinceType.Sea);
    }

    // ===== Cache System =====

    private static bool TryLoadFromCache()
    {
        try
        {
            if (!DirAccess.Open("user://").FileExists("hoi4_province_cache.json"))
                return false;

            var json = Godot.FileAccess.GetFileAsString("user://hoi4_province_cache.json");
            if (string.IsNullOrEmpty(json))
                return false;

            // Parse cache (simplified - in production use JSON deserialization)
            // For now, just return false to force reload
            return false;
        }
        catch
        {
            return false;
        }
    }

    private static void SaveToCache()
    {
        try
        {
            // Save minimal cache: province IDs, centroids, RGB keys
            // Full implementation would serialize _idToProvince and _provinceCentroids
            GD.Print("[ProvinceBitmapLoader] Cache save not fully implemented yet");
        }
        catch (Exception e)
        {
            GD.PrintErr($"[ProvinceBitmapLoader] Cache save failed: {e.Message}");
        }
    }

    /// <summary>
    /// Create a Texture2D from the province bitmap for GPU-based lookup
    /// </summary>
    public static Texture2D CreateProvinceLookupTexture()
    {
        var image = Image.CreateEmpty(MapWidth, MapHeight, false, Image.Format.Rgb8);
        if (image == null || _provinceBmpPixels == null)
            return null;

        // Copy pixel data
        byte[] data = new byte[MapWidth * MapHeight * 3];
        Array.Copy(_provinceBmpPixels, data, data.Length);
        image.SetData(MapWidth, MapHeight, false, Image.Format.Rgb8, data);

        var texture = ImageTexture.CreateFromImage(image);
        GD.Print($"[ProvinceBitmapLoader] Created province lookup texture: {MapWidth}x{MapHeight}");
        return texture;
    }
}
using Godot;
using System;
using System.Linq;
using System.Threading.Tasks;

// Oyun sahnesinin kökü: harita çerçevesi, SubViewport → MapViewHOI4 (HOI4-style map), ülke bilgi paneli, HUD.
// M11: Harita TAM EKRAN (MapViewportFrame FullRect). HUD ve CountryInfoPanel overlay.
// MapViewHOI4: HoI4 Province Bitmap Map (provinces, terrain, paper, borders, rivers)
// world_map: Natural Earth vector + Terrarium elevation map (alternatif)
public partial class Game : Control
{
    private MapViewportFrame _mapFrame;
    private CountryInfoPanel _infoPanel;
    private CountryMiniCard _miniCard; // M15.1: kilitli oyundaki küçük ülke kartı
    private GameHud _hud;
    private MiniMapPanel _miniMap; // M32.4: sağ-alt köşede mini harita
    private MapViewHOI4 _worldMap; // MapViewHOI4 - X/ESC kapatma isteğinde ClearSelection() için
    private WorldMapV5 _worldMapNode; // WorldMapV5 instance (replaces world_map)
    private bool _useWorldMap = true; // WorldMapV5 is now DEFAULT
    private bool _hoi4MapLoaded = false; // Track if MapViewHOI4 was lazy-loaded
    private bool _isNewGame; // M24.1: yeni oyun mu yoksa yükleme mi?

    public const int HudHeight = 64; // HUD yüksekliği (görsel ölçüm) — info panel bundan sonra başlar

    public override void _Ready()
        {
            GD.Print("[Game] _Ready() started!");

            // Check for --hoi4-map flag to optionally enable legacy MapViewHOI4
            var userArgs = OS.GetCmdlineUserArgs();
            GD.Print($"[Game] User args: [{string.Join(", ", userArgs)}]");
            foreach (var arg in userArgs)
            {
                if (arg == "--hoi4-map")
                {
                    _hoi4MapLoaded = true; // Will be loaded in OnMapFrameReady
                    GD.Print("[Game] --hoi4-map flag detected, MapViewHOI4 will be available via F11");
                    break;
                }
            }

            // Check for --v5-shot flag for automated screenshot capture
            var v5ShotArg = userArgs.FirstOrDefault(a => a.StartsWith("--v5-shot="));
            if (v5ShotArg != null)
            {
                string shotName = v5ShotArg.Substring("--v5-shot=".Length);
                GD.Print($"[Game] --v5-shot detected: {shotName}");
                _pendingV5ShotName = shotName;
            }

            // M12: Ana menüden LOAD seçildiyse — pending slot'u yükle.
            // PendingLoadSlot: -1=yok, 0=auto-save, 1-10=slot.
            _isNewGame = SaveSystem.PendingLoadSlot < 0; // M24.1: yeni oyun mu?
            if (SaveSystem.PendingLoadSlot >= 0)
            {
                int slot = SaveSystem.PendingLoadSlot;
                SaveSystem.PendingLoadSlot = -1; // temizle (tek seferlik)
                bool ok = slot == 0 ? SaveSystem.LoadAutoSave() : SaveSystem.LoadGame(slot);
                if (!ok)
                {
                    GD.PrintErr($"[Game] Ana menüden yükleme başarısız (slot={slot}), yeni oyun gibi devam ediliyor");
                }
                else
                {
                    GD.Print($"[Game] Ana menüden yükleme başarılı (slot={slot}) — oyun pause'lu başlıyor");
                }
            }

            // Create MapViewportFrame FIRST - it emits MapFrameReady signal
            _mapFrame = new MapViewportFrame();
            _mapFrame.MapFrameReady += OnMapFrameReady;
            AddChild(_mapFrame);

            // İlk 10 günün tick'ini logla (test/doğrulama amaçlı)
            GameManager.Instance.DayChanged += OnDayChangedForDebug;

            // M-Flags: bayrak raporu — PNG bulunan / yedek kullanan ülkeler (bir kez)
            FlagLibrary.LogReportOnce();

            GD.Print("Game: hazır");
        }

    private string _pendingV5ShotName = null;

    public override void _ExitTree()
    {
        if (!GameManager.IsAvailable) return;
        GameManager.Instance.DayChanged -= OnDayChangedForDebug;
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is InputEventKey keyEvent && keyEvent.Pressed && !keyEvent.Echo)
        {
            if (keyEvent.Keycode == Key.F11)
            {
                ToggleMapSystem();
            }
        }
    }

    private void ToggleMapSystem()
    {
        if (_mapFrame == null) return;

        _useWorldMap = !_useWorldMap;

        if (_useWorldMap)
        {
            // Switch to WorldMapV5 (Visual-reference map) - PRIMARY
            // WorldMapV5 is already in _mapFrame.MapSubViewport, just show the frame
            _mapFrame.Visible = true;
            _mapFrame.ProcessMode = Node.ProcessModeEnum.Inherit;

            // Hide MapViewHOI4 if it was loaded
            if (_worldMap != null)
            {
                _worldMap.Visible = false;
                _worldMap.ProcessMode = Node.ProcessModeEnum.Disabled;
            }

            GD.Print("[Game] Switched to WorldMapV5 (Visual-reference map) — F11 for MapViewHOI4");
        }
        else
        {
            // Switch to MapViewHOI4 (HoI4 province bitmap) - OPTIONAL
            _mapFrame.Visible = false;
            _mapFrame.ProcessMode = Node.ProcessModeEnum.Disabled;

            // Lazy-load MapViewHOI4 on first toggle
            if (!_hoi4MapLoaded && _worldMap == null)
            {
                GD.Print("[Game] Lazy-loading MapViewHOI4...");
                var mapView = new MapViewHOI4();
                _worldMap = mapView;
                _mapFrame.MapSubViewport.AddChild(mapView);
                mapView.SetSubViewport(_mapFrame.MapSubViewport);
                _hoi4MapLoaded = true;
            }

            if (_worldMap != null)
            {
                _worldMap.Visible = true;
                _worldMap.ProcessMode = Node.ProcessModeEnum.Inherit;
            }

            GD.Print("[Game] Switched to MapViewHOI4 (HoI4 Province Bitmap) — F11 for WorldMapV5");
        }
    }

    private async void OnMapFrameReady()
    {
        GD.Print("[Game] OnMapFrameReady() STARTED!");

        // Show loading screen while initializing map systems
        var loadingScreen = new LoadingScreen();
        AddChild(loadingScreen);
        loadingScreen.Show(4);

        GD.Print("Game: Initializing WorldMapV5 (Visual-reference map)...");
        loadingScreen.UpdateProgress("Loading WorldMapV5 data...", 1);

        // Create WorldMap compatibility layer (data provider, not visual)
        var worldMapCompat = new WorldMap();
        AddChild(worldMapCompat);

        // Create WorldMapV5 as PRIMARY map system - add to MapSubViewport
        GD.Print("[Game] Creating WorldMapV5...");
        var worldMapV5 = new WorldMapV5();
        _worldMapNode = worldMapV5; // Store reference for compatibility
        worldMapV5.Name = "WorldMapV5";

        // Add to MapSubViewport (not directly to Game node!)
        _mapFrame.MapSubViewport.AddChild(worldMapV5);
        GD.Print("[Game] WorldMapV5 added to MapSubViewport");

        // Wait one frame for WorldMapV5 to be fully initialized
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

        // WorldMapV5 CountrySelected signal
        worldMapV5.CountrySelected += OnCountrySelected;
        worldMapV5.CountryDeselected += OnCountryDeselected;
        worldMapV5.WaterBodySelected += OnWaterBodySelected;
        worldMapV5.WaterBodyDeselected += OnWaterBodyDeselected;

        loadingScreen.UpdateProgress("WorldMapV5 ready", 2);

        GD.Print("[Game] WorldMapV5 is now the DEFAULT map system");

        // MapViewHOI4 is OPTIONAL - only load if --hoi4-map flag is used
        bool useHoi4Map = _hoi4MapLoaded;
        MapViewHOI4 mapView = null;

        if (useHoi4Map)
        {
            loadingScreen.UpdateProgress("Loading MapViewHOI4 (optional)...", 3);
            mapView = new MapViewHOI4();
            _worldMap = mapView;
            _mapFrame.MapSubViewport.AddChild(mapView);
            mapView.SetSubViewport(_mapFrame.MapSubViewport);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            loadingScreen.UpdateProgress("MapViewHOI4 ready", 4);

            // Hide MapViewHOI4 initially (WorldMapV5 is default)
            mapView.Visible = false;
            mapView.ProcessMode = Node.ProcessModeEnum.Disabled;

            // Layout for MapViewHOI4 (if needed)
            Callable.From(() =>
            {
                _mapFrame.EnforceLayout();
                var viewportContainer = _mapFrame.CenterViewport;
                var containerRect = viewportContainer.GetGlobalRect();
                GD.Print($"[Teşhis] MapViewHOI4 camera={mapView.Camera.Position}, konteyner={containerRect}, " +
                         $"Stretch={viewportContainer.Stretch}, görünür={viewportContainer.IsVisibleInTree()}");

                // Provide camera to WorldMap compatibility layer
                if (mapView.Camera != null)
                {
                    var wmCompat = WorldMap.Instance;
                    if (wmCompat != null)
                        wmCompat._camera = mapView.Camera;
                }
            }).CallDeferred();
        }
        else
        {
            loadingScreen.UpdateProgress("WorldMapV5 is the active map system", 3);
        }

        loadingScreen.UpdateProgress("Setting up UI panels...", 3);

        // --- Sol panel: ülke bilgi paneli (overlay — HUD altında, genişlik sınırlı) ---
        _infoPanel = new CountryInfoPanel();
        AddChild(_infoPanel); // Game köküne overlay olarak ekle (harita üstünde)

        // X / ESC: panel kapatma isteği → harita seçimini de kaldır
        _infoPanel.CloseRequested += () =>
        {
            GD.Print("[Diag] Game: CloseRequested → WorldMap.select_province(0) + HidePanel");
            _worldMapNode?.Call("select_province", 0);
            _infoPanel.HidePanel();
        };

        // --- M15.1: Küçük ülke kartı (kilitli oyunda tam panel yerine) ---
        _miniCard = new CountryMiniCard();
        AddChild(_miniCard);
        _miniCard.CloseRequested += () =>
        {
            GD.Print("[Diag] Game: MiniCard CloseRequested → WorldMap.select_province(0)");
            _worldMapNode?.Call("select_province", 0);
        };

        // --- Üst bar: HUD (CanvasLayer overlay) ---
        _hud = new GameHud();
        AddChild(_hud);

        // Update WorldMapV5 with actual HUD height for camera vertical clamp
        Callable.From(() =>
        {
            float hudHeight = _hud.TopBarHeight;
            if (_worldMapNode != null)
                _worldMapNode.UpdateHudTopHeight(hudHeight);
        }).CallDeferred();

        // --- M32.4: Mini harita (her zaman görünür, sağ-alt köşe) ---
        _miniMap = new MiniMapPanel();
        AddChild(_miniMap);

        // Signals are already connected in OnMapFrameReady for WorldMapV5
        // MapViewHOI4 signals will be connected if/when it's lazy-loaded

        // --- Diagnostik: --screenshot-test (yalnızca komut satırı) ---
        if (ScreenshotTest.Enabled) SetupScreenshotShot();

        // M13.1: Oyun müziği (prosedürel, döngü).
        AudioSystem.PlayGameMusic();

        // --- Render teşhisi: --mapshot=<yol> ile 30. karede PNG kaydet ve çık ---
        // Kullanım: godot --path . res://Scenes/game.tscn -- --mapshot=C:/g/shot.png
        foreach (var arg in OS.GetCmdlineUserArgs())
            if (arg.StartsWith("--mapshot="))
                SetupMapshot(arg.Substring("--mapshot=".Length), _mapFrame.MapSubViewport, _mapFrame.CenterViewport);

        loadingScreen.UpdateProgress("All systems ready", 4);
        await Task.Delay(500);
        loadingScreen.HideScreen();
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        loadingScreen.QueueFree();

        GD.Print("Game: harita + paneller hazır");

        // Handle --v5-shot screenshot capture
        if (!string.IsNullOrEmpty(_pendingV5ShotName))
        {
            // WorldMapV5 is in MapSubViewport
            var mainViewport = _mapFrame.MapSubViewport;
            var dummyContainer = _mapFrame.CenterViewport;
            SetupV5Shot(_pendingV5ShotName, mainViewport, dummyContainer);
        }
    }

    private void SetupCountrySelectTest(WorldMapV5 mapV5Instance)
    {
        GD.Print("=== Country Selection Test Started (Sync Mode) ===");

        var testCases = new[]
        {
            ("Turkey", 35.0, 39.0),
            ("Indonesia", 120.0, -5.0),
            ("Germany", 10.0, 51.0),
            ("Brazil", -50.0, -15.0),
            ("Egypt", 31.0, 26.0),
            ("Japan", 139.0, 35.0),
            ("Ocean", -100.0, 0.0),
        };

        // Store test state for sync execution in _Process
        mapV5Instance.TestMode = true;
        mapV5Instance.TestCases = testCases;
        mapV5Instance.TestIndex = 0;
        mapV5Instance.TestPhase = 0; // 0=send click, 1=check result, 2=deselect, 3=delay
        mapV5Instance.TestTimer = 0f;

        GD.Print("[Test] Test mode enabled, will run in _Process");
    }

    private void CaptureTestScreenshot(WorldMapV5 mapV5Instance, string testName)
    {
        // Capture screenshot for this test
        var viewport = mapV5Instance.GetViewport();
        var tex = viewport.GetTexture();
        var img = tex.GetImage();
        if (img != null && img.GetWidth() > 100 && img.GetHeight() > 100)
        {
            var dir = DirAccess.Open("user://");
            if (dir != null)
            {
                dir.MakeDirRecursive("test-logs/v5");
            }
            var path = $"user://test-logs/v5/sel_{testName}.png";
            img.SavePng(path);
            GD.Print($"[Test] Screenshot saved: {path}");
        }
    }

    private void OnCountrySelected(string countryId, string countryName)
    {
        if (string.IsNullOrEmpty(countryId))
        {
            GD.Print($"[Game] No country selected");
            OnCountryDeselected();
            return;
        }

        var data = CountryDatabase.GetOrCreate(countryId, "");
        if (data == null)
        {
            GD.PrintErr($"[Game] Country data not found for {countryId}");
            return;
        }

        // M24.1: Yeni oyunda ilk ülke seçimi sonrası karakter oluşturma paneli açılır.
        // Yüklü oyunda karakter zaten kayıtta mevcut → panel açılmaz.
        if (GameManager.IsAvailable && !GameManager.Instance.HasPlayer && _isNewGame)
        {
            GameManager.Instance.PlayerCountryChanged += OnPlayerCountryLockedForCharacter;
        }

        // M15.1: Oyuncu ülkesi kilitlendiyse tam panel YOK — yalnızca küçük kart
        // (ad, bayrak, ilişki, savaş durumu). Seçim aşamasında davranış aynı: tam panel.
        if (GameManager.IsAvailable && GameManager.Instance.IsPlayerCountryLocked)
        {
            _infoPanel.HidePanel();
            _miniCard?.ShowCountry(data, data.Name);
        }
        else
        {
            _miniCard?.HideCard();
            _infoPanel.ShowCountry(data, data.Name);
        }
        // Alt çubuğa da seçimi yaz
        _hud?.OnCountrySelected(data.Name);
    }

    private void OnCountryHovered(string countryId, string countryName)
    {
        // Hover handling - could show tooltip in HUD
        // _hud?.OnCountryHovered(countryId, countryName);
    }

    private void OnCountryDeselected()
    {
        GD.Print("[Diag] Game: CountryDeselected → HidePanel");
        _infoPanel.HidePanel();
        _miniCard?.HideCard();
        _hud?.OnCountryDeselected();
    }

    private void OnWaterBodySelected(string waterBodyId, string waterBodyName)
    {
        GD.Print($"[Game] Water body selected: {waterBodyName} ({waterBodyId})");
        // Could show water body info panel in future
    }

    private void OnWaterBodyDeselected()
    {
        GD.Print("[Game] Water body deselected");
    }

    // M24.1: SetPlayerCountry kilidi açıklandıktan sonra karakter panelsini aç (yeni oyun).
    private void OnPlayerCountryLockedForCharacter(string countryId)
    {
        if (GameManager.IsAvailable && GameManager.Instance.IsPlayerCountryLocked && !GameManager.Instance.HasCharacter)
        {
            GameManager.Instance.PlayerCountryChanged -= OnPlayerCountryLockedForCharacter;
            // M24.3: Başlangıç yolu seçimi (Sandbox / Career) önce karakter paneline gelmeden önce.
            ShowStartPathChoice();
        }
    }

    // M24.3: Başlangıç yolu seçimi — Sandbox (doğrudan lider) veya Career (kariyer yolu, M25).
    // Her iki yol da karakter oluşturma panele kadar gider; sadece GameManager.PlayerStartPath farklıdır.
    private void ShowStartPathChoice()
    {
        var choice = new Control { MouseFilter = Control.MouseFilterEnum.Stop };
        choice.SetAnchorsPreset(Control.LayoutPreset.FullRect);

        var backdrop = new ColorRect { Color = new Color(0, 0, 0, 0.5f) };
        backdrop.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        backdrop.MouseFilter = Control.MouseFilterEnum.Stop;
        choice.AddChild(backdrop);

        var panel = new PanelContainer { CustomMinimumSize = new Vector2(600, 320), MouseFilter = Control.MouseFilterEnum.Stop };
        panel.SetAnchorsPreset(Control.LayoutPreset.Center);
        UITheme.ApplyTheme(panel);
        choice.AddChild(panel);

        var vbox = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        vbox.AddThemeConstantOverride("separation", 16);
        vbox.AddThemeConstantOverride("margin_top", 24);
        vbox.AddThemeConstantOverride("margin_bottom", 24);
        vbox.AddThemeConstantOverride("margin_left", 32);
        vbox.AddThemeConstantOverride("margin_right", 32);
        panel.AddChild(vbox);

        var title = new Label { Text = "STARTING PATH", HorizontalAlignment = HorizontalAlignment.Center };
        title.AddThemeFontSizeOverride("font_size", 22);
        vbox.AddChild(title);

        var btnSandbox = new Button { Text = "Start as Leader (Sandbox)", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        btnSandbox.Pressed += () =>
        {
            GameManager.Instance.SetStartPath(GameManager.StartPath.Sandbox);
            choice.QueueFree();
            CharacterCreationPanel.OpenUnder(this, OnCharacterConfirmed);
        };
        UITheme.AddHoverScale(btnSandbox);
        vbox.AddChild(btnSandbox);

        var btnCareer = new Button { Text = "Start Career Path", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        btnCareer.Pressed += () =>
        {
            GameManager.Instance.SetStartPath(GameManager.StartPath.Career);
            choice.QueueFree();
            CharacterCreationPanel.OpenUnder(this, OnCharacterConfirmed);
        };
        UITheme.AddHoverScale(btnCareer);
        vbox.AddChild(btnCareer);

        AddChild(choice);
    }

    private void OnCharacterConfirmed(Character character)
    {
        GameManager.Instance.SetCharacter(character);
        GD.Print($"[Game] Karakter onaylandı ve oyuncu olarak ayarlandı: {character.FullName}");

        // M36.2: İlk açılış rehberini göster (daha önce görülmediyse).
        if (!SettingsSystem.TutorialSeen)
            TutorialPanel.OpenUnder(this);
    }

    private void OnDayChangedForDebug(long totalDays)
    {
        if (totalDays <= 10)
            GD.Print($"[TICK] Gün {totalDays} — {GameManager.Instance.GetDateText()}");
        else if (GameManager.IsAvailable)
            GameManager.Instance.DayChanged -= OnDayChangedForDebug; // log spam'i kes
    }

    // Diagnostik (yalnızca --screenshot-test): hedef sahne/panel açılır, kareler
    // işlendikten sonra PNG kaydedilir ve süreç kapanır. Normal oyun bu yolu kullanmaz.
    private void SetupScreenshotShot()
    {
        switch (ScreenshotTest.Target)
        {
            case ScreenshotTest.ShotTarget.CharacterCreation:
                CharacterCreationPanel.OpenUnder(this, OnCharacterConfirmed);
                break;
            case ScreenshotTest.ShotTarget.StartPath:
                ShowStartPathChoice();
                break;
            case ScreenshotTest.ShotTarget.Cabinet:
                CabinetPanel.OpenUnder(this);
                break;
            case ScreenshotTest.ShotTarget.Statistics:
                StatisticsPanel.OpenUnder(this);
                break;
            case ScreenshotTest.ShotTarget.Election:
                ElectionPanel.OpenUnder(this);
                break;
            case ScreenshotTest.ShotTarget.Organizations:
                OrganizationPanel.OpenUnder(this);
                break;
            case ScreenshotTest.ShotTarget.DecisionPanel:
                DecisionPanel.OpenUnder(this);
                break;
        }

        int frame = 0;
        GetTree().ProcessFrame += () =>
        {
            frame++;
            if (frame < 60) return; // harita + panel açılış animasyonu kadar bekle
            try
            {
                var img = GetViewport().GetTexture().GetImage();
                var rel = ScreenshotTest.OutputPath();
                var abs = System.IO.Path.Combine(ProjectSettings.GlobalizePath("res://test-logs/screens"),
                                                 System.IO.Path.GetFileName(rel));
                var dir = System.IO.Path.GetDirectoryName(abs);
                if (!System.IO.Directory.Exists(dir)) System.IO.Directory.CreateDirectory(dir);
                img.SavePng(abs);
                GD.Print($"[ScreenshotTest] KAYDEDİLDİ: {rel} ({img.GetWidth()}x{img.GetHeight()})");
                GD.Print($"[ScreenshotTest] SONUÇ: PASS ✓");
            }
            catch (System.Exception e)
            {
                GD.PrintErr($"[ScreenshotTest] HATA: {e.Message}");
                GD.Print($"[ScreenshotTest] SONUÇ: FAIL ✗");
            }
            GetTree().Quit(0);
        };
    }

    // 30. karede SubViewport + ana pencere görüntüsünü PNG olarak kaydet.
    // İkisini karşılaştırınca sorun nerede anlaşılır:
    //  - SubViewport'ta harita var, pencerede gri → konteyner compositing sorunu
    //  - İkisi de gri → SubViewport içi (kamera/ülke) sorunu
    private void SetupMapshot(string basePath, SubViewport subViewport, SubViewportContainer container)
    {
        // Set explicit size for headless mode
        subViewport.Size = new Vector2I(1152, 648);

        int frame = 0;
        var tree = GetTree();
        tree.ProcessFrame += () =>
        {
            frame++;
            // Wait longer for layout to settle in headless mode
            if (frame < 60) return;

            var containerRect = container.GetGlobalRect();
            GD.Print($"[Mapshot] Kare {frame}: SubViewport={subViewport.Size}, konteyner={containerRect}");

            try
            {
                var sub = subViewport.GetTexture().GetImage();
                if (sub != null && sub.GetWidth() > 64 && sub.GetHeight() > 64)
                {
                    sub.SavePng(basePath + "_sub.png");
                    GD.Print($"[Mapshot] SubViewport: {basePath}_sub.png ({sub.GetWidth()}x{sub.GetHeight()})");

                    var win = GetViewport().GetTexture().GetImage();
                    win.SavePng(basePath + "_win.png");
                    GD.Print($"[Mapshot] Pencere: {basePath}_win.png ({win.GetWidth()}x{win.GetHeight()})");
                }
                else
                {
                    GD.PrintErr($"[Mapshot] SubViewport still too small: {sub?.GetWidth()}x{sub?.GetHeight()}, waiting...");
                    return; // Keep waiting
                }
            }
            catch (System.Exception e)
            {
                GD.PrintErr($"[Mapshot] HATA: {e.Message}");
            }
            tree.Quit();
        };
    }

    // WorldMapV5 test modu: --v5-shot=<name> ile ekran görüntüsü al ve çık
    // Pencere modunda çalışır (headless'ta SubViewport 64x64 dummy verir)
    // Pencere boyutunu kodla ayarlar, FramePostDraw bekler, test-logs/v5/ altına kaydeder
    private void SetupV5Shot(string shotName, Viewport viewport, Node dummyContainer)
    {
        // Ensure test-logs/v5 directory exists
        var dir = DirAccess.Open("user://");
        if (dir != null)
        {
            dir.MakeDirRecursive("test-logs/v5");
        }

        int frame = 0;
        int captureFrame = -1;
        var tree = GetTree();
        GD.Print($"[V5Shot] Starting screenshot capture for {shotName}");
        tree.ProcessFrame += () =>
        {
            frame++;
            GD.Print($"[V5Shot] ProcessFrame {frame}");
            // Wait for layout and initial render (at least 15 frames)
            if (frame < 15) return;

            // Schedule capture for next frame (after FramePostDraw)
            if (captureFrame == -1)
            {
                captureFrame = frame + 1;
                GD.Print($"[V5Shot] Scheduled capture for frame {captureFrame}");
                return;
            }

            // Capture on the scheduled frame
            if (frame == captureFrame)
            {
                GD.Print($"[V5Shot] Capturing screenshot at frame {frame}");
                try
                {
                    var viewport = GetViewport();
                    GD.Print($"[V5Shot] Viewport: {viewport}");
                    var tex = viewport.GetTexture();
                    GD.Print($"[V5Shot] Texture: {tex}");
                    var img = tex.GetImage();
                    GD.Print($"[V5Shot] Image: {img}");

                    if (img != null && img.GetWidth() > 100 && img.GetHeight() > 100)
                    {
                        var path = $"user://test-logs/v5/{shotName}.png";
                        var absPath = ProjectSettings.GlobalizePath(path);
                        img.SavePng(path);
                        GD.Print($"[V5Shot] Saved: {path} -> {absPath} ({img.GetWidth()}x{img.GetHeight()})");
                        GD.Print($"[V5Shot] SONUÇ: PASS ✓");

                        // Also log camera state if MapViewHOI4
                        if (_worldMap is MapViewHOI4 mvh4)
                        {
                            mvh4.LogCameraState(shotName);
                        }
                    }
                    else
                    {
                        GD.PrintErr($"[V5Shot] Image too small: {img?.GetWidth()}x{img?.GetHeight()}");
                        GD.Print($"[V5Shot] SONUÇ: FAIL ✗");
                    }
                }
                catch (System.Exception e)
                {
                    GD.PrintErr($"[V5Shot] ERROR: {e.Message}");
                    GD.Print($"[V5Shot] SONUÇ: FAIL ✗");
                }

                tree.Quit();
            }
        };
    }
}

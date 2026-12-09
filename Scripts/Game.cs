using Godot;
using System;
using System.Linq;
using System.Threading.Tasks;
using System.Collections.Generic;

// Oyun sahnesinin kökü: world_map.gd (3D Node3D) + HUD + CountryInfoPanel + MiniMapPanel
public partial class Game : Control
{
	private Node3D _worldMap; // world_map.gd instance
	private CountryInfoPanel _infoPanel;
	private CountryMiniCard _miniCard; // M15.1: kilitli oyundaki küçük ülke kartı
	private GameHud _hud;
	private MiniMapPanel _miniMap; // M32.4: sağ-alt köşede mini harita
	private bool _isNewGame; // M24.1: yeni oyun mu yoksa yükleme mi?

	public const int HudHeight = 64; // HUD yüksekliği (görsel ölçüm) — info panel bundan sonra başlar

	public override void _Ready()
	{
		GD.Print("[Game] _Ready() started!");

		// Check for dev screenshot flags: --shot-out=/path --shot-after=N --cam=lat,lon,zoom
		// Use GetCmdlineUserArgs() which returns user args (after -- separator)
		var args = OS.GetCmdlineUserArgs();
		var shotOutIdx = System.Array.FindIndex(args, a => a.StartsWith("--shot-out="));
		var shotAfterIdx = System.Array.FindIndex(args, a => a.StartsWith("--shot-after="));
		var camIdx = System.Array.FindIndex(args, a => a.StartsWith("--cam="));

		if (shotOutIdx >= 0 || shotAfterIdx >= 0 || camIdx >= 0)
		{
			GD.Print("[Game] Dev screenshot mode detected - fast path initialization");
			InitializeForScreenshot(args, shotOutIdx, shotAfterIdx, camIdx);
			return;
		}

		// Check for --v5-shot flag for automated screenshot capture (legacy, ignore)
		GD.Print($"[Game] User args: [{string.Join(", ", args)}]");

		// M12: Ana menüden LOAD seçildiyse — pending slot'u yükle.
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

		// İlk 10 günün tick'ini logla (test/doğrulama amaçlı)
		GameManager.Instance.DayChanged += OnDayChangedForDebug;

		// M-Flags: bayrak raporu — PNG bulunan / yedek kullanan ülkeler (bir kez)
		FlagLibrary.LogReportOnce();

		// ÖNEMLI: Game root Control'un MouseFilter'ını Ignore yap ki world_map._unhandled_input
		// fare olaylarını alabilsin. Aksi halde root Control (MouseFilter.Stop varsayılan)
		// tüm tıklamaları tüketir ve harita tıklanamaz.
		MouseFilter = Control.MouseFilterEnum.Ignore;

		// Create world_map (3D Node3D) as the main map
		_worldMap = GD.Load<PackedScene>("res://world_map/world_map.tscn").Instantiate<Node3D>();
		_worldMap.Name = "WorldMap";
		AddChild(_worldMap);

		// Connect signals from world_map
		_worldMap.Connect("province_selected", new Callable(this, nameof(OnProvinceSelected)));
		_worldMap.Connect("province_hovered", new Callable(this, nameof(OnProvinceHovered)));
		_worldMap.Connect("province_owner_changed", new Callable(this, nameof(OnProvinceOwnerChanged)));
		// map_ready signal → create UI panels (CountryInfoPanel, HUD, MiniMap, etc.)
		_worldMap.Connect("map_ready", new Callable(this, nameof(OnMapReady)));

		GD.Print("Game: hazır");
	}

	public override void _ExitTree()
	{
		if (!GameManager.IsAvailable) return;
		GameManager.Instance.DayChanged -= OnDayChangedForDebug;
	}

	public override void _UnhandledInput(InputEvent @event)
	{
		// F11 for screenshot (no map toggle anymore)
		if (@event is InputEventKey keyEvent && keyEvent.Pressed && !keyEvent.Echo)
		{
			if (keyEvent.Keycode == Key.F11)
			{
				RequestScreenshot("manual_f11");
			}
		}
	}

	private async void OnProvinceSelected(int provinceId)
	{
		GD.Print($"[Game] Province selected: {provinceId}");

		if (provinceId == 0)
		{
			OnProvinceDeselected();
			return;
		}

		var province = _worldMap.Call("get_province", provinceId).AsGodotDictionary();
		if (province.Count == 0)
		{
			GD.PrintErr($"[Game] Province data not found for {provinceId}");
			OnProvinceDeselected();
			return;
		}

		var ownerId = (int)province["owner"];
		var country = _worldMap.Call("get_country", ownerId).AsGodotDictionary();
		string countryName = country.Count > 0 ? (string)country["name"] : "?";
		string countryId = country.Count > 0 ? (string)country["id"] : "";

		// Create CountryData from world_map dictionary
		var countryData = new CountryData
		{
			Id = countryId,
			Name = countryName
		};

		// M24.1: Yeni oyunda ilk ülke seçimi sonrası karakter oluşturma paneli açılır.
		if (GameManager.IsAvailable && !GameManager.Instance.HasPlayer && _isNewGame)
		{
			GameManager.Instance.PlayerCountryChanged += OnPlayerCountryLockedForCharacter;
		}

		// M15.1: Oyuncu ülkesi kilitlendiyse tam panel YOK — yalnızca küçük kart
		if (GameManager.IsAvailable && GameManager.Instance.IsPlayerCountryLocked)
		{
			_infoPanel.HidePanel();
			_miniCard?.ShowCountry(countryData, countryName);
		}
		else
		{
			_miniCard?.HideCard();
			_infoPanel.ShowCountry(countryData, countryName);
		}
		// Alt çubuğa da seçimi yaz
		_hud?.OnCountrySelected(countryName);
	}

	private void OnProvinceHovered(int provinceId)
	{
		if (provinceId == 0)
		{
			// Clear hover
			return;
		}
		var province = _worldMap.Call("get_province", provinceId).AsGodotDictionary();
		if (province.Count == 0) return;
		var ownerId = (int)province["owner"];
		var country = _worldMap.Call("get_country", ownerId).AsGodotDictionary();
		string countryName = country.Count > 0 ? (string)country["name"] : "?";
		// Hover handling - could show tooltip in HUD
	}

	private void OnProvinceOwnerChanged(int provinceId, int countryId)
	{
		GD.Print($"[Game] Province owner changed: {provinceId} -> {countryId}");
		// Update mini map etc.
		_miniMap?.UpdateMap();
	}

	private void OnProvinceDeselected()
	{
		GD.Print("[Diag] Game: ProvinceDeselected → HidePanel");
		_infoPanel.HidePanel();
		_miniCard?.HideCard();
		_hud?.OnCountryDeselected();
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

	private void RequestScreenshot(string shotName)
	{
		GD.Print($"[Game] Screenshot requested: {shotName}");
	}

	// Called after world_map is ready (map_ready signal)
	private async void OnMapReady()
	{
		GD.Print("[Game] OnMapReady() STARTED!");

		// Show loading screen while initializing UI
		var loadingScreen = new LoadingScreen();
		AddChild(loadingScreen);
		loadingScreen.Show(4);

		loadingScreen.UpdateProgress("Setting up UI panels...", 1);

		// --- Sol panel: ülke bilgi paneli (overlay — HUD altında, genişlik sınırlı) ---
		_infoPanel = new CountryInfoPanel();
		AddChild(_infoPanel); // Game köküne overlay olarak ekle (harita üstünde)

		// X / ESC: panel kapatma isteği → harita seçimini de kaldır
		_infoPanel.CloseRequested += () =>
		{
			GD.Print("[Diag] Game: CloseRequested → WorldMap.select_province(0) + HidePanel");
			_worldMap.Call("select_province", 0);
			_infoPanel.HidePanel();
		};

		// --- M15.1: Küçük ülke kartı (kilitli oyunda tam panel yerine) ---
		_miniCard = new CountryMiniCard();
		AddChild(_miniCard);
		_miniCard.CloseRequested += () =>
		{
			GD.Print("[Diag] Game: MiniCard CloseRequested → WorldMap.select_province(0)");
			_worldMap.Call("select_province", 0);
		};

		// --- Üst bar: HUD (CanvasLayer overlay) ---
		_hud = new GameHud();
		AddChild(_hud);

		// --- M32.4: Mini harita (her zaman görünür, sağ-alt köşe) ---
		_miniMap = new MiniMapPanel();
		AddChild(_miniMap);
		_miniMap.SetWorldMap(_worldMap);

		// --- Diagnostik: --screenshot-test (yalnızca komut satırı) ---
		if (ScreenshotTest.Enabled) SetupScreenshotShot();

		// M13.1: Oyun müziği (prosedürel, döngü).
		AudioSystem.PlayGameMusic();

		loadingScreen.UpdateProgress("All systems ready", 4);
		await Task.Delay(500);
		loadingScreen.HideScreen();
		await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
		loadingScreen.QueueFree();

		GD.Print("Game: harita + paneller hazır");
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

	private async void InitializeForScreenshot(string[] args, int shotOutIdx, int shotAfterIdx, int camIdx)
	{
		GD.Print("[Game] Initializing for screenshot capture...");

		string shotOutDir = "/tmp/shots";
		double shotAfterSeconds = 8.0;
		Vector3 camTargetLatLonZoom = new Vector3(0, 0, 1);
		bool shotBordersOn = true;

		if (shotOutIdx >= 0)
			shotOutDir = args[shotOutIdx].Substring("--shot-out=".Length);
		if (shotAfterIdx >= 0)
			double.TryParse(args[shotAfterIdx].Substring("--shot-after=".Length), out shotAfterSeconds);
		if (camIdx >= 0)
		{
			var parts = args[camIdx].Substring("--cam=".Length).Split(',');
			if (parts.Length >= 3 &&
				double.TryParse(parts[0], out var lat) &&
				double.TryParse(parts[1], out var lon) &&
				double.TryParse(parts[2], out var zoom))
			{
				camTargetLatLonZoom = new Vector3((float)lat, (float)lon, (float)zoom);
			}
		}
		// Check for borders flag
		var bordersIdx = System.Array.FindIndex(args, a => a.StartsWith("--shot-borders="));
		if (bordersIdx >= 0)
		{
			var val = args[bordersIdx].Substring("--shot-borders=".Length).ToLower();
			shotBordersOn = val != "off" && val != "false" && val != "0";
		}

		// Ensure output directory exists
		DirAccess.MakeDirRecursiveAbsolute(shotOutDir);

		// Create world_map (3D Node3D) as the main map - minimal init
		_worldMap = GD.Load<PackedScene>("res://world_map/world_map.tscn").Instantiate<Node3D>();
		_worldMap.Name = "WorldMap";
		AddChild(_worldMap);

		// Wait for world_map to signal it's ready (map_ready signal)
		var mapReadyTcs = new System.Threading.Tasks.TaskCompletionSource<bool>();
		Callable mapReadyCallable = new Callable(this, nameof(OnMapReadyForScreenshot));
		_worldMap.Connect("map_ready", mapReadyCallable);

		// Store the camera target for the callback
		_screenshotCamTarget = camTargetLatLonZoom;
		_screenshotShotAfterSeconds = shotAfterSeconds;
		_screenshotShotOutDir = shotOutDir;
		_screenshotTcs = mapReadyTcs;
		_screenshotBordersOn = shotBordersOn;

		// Wait for map_ready signal
		await mapReadyTcs.Task;

		// Clean up
		_worldMap.Disconnect("map_ready", mapReadyCallable);
	}

	private Vector3 _screenshotCamTarget;
	private double _screenshotShotAfterSeconds;
	private string _screenshotShotOutDir;
	private System.Threading.Tasks.TaskCompletionSource<bool> _screenshotTcs;
	private bool _screenshotBordersOn = true;

	private void OnMapReadyForScreenshot()
	{
		GD.Print("[Game] map_ready received for screenshot, positioning camera...");

		// Position camera at target lat/lon
		PositionCameraAtLatLon(_worldMap, _screenshotCamTarget.X, _screenshotCamTarget.Y, _screenshotCamTarget.Z);

		// Toggle borders if requested
		if (!_screenshotBordersOn && _worldMap != null)
		{
			_worldMap.Call("_toggle_borders_for_screenshot");
		}

		// Wait for shot-after delay + frames for rendering
		GetTree().CreateTimer(_screenshotShotAfterSeconds).Timeout += OnScreenshotTimerTimeout;
	}

	private void TakeScreenshotAndQuit()
	{
		// Take screenshot - in headless mode, we need to render the viewport first
		var viewport = GetViewport();

		// Try to get the render target texture
		var texture = viewport.GetTexture();
		Image img = null;

		if (texture != null)
		{
			img = texture.GetImage();
		}

		// If texture is null or image is empty, wait more frames
		if (img == null || img.IsEmpty())
		{
			GD.PrintErr("[Game] Viewport texture not ready!");
			GetTree().Quit();
			return;
		}

		var timeStr = DateTime.Now.ToString("yyyyMMdd_HHmmss");
		var camLat = _screenshotCamTarget.X;
		var camLon = _screenshotCamTarget.Y;
		var locName = GetLocationName(camLat, camLon);
		var filename = $"{timeStr}_{locName}_lat{camLat:F2}_lon{camLon:F2}_zoom{_screenshotCamTarget.Z:F2}.png";
		var filepath = System.IO.Path.Combine(_screenshotShotOutDir, filename);

		var error = img.SavePng(filepath);
		if (error == Error.Ok)
		{
			GD.Print($"[Game] Screenshot saved: {filepath}");
		}
		else
		{
			GD.PrintErr($"[Game] Failed to save screenshot: {error}");
		}

		GetTree().Quit();
	}

	private async void OnScreenshotTimerTimeout()
	{
		// Wait multiple frames for rendering to complete (headless needs more time)
		GD.Print("[Game] Waiting for render frames...");
		for (int i = 0; i < 15; i++)
		{
			await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
			GD.Print($"[Game] Render frame {i + 1}/15");
		}
		TakeScreenshotAndQuit();
	}

	private void PositionCameraAtLatLon(Node3D worldMap, float lat, float lon, float zoom)
	{
		// WorldMap has a Camera3D child - find it
		var camera = worldMap.GetNodeOrNull<Camera3D>("Camera3D") ?? worldMap.GetNodeOrNull<Camera3D>("../Camera3D");
		if (camera == null)
		{
			// Try to find camera in the scene tree
			camera = GetViewport().GetCamera3D();
		}

		if (camera == null)
		{
			GD.PrintErr("[Game] Camera3D not found for screenshot!");
			return;
		}

		// Convert lat/lon to world position using WorldMap's coordinate system
		// world_map.gd uses: X = longitude, Z = latitude (in world units)
		// units_per_degree = 0.6, world_size = (216, 108)
		const float unitsPerDegree = 0.6f;

		float worldX = lon * unitsPerDegree;
		float worldZ = -lat * unitsPerDegree; // Negative because lat: North=+, world Z: North=-

		// Camera distance based on zoom (zoom 1.0 = default distance ~90)
		float baseDistance = 90.0f;
		float distance = baseDistance / zoom;

		// Position camera above the point
		camera.GlobalPosition = new Vector3(worldX, distance, worldZ);

		// Handle pole case: at lat=90 or -90, look vector is parallel to up vector
		// Use a different up vector to avoid colinear error
		Vector3 upVector = Vector3.Up;
		if (Math.Abs(lat) > 89.0f)
		{
			// Near poles, use a different up vector (e.g., along X axis)
			upVector = new Vector3(1, 0, 0);
		}

		camera.LookAt(new Vector3(worldX, 0, worldZ), upVector);

		GD.Print($"[Game] Camera positioned at world=({worldX:F1}, {distance:F1}, {worldZ:F1}) for lat={lat}, lon={lon}, zoom={zoom}");
	}

	private string GetLocationName(float lat, float lon)
	{
		// Known test locations
		if (lat > 80) return "north_pole";
		if (lat < -80) return "south_pole";
		if (Math.Abs(lat) < 5 && lon > 10 && lon < 50) return "equator_africa";
		if (lat > -25 && lat < -10 && lon > 40 && lon < 55) return "madagascar";
		if (lat > 35 && lat < 45 && lon > 25 && lon < 45) return "turkey";
		if (lat > -20 && lat < -10 && lon > -60 && lon < -40) return "brazil";
		return $"lat{lat:F0}_lon{lon:F0}";
	}
}

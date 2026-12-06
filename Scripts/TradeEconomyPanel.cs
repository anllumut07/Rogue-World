using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

/// <summary>
/// M61.5: Ticaret & Ekonomi Paneli — Trade Routes, Commodities, Central Bank & IMF
/// Uses GameTheme + reusable UI components (GamePanel, ProgressBar, Chip, EmptyState, TooltipBuilder).
/// Preserves: backdrop blocking map input, ESC to close, search filter, category tabs.
/// Test properties preserved for --trade-economy-panel-test compatibility.
/// </summary>
public partial class TradeEconomyPanel : GamePanel
{
    public static bool IsOpen { get; private set; } = false;

    // UI Components
    private TabBar _tabBar;
    private VBoxContainer _corridorList;
    private VBoxContainer _agreementList;
    private VBoxContainer _commodityList;
    private VBoxContainer _bankList;
    private EmptyState _emptyCorridors;
    private EmptyState _emptyAgreements;
    private EmptyState _emptyCommodities;
    private EmptyState _emptyBanks;
    private Label _headerLabel;
    private Label _summaryLabel;

    // Search/Filter
    private SearchBox _searchBox;
    private OptionButton _filterOption;

    // Tabs
    public enum PanelTab { Corridors, Agreements, Commodities, CentralBank }
    private PanelTab _currentTab = PanelTab.Corridors;

    // Test / UI inspection accessors
    public int CorridorRowCount
    {
        get
        {
            if (_corridorList == null) return 0;
            int count = 0;
            foreach (var child in _corridorList.GetChildren())
                if (child != _emptyCorridors && child is HBoxContainer) count++;
            return count;
        }
    }

    public int AgreementRowCount
    {
        get
        {
            if (_agreementList == null) return 0;
            int count = 0;
            foreach (var child in _agreementList.GetChildren())
                if (child != _emptyAgreements && child is HBoxContainer) count++;
            return count;
        }
    }

    public int CommodityRowCount
    {
        get
        {
            if (_commodityList == null) return 0;
            int count = 0;
            foreach (var child in _commodityList.GetChildren())
                if (child != _emptyCommodities && child is HBoxContainer) count++;
            return count;
        }
    }

    public int BankRowCount
    {
        get
        {
            if (_bankList == null) return 0;
            int count = 0;
            foreach (var child in _bankList.GetChildren())
                if (child != _emptyBanks && child is HBoxContainer) count++;
            return count;
        }
    }

    public string SummaryText => _summaryLabel?.Text ?? "";
    public new bool CloseRequested { get; private set; }

    public static void OpenUnder(Node parent)
    {
        if (IsOpen) return;
        if (parent == null) return;

        var gm = GameManager.Instance;
        if (gm == null || !gm.HasPlayer) return;

        GD.Print($"[TradeEconomyPanel] Açılıyor — ülke={gm.PlayerCountryId}, koridor={TradeRouteSystem.Corridors.Count}, emtia={CommodityMarketSystem.Commodities.Count}");

        var panel = new TradeEconomyPanel();
        parent.AddChild(panel);
    }

    public override void _Ready()
    {
        Title = "TRADE & ECONOMY";
        MinSize = new Vector2(1080, 600);
        MaxSize = new Vector2(1152, 648);
        Draggable = false;
        Closable = true;
        Modal = true;
        AutoCenter = true;

        base._Ready();

        ProcessMode = ProcessModeEnum.Always;
        BuildUi();
        RefreshAll();
        IsOpen = true;

        GD.Print("TradeEconomyPanel: hazır (M61.5)");
    }

    public override void _ExitTree()
    {
        IsOpen = false;
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (e is InputEventKey key && key.Pressed && !key.Echo && key.Keycode == Key.Escape)
        {
            GetViewport().SetInputAsHandled();
            CloseRequested = true;
            Close();
        }
    }

    private void BuildUi()
    {
        var content = ContentContainer;
        content.AddThemeConstantOverride("separation", GameTheme.SpaceM);

        // Header
        var header = new HBoxContainer();
        header.AddThemeConstantOverride("separation", GameTheme.SpaceM);
        content.AddChild(header);

        var title = new Label { Text = "TRADE & ECONOMY" };
        title.AddThemeFontSizeOverride("font_size", GameTheme.FontSizeXLarge);
        title.AddThemeColorOverride("font_color", GameTheme.GoldBright);
        header.AddChild(title);

        _headerLabel = new Label { Text = "" };
        _headerLabel.AddThemeFontSizeOverride("font_size", GameTheme.FontSizeNormal);
        _headerLabel.AddThemeColorOverride("font_color", GameTheme.TextMuted);
        _headerLabel.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _headerLabel.HorizontalAlignment = HorizontalAlignment.Right;
        header.AddChild(_headerLabel);

        var closeBtn = new Button
        {
            Text = "CLOSE",
            FocusMode = Control.FocusModeEnum.None,
            CustomMinimumSize = new Vector2(96, 34)
        };
        closeBtn.Pressed += Close;
        GameTheme.StyleButton(closeBtn);
        header.AddChild(closeBtn);

        content.AddChild(new HSeparator());

        // Summary
        _summaryLabel = new Label { Text = "" };
        _summaryLabel.AddThemeFontSizeOverride("font_size", GameTheme.FontSizeMedium);
        _summaryLabel.AddThemeColorOverride("font_color", GameTheme.Gold);
        content.AddChild(_summaryLabel);

        // Tabs (using TabBar component)
        _tabBar = new TabBar
        {
            TabIds = new[] { "corridors", "agreements", "commodities", "centralbank" },
            TabLabels = new[] { "CORRIDORS", "AGREEMENTS", "COMMODITIES", "CENTRAL BANK" },
            SelectedIndex = (int)_currentTab,
            AllowDeselect = false
        };
        _tabBar.TabChanged += OnTabChanged;
        content.AddChild(_tabBar);

        content.AddChild(new HSeparator());

        // Filter/Search row
        var filterRow = new HBoxContainer();
        filterRow.AddThemeConstantOverride("separation", GameTheme.SpaceM);
        content.AddChild(filterRow);

        var filterLbl = new Label { Text = "FILTER:" };
        filterLbl.AddThemeFontSizeOverride("font_size", GameTheme.FontSizeSmall);
        filterLbl.AddThemeColorOverride("font_color", GameTheme.TextMuted);
        filterRow.AddChild(filterLbl);

        _filterOption = new OptionButton
        {
            CustomMinimumSize = new Vector2(180, 30),
            TooltipText = "Filter by status/type"
        };
        _filterOption.AddItem("ALL");
        _filterOption.AddItem("OPEN");
        _filterOption.AddItem("THREATENED");
        _filterOption.AddItem("BLOCKED");
        _filterOption.AddItem("DISRUPTED");
        _filterOption.ItemSelected += OnFilterChanged;
        filterRow.AddChild(_filterOption);

        _searchBox = new SearchBox
        {
            PlaceholderText = "Search corridors, agreements, commodities...",
            CustomMinimumSize = new Vector2(300, 30),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        _searchBox.TextChanged += OnSearchChanged;
        filterRow.AddChild(_searchBox);

        content.AddChild(new HSeparator());

        // Tab Content Container
        var tabContent = new VBoxContainer
        {
            SizeFlagsVertical = Control.SizeFlags.ExpandFill
        };
        content.AddChild(tabContent);

        // --- Tab 0: CORRIDORS ---
        var corridorsContainer = new VBoxContainer();
        tabContent.AddChild(corridorsContainer);

        var corrScroll = new ScrollContainer
        {
            CustomMinimumSize = new Vector2(0, 300),
            SizeFlagsVertical = Control.SizeFlags.ExpandFill
        };
        corridorsContainer.AddChild(corrScroll);

        _corridorList = new VBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        _corridorList.AddThemeConstantOverride("separation", GameTheme.SpaceXS);
        corrScroll.AddChild(_corridorList);

        _emptyCorridors = EmptyState.CreateGeneric("No Trade Corridors", "Corridor data not available.");
        _emptyCorridors.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
        _emptyCorridors.Visible = false;
        _corridorList.AddChild(_emptyCorridors);

        // --- Tab 1: AGREEMENTS ---
        var agreementsContainer = new VBoxContainer();
        tabContent.AddChild(agreementsContainer);

        var agrScroll = new ScrollContainer
        {
            CustomMinimumSize = new Vector2(0, 300),
            SizeFlagsVertical = Control.SizeFlags.ExpandFill
        };
        agreementsContainer.AddChild(agrScroll);

        _agreementList = new VBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        _agreementList.AddThemeConstantOverride("separation", GameTheme.SpaceXS);
        agrScroll.AddChild(_agreementList);

        _emptyAgreements = EmptyState.CreateGeneric("No Trade Agreements", "No bilateral trade agreements active.");
        _emptyAgreements.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
        _emptyAgreements.Visible = false;
        _agreementList.AddChild(_emptyAgreements);

        // --- Tab 2: COMMODITIES ---
        var commoditiesContainer = new VBoxContainer();
        tabContent.AddChild(commoditiesContainer);

        var commScroll = new ScrollContainer
        {
            CustomMinimumSize = new Vector2(0, 300),
            SizeFlagsVertical = Control.SizeFlags.ExpandFill
        };
        commoditiesContainer.AddChild(commScroll);

        _commodityList = new VBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        _commodityList.AddThemeConstantOverride("separation", GameTheme.SpaceXS);
        commScroll.AddChild(_commodityList);

        _emptyCommodities = EmptyState.CreateGeneric("No Commodities", "Commodity market data not available.");
        _emptyCommodities.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
        _emptyCommodities.Visible = false;
        _commodityList.AddChild(_emptyCommodities);

        // --- Tab 3: CENTRAL BANK ---
        var banksContainer = new VBoxContainer();
        tabContent.AddChild(banksContainer);

        var bankScroll = new ScrollContainer
        {
            CustomMinimumSize = new Vector2(0, 300),
            SizeFlagsVertical = Control.SizeFlags.ExpandFill
        };
        banksContainer.AddChild(bankScroll);

        _bankList = new VBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        _bankList.AddThemeConstantOverride("separation", GameTheme.SpaceXS);
        bankScroll.AddChild(_bankList);

        _emptyBanks = EmptyState.CreateGeneric("No Central Bank Data", "Central bank / IMF data not available.");
        _emptyBanks.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
        _emptyBanks.Visible = false;
        _bankList.AddChild(_emptyBanks);

        // Store references to tab containers for switching
        _tabContainers = new[] { corridorsContainer, agreementsContainer, commoditiesContainer, banksContainer };
        SwitchTab(_currentTab);
    }

    private VBoxContainer[] _tabContainers;

    private void OnTabChanged(string tabId, int tabIndex)
    {
        _currentTab = (PanelTab)tabIndex;
        SwitchTab(_currentTab);
        RefreshAll();
    }

    private void SwitchTab(PanelTab tab)
    {
        for (int i = 0; i < _tabContainers.Length; i++)
        {
            _tabContainers[i].Visible = (i == (int)tab);
        }
    }

    private void OnFilterChanged(long index)
    {
        RefreshAll();
    }

    private void OnSearchChanged(string text)
    {
        RefreshAll();
    }

    private void RefreshAll()
    {
        RefreshHeader();
        RefreshSummary();

        switch (_currentTab)
        {
            case PanelTab.Corridors:
                BuildCorridorList();
                break;
            case PanelTab.Agreements:
                BuildAgreementList();
                break;
            case PanelTab.Commodities:
                BuildCommodityList();
                break;
            case PanelTab.CentralBank:
                BuildBankList();
                break;
        }
    }

    private void RefreshHeader()
    {
        var gm = GameManager.Instance;
        var country = CountryDatabase.Get(gm?.PlayerCountryId ?? "");
        int activeCorridors = TradeRouteSystem.Corridors.Values.Count(c => c.Status == TradeRouteSystem.RouteStatus.Open);
        int activeAgreements = BilateralTradeSystem.Agreements.Values.Count(a => a.Active);
        int activeIncidents = TradeRouteSystem.ActiveIncidents.Values.Count(i => !i.Resolved);

        _headerLabel.Text = $"{country?.Name ?? gm?.PlayerCountryId ?? "?"}   •   CORRIDORS {activeCorridors}   AGREEMENTS {activeAgreements}   INCIDENTS {activeIncidents}";
    }

    private void RefreshSummary()
    {
        var gm = GameManager.Instance;
        var playerId = gm?.PlayerCountryId ?? "";

        // Trade efficiency
        double avgEfficiency = 0.0;
        int corrCount = 0;
        foreach (var c in TradeRouteSystem.GetCorridorsFor(playerId))
        {
            if (c.Status != TradeRouteSystem.RouteStatus.Blocked)
            {
                avgEfficiency += c.CurrentEfficiency;
                corrCount++;
            }
        }
        avgEfficiency = corrCount > 0 ? avgEfficiency / corrCount : 0.0;

        // Active embargoes
        int embargoCount = BilateralTradeSystem.GetActiveEmbargoesFor(playerId).Count(e => e.Active);

        // Commodity prices
        double oilPrice = CommodityMarketSystem.GetPrice("oil");
        double gasPrice = CommodityMarketSystem.GetPrice("natural_gas");

        // Central Bank
        double policyRate = CentralBankSystem.GetPolicyRate(playerId);
        double reserves = CentralBankSystem.GetForeignReserves(playerId);
        bool hasIMF = CentralBankSystem.HasActiveIMFProgram(playerId);

        _summaryLabel.Text =
            $"TRADE EFFICIENCY {avgEfficiency * 100:F1}%   •   ACTIVE EMBARGOES {embargoCount}   •   OIL ${oilPrice:F2}   GAS ${gasPrice:F2}   •   " +
            $"POLICY RATE {policyRate:F2}%   RESERVES ${reserves:F0}B   •   IMF PROGRAM {(hasIMF ? "ACTIVE" : "NONE")}";
    }

    private void BuildCorridorList()
    {
        foreach (var child in _corridorList.GetChildren())
        {
            if (child == _emptyCorridors) continue;
            _corridorList.RemoveChild(child);
            child.QueueFree();
        }

        var corridors = TradeRouteSystem.GetCorridorsFor(GameManager.Instance?.PlayerCountryId ?? "");
        string filter = _searchBox?.GetText()?.ToLower() ?? "";
        string statusFilter = _filterOption?.GetItemText(_filterOption.Selected) ?? "ALL";

        int displayed = 0;
        foreach (var c in corridors.OrderBy(x => x.Type).ThenBy(x => x.Name))
        {
            if (statusFilter != "ALL" && c.Status.ToString().ToUpper() != statusFilter.ToUpper())
                continue;

            if (!string.IsNullOrEmpty(filter) &&
                !c.Name.ToLower().Contains(filter) &&
                !c.OriginCountryId.ToLower().Contains(filter) &&
                !c.DestinationCountryId.ToLower().Contains(filter))
                continue;

            var row = CreateCorridorRow(c);
            _corridorList.AddChild(row);
            displayed++;
        }

        _emptyCorridors.Visible = displayed == 0;
    }

    private HBoxContainer CreateCorridorRow(TradeRouteSystem.TradeCorridor c)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", GameTheme.SpaceM);
        row.TooltipText = $"{c.Name}\nType: {c.Type}\nOrigin: {c.OriginCountryId} → Dest: {c.DestinationCountryId}\nSecurity: {c.SecurityLevel:P1}\nEfficiency: {c.CurrentEfficiency:P1}\nVolume: {c.CurrentVolume:F1}/day\nPiracy Risk: {c.PiracyRisk:P1}\nEmbargo Risk: {c.EmbargoRisk:P1}";

        // Name + Type
        var name = new Label { Text = $"{c.Name} [{c.Type}]" };
        name.AddThemeFontSizeOverride("font_size", GameTheme.FontSizeNormal);
        name.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        if (c.Status == TradeRouteSystem.RouteStatus.Blocked)
            name.AddThemeColorOverride("font_color", GameTheme.TextDisabled);
        else if (c.Status == TradeRouteSystem.RouteStatus.Threatened || c.Status == TradeRouteSystem.RouteStatus.Disrupted)
            name.AddThemeColorOverride("font_color", GameTheme.Yellow);
        row.AddChild(name);

        // Status Chip
        var statusChip = new Chip
        {
            ChipText = c.Status.ToString().ToUpper(),
            ChipVariant = StatusToVariant(c.Status),
            CustomMinimumSize = new Vector2(110, 26)
        };
        row.AddChild(statusChip);

        // Security Bar
        var secBar = new ProgressBar
        {
            MinValue = 0,
            MaxValue = 100,
            Value = c.SecurityLevel * 100,
            CustomMinimumSize = new Vector2(140, 18)
        };
        var (secBg, secFill) = GameTheme.ProgressBarStyles(SecurityColor(c.SecurityLevel));
        secBar.AddThemeStyleboxOverride("background", secBg);
        secBar.AddThemeStyleboxOverride("fill", secFill);
        row.AddChild(secBar);

        // Efficiency Bar
        var effBar = new ProgressBar
        {
            MinValue = 0,
            MaxValue = 100,
            Value = c.CurrentEfficiency * 100,
            CustomMinimumSize = new Vector2(140, 18)
        };
        var (effBg, effFill) = GameTheme.ProgressBarStyles(EfficiencyColor(c.CurrentEfficiency));
        effBar.AddThemeStyleboxOverride("background", effBg);
        effBar.AddThemeStyleboxOverride("fill", effFill);
        row.AddChild(effBar);

        // Volume
        var volLbl = new Label
        {
            Text = $"{c.CurrentVolume:F1}/day",
            CustomMinimumSize = new Vector2(90, 0)
        };
        volLbl.AddThemeFontSizeOverride("font_size", GameTheme.FontSizeSmall);
        volLbl.AddThemeColorOverride("font_color", GameTheme.TextMuted);
        volLbl.HorizontalAlignment = HorizontalAlignment.Right;
        row.AddChild(volLbl);

        return row;
    }

    private void BuildAgreementList()
    {
        foreach (var child in _agreementList.GetChildren())
        {
            if (child == _emptyAgreements) continue;
            _agreementList.RemoveChild(child);
            child.QueueFree();
        }

        var agreements = BilateralTradeSystem.Agreements.Values.Where(a => a.Active).ToList();
        string filter = _searchBox?.GetText()?.ToLower() ?? "";

        int displayed = 0;
        foreach (var a in agreements.OrderBy(x => x.Type))
        {
            if (!string.IsNullOrEmpty(filter) &&
                !a.CountryA.ToLower().Contains(filter) &&
                !a.CountryB.ToLower().Contains(filter) &&
                !a.Type.ToString().ToLower().Contains(filter))
                continue;

            var row = CreateAgreementRow(a);
            _agreementList.AddChild(row);
            displayed++;
        }

        _emptyAgreements.Visible = displayed == 0;
    }

    private HBoxContainer CreateAgreementRow(BilateralTradeSystem.TradeAgreement a)
    {
        var countryA = CountryDatabase.Get(a.CountryA);
        var countryB = CountryDatabase.Get(a.CountryB);
        int daysLeft = Math.Max(0, a.DaySigned + a.DurationDays - (int)GameManager.Instance?.TotalDays);

        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", GameTheme.SpaceM);
        row.TooltipText = $"{a.Type}\n{countryA?.Name ?? a.CountryA} ↔ {countryB?.Name ?? a.CountryB}\nSigned: Day {a.DaySigned}\nDuration: {a.DurationDays} days ({daysLeft} left)\nTrade Volume Mult: {a.TradeVolumeMultiplier:F2}\nGDP Growth Bonus: {a.GDPGrowthBonus * 100:F2}%\nPrice Reduction: {a.ConsumerPriceReduction * 100:F2}%";

        // Type Chip
        var typeChip = new Chip
        {
            ChipText = a.Type.ToString().ToUpper().Replace("_", " "),
            ChipVariant = TypeToVariant(a.Type),
            CustomMinimumSize = new Vector2(180, 26)
        };
        row.AddChild(typeChip);

        // Countries
        var name = new Label
        {
            Text = $"{countryA?.Name ?? a.CountryA} ↔ {countryB?.Name ?? a.CountryB}",
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        name.AddThemeFontSizeOverride("font_size", GameTheme.FontSizeNormal);
        row.AddChild(name);

        // Duration
        var durLbl = new Label
        {
            Text = $"{daysLeft}d left",
            CustomMinimumSize = new Vector2(100, 0)
        };
        durLbl.AddThemeFontSizeOverride("font_size", GameTheme.FontSizeSmall);
        if (daysLeft <= 30) durLbl.AddThemeColorOverride("font_color", GameTheme.Red);
        else if (daysLeft <= 90) durLbl.AddThemeColorOverride("font_color", GameTheme.Yellow);
        durLbl.HorizontalAlignment = HorizontalAlignment.Right;
        row.AddChild(durLbl);

        // Effects
        var effLbl = new Label
        {
            Text = $"Vol ×{a.TradeVolumeMultiplier:F2}  GDP +{a.GDPGrowthBonus * 100:F2}%  Price -{a.ConsumerPriceReduction * 100:F2}%",
            CustomMinimumSize = new Vector2(280, 0)
        };
        effLbl.AddThemeFontSizeOverride("font_size", GameTheme.FontSizeSmall);
        effLbl.AddThemeColorOverride("font_color", GameTheme.TextMuted);
        effLbl.HorizontalAlignment = HorizontalAlignment.Right;
        row.AddChild(effLbl);

        return row;
    }

    private void BuildCommodityList()
    {
        foreach (var child in _commodityList.GetChildren())
        {
            if (child == _emptyCommodities) continue;
            _commodityList.RemoveChild(child);
            child.QueueFree();
        }

        string filter = _searchBox?.GetText()?.ToLower() ?? "";

        int displayed = 0;
        foreach (var kv in CommodityMarketSystem.Commodities.OrderBy(x => x.Key))
        {
            var c = kv.Value;
            if (!string.IsNullOrEmpty(filter) && !c.Name.ToLower().Contains(filter) && !c.Id.ToLower().Contains(filter))
                continue;

            var row = CreateCommodityRow(c);
            _commodityList.AddChild(row);
            displayed++;
        }

        _emptyCommodities.Visible = displayed == 0;
    }

    private HBoxContainer CreateCommodityRow(CommodityMarketSystem.CommodityData c)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", GameTheme.SpaceM);
        row.TooltipText = $"{c.Name} ({c.Unit})\nPrice: {c.CurrentPrice:F2} (Base: {c.BasePrice:F2})\nSupply: {c.CurrentSupply:F1} (Base: {c.BaseSupply:F1})\nDemand: {c.CurrentDemand:F1} (Base: {c.BaseDemand:F1})\nVolatility: {c.Volatility:P1}\nHistory: {c.PriceHistory.Count} days";

        // Name
        var name = new Label { Text = c.Name };
        name.AddThemeFontSizeOverride("font_size", GameTheme.FontSizeNormal);
        name.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        row.AddChild(name);

        // Price
        var priceLbl = new Label
        {
            Text = $"{c.CurrentPrice:F2} {c.Unit}",
            CustomMinimumSize = new Vector2(140, 0)
        };
        priceLbl.AddThemeFontSizeOverride("font_size", GameTheme.FontSizeNormal);
        if (c.CurrentPrice > c.BasePrice * 1.2)
            priceLbl.AddThemeColorOverride("font_color", GameTheme.Red);
        else if (c.CurrentPrice < c.BasePrice * 0.8)
            priceLbl.AddThemeColorOverride("font_color", GameTheme.Green);
        else
            priceLbl.AddThemeColorOverride("font_color", GameTheme.GoldBright);
        priceLbl.HorizontalAlignment = HorizontalAlignment.Right;
        row.AddChild(priceLbl);

        // Change % from base
        double change = ((c.CurrentPrice - c.BasePrice) / c.BasePrice) * 100;
        var changeLbl = new Label
        {
            Text = $"{change:+0.0;-0.0;0}%",
            CustomMinimumSize = new Vector2(70, 0)
        };
        changeLbl.AddThemeFontSizeOverride("font_size", GameTheme.FontSizeSmall);
        if (change > 10) changeLbl.AddThemeColorOverride("font_color", GameTheme.Red);
        else if (change < -10) changeLbl.AddThemeColorOverride("font_color", GameTheme.Green);
        else changeLbl.AddThemeColorOverride("font_color", GameTheme.TextMuted);
        changeLbl.HorizontalAlignment = HorizontalAlignment.Right;
        row.AddChild(changeLbl);

        // Supply/Demand ratio
        double ratio = c.CurrentSupply > 0 ? c.CurrentDemand / c.CurrentSupply : 2.0;
        var ratioLbl = new Label
        {
            Text = $"S/D {ratio:F2}",
            CustomMinimumSize = new Vector2(90, 0)
        };
        ratioLbl.AddThemeFontSizeOverride("font_size", GameTheme.FontSizeSmall);
        if (ratio > 1.2) ratioLbl.AddThemeColorOverride("font_color", GameTheme.Red);
        else if (ratio < 0.8) ratioLbl.AddThemeColorOverride("font_color", GameTheme.Green);
        else ratioLbl.AddThemeColorOverride("font_color", GameTheme.TextMuted);
        ratioLbl.HorizontalAlignment = HorizontalAlignment.Right;
        row.AddChild(ratioLbl);

        // History
        var shockLbl = new Label
        {
            Text = c.PriceHistory.Count > 0 ? $"History: {c.PriceHistory.Count}d" : "No history",
            CustomMinimumSize = new Vector2(120, 0)
        };
        shockLbl.AddThemeFontSizeOverride("font_size", GameTheme.FontSizeSmall);
        shockLbl.AddThemeColorOverride("font_color", GameTheme.TextMuted);
        shockLbl.HorizontalAlignment = HorizontalAlignment.Right;
        row.AddChild(shockLbl);

        return row;
    }

    private void BuildBankList()
    {
        foreach (var child in _bankList.GetChildren())
        {
            if (child == _emptyBanks) continue;
            _bankList.RemoveChild(child);
            child.QueueFree();
        }

        var playerId = GameManager.Instance?.PlayerCountryId ?? "";
        var bank = CentralBankSystem.CentralBanks.GetValueOrDefault(playerId);
        var imfProgram = CentralBankSystem.GetActiveIMFProgram(playerId);

        int displayed = 0;

        // Central Bank row
        if (bank != null)
        {
            var row = CreateBankRow(bank);
            _bankList.AddChild(row);
            displayed++;
        }

        // IMF Program row
        if (imfProgram != null)
        {
            var row = CreateIMFRow(imfProgram);
            _bankList.AddChild(row);
            displayed++;
        }

        // Other countries' central banks (summary)
        foreach (var kv in CentralBankSystem.CentralBanks)
        {
            if (kv.Key == playerId) continue;
            if (displayed >= 10) break; // Limit for performance
            var row = CreateBankRow(kv.Value, true);
            _bankList.AddChild(row);
            displayed++;
        }

        _emptyBanks.Visible = displayed == 0;
    }

    private HBoxContainer CreateBankRow(CentralBankSystem.CentralBankState bank, bool isOther = false)
    {
        var country = CountryDatabase.Get(bank.CountryId);
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", GameTheme.SpaceM);
        row.TooltipText = $"{country?.Name ?? bank.CountryId} Central Bank\nPolicy Rate: {bank.PolicyRate:F2}%\nInflation Target: {bank.InflationTarget:F2}%\nMoney Supply: {bank.MoneySupply:F1}B\nReserves: {bank.ForeignReserves:F1}B\nExchange Rate: {bank.ExchangeRate:F3}\nStance: {bank.Stance}\nIndependent: {bank.Independent}";

        // Country + Stance
        var stanceChip = new Chip
        {
            ChipText = bank.Stance.ToString().ToUpper(),
            ChipVariant = StanceToVariant(bank.Stance),
            CustomMinimumSize = new Vector2(120, 26)
        };
        row.AddChild(stanceChip);

        var name = new Label
        {
            Text = isOther ? $"{country?.Name ?? bank.CountryId} (Other)" : $"{country?.Name ?? bank.CountryId} (YOURS)",
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        name.AddThemeFontSizeOverride("font_size", GameTheme.FontSizeNormal);
        if (isOther) name.AddThemeColorOverride("font_color", GameTheme.TextMuted);
        row.AddChild(name);

        // Policy Rate
        var rateLbl = new Label
        {
            Text = $"{bank.PolicyRate:F2}%",
            CustomMinimumSize = new Vector2(90, 0)
        };
        rateLbl.AddThemeFontSizeOverride("font_size", GameTheme.FontSizeNormal);
        rateLbl.AddThemeColorOverride("font_color", bank.PolicyRate > 10 ? GameTheme.Red : (bank.PolicyRate < 3 ? GameTheme.Green : GameTheme.GoldBright));
        rateLbl.HorizontalAlignment = HorizontalAlignment.Right;
        row.AddChild(rateLbl);

        // Reserves
        var resLbl = new Label
        {
            Text = $"{bank.ForeignReserves:F1}B",
            CustomMinimumSize = new Vector2(100, 0)
        };
        resLbl.AddThemeFontSizeOverride("font_size", GameTheme.FontSizeSmall);
        resLbl.AddThemeColorOverride("font_color", GameTheme.TextMuted);
        resLbl.HorizontalAlignment = HorizontalAlignment.Right;
        row.AddChild(resLbl);

        // Exchange Rate
        var exchLbl = new Label
        {
            Text = $"{bank.ExchangeRate:F3}",
            CustomMinimumSize = new Vector2(80, 0)
        };
        exchLbl.AddThemeFontSizeOverride("font_size", GameTheme.FontSizeSmall);
        exchLbl.AddThemeColorOverride("font_color", GameTheme.TextMuted);
        exchLbl.HorizontalAlignment = HorizontalAlignment.Right;
        row.AddChild(exchLbl);

        return row;
    }

    private HBoxContainer CreateIMFRow(CentralBankSystem.IMFProgram p)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", GameTheme.SpaceM);
        row.TooltipText = $"IMF Program: {p.Type}\nTotal: ${p.TotalAmount:F1}B\nDisbursed: ${p.DisbursedAmount:F1}B\nInterest: {p.InterestRate * 100:F2}%\nDays Left: {p.DayStarted + p.DurationDays - GameManager.Instance.TotalDays}\nReviews Completed: {p.CompletedReviews}\nConditions: {p.Conditions.Length}";

        var typeChip = new Chip
        {
            ChipText = "IMF: " + p.Type.ToString().ToUpper().Replace("_", " "),
            ChipVariant = Chip.Variant.Info,
            CustomMinimumSize = new Vector2(200, 26)
        };
        row.AddChild(typeChip);

        var status = new Label
        {
            Text = $"${p.DisbursedAmount:F1}B / ${p.TotalAmount:F1}B  ({p.CompletedReviews} reviews)",
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        status.AddThemeFontSizeOverride("font_size", GameTheme.FontSizeNormal);
        row.AddChild(status);

        var daysLeft = Math.Max(0, p.DayStarted + p.DurationDays - GameManager.Instance.TotalDays);
        var daysLbl = new Label
        {
            Text = $"{daysLeft}d left",
            CustomMinimumSize = new Vector2(90, 0)
        };
        daysLbl.AddThemeFontSizeOverride("font_size", GameTheme.FontSizeSmall);
        if (daysLeft <= 30) daysLbl.AddThemeColorOverride("font_color", GameTheme.Red);
        daysLbl.HorizontalAlignment = HorizontalAlignment.Right;
        row.AddChild(daysLbl);

        return row;
    }

    private static Chip.Variant StatusToVariant(TradeRouteSystem.RouteStatus status)
    {
        return status switch
        {
            TradeRouteSystem.RouteStatus.Open => Chip.Variant.Success,
            TradeRouteSystem.RouteStatus.Threatened => Chip.Variant.Warning,
            TradeRouteSystem.RouteStatus.Blocked => Chip.Variant.Danger,
            TradeRouteSystem.RouteStatus.Disrupted => Chip.Variant.Special,
            _ => Chip.Variant.Primary
        };
    }

    private static Chip.Variant TypeToVariant(BilateralTradeSystem.TradeAgreementType type)
    {
        return type switch
        {
            BilateralTradeSystem.TradeAgreementType.FreeTradeAgreement => Chip.Variant.Success,
            BilateralTradeSystem.TradeAgreementType.CustomsUnion => Chip.Variant.Primary,
            BilateralTradeSystem.TradeAgreementType.PreferentialTradeAgreement => Chip.Variant.Info,
            BilateralTradeSystem.TradeAgreementType.StrategicPartnership => Chip.Variant.Special,
            _ => Chip.Variant.Primary
        };
    }

    private static Chip.Variant StanceToVariant(CentralBankSystem.PolicyStance stance)
    {
        return stance switch
        {
            CentralBankSystem.PolicyStance.Dovish => Chip.Variant.Success,
            CentralBankSystem.PolicyStance.Neutral => Chip.Variant.Info,
            CentralBankSystem.PolicyStance.Hawkish => Chip.Variant.Warning,
            _ => Chip.Variant.Primary
        };
    }

    private static Color SecurityColor(double security)
    {
        if (security >= 0.8) return GameTheme.Green;
        if (security >= 0.5) return GameTheme.Yellow;
        return GameTheme.Red;
    }

    private static Color EfficiencyColor(double efficiency)
    {
        if (efficiency >= 0.8) return GameTheme.Green;
        if (efficiency >= 0.5) return GameTheme.Yellow;
        return GameTheme.Red;
    }

    public override void Close()
    {
        GD.Print("TradeEconomyPanel: kapatılıyor");
        base.Close();
    }
}
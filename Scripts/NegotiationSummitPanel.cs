using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

/// <summary>
/// M62.4: Pazarlık Masası & Zirve UI Paneli
/// - Negotiation sekmesi: Aktif müzakereler, Geçmiş, Gizli Anlaşmalar
/// - Summit sekmesi: Planlı zirveler, Devam edenler, Geçmiş, Yan Görüşmeler
/// GameTheme + reusable UI components (GamePanel, TabBar, SearchBox, Chip, ProgressBar, EmptyState, ListRow).
/// </summary>
public partial class NegotiationSummitPanel : GamePanel
{
    public static bool IsOpen { get; private set; } = false;

    // UI Components
    private TabBar _mainTabBar;
    private VBoxContainer _negotiationContent;
    private VBoxContainer _summitContent;

    // Negotiation sub-tabs
    private TabBar _negTabBar;
    private VBoxContainer _activeSessionsList;
    private VBoxContainer _negHistoryList;
    private VBoxContainer _secretAgreementsList;
    private EmptyState _emptyActiveSessions;
    private EmptyState _emptyNegHistory;
    private EmptyState _emptySecretAgreements;

    // Summit sub-tabs
    private TabBar _summitTabBar;
    private VBoxContainer _scheduledSummitsList;
    private VBoxContainer _inProgressSummitsList;
    private VBoxContainer _summitHistoryList;
    private VBoxContainer _sidelinesMeetingsList;
    private EmptyState _emptyScheduled;
    private EmptyState _emptyInProgress;
    private EmptyState _emptySummitHistory;
    private EmptyState _emptySidelines;

    // Search/Filters
    private SearchBox _negSearchBox;
    private SearchBox _summitSearchBox;

    // Summary
    private Label _summaryLabel;
    private Label _headerLabel;

    // Tabs
    public enum MainTab { Negotiation, Summit }
    private MainTab _currentMainTab = MainTab.Negotiation;

    public enum NegTab { Active, History, SecretAgreements }
    private NegTab _currentNegTab = NegTab.Active;

    public enum SummitTab { Scheduled, InProgress, History, Sidelines }
    private SummitTab _currentSummitTab = SummitTab.Scheduled;

    // Test / UI inspection accessors
    public int ActiveSessionCount
    {
        get
        {
            if (_activeSessionsList == null) return 0;
            int count = 0;
            foreach (var child in _activeSessionsList.GetChildren())
                if (child != _emptyActiveSessions && child is HBoxContainer) count++;
            return count;
        }
    }

    public int NegHistoryCount
    {
        get
        {
            if (_negHistoryList == null) return 0;
            int count = 0;
            foreach (var child in _negHistoryList.GetChildren())
                if (child != _emptyNegHistory && child is HBoxContainer) count++;
            return count;
        }
    }

    public int SecretAgreementCount
    {
        get
        {
            if (_secretAgreementsList == null) return 0;
            int count = 0;
            foreach (var child in _secretAgreementsList.GetChildren())
                if (child != _emptySecretAgreements && child is HBoxContainer) count++;
            return count;
        }
    }

    public int ScheduledSummitCount
    {
        get
        {
            if (_scheduledSummitsList == null) return 0;
            int count = 0;
            foreach (var child in _scheduledSummitsList.GetChildren())
                if (child != _emptyScheduled && child is HBoxContainer) count++;
            return count;
        }
    }

    public int SummitHistoryCount
    {
        get
        {
            if (_summitHistoryList == null) return 0;
            int count = 0;
            foreach (var child in _summitHistoryList.GetChildren())
                if (child != _emptySummitHistory && child is HBoxContainer) count++;
            return count;
        }
    }

    public int SidelinesMeetingCount
    {
        get
        {
            if (_sidelinesMeetingsList == null) return 0;
            int count = 0;
            foreach (var child in _sidelinesMeetingsList.GetChildren())
                if (child != _emptySidelines && child is HBoxContainer) count++;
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

        GD.Print($"[NegotiationSummitPanel] Açılıyor — ülke={gm.PlayerCountryId}, aktif müz={NegotiationSystem.ActiveSessions.Count}, planlı zirve={SummitSystem.ScheduledSummits.Count}");

        var panel = new NegotiationSummitPanel();
        parent.AddChild(panel);
    }

    public override void _Ready()
    {
        Title = "NEGOTIATIONS & SUMMITS";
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

        GD.Print("NegotiationSummitPanel: hazır (M62.4)");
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

        var title = new Label { Text = "NEGOTIATIONS & SUMMITS" };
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

        // Main Tabs
        _mainTabBar = new TabBar
        {
            TabIds = new[] { "negotiation", "summit" },
            TabLabels = new[] { "NEGOTIATION", "SUMMIT" },
            SelectedIndex = (int)_currentMainTab,
            AllowDeselect = false
        };
        _mainTabBar.TabChanged += OnMainTabChanged;
        content.AddChild(_mainTabBar);

        content.AddChild(new HSeparator());

        // Negotiation Content
        _negotiationContent = new VBoxContainer();
        _negotiationContent.AddThemeConstantOverride("separation", GameTheme.SpaceM);
        content.AddChild(_negotiationContent);
        BuildNegotiationTab();

        // Summit Content
        _summitContent = new VBoxContainer();
        _summitContent.AddThemeConstantOverride("separation", GameTheme.SpaceM);
        _summitContent.Visible = false;
        content.AddChild(_summitContent);
        BuildSummitTab();
    }

    private void BuildNegotiationTab()
    {
        // Negotiation Sub-tabs
        _negTabBar = new TabBar
        {
            TabIds = new[] { "active", "history", "secret" },
            TabLabels = new[] { "ACTIVE", "HISTORY", "SECRET AGREEMENTS" },
            SelectedIndex = (int)_currentNegTab,
            AllowDeselect = false
        };
        _negTabBar.TabChanged += OnNegTabChanged;
        _negotiationContent.AddChild(_negTabBar);

        // Search box for negotiation
        var negSearchRow = new HBoxContainer();
        negSearchRow.AddThemeConstantOverride("separation", GameTheme.SpaceM);
        _negotiationContent.AddChild(negSearchRow);

        var negSearchLabel = new Label { Text = "SEARCH:" };
        negSearchLabel.AddThemeFontSizeOverride("font_size", GameTheme.FontSizeSmall);
        negSearchLabel.AddThemeColorOverride("font_color", GameTheme.TextMuted);
        negSearchRow.AddChild(negSearchLabel);

        _negSearchBox = new SearchBox { PlaceholderText = "Search negotiations..." };
        _negSearchBox.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _negSearchBox.TextChanged += OnNegSearchChanged;
        negSearchRow.AddChild(_negSearchBox);

        _negotiationContent.AddChild(new HSeparator());

        // Active Sessions
        _activeSessionsList = new VBoxContainer();
        _activeSessionsList.AddThemeConstantOverride("separation", GameTheme.SpaceS);
        _emptyActiveSessions = new EmptyState();
        _emptyActiveSessions.Title = "No active negotiations";
        _emptyActiveSessions.Message = "No negotiation sessions are currently in progress. Start one from the Diplomacy panel or via a Summit sidelines meeting.";
        _emptyActiveSessions.Icon = "🤝";
        _activeSessionsList.AddChild(_emptyActiveSessions);
        _negotiationContent.AddChild(_activeSessionsList);

        // History
        _negHistoryList = new VBoxContainer();
        _negHistoryList.AddThemeConstantOverride("separation", GameTheme.SpaceS);
        _negHistoryList.Visible = false;
        _emptyNegHistory = new EmptyState();
        _emptyNegHistory.Title = "No negotiation history";
        _emptyNegHistory.Message = "Completed negotiations will appear here.";
        _emptyNegHistory.Icon = "📜";
        _negHistoryList.AddChild(_emptyNegHistory);
        _negotiationContent.AddChild(_negHistoryList);

        // Secret Agreements
        _secretAgreementsList = new VBoxContainer();
        _secretAgreementsList.AddThemeConstantOverride("separation", GameTheme.SpaceS);
        _secretAgreementsList.Visible = false;
        _emptySecretAgreements = new EmptyState();
        _emptySecretAgreements.Title = "No secret agreements";
        _emptySecretAgreements.Message = "Secret agreements between countries will appear here. Use espionage to uncover them.";
        _emptySecretAgreements.Icon = "🔒";
        _secretAgreementsList.AddChild(_emptySecretAgreements);
        _negotiationContent.AddChild(_secretAgreementsList);
    }

    private void BuildSummitTab()
    {
        // Summit Sub-tabs
        _summitTabBar = new TabBar
        {
            TabIds = new[] { "scheduled", "inprogress", "history", "sidelines" },
            TabLabels = new[] { "SCHEDULED", "IN PROGRESS", "HISTORY", "SIDELINES" },
            SelectedIndex = (int)_currentSummitTab,
            AllowDeselect = false
        };
        _summitTabBar.TabChanged += OnSummitTabChanged;
        _summitContent.AddChild(_summitTabBar);

        // Search box for summit
        var summitSearchRow = new HBoxContainer();
        summitSearchRow.AddThemeConstantOverride("separation", GameTheme.SpaceM);
        _summitContent.AddChild(summitSearchRow);

        var summitSearchLabel = new Label { Text = "SEARCH:" };
        summitSearchLabel.AddThemeFontSizeOverride("font_size", GameTheme.FontSizeSmall);
        summitSearchLabel.AddThemeColorOverride("font_color", GameTheme.TextMuted);
        summitSearchRow.AddChild(summitSearchLabel);

        _summitSearchBox = new SearchBox { PlaceholderText = "Search summits..." };
        _summitSearchBox.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _summitSearchBox.TextChanged += OnSummitSearchChanged;
        summitSearchRow.AddChild(_summitSearchBox);

        _summitContent.AddChild(new HSeparator());

        // Scheduled Summits
        _scheduledSummitsList = new VBoxContainer();
        _scheduledSummitsList.AddThemeConstantOverride("separation", GameTheme.SpaceS);
        _emptyScheduled = new EmptyState();
        _emptyScheduled.Title = "No scheduled summits";
        _emptyScheduled.Message = "Upcoming international summits will appear here.";
        _emptyScheduled.Icon = "🌍";
        _scheduledSummitsList.AddChild(_emptyScheduled);
        _summitContent.AddChild(_scheduledSummitsList);

        // In Progress
        _inProgressSummitsList = new VBoxContainer();
        _inProgressSummitsList.AddThemeConstantOverride("separation", GameTheme.SpaceS);
        _inProgressSummitsList.Visible = false;
        _emptyInProgress = new EmptyState();
        _emptyInProgress.Title = "No summits in progress";
        _emptyInProgress.Message = "Ongoing summits will appear here.";
        _emptyInProgress.Icon = "🏛️";
        _inProgressSummitsList.AddChild(_emptyInProgress);
        _summitContent.AddChild(_inProgressSummitsList);

        // History
        _summitHistoryList = new VBoxContainer();
        _summitHistoryList.AddThemeConstantOverride("separation", GameTheme.SpaceS);
        _summitHistoryList.Visible = false;
        _emptySummitHistory = new EmptyState();
        _emptySummitHistory.Title = "No summit history";
        _emptySummitHistory.Message = "Completed summits will appear here with their communiqués and outcomes.";
        _emptySummitHistory.Icon = "📜";
        _summitHistoryList.AddChild(_emptySummitHistory);
        _summitContent.AddChild(_summitHistoryList);

        // Sidelines Meetings
        _sidelinesMeetingsList = new VBoxContainer();
        _sidelinesMeetingsList.AddThemeConstantOverride("separation", GameTheme.SpaceS);
        _sidelinesMeetingsList.Visible = false;
        _emptySidelines = new EmptyState();
        _emptySidelines.Title = "No sidelines meetings";
        _emptySidelines.Message = "Bilateral meetings held during summits will appear here.";
        _emptySidelines.Icon = "🤝";
        _sidelinesMeetingsList.AddChild(_emptySidelines);
        _summitContent.AddChild(_sidelinesMeetingsList);
    }

    private void OnMainTabChanged(string tabId, int tabIndex)
    {
        _currentMainTab = (MainTab)tabIndex;
        _negotiationContent.Visible = _currentMainTab == MainTab.Negotiation;
        _summitContent.Visible = _currentMainTab == MainTab.Summit;
        RefreshAll();
    }

    private void OnNegTabChanged(string tabId, int tabIndex)
    {
        _currentNegTab = (NegTab)tabIndex;
        _activeSessionsList.Visible = _currentNegTab == NegTab.Active;
        _negHistoryList.Visible = _currentNegTab == NegTab.History;
        _secretAgreementsList.Visible = _currentNegTab == NegTab.SecretAgreements;
        RefreshNegotiation();
    }

    private void OnSummitTabChanged(string tabId, int tabIndex)
    {
        _currentSummitTab = (SummitTab)tabIndex;
        _scheduledSummitsList.Visible = _currentSummitTab == SummitTab.Scheduled;
        _inProgressSummitsList.Visible = _currentSummitTab == SummitTab.InProgress;
        _summitHistoryList.Visible = _currentSummitTab == SummitTab.History;
        _sidelinesMeetingsList.Visible = _currentSummitTab == SummitTab.Sidelines;
        RefreshSummit();
    }

    private void OnNegSearchChanged(string text)
    {
        RefreshNegotiation();
    }

    private void OnSummitSearchChanged(string text)
    {
        RefreshSummit();
    }

    private void RefreshAll()
    {
        UpdateSummary();
        RefreshNegotiation();
        RefreshSummit();
    }

    private void UpdateSummary()
    {
        int activeNeg = NegotiationSystem.ActiveSessions.Count;
        int historyNeg = NegotiationSystem.History.Count;
        int secretCount = NegotiationSystem.SecretAgreements.Count(s => s.Active);
        int leakedCount = NegotiationSystem.SecretAgreements.Count(s => s.IsLeaked);
        int scheduledSummits = SummitSystem.ScheduledSummits.Count;
        int historySummits = SummitSystem.SummitHistory.Count;
        int sidelinesCount = SummitSystem.SidelinesMeetings.Count;

        _headerLabel.Text = $"Active: {activeNeg} | History: {historyNeg} | Secret: {secretCount} ({leakedCount} leaked) | Scheduled Summits: {scheduledSummits} | Completed: {historySummits} | Sidelines: {sidelinesCount}";

        _summaryLabel.Text = $"Active Negotiations: {activeNeg}  •  Negotiation History: {historyNeg}  •  Secret Agreements: {secretCount} (Leaked: {leakedCount})  •  Scheduled Summits: {scheduledSummits}  •  Summit History: {historySummits}  •  Sidelines Meetings: {sidelinesCount}";
    }

    private void RefreshNegotiation()
    {
        string filter = _negSearchBox?.GetText()?.ToLower() ?? "";

        // Active Sessions
        ClearInternalChildren(_activeSessionsList);
        var activeSessions = NegotiationSystem.ActiveSessions.Values
            .Where(s => string.IsNullOrEmpty(filter) || s.Id.ToLower().Contains(filter) ||
                       s.InitiatorId.ToLower().Contains(filter) || s.TargetId.ToLower().Contains(filter))
            .OrderByDescending(s => s.StartDay)
            .ToList();

        if (activeSessions.Count == 0)
        {
            if (!_emptyActiveSessions.IsInsideTree() || _emptyActiveSessions.GetParent() != _activeSessionsList)
                _activeSessionsList.AddChild(_emptyActiveSessions);
        }
        else
        {
            foreach (var session in activeSessions)
            {
                _activeSessionsList.AddChild(CreateNegotiationSessionRow(session));
            }
        }

        // History
        ClearInternalChildren(_negHistoryList);
        var history = NegotiationSystem.History
            .Where(s => string.IsNullOrEmpty(filter) || s.Id.ToLower().Contains(filter) ||
                       s.InitiatorId.ToLower().Contains(filter) || s.TargetId.ToLower().Contains(filter))
            .OrderByDescending(s => s.StartDay)
            .ToList();

        if (history.Count == 0)
        {
            if (!_emptyNegHistory.IsInsideTree() || _emptyNegHistory.GetParent() != _negHistoryList)
                _negHistoryList.AddChild(_emptyNegHistory);
        }
        else
        {
            foreach (var session in history)
            {
                _negHistoryList.AddChild(CreateNegotiationSessionRow(session, isHistory: true));
            }
        }

        // Secret Agreements
        ClearInternalChildren(_secretAgreementsList);
        var secretAgreements = NegotiationSystem.SecretAgreements
            .Where(s => string.IsNullOrEmpty(filter) || s.Id.ToLower().Contains(filter) ||
                       s.InitiatorId.ToLower().Contains(filter) || s.TargetId.ToLower().Contains(filter))
            .OrderByDescending(s => s.StartDay)
            .ToList();

        if (secretAgreements.Count == 0)
        {
            if (!_emptySecretAgreements.IsInsideTree() || _emptySecretAgreements.GetParent() != _secretAgreementsList)
                _secretAgreementsList.AddChild(_emptySecretAgreements);
        }
        else
        {
            foreach (var agreement in secretAgreements)
            {
                _secretAgreementsList.AddChild(CreateSecretAgreementRow(agreement));
            }
        }
    }

    private void RefreshSummit()
    {
        string filter = _summitSearchBox?.GetText()?.ToLower() ?? "";

        // Scheduled Summits
        ClearInternalChildren(_scheduledSummitsList);
        var scheduled = SummitSystem.ScheduledSummits.Values
            .Where(s => string.IsNullOrEmpty(filter) || s.Id.ToLower().Contains(filter) ||
                       s.Type.ToString().ToLower().Contains(filter))
            .OrderBy(s => s.StartDay)
            .ToList();

        if (scheduled.Count == 0)
        {
            if (!_emptyScheduled.IsInsideTree() || _emptyScheduled.GetParent() != _scheduledSummitsList)
                _scheduledSummitsList.AddChild(_emptyScheduled);
        }
        else
        {
            foreach (var summit in scheduled)
            {
                _scheduledSummitsList.AddChild(CreateSummitSessionRow(summit));
            }
        }

        // In Progress
        ClearInternalChildren(_inProgressSummitsList);
        var inProgress = SummitSystem.SummitHistory
            .Where(s => s.State == SummitSystem.SummitState.InProgress &&
                       (string.IsNullOrEmpty(filter) || s.Id.ToLower().Contains(filter) || s.Type.ToString().ToLower().Contains(filter)))
            .OrderByDescending(s => s.StartDay)
            .ToList();

        if (inProgress.Count == 0)
        {
            if (!_emptyInProgress.IsInsideTree() || _emptyInProgress.GetParent() != _inProgressSummitsList)
                _inProgressSummitsList.AddChild(_emptyInProgress);
        }
        else
        {
            foreach (var summit in inProgress)
            {
                _inProgressSummitsList.AddChild(CreateSummitSessionRow(summit));
            }
        }

        // History
        ClearInternalChildren(_summitHistoryList);
        var history = SummitSystem.SummitHistory
            .Where(s => s.State == SummitSystem.SummitState.Concluded &&
                       (string.IsNullOrEmpty(filter) || s.Id.ToLower().Contains(filter) || s.Type.ToString().ToLower().Contains(filter)))
            .OrderByDescending(s => s.StartDay)
            .ToList();

        if (history.Count == 0)
        {
            if (!_emptySummitHistory.IsInsideTree() || _emptySummitHistory.GetParent() != _summitHistoryList)
                _summitHistoryList.AddChild(_emptySummitHistory);
        }
        else
        {
            foreach (var summit in history)
            {
                _summitHistoryList.AddChild(CreateSummitSessionRow(summit));
            }
        }

        // Sidelines Meetings
        ClearInternalChildren(_sidelinesMeetingsList);
        var sidelines = SummitSystem.SidelinesMeetings
            .Where(s => string.IsNullOrEmpty(filter) || s.Id.ToLower().Contains(filter) ||
                       s.CountryA.ToLower().Contains(filter) || s.CountryB.ToLower().Contains(filter))
            .OrderByDescending(s => s.Day)
            .ToList();

        if (sidelines.Count == 0)
        {
            if (!_emptySidelines.IsInsideTree() || _emptySidelines.GetParent() != _sidelinesMeetingsList)
                _sidelinesMeetingsList.AddChild(_emptySidelines);
        }
        else
        {
            foreach (var meeting in sidelines)
            {
                _sidelinesMeetingsList.AddChild(CreateSidelinesMeetingRow(meeting));
            }
        }
    }

    private void ClearInternalChildren(VBoxContainer container)
    {
        foreach (var child in container.GetChildren())
        {
            if (child != _emptyActiveSessions && child != _emptyNegHistory &&
                child != _emptySecretAgreements && child != _emptyScheduled &&
                child != _emptyInProgress && child != _emptySummitHistory &&
                child != _emptySidelines)
            {
                child.QueueFree();
            }
        }
    }

    private Control CreateNegotiationSessionRow(NegotiationSystem.NegotiationSession session, bool isHistory = false)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", GameTheme.SpaceM);
        row.AddThemeStyleboxOverride("panel", GameTheme.CardBox());
        row.MouseFilter = Control.MouseFilterEnum.Pass;

        // Country flags and names
        var leftBox = new VBoxContainer();
        leftBox.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;

        var countriesRow = new HBoxContainer();
        countriesRow.AddThemeConstantOverride("separation", GameTheme.SpaceS);

        var initFlag = new FlagBox { CustomMinimumSize = new Vector2(24, 16) };
        initFlag.SetCountry(session.InitiatorId);
        countriesRow.AddChild(initFlag);

        var initLabel = new Label { Text = CountryDatabase.Get(session.InitiatorId)?.Name ?? session.InitiatorId };
        initLabel.AddThemeFontSizeOverride("font_size", GameTheme.FontSizeNormal);
        initLabel.AddThemeColorOverride("font_color", GameTheme.TextPrimary);
        countriesRow.AddChild(initLabel);

        var arrowLabel = new Label { Text = "↔" };
        arrowLabel.AddThemeFontSizeOverride("font_size", GameTheme.FontSizeNormal);
        arrowLabel.AddThemeColorOverride("font_color", GameTheme.TextMuted);
        countriesRow.AddChild(arrowLabel);

        var targetFlag = new FlagBox { CustomMinimumSize = new Vector2(24, 16) };
        targetFlag.SetCountry(session.TargetId);
        countriesRow.AddChild(targetFlag);

        var targetLabel = new Label { Text = CountryDatabase.Get(session.TargetId)?.Name ?? session.TargetId };
        targetLabel.AddThemeFontSizeOverride("font_size", GameTheme.FontSizeNormal);
        targetLabel.AddThemeColorOverride("font_color", GameTheme.TextPrimary);
        countriesRow.AddChild(targetLabel);

        leftBox.AddChild(countriesRow);

        // Session info
        var infoLabel = new Label
        {
            Text = $"Day {session.StartDay}  •  Round {session.CurrentRound}/{session.MaxRounds}  •  {session.ItemsOnTable.Count} items"
        };
        infoLabel.AddThemeFontSizeOverride("font_size", GameTheme.FontSizeSmall);
        infoLabel.AddThemeColorOverride("font_color", GameTheme.TextSecondary);
        leftBox.AddChild(infoLabel);

        // Agreed/Rejected items
        if (session.AgreedItems.Count > 0 || session.RejectedItems.Count > 0)
        {
            var itemsLabel = new Label
            {
                Text = $"✓ {session.AgreedItems.Count}  ✗ {session.RejectedItems.Count}"
            };
            itemsLabel.AddThemeFontSizeOverride("font_size", GameTheme.FontSizeSmall);
            itemsLabel.AddThemeColorOverride("font_color", session.AgreedItems.Count > session.RejectedItems.Count ? GameTheme.Green : GameTheme.Red);
            leftBox.AddChild(itemsLabel);
        }

        row.AddChild(leftBox);

        // Status badge
        var statusText = session.State.ToString();
        var statusColor = session.State switch
        {
            NegotiationSystem.NegotiationState.Success => GameTheme.Green,
            NegotiationSystem.NegotiationState.Partial => GameTheme.Yellow,
            NegotiationSystem.NegotiationState.Failed => GameTheme.Red,
            NegotiationSystem.NegotiationState.Signed => GameTheme.Blue,
            NegotiationSystem.NegotiationState.InProgress => GameTheme.Orange,
            _ => GameTheme.TextMuted
        };

        var statusChip = new Label { Text = statusText };
        statusChip.AddThemeFontSizeOverride("font_size", GameTheme.FontSizeSmall);
        statusChip.AddThemeColorOverride("font_color", statusColor);
        statusChip.AddThemeStyleboxOverride("panel", GameTheme.CardBox(statusColor));
        statusChip.SizeFlagsHorizontal = Control.SizeFlags.ShrinkEnd;
        row.AddChild(statusChip);

        // Acceptance score (for in-progress)
        if (session.State == NegotiationSystem.NegotiationState.InProgress)
        {
            var scoreBar = new ProgressBar
            {
                Value = session.AcceptanceScore,
                MaxValue = 100,
                MinValue = 0,
                SizeFlagsHorizontal = Control.SizeFlags.ShrinkEnd,
                CustomMinimumSize = new Vector2(150, 20)
            };
            var (bg, fill) = GameTheme.ProgressBarStyles(statusColor);
            scoreBar.AddThemeStyleboxOverride("background", bg);
            scoreBar.AddThemeStyleboxOverride("fill", fill);
            scoreBar.TooltipText = $"Acceptance Score: {session.AcceptanceScore:F1}%";
            row.AddChild(scoreBar);
        }

        // Tooltip
        row.TooltipText = $"Negotiation: {session.Id}\n" +
            $"Initiator: {CountryDatabase.Get(session.InitiatorId)?.Name ?? session.InitiatorId}\n" +
            $"Target: {CountryDatabase.Get(session.TargetId)?.Name ?? session.TargetId}\n" +
            $"State: {session.State}\n" +
            $"Start Day: {session.StartDay}\n" +
            $"Current Round: {session.CurrentRound}/{session.MaxRounds}\n" +
            $"Items on Table: {session.ItemsOnTable.Count}\n" +
            $"Agreed: {session.AgreedItems.Count}\n" +
            $"Rejected: {session.RejectedItems.Count}\n" +
            $"Acceptance Score: {session.AcceptanceScore:F1}%";

        return row;
    }

    private Control CreateSecretAgreementRow(NegotiationSystem.SecretAgreement agreement)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", GameTheme.SpaceM);
        row.AddThemeStyleboxOverride("panel", GameTheme.CardBox(agreement.IsLeaked ? GameTheme.Red : GameTheme.Purple));
        row.MouseFilter = Control.MouseFilterEnum.Pass;

        // Country flags and names
        var leftBox = new VBoxContainer();
        leftBox.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;

        var countriesRow = new HBoxContainer();
        countriesRow.AddThemeConstantOverride("separation", GameTheme.SpaceS);

        var initFlag = new FlagBox { CustomMinimumSize = new Vector2(24, 16) };
        initFlag.SetCountry(agreement.InitiatorId);
        countriesRow.AddChild(initFlag);

        var initLabel = new Label { Text = CountryDatabase.Get(agreement.InitiatorId)?.Name ?? agreement.InitiatorId };
        initLabel.AddThemeFontSizeOverride("font_size", GameTheme.FontSizeNormal);
        initLabel.AddThemeColorOverride("font_color", GameTheme.TextPrimary);
        countriesRow.AddChild(initLabel);

        var arrowLabel = new Label { Text = "↔" };
        arrowLabel.AddThemeFontSizeOverride("font_size", GameTheme.FontSizeNormal);
        arrowLabel.AddThemeColorOverride("font_color", GameTheme.TextMuted);
        countriesRow.AddChild(arrowLabel);

        var targetFlag = new FlagBox { CustomMinimumSize = new Vector2(24, 16) };
        targetFlag.SetCountry(agreement.TargetId);
        countriesRow.AddChild(targetFlag);

        var targetLabel = new Label { Text = CountryDatabase.Get(agreement.TargetId)?.Name ?? agreement.TargetId };
        targetLabel.AddThemeFontSizeOverride("font_size", GameTheme.FontSizeNormal);
        targetLabel.AddThemeColorOverride("font_color", GameTheme.TextPrimary);
        countriesRow.AddChild(targetLabel);

        leftBox.AddChild(countriesRow);

        // Agreement info
        var infoLabel = new Label
        {
            Text = $"{agreement.Type}  •  Day {agreement.StartDay}  •  {(agreement.DurationDays > 0 ? $"{agreement.DurationDays} days" : "Indefinite")}"
        };
        infoLabel.AddThemeFontSizeOverride("font_size", GameTheme.FontSizeSmall);
        infoLabel.AddThemeColorOverride("font_color", GameTheme.TextSecondary);
        leftBox.AddChild(infoLabel);

        // Description
        var descLabel = new Label { Text = agreement.EffectDescription };
        descLabel.AddThemeFontSizeOverride("font_size", GameTheme.FontSizeSmall);
        descLabel.AddThemeColorOverride("font_color", GameTheme.TextMuted);
        descLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        leftBox.AddChild(descLabel);

        row.AddChild(leftBox);

        // Status badges
        var rightBox = new VBoxContainer();
        rightBox.SizeFlagsHorizontal = Control.SizeFlags.ShrinkEnd;

        if (agreement.IsLeaked)
        {
            var leakedChip = new Label { Text = "LEAKED" };
            leakedChip.AddThemeFontSizeOverride("font_size", GameTheme.FontSizeSmall);
            leakedChip.AddThemeColorOverride("font_color", GameTheme.TextOnGold);
            leakedChip.AddThemeStyleboxOverride("panel", GameTheme.CardBox(GameTheme.Red));
            rightBox.AddChild(leakedChip);
        }
        else if (agreement.Active)
        {
            var activeChip = new Label { Text = "ACTIVE" };
            activeChip.AddThemeFontSizeOverride("font_size", GameTheme.FontSizeSmall);
            activeChip.AddThemeColorOverride("font_color", GameTheme.TextOnGold);
            activeChip.AddThemeStyleboxOverride("panel", GameTheme.CardBox(GameTheme.Green));
            rightBox.AddChild(activeChip);
        }
        else
        {
            var expiredChip = new Label { Text = "EXPIRED" };
            expiredChip.AddThemeFontSizeOverride("font_size", GameTheme.FontSizeSmall);
            expiredChip.AddThemeColorOverride("font_color", GameTheme.TextMuted);
            expiredChip.AddThemeStyleboxOverride("panel", GameTheme.CardBox());
            rightBox.AddChild(expiredChip);
        }

        if (agreement.IsLeaked)
        {
            var leakDayLabel = new Label { Text = $"Leaked: Day {agreement.LeakDay}" };
            leakDayLabel.AddThemeFontSizeOverride("font_size", GameTheme.FontSizeSmall);
            leakDayLabel.AddThemeColorOverride("font_color", GameTheme.Yellow);
            rightBox.AddChild(leakDayLabel);

            if (!string.IsNullOrEmpty(agreement.LeakSourceCountryId))
            {
                var sourceLabel = new Label { Text = $"Source: {agreement.LeakSourceCountryId}" };
                sourceLabel.AddThemeFontSizeOverride("font_size", GameTheme.FontSizeSmall);
                sourceLabel.AddThemeColorOverride("font_color", GameTheme.Yellow);
                rightBox.AddChild(sourceLabel);
            }
        }

        row.AddChild(rightBox);

        // Tooltip
        row.TooltipText = $"Secret Agreement: {agreement.Type}\n" +
            $"Between: {CountryDatabase.Get(agreement.InitiatorId)?.Name ?? agreement.InitiatorId} ↔ {CountryDatabase.Get(agreement.TargetId)?.Name ?? agreement.TargetId}\n" +
            $"Status: {(agreement.IsLeaked ? "LEAKED" : (agreement.Active ? "Active" : "Expired"))}\n" +
            $"Signed: Day {agreement.StartDay}\n" +
            $"Duration: {(agreement.DurationDays > 0 ? $"{agreement.DurationDays} days" : "Indefinite")}\n" +
            $"Description: {agreement.EffectDescription}";

        return row;
    }

    private Control CreateSummitSessionRow(SummitSystem.SummitSession summit)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", GameTheme.SpaceM);
        row.AddThemeStyleboxOverride("panel", GameTheme.CardBox());
        row.MouseFilter = Control.MouseFilterEnum.Pass;

        // Summit type and host
        var leftBox = new VBoxContainer();
        leftBox.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;

        var headerRow = new HBoxContainer();
        headerRow.AddThemeConstantOverride("separation", GameTheme.SpaceS);

        var typeLabel = new Label { Text = summit.Type.ToString() };
        typeLabel.AddThemeFontSizeOverride("font_size", GameTheme.FontSizeNormal);
        typeLabel.AddThemeColorOverride("font_color", GameTheme.GoldBright);
        headerRow.AddChild(typeLabel);

        var hostFlag = new FlagBox { CustomMinimumSize = new Vector2(24, 16) };
        hostFlag.SetCountry(summit.HostCountryId);
        headerRow.AddChild(hostFlag);

        var hostLabel = new Label { Text = $"Host: {CountryDatabase.Get(summit.HostCountryId)?.Name ?? summit.HostCountryId}" };
        hostLabel.AddThemeFontSizeOverride("font_size", GameTheme.FontSizeSmall);
        hostLabel.AddThemeColorOverride("font_color", GameTheme.TextSecondary);
        headerRow.AddChild(hostLabel);

        leftBox.AddChild(headerRow);

        // Dates and duration
        var dateLabel = new Label { Text = $"Start: Day {summit.StartDay}  •  Duration: {summit.DurationDays} days  •  Participants: {summit.Participants.Count(p => p.Attended)}" };
        dateLabel.AddThemeFontSizeOverride("font_size", GameTheme.FontSizeSmall);
        dateLabel.AddThemeColorOverride("font_color", GameTheme.TextSecondary);
        leftBox.AddChild(dateLabel);

        // Communique info (for concluded)
        if (summit.State == SummitSystem.SummitState.Concluded && summit.Communique != null)
        {
            var commLabel = new Label
            {
                Text = $"Communiqué: {summit.Communique.Tone}  •  Signatories: {summit.Communique.SupportCount}  •  Walkouts: {summit.Participants.Count(p => p.WalkedOut)}"
            };
            commLabel.AddThemeFontSizeOverride("font_size", GameTheme.FontSizeSmall);
            commLabel.AddThemeColorOverride("font_color", summit.Communique.Tone == SummitSystem.CommuniqueTone.Consensus ? GameTheme.Green :
                                              summit.Communique.Tone == SummitSystem.CommuniqueTone.Walkout ? GameTheme.Red : GameTheme.Yellow);
            leftBox.AddChild(commLabel);

            // Sidelines meetings count
            var sidelinesCount = SummitSystem.SidelinesMeetings.Count(m => m.SummitId == summit.Id);
            var sidelinesLabel = new Label { Text = $"Sidelines Meetings: {sidelinesCount}" };
            sidelinesLabel.AddThemeFontSizeOverride("font_size", GameTheme.FontSizeSmall);
            sidelinesLabel.AddThemeColorOverride("font_color", GameTheme.TextMuted);
            leftBox.AddChild(sidelinesLabel);
        }

        row.AddChild(leftBox);

        // Status badge
        var statusText = summit.State.ToString();
        var statusColor = summit.State switch
        {
            SummitSystem.SummitState.Concluded => GameTheme.Green,
            SummitSystem.SummitState.InProgress => GameTheme.Orange,
            SummitSystem.SummitState.Cancelled => GameTheme.Red,
            _ => GameTheme.TextMuted
        };

        var statusChip = new Label { Text = statusText };
        statusChip.AddThemeFontSizeOverride("font_size", GameTheme.FontSizeSmall);
        statusChip.AddThemeColorOverride("font_color", statusColor);
        statusChip.AddThemeStyleboxOverride("panel", GameTheme.CardBox(statusColor));
        statusChip.SizeFlagsHorizontal = Control.SizeFlags.ShrinkEnd;
        row.AddChild(statusChip);

        // Tooltip
        var tooltip = $"Summit: {summit.Type}\n" +
            $"Host: {CountryDatabase.Get(summit.HostCountryId)?.Name ?? summit.HostCountryId}\n" +
            $"State: {summit.State}\n" +
            $"Start Day: {summit.StartDay}\n" +
            $"Duration: {summit.DurationDays} days\n" +
            $"Participants: {summit.Participants.Count(p => p.Attended)}";

        if (summit.Communique != null)
        {
            tooltip += $"\nCommuniqué Tone: {summit.Communique.Tone}\n" +
                $"Signatories: {summit.Communique.SupportCount}\n" +
                $"Walkouts: {summit.Participants.Count(p => p.WalkedOut)}";
        }

        row.TooltipText = tooltip;

        return row;
    }

    private Control CreateSidelinesMeetingRow(SummitSystem.SidelinesMeeting meeting)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", GameTheme.SpaceM);
        row.AddThemeStyleboxOverride("panel", GameTheme.CardBox());
        row.MouseFilter = Control.MouseFilterEnum.Pass;

        // Countries
        var leftBox = new VBoxContainer();
        leftBox.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;

        var countriesRow = new HBoxContainer();
        countriesRow.AddThemeConstantOverride("separation", GameTheme.SpaceS);

        var flagA = new FlagBox { CustomMinimumSize = new Vector2(24, 16) };
        flagA.SetCountry(meeting.CountryA);
        countriesRow.AddChild(flagA);

        var labelA = new Label { Text = CountryDatabase.Get(meeting.CountryA)?.Name ?? meeting.CountryA };
        labelA.AddThemeFontSizeOverride("font_size", GameTheme.FontSizeNormal);
        labelA.AddThemeColorOverride("font_color", GameTheme.TextPrimary);
        countriesRow.AddChild(labelA);

        var arrowLabel = new Label { Text = "↔" };
        arrowLabel.AddThemeFontSizeOverride("font_size", GameTheme.FontSizeNormal);
        arrowLabel.AddThemeColorOverride("font_color", GameTheme.TextMuted);
        countriesRow.AddChild(arrowLabel);

        var flagB = new FlagBox { CustomMinimumSize = new Vector2(24, 16) };
        flagB.SetCountry(meeting.CountryB);
        countriesRow.AddChild(flagB);

        var labelB = new Label { Text = CountryDatabase.Get(meeting.CountryB)?.Name ?? meeting.CountryB };
        labelB.AddThemeFontSizeOverride("font_size", GameTheme.FontSizeNormal);
        labelB.AddThemeColorOverride("font_color", GameTheme.TextPrimary);
        countriesRow.AddChild(labelB);

        leftBox.AddChild(countriesRow);

        // Meeting info
        var infoLabel = new Label
        {
            Text = $"Summit: {meeting.SummitId}  •  Day {meeting.Day}  •  Outcome: {meeting.Outcome}  •  Score: {meeting.SuccessScore:F1}"
        };
        infoLabel.AddThemeFontSizeOverride("font_size", GameTheme.FontSizeSmall);
        infoLabel.AddThemeColorOverride("font_color", GameTheme.TextSecondary);
        leftBox.AddChild(infoLabel);

        // Agreed items
        if (meeting.AgreedItems.Count > 0)
        {
            var itemsText = string.Join(", ", meeting.AgreedItems.Select(i => i.Type.ToString()));
            var itemsLabel = new Label { Text = $"Agreed: {itemsText}" };
            itemsLabel.AddThemeFontSizeOverride("font_size", GameTheme.FontSizeSmall);
            itemsLabel.AddThemeColorOverride("font_color", GameTheme.Green);
            leftBox.AddChild(itemsLabel);
        }

        row.AddChild(leftBox);

        // Outcome badge
        var outcomeColor = meeting.Outcome switch
        {
            SummitSystem.SidelinesOutcome.Success => GameTheme.Green,
            SummitSystem.SidelinesOutcome.Partial => GameTheme.Yellow,
            SummitSystem.SidelinesOutcome.Failed => GameTheme.Red,
            SummitSystem.SidelinesOutcome.Walkout => GameTheme.Red,
            _ => GameTheme.TextMuted
        };

        var outcomeChip = new Label { Text = meeting.Outcome.ToString() };
        outcomeChip.AddThemeFontSizeOverride("font_size", GameTheme.FontSizeSmall);
        outcomeChip.AddThemeColorOverride("font_color", outcomeColor);
        outcomeChip.AddThemeStyleboxOverride("panel", GameTheme.CardBox(outcomeColor));
        outcomeChip.SizeFlagsHorizontal = Control.SizeFlags.ShrinkEnd;
        row.AddChild(outcomeChip);

        // Tooltip
        var tooltip = $"Sidelines Meeting: {meeting.Id}\n" +
            $"{CountryDatabase.Get(meeting.CountryA)?.Name ?? meeting.CountryA} ↔ {CountryDatabase.Get(meeting.CountryB)?.Name ?? meeting.CountryB}\n" +
            $"Summit: {meeting.SummitId}\n" +
            $"Day: {meeting.Day}\n" +
            $"Outcome: {meeting.Outcome}\n" +
            $"Success Score: {meeting.SuccessScore:F1}";

        if (meeting.AgreedItems.Count > 0)
        {
            tooltip += "\nAgreed Items:";
            foreach (var item in meeting.AgreedItems)
            {
                tooltip += $"\n  • {item.Type}: {item.Description}";
            }
        }

        row.TooltipText = tooltip;

        return row;
    }
}
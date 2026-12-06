using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

/// <summary>
/// M63.4: Character Legacy Panel (Karakter Miras Paneli)
/// - Sekmeler: Karakter (yaşlanma/sağlık/enerji), Halefler (adayı/yetiştirme/devir), Miras Geçmişi
/// - HUD LEGACY butonundan açılır
/// - Basit panel implementation for headless test compatibility
/// </summary>
public partial class CharacterLegacyPanel : GamePanel
{
    public static bool IsOpen { get; private set; }

    // === UI Components ===
    private TabBar _tabBar;
    private VBoxContainer _contentContainer;
    private ScrollContainer _contentScroll;
    private EmptyState _emptyState;

    private static readonly string[] TabIds = { "Character", "Heirs", "Legacy" };
    private static readonly string[] TabLabels = { "CHARACTER", "HEIRS", "LEGACY" };

    private string _activeTab = "Character";

    public static void OpenUnder(Node parent)
    {
        if (IsOpen) return;

        GD.Print("[CharacterLegacyPanel] OpenUnder — parent=" + (parent?.GetType().Name ?? "null"));
        var panel = new CharacterLegacyPanel();
        parent.AddChild(panel);
    }

    public override void _Ready()
    {
        Title = "CHARACTER LEGACY";
        MinSize = new Vector2(1080, 600);
        MaxSize = new Vector2(1152, 648);
        Draggable = false;
        Closable = true;
        Modal = true;
        AutoCenter = true;

        base._Ready();

        ProcessMode = ProcessModeEnum.Always;
        BuildUi();
        ConnectSignals();
        RefreshContent();
        IsOpen = true;

        GD.Print("CharacterLegacyPanel: hazır (M63.4)");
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
            Close();
        }
    }

    private void BuildUi()
    {
        var content = ContentContainer;
        content.AddThemeConstantOverride("separation", GameTheme.SpaceM);

        // === Category Tabs ===
        _tabBar = new TabBar
        {
            TabIds = TabIds,
            TabLabels = TabLabels,
            SelectedIndex = 0,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        _tabBar.TabChanged += OnTabChanged;
        content.AddChild(_tabBar);

        // === Content Scroll ===
        _contentScroll = new ScrollContainer
        {
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled
        };
        content.AddChild(_contentScroll);

        _contentContainer = new VBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ShrinkBegin
        };
        _contentContainer.AddThemeConstantOverride("separation", GameTheme.SpaceM);
        _contentScroll.AddChild(_contentContainer);

        // === Empty State ===
        _emptyState = new EmptyState
        {
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        _contentContainer.AddChild(_emptyState);
    }

    private void ConnectSignals()
    {
        CloseRequested += OnCloseRequested;
    }

    private void OnCloseRequested()
    {
        IsOpen = false;
        GD.Print("[CharacterLegacyPanel] Kapatıldı");
    }

    private void OnTabChanged(string tabId, int index)
    {
        if (index >= 0 && index < TabIds.Length)
        {
            _activeTab = TabIds[index];
            RefreshContent();
        }
    }

    private void RefreshContent()
    {
        foreach (var child in _contentContainer.GetChildren())
        {
            if (child != _emptyState)
                child.QueueFree();
        }

        if (!GameManager.IsAvailable || !GameManager.Instance.HasPlayer)
        {
            ShowEmptyState("No Player Country", "Start a game to view character legacy.");
            return;
        }

        var gm = GameManager.Instance;
        var playerId = gm.PlayerCountryId;
        var playerData = gm.PlayerCountryData;
        var character = gm.PlayerCharacter;

        switch (_activeTab)
        {
            case "Character":
                BuildCharacterTab(character, playerData);
                break;
            case "Heirs":
                BuildHeirsTab(playerId);
                break;
            case "Legacy":
                BuildLegacyTab(playerId);
                break;
        }
    }

    private void ShowEmptyState(string title, string message)
    {
        _emptyState.Visible = true;
        _emptyState.SetContent(title, message, "info");
        _contentScroll.Visible = false;
    }

    private void HideEmptyState()
    {
        _emptyState.Visible = false;
        _contentScroll.Visible = true;
    }

    // ===== CHARACTER TAB =====

    private void BuildCharacterTab(Character character, CountryData playerData)
    {
        HideEmptyState();

        if (character == null)
        {
            ShowEmptyState("No Character", "Character not created yet.");
            return;
        }

        var healthState = CharacterAgingSystem.GetHealthState(playerData.Id);

        // Basic Info
        var infoGrid = new GridContainer
        {
            Columns = 4,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        _contentContainer.AddChild(infoGrid);

        AddInfoRow(infoGrid, "Name", character.FullName);
        AddInfoRow(infoGrid, "Age", healthState?.Age.ToString() ?? character.Age.ToString());
        AddInfoRow(infoGrid, "Background", Character.BackgroundLabel(character.Background));
        AddInfoRow(infoGrid, "Country", playerData?.Name ?? "—");

        // Health / Energy / Stress bars
        var statsContainer = new HBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        _contentContainer.AddChild(statsContainer);

        if (healthState != null)
        {
            AddStatBar(statsContainer, "HEALTH", healthState.Health, 100, Colors.Green);
            AddStatBar(statsContainer, "ENERGY", healthState.Energy, 100, Colors.Blue);
            AddStatBar(statsContainer, "STRESS", healthState.Stress, 100, Colors.Red);
            AddStatBar(statsContainer, "YEARS IN OFFICE", healthState.YearsInOffice, 50, Colors.Gold);
        }

        // Traits
        var traitsLabel = new Label
        {
            Text = "TRAITS: " + (character.Traits.Count > 0 ? string.Join(", ", character.Traits) : "None"),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        traitsLabel.AddThemeColorOverride("font_color", GameTheme.TextSecondary);
        _contentContainer.AddChild(traitsLabel);

        // Health History
        if (healthState?.History?.Count > 0)
        {
            var historyLabel = new Label
            {
                Text = "HEALTH HISTORY:",
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
            };
            historyLabel.AddThemeColorOverride("font_color", GameTheme.TextSecondary);
            _contentContainer.AddChild(historyLabel);

            foreach (var evt in healthState.History.Take(10))
            {
                var row = new HBoxContainer();
                var typeChip = new Chip
                {
                    Text = evt.Type.ToString(),
                    ChipVariant =GetChipVariantForHealthEvent(evt.Type),
                    SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin
                };
                row.AddChild(typeChip);

                var descLabel = new Label
                {
                    Text = $"Age {evt.Age}: {evt.Description} (Health:{evt.HealthImpact:+#;-#;0}, Energy:{evt.EnergyImpact:+#;-#;0}, Stress:{evt.StressImpact:+#;-#;0}, {evt.DurationDays}d)",
                    SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                    HorizontalAlignment = HorizontalAlignment.Left
                };
                row.AddChild(descLabel);
                _contentContainer.AddChild(row);
            }
        }

        // Chronic Condition
        if (healthState?.HasChronicCondition == true)
        {
            var chronicChip = new Chip
            {
                Text = $"CHRONIC: {healthState.ChronicConditionId} (Severity: {healthState.ChronicConditionSeverity})",
                ChipVariant =Chip.Variant.Danger,
                SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin
            };
            _contentContainer.AddChild(chronicChip);
        }

        // Attributes
        if (character != null)
        {
            var attrLabel = new Label
            {
                Text = "ATTRIBUTES:",
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
            };
            attrLabel.AddThemeColorOverride("font_color", GameTheme.TextSecondary);
            _contentContainer.AddChild(attrLabel);

            var attrGrid = new GridContainer
            {
                Columns = 4,
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
            };
            _contentContainer.AddChild(attrGrid);

            AddAttrRow(attrGrid, "Diplomacy", character.Diplomacy);
            AddAttrRow(attrGrid, "Administration", character.Administration);
            AddAttrRow(attrGrid, "Intelligence", character.Intelligence);
            AddAttrRow(attrGrid, "Charisma", character.Charisma);
            AddAttrRow(attrGrid, "Military", character.Military);
            AddAttrRow(attrGrid, "Economy", character.Economy);
            AddAttrRow(attrGrid, "Law", character.Law);
        }
    }

    // ===== HEIRS TAB =====

    private void BuildHeirsTab(string countryId)
    {
        HideEmptyState();

        var process = SuccessionSystem.GetActiveProcess(countryId);
        var candidates = SuccessionSystem.GetCandidatesForCountry(countryId);

        if (process != null)
        {
            var headerBox = new HBoxContainer();
            var statusChip = new Chip
            {
                Text = $"STATUS: {process.Status}",
                ChipVariant =GetChipVariantForSuccessionStatus(process.Status),
                SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin
            };
            headerBox.AddChild(statusChip);

            var progressBar = new ProgressBar
            {
                Value = process.TrainingProgress,
                MaxValue = 100,
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
            };
            headerBox.AddChild(progressBar);
            _contentContainer.AddChild(headerBox);

            if (!string.IsNullOrEmpty(process.HeirId))
            {
                var heir = candidates.FirstOrDefault(c => c.Id == process.HeirId);
                if (heir != null)
                {
                    BuildHeirCard(heir, true, process);
                }
            }
        }

        var candidatesLabel = new Label
        {
            Text = "CANDIDATES:",
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        candidatesLabel.AddThemeColorOverride("font_color", GameTheme.TextSecondary);
        _contentContainer.AddChild(candidatesLabel);

        if (candidates.Count == 0)
        {
            var noResults = new Label
            {
                Text = "No candidates found.",
                HorizontalAlignment = HorizontalAlignment.Center,
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
            };
            noResults.AddThemeColorOverride("font_color", GameTheme.TextDisabled);
            _contentContainer.AddChild(noResults);
        }
        else
        {
            foreach (var candidate in candidates)
            {
                BuildHeirCard(candidate, candidate.IsDesignated, process);
            }
        }
    }

    private void BuildHeirCard(SuccessionSystem.HeirCandidate candidate, bool isDesignated, SuccessionSystem.SuccessionProcess process)
    {
        var card = new VBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        card.AddThemeStyleboxOverride("panel", GameTheme.CardBox());
        _contentContainer.AddChild(card);

        // Header
        var header = new HBoxContainer();
        var nameLabel = new Label
        {
            Text = $"{candidate.FirstName} {candidate.LastName} (Age {candidate.Age}, {candidate.OriginDetail})",
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            HorizontalAlignment = HorizontalAlignment.Left
        };
        nameLabel.AddThemeColorOverride("font_color", GameTheme.TextPrimary);
        header.AddChild(nameLabel);

        var originChip = new Chip
        {
            Text = candidate.Origin.ToString(),
            ChipVariant =GetChipVariantForOrigin(candidate.Origin),
            SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin
        };
        header.AddChild(originChip);

        if (isDesignated)
        {
            var designatedChip = new Chip
            {
                Text = "DESIGNATED HEIR",
                ChipVariant =Chip.Variant.Success,
                SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin
            };
            header.AddChild(designatedChip);
        }
        card.AddChild(header);

        // Stats row
        var statsBox = new HBoxContainer();
        AddMiniStatBar(statsBox, "Loyalty", candidate.Loyalty, 100, Colors.Green);
        AddMiniStatBar(statsBox, "Competence", candidate.Competence, 100, Colors.Blue);
        AddMiniStatBar(statsBox, "Popularity", candidate.Popularity, 100, Colors.Gold);
        AddMiniStatBar(statsBox, "Training", candidate.TrainingLevel * 20, 100, Colors.Purple);
        card.AddChild(statsBox);

        // Traits
        if (candidate.Traits.Count > 0)
        {
            var traitsBox = new HBoxContainer();
            var traitsLabel = new Label
            {
                Text = "Traits: " + string.Join(", ", candidate.Traits),
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
            };
            traitsLabel.AddThemeColorOverride("font_color", GameTheme.TextSecondary);
            traitsBox.AddChild(traitsLabel);
            card.AddChild(traitsBox);
        }

        // Process events
        if (isDesignated && process?.Events?.Count > 0)
        {
            var eventsLabel = new Label
            {
                Text = "Recent Events:",
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
            };
            eventsLabel.AddThemeColorOverride("font_color", GameTheme.TextSecondary);
            card.AddChild(eventsLabel);

            foreach (var evt in process.Events.Take(5))
            {
                var evtRow = new HBoxContainer();
                var evtChip = new Chip
                {
                    Text = evt.Type.ToString(),
                    ChipVariant =GetChipVariantForSuccessionEvent(evt.Type),
                    SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin
                };
                evtRow.AddChild(evtChip);

                var descLabel = new Label
                {
                    Text = evt.Description,
                    SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
                };
                evtRow.AddChild(descLabel);
                card.AddChild(evtRow);
            }
        }

        // Separator
        var sep = new HSeparator();
        card.AddChild(sep);
    }

    // ===== LEGACY TAB =====

    private void BuildLegacyTab(string countryId)
    {
        HideEmptyState();

        var completed = SuccessionSystem.CompletedProcesses
            .Where(p => p.CountryId == countryId)
            .ToList();

        if (completed.Count == 0)
        {
            ShowEmptyState("No Legacy Yet", "No completed successions for this country.");
            return;
        }

        var label = new Label
        {
            Text = "COMPLETED SUCCESSIONS:",
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        label.AddThemeColorOverride("font_color", GameTheme.TextSecondary);
        _contentContainer.AddChild(label);

        foreach (var proc in completed)
        {
            var card = new VBoxContainer
            {
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
            };
            card.AddThemeStyleboxOverride("panel", GameTheme.CardBox());
            _contentContainer.AddChild(card);

            var header = new HBoxContainer();
            var nameLabel = new Label
            {
                Text = $"Succession: {proc.HeirId} → Leader ({proc.CompletionReason})",
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
            };
            header.AddChild(nameLabel);

            var dateLabel = new Label
            {
                Text = $"Day {proc.CompletedDay} ({proc.CompletionReason})",
                SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin
            };
            dateLabel.AddThemeColorOverride("font_color", GameTheme.TextSecondary);
            header.AddChild(dateLabel);
            card.AddChild(header);

            var detailsBox = new HBoxContainer();
            AddMiniStatBar(detailsBox, "Training", proc.TrainingProgress, 100, Colors.Purple);
            var eventsCount = new Label
            {
                Text = $"Events: {proc.Events?.Count ?? 0}",
                SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin
            };
            detailsBox.AddChild(eventsCount);
            card.AddChild(detailsBox);

            var sep = new HSeparator();
            card.AddChild(sep);
        }
    }

    // ===== HELPER METHODS =====

    private void AddInfoRow(GridContainer grid, string label, string value)
    {
        var labelNode = new Label
        {
            Text = label + ":",
            HorizontalAlignment = HorizontalAlignment.Right,
            SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin
        };
        labelNode.AddThemeColorOverride("font_color", GameTheme.TextSecondary);
        grid.AddChild(labelNode);

        var valueNode = new Label
        {
            Text = value,
            HorizontalAlignment = HorizontalAlignment.Left,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        grid.AddChild(valueNode);
    }

    private void AddAttrRow(GridContainer grid, string label, int value)
    {
        var labelNode = new Label
        {
            Text = label,
            HorizontalAlignment = HorizontalAlignment.Right
        };
        labelNode.AddThemeColorOverride("font_color", GameTheme.TextSecondary);
        grid.AddChild(labelNode);

        var valueNode = new Label
        {
            Text = value.ToString(),
            HorizontalAlignment = HorizontalAlignment.Center,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        if (value >= 70) valueNode.AddThemeColorOverride("font_color", Colors.Green);
        else if (value >= 50) valueNode.AddThemeColorOverride("font_color", Colors.Gold);
        else valueNode.AddThemeColorOverride("font_color", Colors.Red);
        grid.AddChild(valueNode);
    }

    private void AddStatBar(HBoxContainer container, string label, int value, int max, Color color)
    {
        var box = new VBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };

        var labelNode = new Label
        {
            Text = label,
            HorizontalAlignment = HorizontalAlignment.Center,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        labelNode.AddThemeColorOverride("font_color", GameTheme.TextSecondary);
        labelNode.AddThemeFontSizeOverride("font_size", GameTheme.FontSizeSmall);
        box.AddChild(labelNode);

        var bar = new ProgressBar
        {
            Value = value,
            MaxValue = max,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        bar.AddThemeColorOverride("fill", color);
        box.AddChild(bar);

        var valueLabel = new Label
        {
            Text = $"{value}/{max}",
            HorizontalAlignment = HorizontalAlignment.Center,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        valueLabel.AddThemeFontSizeOverride("font_size", GameTheme.FontSizeSmall);
        box.AddChild(valueLabel);

        container.AddChild(box);
    }

    private void AddMiniStatBar(HBoxContainer container, string label, int value, int max, Color color)
    {
        var box = new VBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };

        var labelNode = new Label
        {
            Text = label,
            HorizontalAlignment = HorizontalAlignment.Center,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        labelNode.AddThemeFontSizeOverride("font_size", GameTheme.FontSizeSmall);
        labelNode.AddThemeColorOverride("font_color", GameTheme.TextSecondary);
        box.AddChild(labelNode);

        var bar = new ProgressBar
        {
            Value = value,
            MaxValue = max,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        bar.AddThemeColorOverride("fill", color);
        box.AddChild(bar);

        var valueLabel = new Label
        {
            Text = value.ToString(),
            HorizontalAlignment = HorizontalAlignment.Center,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        valueLabel.AddThemeFontSizeOverride("font_size", GameTheme.FontSizeSmall);
        box.AddChild(valueLabel);

        container.AddChild(box);
    }

    private Chip.Variant GetChipVariantForHealthEvent(CharacterAgingSystem.HealthEventType type)
    {
        return type switch
        {
            CharacterAgingSystem.HealthEventType.MajorIllness => Chip.Variant.Danger,
            CharacterAgingSystem.HealthEventType.ChronicOnset => Chip.Variant.Danger,
            CharacterAgingSystem.HealthEventType.ChronicFlareup => Chip.Variant.Warning,
            CharacterAgingSystem.HealthEventType.Injury => Chip.Variant.Warning,
            CharacterAgingSystem.HealthEventType.StressBurnout => Chip.Variant.Warning,
            CharacterAgingSystem.HealthEventType.MentalHealth => Chip.Variant.Warning,
            CharacterAgingSystem.HealthEventType.Recovery => Chip.Variant.Success,
            CharacterAgingSystem.HealthEventType.Checkup => Chip.Variant.Info,
            _ => Chip.Variant.Info
        };
    }

    private Chip.Variant GetChipVariantForSuccessionStatus(SuccessionSystem.SuccessionStatus status)
    {
        return status switch
        {
            SuccessionSystem.SuccessionStatus.Planning => Chip.Variant.Info,
            SuccessionSystem.SuccessionStatus.Designated => Chip.Variant.Primary,
            SuccessionSystem.SuccessionStatus.Training => Chip.Variant.Warning,
            SuccessionSystem.SuccessionStatus.Ready => Chip.Variant.Success,
            SuccessionSystem.SuccessionStatus.InTransition => Chip.Variant.Danger,
            SuccessionSystem.SuccessionStatus.Completed => Chip.Variant.Success,
            SuccessionSystem.SuccessionStatus.Failed => Chip.Variant.Danger,
            SuccessionSystem.SuccessionStatus.Cancelled => Chip.Variant.Default,
            _ => Chip.Variant.Info
        };
    }

    private Chip.Variant GetChipVariantForOrigin(SuccessionSystem.SuccessionOrigin origin)
    {
        return origin switch
        {
            SuccessionSystem.SuccessionOrigin.PartySenior => Chip.Variant.Primary,
            SuccessionSystem.SuccessionOrigin.PartyJunior => Chip.Variant.Info,
            SuccessionSystem.SuccessionOrigin.FamilyMember => Chip.Variant.Special,
            SuccessionSystem.SuccessionOrigin.CloseAssociate => Chip.Variant.Success,
            SuccessionSystem.SuccessionOrigin.MilitaryOfficer => Chip.Variant.Danger,
            SuccessionSystem.SuccessionOrigin.Technocrat => Chip.Variant.Info,
            SuccessionSystem.SuccessionOrigin.OppositionFigure => Chip.Variant.Warning,
            SuccessionSystem.SuccessionOrigin.External => Chip.Variant.Primary,
            _ => Chip.Variant.Info
        };
    }

    private Chip.Variant GetChipVariantForSuccessionEvent(SuccessionSystem.SuccessionEventType type)
    {
        return type switch
        {
            SuccessionSystem.SuccessionEventType.ScandalRisk => Chip.Variant.Danger,
            SuccessionSystem.SuccessionEventType.HealthScare => Chip.Variant.Warning,
            SuccessionSystem.SuccessionEventType.OppositionChallenge => Chip.Variant.Warning,
            SuccessionSystem.SuccessionEventType.CrisisTest => Chip.Variant.Primary,
            SuccessionSystem.SuccessionEventType.PublicAppearance => Chip.Variant.Info,
            SuccessionSystem.SuccessionEventType.PartyEndorsement => Chip.Variant.Success,
            SuccessionSystem.SuccessionEventType.MentorAdvice => Chip.Variant.Success,
            SuccessionSystem.SuccessionEventType.ForeignTrip => Chip.Variant.Info,
            SuccessionSystem.SuccessionEventType.PolicyAnnouncement => Chip.Variant.Primary,
            SuccessionSystem.SuccessionEventType.DesignationCeremony => Chip.Variant.Special,
            SuccessionSystem.SuccessionEventType.TransitionStarted => Chip.Variant.Danger,
            SuccessionSystem.SuccessionEventType.SuccessionCompleted => Chip.Variant.Success,
            _ => Chip.Variant.Info
        };
    }
}
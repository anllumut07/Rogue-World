using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

/// <summary>
/// M60.2: Münazara Paneli
/// TV münazarası sonuçlarını gösterir: turlar, argümanlar, skorlar, basın baskısı.
/// GameTheme + reusable UI components kullanır.
/// </summary>
public partial class DebatePanel : GamePanel
{
    public static bool IsOpen { get; private set; } = false;

    private VBoxContainer _contentContainer;
    private Label _titleLabel;
    private Label _opponentLabel;
    private Label _outcomeLabel;
    private Label _totalSwingLabel;
    private VBoxContainer _roundsContainer;
    private Button _closeButton;
    private EmptyState _emptyState;

    private DebateSystem.DebateEvent _debate;
    private string _countryId = "";
    private string _opponentId = "";

    public static void OpenUnder(Node parent, DebateSystem.DebateEvent debate)
    {
        if (IsOpen) return;
        var panel = new DebatePanel();
        panel._debate = debate;
        parent.AddChild(panel);
    }

    public static void OpenLastUnder(Node parent, string countryId)
    {
        if (IsOpen) return;
        var history = DebateSystem.GetHistory(countryId);
        if (history.Count == 0) return;
        var debate = history[history.Count - 1];
        var panel = new DebatePanel();
        panel._debate = debate;
        parent.AddChild(panel);
    }

    public override void _Ready()
    {
        // Configure GamePanel properties
        Title = "TV MÜNAZARASI";
        MinSize = new Vector2(900, 600);
        MaxSize = new Vector2(1152, 800);
        Draggable = false;
        Closable = true;
        Modal = true;
        AutoCenter = true;

        base._Ready();

        ProcessMode = ProcessModeEnum.Always;
        BuildUi();
        Refresh();
        IsOpen = true;
    }

    public override void _ExitTree()
    {
        IsOpen = false;
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is InputEventKey key && key.Pressed && !key.Echo && key.Keycode == Key.Escape)
        {
            GetViewport().SetInputAsHandled();
            Close();
        }
    }

    private void BuildUi()
    {
        _contentContainer = ContentContainer as VBoxContainer;
        _contentContainer.AddThemeConstantOverride("separation", GameTheme.SpaceM);

        // Title
        _titleLabel = new Label();
        _titleLabel.AddThemeFontSizeOverride("font_size", GameTheme.FontSizeLarge);
        _titleLabel.AddThemeColorOverride("font_color", GameTheme.GoldBright);
        _contentContainer.AddChild(_titleLabel);

        // Opponent info
        _opponentLabel = new Label();
        _opponentLabel.AddThemeFontSizeOverride("font_size", GameTheme.FontSizeNormal);
        _opponentLabel.AddThemeColorOverride("font_color", GameTheme.TextSecondary);
        _contentContainer.AddChild(_opponentLabel);

        _contentContainer.AddChild(new HSeparator());

        // Outcome
        _outcomeLabel = new Label();
        _outcomeLabel.AddThemeFontSizeOverride("font_size", GameTheme.FontSizeMedium);
        _contentContainer.AddChild(_outcomeLabel);

        // Total swing
        _totalSwingLabel = new Label();
        _totalSwingLabel.AddThemeFontSizeOverride("font_size", GameTheme.FontSizeMedium);
        _contentContainer.AddChild(_totalSwingLabel);

        _contentContainer.AddChild(new HSeparator());

        // Rounds header
        var roundsHeader = new Label { Text = "MÜNAZARA TURLARI" };
        roundsHeader.AddThemeFontSizeOverride("font_size", GameTheme.FontSizeMedium);
        roundsHeader.AddThemeColorOverride("font_color", GameTheme.GoldBright);
        _contentContainer.AddChild(roundsHeader);

        // Rounds container (scrollable)
        var scrollContainer = new ScrollContainer
        {
            SizeFlagsVertical = Control.SizeFlags.ExpandFill
        };
        _roundsContainer = new VBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        _roundsContainer.AddThemeConstantOverride("separation", GameTheme.SpaceM);
        scrollContainer.AddChild(_roundsContainer);
        _contentContainer.AddChild(scrollContainer);

        // Press pressure info (if any)
        _emptyState = new EmptyState();
        _contentContainer.AddChild(_emptyState);

        // Close button row
        var btnRow = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.End };
        _closeButton = new Button { Text = "KAPAT", FocusMode = Control.FocusModeEnum.None };
        _closeButton.Pressed += Close;
        GameTheme.StyleButton(_closeButton);
        btnRow.AddChild(_closeButton);
        _contentContainer.AddChild(btnRow);
    }

    private void Refresh()
    {
        if (_debate == null) return;

        _countryId = _debate.CountryId;
        _opponentId = _debate.OpponentCountryId;

        var myData = CountryDatabase.Get(_countryId);
        var oppData = CountryDatabase.Get(_opponentId);
        var myLeader = LeaderSystem.GetLeader(_countryId);
        var oppLeader = LeaderSystem.GetLeader(_opponentId);

        // Title
        string myName = myData?.Name ?? _countryId;
        string oppName = oppData?.Name ?? _opponentId;
        _titleLabel.Text = $"TV MÜNAZARASI: {myName} vs {oppName}";

        // Opponent info
        string myLeaderName = myLeader?.FullName ?? "Bilinmiyor";
        string oppLeaderName = oppLeader?.FullName ?? "Bilinmiyor";
        string dateStr = GameManager.Instance?.CurrentDate.ToString("yyyy-MM-dd") ?? "??";
        _opponentLabel.Text = $"{myLeaderName} ({myLeader?.Party ?? "-"}) —vs— {oppLeaderName} ({oppLeader?.Party ?? "-"}) | Tarih: {dateStr} | Toplam Tur: {_debate.Rounds.Count}";

        // Outcome
        Color outcomeColor = _debate.Outcome switch
        {
            DebateSystem.DebateOutcome.PlayerWon => GameTheme.GreenBright,
            DebateSystem.DebateOutcome.PlayerLost => GameTheme.RedBright,
            DebateSystem.DebateOutcome.Draw => GameTheme.YellowBright,
            _ => GameTheme.TextSecondary
        };
        _outcomeLabel.AddThemeColorOverride("font_color", outcomeColor);
        _outcomeLabel.Text = $"SONUÇ: {GetOutcomeText(_debate.Outcome)}";

        // Total swing
        Color swingColor = _debate.TotalSwing > 0 ? GameTheme.GreenBright
                              : _debate.TotalSwing < 0 ? GameTheme.RedBright
                              : GameTheme.YellowBright;
        _totalSwingLabel.AddThemeColorOverride("font_color", swingColor);
        _totalSwingLabel.Text = $"TOPLAM KARARSIZ SEÇMEN ETKİSİ: {_debate.TotalSwing:+#.##;-#.##;0}%";

        // Rounds
        // Clear rounds container
        foreach (var child in _roundsContainer.GetChildren())
            child.QueueFree();
        foreach (var round in _debate.Rounds)
        {
            AddRoundCard(round);
        }

        // Press pressure info
        bool hasPressPressure = Math.Abs(_debate.TotalSwing) >= DebateSystem.PressPressureThreshold;
        if (hasPressPressure)
        {
            _emptyState.Visible = false;
            var pressLabel = new Label();
            pressLabel.AddThemeFontSizeOverride("font_size", GameTheme.FontSizeNormal);
            pressLabel.AddThemeColorOverride("font_color", _debate.TotalSwing > 0 ? GameTheme.GreenBright : GameTheme.RedBright);
            pressLabel.Text = _debate.TotalSwing > 0
                ? "✦ BASIN DESTEĞİ: Münazara zaferi sonrası medya olumlu yorumladı. Kararsız seçmenler tarafınıza kaydı."
                : "✦ BASIN BASKISI: Münazara yenilgisi sonrası medya eleştirdi. Kararsız seçmenler rakibe kaydı.";
            pressLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            _contentContainer.AddChild(pressLabel);
        }
        else
        {
            _emptyState.Visible = true;
            _emptyState.SetContent("📰", "Basın Baskısı Yok", "Münazara sonucu kararsız seçmen üzerinde belirgin bir etki yaratmadı (eşik: ±10%).");
        }
    }

    private void AddRoundCard(DebateSystem.DebateRound round)
    {
        var card = new PanelContainer();
        card.AddThemeStyleboxOverride("panel", GameTheme.CardBox());
        card.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;

        var vbox = new VBoxContainer();
        vbox.AddThemeConstantOverride("separation", GameTheme.SpaceS);
        card.AddChild(vbox);

        // Round header
        var headerRow = new HBoxContainer();
        headerRow.AddThemeConstantOverride("separation", GameTheme.SpaceM);

        var roundLabel = new Label { Text = $"TUR {round.RoundNumber}" };
        roundLabel.AddThemeFontSizeOverride("font_size", GameTheme.FontSizeMedium);
        roundLabel.AddThemeColorOverride("font_color", GameTheme.GoldBright);
        roundLabel.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        headerRow.AddChild(roundLabel);

        var topic = DebateSystem.Topics.GetValueOrDefault(round.TopicId);
        string topicName = topic?.Name ?? round.TopicId;
        var topicLabel = new Label { Text = topicName };
        topicLabel.AddThemeFontSizeOverride("font_size", GameTheme.FontSizeNormal);
        topicLabel.AddThemeColorOverride("font_color", GameTheme.BlueBright);
        headerRow.AddChild(topicLabel);

        vbox.AddChild(headerRow);

        // Arguments
        var argsRow = new HBoxContainer();
        argsRow.AddThemeConstantOverride("separation", GameTheme.SpaceM);

        var playerArg = DebateSystem.Arguments.GetValueOrDefault(round.PlayerArgumentId);
        var oppArg = DebateSystem.Arguments.GetValueOrDefault(round.OpponentArgumentId);

        // Player argument
        var playerBox = new VBoxContainer();
        playerBox.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        var playerTitle = new Label { Text = "SİZ" };
        playerTitle.AddThemeFontSizeOverride("font_size", GameTheme.FontSizeSmall);
        playerTitle.AddThemeColorOverride("font_color", GameTheme.GreenBright);
        playerBox.AddChild(playerTitle);

        var playerArgName = new Label { Text = playerArg?.Name ?? round.PlayerArgumentId };
        playerArgName.AddThemeFontSizeOverride("font_size", GameTheme.FontSizeNormal);
        playerArgName.AddThemeColorOverride("font_color", GameTheme.TextPrimary);
        playerArgName.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        playerBox.AddChild(playerArgName);

        var playerScoreLabel = new Label { Text = $"Skor: {round.PlayerScore:F1}" };
        playerScoreLabel.AddThemeFontSizeOverride("font_size", GameTheme.FontSizeSmall);
        playerScoreLabel.AddThemeColorOverride("font_color", GameTheme.GreenBright);
        playerBox.AddChild(playerScoreLabel);

        argsRow.AddChild(playerBox);

        // VS separator
        var vsLabel = new Label { Text = "vs" };
        vsLabel.AddThemeFontSizeOverride("font_size", GameTheme.FontSizeMedium);
        vsLabel.AddThemeColorOverride("font_color", GameTheme.GoldBright);
        vsLabel.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        argsRow.AddChild(vsLabel);

        // Opponent argument
        var oppBox = new VBoxContainer();
        oppBox.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        var oppTitle = new Label { Text = "RAKİP" };
        oppTitle.AddThemeFontSizeOverride("font_size", GameTheme.FontSizeSmall);
        oppTitle.AddThemeColorOverride("font_color", GameTheme.RedBright);
        oppBox.AddChild(oppTitle);

        var oppArgName = new Label { Text = oppArg?.Name ?? round.OpponentArgumentId };
        oppArgName.AddThemeFontSizeOverride("font_size", GameTheme.FontSizeNormal);
        oppArgName.AddThemeColorOverride("font_color", GameTheme.TextPrimary);
        oppArgName.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        oppBox.AddChild(oppArgName);

        var oppScoreLabel = new Label { Text = $"Skor: {round.OpponentScore:F1}" };
        oppScoreLabel.AddThemeFontSizeOverride("font_size", GameTheme.FontSizeSmall);
        oppScoreLabel.AddThemeColorOverride("font_color", GameTheme.RedBright);
        oppBox.AddChild(oppScoreLabel);

        argsRow.AddChild(oppBox);
        vbox.AddChild(argsRow);

        // Swing effect
        var swingRow = new HBoxContainer();
        var swingLabel = new Label { Text = $"Kararsız Seçmen Etkisi: {round.SwingEffect:+#.##;-#.##;0}%" };
        swingLabel.AddThemeFontSizeOverride("font_size", GameTheme.FontSizeNormal);
        Color swingColor = round.SwingEffect > 0 ? GameTheme.GreenBright
                                : round.SwingEffect < 0 ? GameTheme.RedBright
                                : GameTheme.YellowBright;
        swingLabel.AddThemeColorOverride("font_color", swingColor);
        swingRow.AddChild(swingLabel);

        var narrativeLabel = new Label { Text = round.Narrative };
        narrativeLabel.AddThemeFontSizeOverride("font_size", GameTheme.FontSizeSmall);
        narrativeLabel.AddThemeColorOverride("font_color", GameTheme.TextSecondary);
        narrativeLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        narrativeLabel.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        swingRow.AddChild(narrativeLabel);

        vbox.AddChild(swingRow);

        // Separator
        vbox.AddChild(new HSeparator());

        _roundsContainer.AddChild(card);
    }

    private string GetOutcomeText(DebateSystem.DebateOutcome outcome)
    {
        return outcome switch
        {
            DebateSystem.DebateOutcome.PlayerWon => "KAZANANDINIZ — Kararsız seçmenler tarafınıza kaydı",
            DebateSystem.DebateOutcome.PlayerLost => "KAYBETTİNİZ — Kararsız seçmenler rakibe kaydı",
            DebateSystem.DebateOutcome.Draw => "BERABERE — Kararsız seçmenler kararsız kaldı",
            _ => "BELİRSİZ"
        };
    }

    public override void Close()
    {
        GD.Print("DebatePanel: kapatılıyor");
        base.Close();
    }
}
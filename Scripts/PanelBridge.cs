using Godot;

// Bridge class to expose panel creation methods to GDScript
// Registered as an autoload singleton via AutoloadRegistrar.RegisterSingletons()
[GlobalClass]
public partial class PanelBridge : Node
{
    public static PanelBridge Instance { get; private set; }

    public override void _Ready()
    {
        Instance = this;
        GD.Print("[PanelBridge] Ready");
    }

    public ScenarioSelectPanel CreateScenarioSelectPanel()
    {
        return new ScenarioSelectPanel();
    }

    public LibraryPanel CreateLibraryPanel()
    {
        return new LibraryPanel();
    }

    public LoadGamePanel CreateLoadGamePanel()
    {
        return new LoadGamePanel();
    }

    public SettingsPanel CreateSettingsPanel()
    {
        return new SettingsPanel();
    }

    public AudioSystemBridge CreateAudioSystemBridge()
    {
        return new AudioSystemBridge();
    }

    // Expose ModalHost.AddUnder to GDScript
    public void ModalHostAddUnder(Node parent, Node panel)
    {
        ModalHost.AddUnder(parent, panel);
    }

    public override void _ExitTree()
    {
        Instance = null;
    }
}
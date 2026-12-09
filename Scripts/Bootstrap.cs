using Godot;
using System;

// Bootstrap scene: loads the real main menu after C# is initialized.
// This is a C# script to ensure C# assembly loads and singletons register.
// Also provides static method for GDScript bootstrap to initialize singletons.
public partial class Bootstrap : Node
{
    // Static method called from GDScript bootstrap to initialize C# singletons
    public static void InitializeSingletons()
    {
        GD.Print("[BootstrapCS] Initializing C# singletons...");
        AutoloadRegistrar.RegisterSingletons();
    }

    public override void _Ready()
    {
        GD.Print("[Bootstrap] Starting C# bootstrap...");

        // Force C# assembly to load and register singletons
        InitializeSingletons();
        GD.Print("[Bootstrap] Singletons initialized");

        GD.Print("[Bootstrap] C# singletons initialized, waiting a frame...");

        // Wait one frame for C# runtime to fully initialize
        CallDeferred(nameof(LoadMainMenu));
    }

    private void LoadMainMenu()
    {
        GD.Print("[Bootstrap] Loading main menu scene...");
        var main_menu_scene = ResourceLoader.Load<PackedScene>("res://Scenes/main_menu.tscn");
        if (main_menu_scene != null)
        {
            var main_menu = main_menu_scene.Instantiate();
            AddChild(main_menu); // Add as child of Bootstrap so it's freed on scene change
            GD.Print("[Bootstrap] Main menu loaded successfully");
        }
        else
        {
            GD.PrintErr("[Bootstrap] Failed to load main_menu.tscn");
        }
        // Bootstrap stays alive as scene root; freed when ChangeSceneToFile replaces the scene
    }
}
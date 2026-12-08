using Godot;
using System;

// AutoloadRegistrar provides static methods to register C# singletons.
// Called from Bootstrap.InitializeSingletons() after C# runtime is fully initialized.
// This avoids ModuleInitializer which runs before GodotSharp interop is ready (causing SIGSEGV in exports).
public static class AutoloadRegistrar
{
    public static void RegisterSingletons()
    {
        GD.Print("[AutoloadRegistrar] RegisterSingletons starting...");

        var tree = Engine.GetMainLoop() as SceneTree;
        var root = tree?.Root;

        // Register GameManager as a singleton autoload
        var gameManagerType = typeof(GameManager);
        if (!Engine.HasSingleton("GameManager"))
        {
            var instance = (Node)Activator.CreateInstance(gameManagerType);
            Engine.RegisterSingleton("GameManager", instance);
            // Add to scene tree so _Ready() is called - use CallDeferred to avoid "busy setting up children" error
            root?.CallDeferred(Node.MethodName.AddChild, instance);
            GD.Print("[AutoloadRegistrar] Registered GameManager singleton");
        }
        else
        {
            GD.Print("[AutoloadRegistrar] GameManager already registered");
        }

        // Register PanelBridge as a singleton autoload (provides access to panel creation)
        var panelBridgeType = typeof(PanelBridge);
        if (!Engine.HasSingleton("PanelBridge"))
        {
            var instance = (Node)Activator.CreateInstance(panelBridgeType);
            Engine.RegisterSingleton("PanelBridge", instance);
            // Add to scene tree so _Ready() is called - use CallDeferred to avoid "busy setting up children" error
            root?.CallDeferred(Node.MethodName.AddChild, instance);
            GD.Print("[AutoloadRegistrar] Registered PanelBridge singleton");
        }
        else
        {
            GD.Print("[AutoloadRegistrar] PanelBridge already registered");
        }

        GD.Print("[AutoloadRegistrar] RegisterSingletons complete");
    }
}
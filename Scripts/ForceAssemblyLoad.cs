using System;
using System.Reflection;

// ForceAssemblyLoad ensures the RogueWorld assembly is loaded by referencing types.
// This can be called from GDScript via C# interop if needed.
public static class ForceAssemblyLoad
{
    public static void TouchTypes()
    {
        // Force loading by accessing types
        _ = typeof(GameManager);
        _ = typeof(PanelBridge);
        _ = typeof(AudioSystemBridge);
        _ = typeof(Bootstrap);

        // Also force any other critical types
        _ = typeof(SaveSystem);
        _ = typeof(GameManager);
    }

    public static Assembly GetAssembly()
    {
        return typeof(ForceAssemblyLoad).Assembly;
    }
}
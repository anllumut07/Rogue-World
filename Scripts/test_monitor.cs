using Godot;
using System;

public partial class TestMonitor : Node
{
    public override void _Ready()
    {
        var enumType = typeof(Performance.Monitor);
        var values = Enum.GetValues(enumType);
        foreach (var v in values)
        {
            GD.Print(v.ToString() + " = " + (int)v);
        }
        GetTree().Quit();
    }
}

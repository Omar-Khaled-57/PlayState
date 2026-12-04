namespace PlayState.Core.Models;

/// <summary>A named color choice. `Hex` null = "Default" (use theme accent); accepts `#RRGGBB`.</summary>
public sealed record StateColorOption(string Name, string? Hex);

/// <summary>Built-in per-state color palette offered in the state editor; custom colors are also allowed.</summary>
public static class StateColorPalette
{
    /// <summary>Ordered options; first is "Default" (no explicit color).</summary>
    public static IReadOnlyList<StateColorOption> Options { get; } =
    [
        new("Default", null),
        new("Teal", "#2DD4BF"),
        new("Blue", "#60A5FA"),
        new("Violet", "#A78BFA"),
        new("Amber", "#FBBF24"),
        new("Rose", "#FB7185"),
        new("Green", "#4ADE80"),
        new("Orange", "#FB923C")
    ];
}

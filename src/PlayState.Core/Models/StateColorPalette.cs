namespace PlayState.Core.Models;

public sealed record StateColorOption(string Name, string? Hex);

public static class StateColorPalette
{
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

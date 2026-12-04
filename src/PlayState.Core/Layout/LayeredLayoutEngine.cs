using PlayState.Core.Models;

namespace PlayState.Core.Layout;

/// <summary>A 2D canvas coordinate (layout output; WPF-free).</summary>
public readonly record struct LayoutPoint(double X, double Y);

/// <summary>Computed layout: state name → `LayoutPoint` position (empty when no states).</summary>
public sealed class LayoutResult
{
    /// <summary>Per-state canvas positions; case-sensitive keys.</summary>
    public IReadOnlyDictionary<string, LayoutPoint> Positions { get; init; } =
        new Dictionary<string, LayoutPoint>(StringComparer.Ordinal);
}

/// <summary>
/// Deterministic layered layout. It is intentionally small: states are placed
/// by breadth-first distance from the initial state, with cycles tolerated
/// because a state is only assigned a layer once.
/// </summary>
public sealed class LayeredLayoutEngine
{
    /// <summary>Spacing between layers (along the layout axis).</summary>
    public const double LayerGap = 270;

    /// <summary>Spacing between sibling nodes within a layer.</summary>
    public const double NodeGap = 210;

    /// <summary>
    /// Computes positions: layer = BFS depth from initial (unreachable = 0);
    /// order within layer = declaration order; `topToBottom` swaps axes (TB vs LR).
    /// </summary>
    public LayoutResult Layout(FsmDefinition definition, bool topToBottom = true)
    {
        var depth = AssignDepths(definition);
        var order = definition.States
            .Select((state, index) => (state.Name, index))
            .ToDictionary(item => item.Name, item => item.index, StringComparer.Ordinal);

        var layers = definition.States
            .GroupBy(state => depth.TryGetValue(state.Name, out var value) ? value : 0)
            .OrderBy(group => group.Key)
            .ToArray();

        var positions = new Dictionary<string, LayoutPoint>(StringComparer.Ordinal);
        for (var layerIndex = 0; layerIndex < layers.Length; layerIndex++)
        {
            var nodes = layers[layerIndex]
                .OrderBy(state => order[state.Name])
                .ToArray();

            for (var nodeIndex = 0; nodeIndex < nodes.Length; nodeIndex++)
            {
                var offset = (nodeIndex - (nodes.Length - 1) / 2.0) * NodeGap;
                var along = layerIndex * LayerGap;
                positions[nodes[nodeIndex].Name] = topToBottom
                    ? new LayoutPoint(offset, along)
                    : new LayoutPoint(along, offset);
            }
        }

        return new LayoutResult { Positions = positions };
    }

    private static Dictionary<string, int> AssignDepths(FsmDefinition definition)
    {
        var depths = new Dictionary<string, int>(StringComparer.Ordinal);

        if (definition.InitialState is not null && definition.States.Any(state => state.Name == definition.InitialState))
        {
            depths[definition.InitialState] = 0;
            var queue = new Queue<string>();
            queue.Enqueue(definition.InitialState);

            while (queue.Count > 0)
            {
                var current = queue.Dequeue();
                var nextDepth = depths[current] + 1;

                foreach (var transition in definition.Transitions.Where(item => item.From == current))
                {
                    if (!depths.ContainsKey(transition.To))
                    {
                        depths[transition.To] = nextDepth;
                        queue.Enqueue(transition.To);
                    }
                }
            }
        }

        foreach (var state in definition.States)
        {
            depths.TryAdd(state.Name, 0);
        }

        return depths;
    }
}

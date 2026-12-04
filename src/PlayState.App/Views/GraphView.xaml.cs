using System.ComponentModel;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;
using PlayState.App.ViewModels;
using PlayState.Core.Layout;
using PlayState.Core.Models;

namespace PlayState.App.Views;

/// <summary>
/// WPF <c>Canvas</c> renderer for the FSM graph. Rebuilds state cards +
/// transitions when the definition / layout direction / theme / colors /
/// manual positions / issue count change; highlights the active state and
/// glows the exact connector after a transition; supports pan, zoom
/// (0.5–2.5), dragging states, hover, keyboard, a state context menu, and
/// canvas add/auto-layout; reports single-click jump vs double-click edit
/// with a system double-click timer. Layout comes from `LayeredLayoutEngine`
/// plus persisted `statePositions`. Binds to `WorkspaceViewModel`.
/// </summary>
public partial class GraphView : UserControl
{
    // Card size in canvas units; origin matches WorkspaceViewModel.GraphOriginX/Y.
    private const double NodeWidth = 180;
    private const double NodeHeight = 112;
    private const double OriginX = WorkspaceViewModel.GraphOriginX;
    private const double OriginY = WorkspaceViewModel.GraphOriginY;
    private const double EdgeStrokeThickness = 2;

    /// <summary>Identity of a connector so the exact transition (not just from/to) can glow; matches `SimulationLogEntry`.</summary>
    private readonly record struct TransitionVisualKey(
        string From,
        string To,
        string? Event,
        string? Guard,
        string? Action);

    // Created state cards by name (for active-state updates + drag + focus).
    private readonly Dictionary<string, Border> _stateBorders = new();
    // Connector visuals keyed by transition identity (for glow + hover).
    private readonly Dictionary<TransitionVisualKey, List<UIElement>> _transitionVisuals = new();
    private readonly HashSet<TransitionVisualKey> _hoveredTransitions = new();
    // Bounds collected during a render pass to keep labels off cards + each other.
    private readonly List<Rect> _nodeBounds = new();
    private readonly List<Rect> _labelBounds = new();
    private WorkspaceViewModel? _viewModel;
    private bool _isPanning;
    private Point _lastPointer;
    private double _zoom = 1.0;
    private string? _renderSignature;
    private string? _activeState;
    private string? _draggingState;
    private Point _dragStartPointer;
    private Point _dragStartPosition;
    private Point? _dragPosition;
    private bool _stateDragMoved;
    private bool _dragVisualMoved;
    private bool _forceRender;
    private string? _focusedStateName;
    private bool _rendering;
    private readonly DispatcherTimer _stateClickTimer;
    private string? _pendingClickState;

    public GraphView()
    {
        InitializeComponent();
        _stateClickTimer = new DispatcherTimer
        {
            Interval = DoubleClickInterval()
        };
        _stateClickTimer.Tick += (_, _) => CommitPendingClick();
        DataContextChanged += (_, _) => HookViewModel();
        Unloaded += (_, _) => CancelPendingClick();
    }

    private void GraphSurface_OnSizeChanged(object sender, SizeChangedEventArgs e)
    {
        GraphSurface.Clip = new RectangleGeometry(
            new Rect(0, 0, GraphSurface.ActualWidth, GraphSurface.ActualHeight), 10, 10);
    }

    private void HookViewModel()
    {
        if (_viewModel is not null)
        {
            _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
            _viewModel.Simulator.PropertyChanged -= OnSimulatorPropertyChanged;
        }

        _viewModel = DataContext as WorkspaceViewModel;

        if (_viewModel is not null)
        {
            _viewModel.PropertyChanged += OnViewModelPropertyChanged;
            _viewModel.Simulator.PropertyChanged += OnSimulatorPropertyChanged;

            _zoom = _viewModel.Zoom;
            ZoomTransform.ScaleX = _zoom;
            ZoomTransform.ScaleY = _zoom;
            ZoomTransform.CenterX = 0;
            ZoomTransform.CenterY = 0;
            PanTransform.X = 0;
            PanTransform.Y = 0;
        }

        Render();
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName is nameof(WorkspaceViewModel.Definition)
            or nameof(WorkspaceViewModel.TopToBottom)
            or nameof(WorkspaceViewModel.Theme)
            or nameof(WorkspaceViewModel.StateColorsVersion)
            or nameof(WorkspaceViewModel.StatePositionsVersion)
            or nameof(WorkspaceViewModel.HasIssues))
        {
            Render();
        }
    }

    private void OnSimulatorPropertyChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(SimulatorViewModel.CurrentState))
        {
            UpdateActiveState(_viewModel?.Simulator.CurrentState);
        }
        else if (args.PropertyName == nameof(SimulatorViewModel.LastTransition))
        {
            var transition = _viewModel?.Simulator.LastTransition;
            if (transition is null)
            {
                ClearTransitionGlow();
            }
            else
            {
                AnimateTransition(transition);
            }
        }
    }

    /// <summary>Full redraw (no-op while already rendering / when signature unchanged unless forced).</summary>
    private void Render()
    {
        var definition = _viewModel?.Definition;
        if (definition is null || definition.States.Count == 0)
        {
            World.Children.Clear();
            _stateBorders.Clear();
            _transitionVisuals.Clear();
            _hoveredTransitions.Clear();
            _nodeBounds.Clear();
            _labelBounds.Clear();
            _renderSignature = null;
            _activeState = null;
            _forceRender = false;
            EmptyOverlay.Visibility = Visibility.Visible;
            GraphStatusBanner.Visibility = Visibility.Collapsed;
            return;
        }

        EmptyOverlay.Visibility = Visibility.Collapsed;

        var positions = ResolvePositions(definition);
        var signature = BuildSignature(
            definition,
            _viewModel!.TopToBottom,
            _viewModel.Theme,
            _viewModel.StateColorsVersion,
            positions);

        if (_forceRender || !string.Equals(signature, _renderSignature, StringComparison.Ordinal))
        {
            _forceRender = false;
            _rendering = true;
            try
            {
                World.Children.Clear();
                _stateBorders.Clear();
                _transitionVisuals.Clear();
                _hoveredTransitions.Clear();
                _nodeBounds.Clear();
                _labelBounds.Clear();

                BuildNodeBounds(definition, positions);
                DrawTransitions(definition, positions);

                foreach (var state in definition.States)
                {
                    if (!positions.TryGetValue(state.Name, out var point))
                    {
                        continue;
                    }

                    DrawState(state, point);
                }

                _renderSignature = signature;
                _activeState = null;
            }
            finally
            {
                _rendering = false;
            }
        }

        UpdateActiveState(_viewModel.Simulator.CurrentState);
        UpdateStatusBanner();
    }

    private void BuildNodeBounds(FsmDefinition definition, IReadOnlyDictionary<string, LayoutPoint> positions)
    {
        _nodeBounds.Clear();
        foreach (var state in definition.States)
        {
            if (positions.TryGetValue(state.Name, out var point))
            {
                _nodeBounds.Add(new Rect(point.X + OriginX, point.Y + OriginY, NodeWidth, NodeHeight));
            }
        }
    }

    private void DrawTransitions(FsmDefinition definition, IReadOnlyDictionary<string, LayoutPoint> positions)
    {
        var reverseLane = 0;
        var transitionGroups = definition.Transitions
            .GroupBy(transition => (transition.From, transition.To))
            .ToDictionary(group => group.Key, group => group.Count());
        var parallelIndexes = new Dictionary<(string From, string To), int>();
        foreach (var transition in definition.Transitions)
        {
            var isReverse = IsReverseTransition(transition, positions, _viewModel!.TopToBottom);
            var key = (transition.From, transition.To);
            parallelIndexes.TryGetValue(key, out var parallelIndex);
            parallelIndexes[key] = parallelIndex + 1;
            var parallelOffset = (parallelIndex - (transitionGroups[key] - 1) / 2.0) * 24;
            DrawTransition(transition, positions, _viewModel.TopToBottom,
                isReverse ? reverseLane++ : -1, parallelOffset);
        }
    }

    private void RenderDraggingState()
    {
        if (_draggingState is null || _dragPosition is null || _viewModel?.Definition is not { } definition)
        {
            return;
        }

        var positions = ResolvePositions(definition);
        _dragVisualMoved = true;
        if (_stateBorders.TryGetValue(_draggingState, out var border))
        {
            Canvas.SetLeft(border, _dragPosition.Value.X);
            Canvas.SetTop(border, _dragPosition.Value.Y);
        }

        BuildNodeBounds(definition, positions);
        RemoveTransitionVisuals();
        DrawTransitions(definition, positions);
    }

    private void RemoveTransitionVisuals()
    {
        foreach (var visual in _transitionVisuals.Values.SelectMany(items => items))
        {
            World.Children.Remove(visual);
        }

        _transitionVisuals.Clear();
        _hoveredTransitions.Clear();
        _labelBounds.Clear();
    }

    private Dictionary<string, LayoutPoint> ResolvePositions(FsmDefinition definition)
    {
        var positions = new LayeredLayoutEngine()
            .Layout(definition, _viewModel!.TopToBottom)
            .Positions
            .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);

        foreach (var state in definition.States)
        {
            var saved = _viewModel.GetStatePosition(state.Name);
            if (saved is not null)
            {
                positions[state.Name] = new LayoutPoint(saved.X - OriginX, saved.Y - OriginY);
            }
        }

        if (_draggingState is not null &&
            _dragPosition is { } dragged &&
            positions.ContainsKey(_draggingState))
        {
            positions[_draggingState] = new LayoutPoint(dragged.X - OriginX, dragged.Y - OriginY);
        }

        return positions;
    }

    private void UpdateStatusBanner()
    {
        if (_viewModel is null || _viewModel.Issues.Count == 0)
        {
            GraphStatusBanner.Visibility = Visibility.Collapsed;
            return;
        }

        GraphStatusBanner.Text = $"Showing the last valid graph · {_viewModel.Issues.Count} issue(s) need attention";
        GraphStatusBanner.Visibility = Visibility.Visible;
    }

    /// <summary>Re-marks the active card + current-state styling without a full rebuild.</summary>
    private void UpdateActiveState(string? activeState)
    {
        if (string.Equals(_activeState, activeState, StringComparison.Ordinal) && _stateBorders.Count > 0)
        {
            return;
        }

        foreach (var pair in _stateBorders)
        {
            var active = string.Equals(pair.Key, activeState, StringComparison.Ordinal);
            pair.Value.Background = (Brush)FindResource(active ? "SelectionBrush" : "NodeBrush");
            pair.Value.BorderBrush = active ? GetStateColorBrush(pair.Key) : (Brush)FindResource("BorderBrush");
            pair.Value.BorderThickness = new Thickness(active ? 2 : 1);

            var stack = pair.Value.Child is Grid card
                ? card.Children.OfType<StackPanel>().FirstOrDefault()
                : pair.Value.Child as StackPanel;
            if (stack is null)
            {
                continue;
            }

            var index = 0;
            foreach (var text in stack.Children.OfType<TextBlock>())
            {
                var token = active
                    ? "SelectionTextBrush"
                    : index++ == 0 ? "TextBrush" : "MutedTextBrush";
                text.Foreground = (Brush)FindResource(token);
            }
        }

        _activeState = activeState;
    }

    private static string BuildSignature(
        FsmDefinition definition,
        bool topToBottom,
        string theme,
        int stateColorsVersion,
        IReadOnlyDictionary<string, LayoutPoint> positions)
    {
        var states = string.Join("|", definition.States.Select(state =>
            $"{state.Name}:{state.Description}:{string.Join(',', state.EntryActions)}:{string.Join(',', state.ExitActions)}"));
        var transitions = string.Join("|", definition.Transitions.Select(transition =>
            $"{transition.From}>{transition.To}:{transition.Event}:{transition.Guard}:{transition.Action}"));
        var layout = string.Join("|", definition.States.Select(state =>
            positions.TryGetValue(state.Name, out var point)
                ? $"{state.Name}@{point.X:F1},{point.Y:F1}"
                : $"{state.Name}@?"));
        return $"{definition.InitialState}\u001f{topToBottom}\u001f{theme}\u001f{stateColorsVersion}\u001f{states}\u001f{transitions}\u001f{layout}";
    }

    private void DrawState(StateDefinition state, LayoutPoint point)
    {
        var actionSummary = BuildActionSummary(state);
        var stateColor = GetStateColorBrush(state.Name);
        var border = new Border
        {
            Width = NodeWidth,
            Height = NodeHeight,
            Background = (Brush)FindResource("NodeBrush"),
            BorderBrush = (Brush)FindResource("BorderBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            ClipToBounds = true,
            Padding = new Thickness(0),
            Focusable = true,
            Effect = new DropShadowEffect
            {
                BlurRadius = 16,
                ShadowDepth = 2,
                Opacity = 0.22
            }
        };
        AutomationProperties.SetName(border, string.IsNullOrWhiteSpace(actionSummary)
            ? $"State {state.Name}"
            : $"State {state.Name}. {actionSummary}");
        AutomationProperties.SetHelpText(border,
            "Press Enter for state options, Space to set it as current, or Ctrl plus arrow keys to move it.");

        var card = new Grid();
        card.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(5) });
        card.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        card.Children.Add(new Border
        {
            Background = stateColor,
            CornerRadius = new CornerRadius(10, 0, 0, 10)
        });
        var stack = new StackPanel { Margin = new Thickness(13, 11, 14, 9) };
        Grid.SetColumn(stack, 1);
        stack.Children.Add(new TextBlock
        {
            Text = state.Name,
            FontWeight = FontWeights.SemiBold,
            FontSize = 13,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Foreground = (Brush)FindResource("TextBrush")
        });

        if (!string.IsNullOrWhiteSpace(state.Description))
        {
            stack.Children.Add(new TextBlock
            {
                Text = state.Description,
                Foreground = (Brush)FindResource("MutedTextBrush"),
                FontSize = 11,
                MaxHeight = 30,
                TextTrimming = TextTrimming.CharacterEllipsis,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 4, 0, 0)
            });
        }

        if (!string.IsNullOrWhiteSpace(actionSummary))
        {
            stack.Children.Add(new TextBlock
            {
                Text = actionSummary,
                Foreground = (Brush)FindResource("MutedTextBrush"),
                FontSize = 10,
                MaxHeight = 30,
                TextTrimming = TextTrimming.CharacterEllipsis,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 3, 0, 0)
            });
        }

        card.Children.Add(stack);

        if (string.Equals(_viewModel?.Definition?.InitialState, state.Name, StringComparison.Ordinal))
        {
            var marker = new Ellipse
            {
                Width = 8,
                Height = 8,
                Fill = stateColor,
                Stroke = (Brush)FindResource("SurfaceBrush"),
                StrokeThickness = 2,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 8, 8, 0),
                ToolTip = "Initial state"
            };
            Grid.SetColumnSpan(marker, 2);
            AutomationProperties.SetName(marker, $"{state.Name} is the initial state");
            card.Children.Add(marker);
        }

        border.Child = card;
        border.Tag = state.Name;
        border.Cursor = Cursors.Hand;
        border.ContextMenu = CreateStateMenu(state.Name);
        border.ToolTip = "Drag to move · click to jump · double-click to edit · right-click for options";
        KeyboardNavigation.SetIsTabStop(border, true);
        border.MouseLeftButtonDown += StateBorder_OnMouseLeftButtonDown;
        border.GotFocus += StateBorder_OnGotFocus;
        border.LostFocus += StateBorder_OnLostFocus;
        border.KeyDown += StateBorder_OnKeyDown;
        Canvas.SetLeft(border, point.X + OriginX);
        Canvas.SetTop(border, point.Y + OriginY);
        Panel.SetZIndex(border, 10);
        World.Children.Add(border);
        _stateBorders[state.Name] = border;
        if (string.Equals(_focusedStateName, state.Name, StringComparison.Ordinal))
        {
            border.Focus();
        }
    }

    private void DrawTransition(
        TransitionDefinition transition,
        IReadOnlyDictionary<string, LayoutPoint> positions,
        bool topToBottom,
        int reverseLane,
        double parallelOffset)
    {
        if (!positions.TryGetValue(transition.From, out var from) ||
            !positions.TryGetValue(transition.To, out var to))
        {
            return;
        }

        var brush = (Brush)FindResource("EdgeBrush");
        var fromLeft = from.X + OriginX;
        var fromTop = from.Y + OriginY;
        var toLeft = to.X + OriginX;
        var toTop = to.Y + OriginY;

        if (string.Equals(transition.From, transition.To, StringComparison.Ordinal))
        {
            var start = new Point(fromLeft + NodeWidth / 2.0, fromTop);
            var end = new Point(fromLeft + NodeWidth - 26, fromTop);
            var control1 = new Point(start.X, fromTop - 54);
            var control2 = new Point(end.X, fromTop - 54);

            var loop = new PathGeometry();
            var loopFigure = new PathFigure { StartPoint = start, IsClosed = false };
            loopFigure.Segments.Add(new BezierSegment(control1, control2, end, true));
            loop.Figures.Add(loopFigure);

            AddTransitionVisual(transition, new Path
            {
                Data = loop,
                Stroke = brush,
                StrokeThickness = EdgeStrokeThickness,
                StrokeLineJoin = PenLineJoin.Round,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round
            });
            AddTransitionVisual(transition, new Polygon
            {
                Points = ArrowPoints(end, control2),
                Fill = brush
            });

            AddLabel(transition, (start.X + 3 * control1.X + 3 * control2.X + end.X) / 8.0,
                (start.Y + 3 * control1.Y + 3 * control2.Y + end.Y) / 8.0 - 14);
            return;
        }

        // Backward edges otherwise run straight through every state between
        // their endpoints (for example the final edge in a three-state cycle).
        // Give each one its own outer lane around the layout.
        if (reverseLane >= 0)
        {
            Point reverseStart;
            Point reverseEnd;
            Point corner1;
            Point corner2;

            if (topToBottom)
            {
                var laneX = positions.Values.Min(point => point.X) + OriginX - 52 - reverseLane * 30;
                reverseStart = new Point(fromLeft, fromTop + NodeHeight / 2.0 + parallelOffset);
                reverseEnd = new Point(toLeft, toTop + NodeHeight / 2.0 + parallelOffset);
                corner1 = new Point(laneX, reverseStart.Y);
                corner2 = new Point(laneX, reverseEnd.Y);
            }
            else
            {
                var laneY = positions.Values.Min(point => point.Y) + OriginY - 52 - reverseLane * 30;
                reverseStart = new Point(fromLeft + NodeWidth / 2.0 + parallelOffset, fromTop);
                reverseEnd = new Point(toLeft + NodeWidth / 2.0 + parallelOffset, toTop);
                corner1 = new Point(reverseStart.X, laneY);
                corner2 = new Point(reverseEnd.X, laneY);
            }

            var reverseGeometry = CreateRoundedOrthogonalGeometry(reverseStart, corner1, corner2, reverseEnd, 14);
            AddTransitionVisual(transition, new Path
            {
                Data = reverseGeometry,
                Stroke = brush,
                StrokeThickness = EdgeStrokeThickness,
                StrokeLineJoin = PenLineJoin.Round,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round
            });
            AddTransitionVisual(transition, new Polygon
            {
                Points = ArrowPoints(reverseEnd, PreviousPoint(reverseEnd, corner2)),
                Fill = brush
            });

            // Keep the lane label inside the canvas by anchoring it on the
            // inner side of the outer lane rather than centred on the lane.
            AddLabel(
                transition,
                topToBottom ? corner1.X + 42 : (corner1.X + corner2.X) / 2.0,
                topToBottom ? (corner1.Y + corner2.Y) / 2.0 - 14 : corner1.Y + 42);
            return;
        }

        var centerDx = toLeft - fromLeft;
        var centerDy = toTop - fromTop;
        var sameLayer = topToBottom
            ? Math.Abs(centerDy) < 1
            : Math.Abs(centerDx) < 1;

        // Side-by-side states in a top-to-bottom rank would otherwise get an
        // S-curve that loops through the row. Connect them straight across the
        // gap when it is clear, or route around the rank when another state
        // sits between them. Stacked states and left-to-right edges keep the
        // normal S-curve.
        var sideBySide = sameLayer && topToBottom && Math.Abs(centerDx) >= 20;
        if (sideBySide)
        {
            var direction = centerDx >= 0 ? 1 : -1;
            var start = new Point(
                fromLeft + (direction > 0 ? NodeWidth : 0),
                fromTop + NodeHeight / 2.0 + parallelOffset);
            var end = new Point(
                toLeft + (direction > 0 ? 0 : NodeWidth),
                toTop + NodeHeight / 2.0 + parallelOffset);
            var lineBand = new Rect(
                Math.Min(start.X, end.X),
                Math.Min(start.Y, end.Y) - 3,
                Math.Abs(end.X - start.X),
                6);
            var blocked = _nodeBounds.Any(rect =>
                !rect.Equals(new Rect(fromLeft, fromTop, NodeWidth, NodeHeight)) &&
                !rect.Equals(new Rect(toLeft, toTop, NodeWidth, NodeHeight)) &&
                rect.IntersectsWith(lineBand));

            if (!blocked)
            {
                AddTransitionVisual(transition, new Path
                {
                    Data = new LineGeometry(start, end),
                    Stroke = brush,
                    StrokeThickness = EdgeStrokeThickness,
                    StrokeStartLineCap = PenLineCap.Round,
                    StrokeEndLineCap = PenLineCap.Round
                });
                AddTransitionVisual(transition, new Polygon
                {
                    Points = ArrowPoints(end, start),
                    Fill = brush
                });

                // The gap between side-by-side cards is only the 30px left by
                // the 210px rank spacing, too narrow for a label, so float it
                // just above the rank.
                AddLabel(
                    transition,
                    (start.X + end.X) / 2.0,
                    Math.Min(start.Y, end.Y) - NodeHeight / 2.0 - 16);
                return;
            }

            var rowTop = _nodeBounds.Count > 0 ? _nodeBounds.Min(rect => rect.Top) : fromTop;
            var outY = rowTop > 72 ? fromTop - 34 : fromTop + NodeHeight + 34;
            var inY = rowTop > 72 ? toTop - 34 : toTop + NodeHeight + 34;
            var below = outY > fromTop;

            // If the lower lane is clear, prefer it so the arc hugs the row.
            if (below)
            {
                var aboveOut = fromTop - 34;
                var aboveIn = toTop - 34;
                var midX = (fromLeft + toLeft + NodeWidth) / 2.0;
                var laneClear = !_nodeBounds.Any(rect =>
                    rect.Left - 16 <= midX && midX <= rect.Right + 16 &&
                    rect.Top <= Math.Max(aboveOut, aboveIn) - 8 && rect.Bottom >= Math.Min(aboveOut, aboveIn) + 8);
                if (laneClear)
                {
                    outY = aboveOut;
                    inY = aboveIn;
                    below = false;
                }
            }

            var laneStart = new Point(
                fromLeft + NodeWidth / 2.0 + parallelOffset,
                below ? fromTop + NodeHeight : fromTop);
            var laneEnd = new Point(
                toLeft + NodeWidth / 2.0 + parallelOffset,
                below ? toTop + NodeHeight : toTop);
            var waypoints = new[]
            {
                laneStart,
                new Point(laneStart.X, outY),
                new Point(laneEnd.X, inY),
                laneEnd
            };

            AddTransitionVisual(transition, new Path
            {
                Data = CreateRoundedPolylineGeometry(waypoints, 12),
                Stroke = brush,
                StrokeThickness = EdgeStrokeThickness,
                StrokeLineJoin = PenLineJoin.Round,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round
            });
            AddTransitionVisual(transition, new Polygon
            {
                Points = ArrowPoints(laneEnd, PreviousPoint(laneEnd, waypoints[waypoints.Length - 2])),
                Fill = brush
            });
            AddLabel(
                transition,
                (waypoints[0].X + 2 * waypoints[1].X + waypoints[2].X) / 4.0,
                (waypoints[0].Y + 2 * waypoints[1].Y + waypoints[2].Y) / 4.0 - 10);
            return;
        }

        // Forward rank edges flow out of the source border and into the target
        // border with matching tangents. Aligned states get a straight line;
        // offset states get a centered S-curve so the line reads as one route.
        Point curveStart;
        Point curveEnd;
        Point curveControl1;
        Point curveControl2;

        if (topToBottom)
        {
            var startX = fromLeft + NodeWidth / 2.0 + parallelOffset;
            var endX = toLeft + NodeWidth / 2.0 + parallelOffset;
            var startY = centerDy >= 0 ? fromTop + NodeHeight : fromTop;
            var endY = centerDy >= 0 ? toTop : toTop + NodeHeight;
            curveStart = new Point(startX, startY);
            curveEnd = new Point(endX, endY);
            var middleY = (startY + endY) / 2.0;
            curveControl1 = new Point(startX, middleY);
            curveControl2 = new Point(endX, middleY);
        }
        else
        {
            var startY = fromTop + NodeHeight / 2.0 + parallelOffset;
            var endY = toTop + NodeHeight / 2.0 + parallelOffset;
            var startX = centerDx >= 0 ? fromLeft + NodeWidth : fromLeft;
            var endX = centerDx >= 0 ? toLeft : toLeft + NodeWidth;
            curveStart = new Point(startX, startY);
            curveEnd = new Point(endX, endY);
            var middleX = (startX + endX) / 2.0;
            curveControl1 = new Point(middleX, startY);
            curveControl2 = new Point(middleX, endY);
        }

        var geometry = new PathGeometry();
        var figure = new PathFigure { StartPoint = curveStart, IsClosed = false };
        figure.Segments.Add(new BezierSegment(curveControl1, curveControl2, curveEnd, true));
        geometry.Figures.Add(figure);

        AddTransitionVisual(transition, new Path
        {
            Data = geometry,
            Stroke = brush,
            StrokeThickness = EdgeStrokeThickness,
            StrokeLineJoin = PenLineJoin.Round,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round
        });
        AddTransitionVisual(transition, new Polygon
        {
            Points = ArrowPoints(curveEnd, curveControl2),
            Fill = brush
        });

        AddLabel(
            transition,
            (curveStart.X + 3 * curveControl1.X + 3 * curveControl2.X + curveEnd.X) / 8.0,
            (curveStart.Y + 3 * curveControl1.Y + 3 * curveControl2.Y + curveEnd.Y) / 8.0 - 14);
    }

    private static bool IsReverseTransition(
        TransitionDefinition transition,
        IReadOnlyDictionary<string, LayoutPoint> positions,
        bool topToBottom)
    {
        if (transition.From == transition.To ||
            !positions.TryGetValue(transition.From, out var from) ||
            !positions.TryGetValue(transition.To, out var to))
        {
            return false;
        }

        return topToBottom ? to.Y < from.Y : to.X < from.X;
    }

    private static Point PreviousPoint(Point tip, Point fallback) =>
        (tip - fallback).Length < 0.5
            ? new Point(tip.X - 1, tip.Y)
            : fallback;

    private static PathGeometry CreateRoundedPolylineGeometry(IReadOnlyList<Point> points, double desiredRadius)
    {
        var figure = new PathFigure { StartPoint = points[0], IsClosed = false };
        var current = points[0];

        for (var index = 1; index < points.Count - 1; index++)
        {
            var previous = points[index - 1];
            var corner = points[index];
            var next = points[index + 1];
            var incoming = corner - previous;
            var outgoing = next - corner;
            var incomingLength = incoming.Length;
            var outgoingLength = outgoing.Length;
            if (incomingLength < 0.5 || outgoingLength < 0.5)
            {
                continue;
            }

            incoming.Normalize();
            outgoing.Normalize();
            var radius = Math.Min(desiredRadius, Math.Min(incomingLength / 2, outgoingLength / 2));
            var before = corner - incoming * radius;
            var after = corner + outgoing * radius;
            if ((before - current).Length > 0.5)
            {
                figure.Segments.Add(new LineSegment(before, true));
            }

            figure.Segments.Add(new QuadraticBezierSegment(corner, after, true));
            current = after;
        }

        var end = points[points.Count - 1];
        if ((end - current).Length > 0.5)
        {
            figure.Segments.Add(new LineSegment(end, true));
        }

        var geometry = new PathGeometry();
        geometry.Figures.Add(figure);
        return geometry;
    }

    private static PathGeometry CreateRoundedOrthogonalGeometry(
        Point start,
        Point firstCorner,
        Point secondCorner,
        Point end,
        double desiredRadius) =>
        CreateRoundedPolylineGeometry(new[] { start, firstCorner, secondCorner, end }, desiredRadius);

    private void AddTransitionVisual(TransitionDefinition transition, UIElement visual)
    {
        World.Children.Add(visual);
        var key = new TransitionVisualKey(
            transition.From,
            transition.To,
            transition.Event,
            transition.Guard,
            transition.Action);
        if (!_transitionVisuals.TryGetValue(key, out var visuals))
        {
            visuals = new List<UIElement>();
            _transitionVisuals[key] = visuals;
        }

        visuals.Add(visual);
        visual.MouseEnter += (_, _) => SetTransitionHovered(key, true);
        visual.MouseLeave += (_, _) => QueueTransitionHoverUpdate(key);
    }

    /// <summary>Briefly glows the exact connector matching `transition` (then restores).</summary>
    private void AnimateTransition(SimulationLogEntry? transition)
    {
        if (transition?.FromState is null || transition.ToState is null)
        {
            return;
        }

        var key = new TransitionVisualKey(
            transition.FromState,
            transition.ToState,
            transition.EventName,
            transition.Guard,
            transition.Action);
        if (!_transitionVisuals.TryGetValue(key, out var visuals))
        {
            return;
        }

        if (_hoveredTransitions.Contains(key))
        {
            ApplyTransitionHover(key);
            return;
        }

        var brush = GetStateColorBrush(transition.ToState);
        var color = brush is SolidColorBrush solid ? solid.Color : Colors.Teal;
        var edgeBrush = (Brush)FindResource("EdgeBrush");
        foreach (var visual in visuals)
        {
            visual.BeginAnimation(UIElement.OpacityProperty, null);
            visual.Opacity = 1;
            if (visual is Polygon arrow)
            {
                arrow.Fill = brush;
            }
            else if (visual is Shape shape)
            {
                shape.Stroke = brush;
                shape.StrokeThickness = 3;
            }

            var glow = new DropShadowEffect
            {
                Color = color,
                BlurRadius = 20,
                ShadowDepth = 0,
                Opacity = 0.95
            };
            visual.Effect = glow;
            var fade = new DoubleAnimation(0.95, 0, TimeSpan.FromMilliseconds(850));
            fade.Completed += (_, _) =>
            {
                if (!ReferenceEquals(visual.Effect, glow))
                {
                    return;
                }

                visual.Effect = null;
                if (visual is Polygon polygon)
                {
                    polygon.Fill = edgeBrush;
                }
                else if (visual is Shape path)
                {
                    path.Stroke = edgeBrush;
                    path.StrokeThickness = EdgeStrokeThickness;
                }
            };
            glow.BeginAnimation(DropShadowEffect.OpacityProperty, fade);
        }
    }

    private void ClearTransitionGlow()
    {
        foreach (var visual in _transitionVisuals.Values.SelectMany(items => items))
        {
            visual.BeginAnimation(UIElement.OpacityProperty, null);
            visual.Opacity = 1;
            visual.Effect = null;
            if (visual is Polygon arrow)
            {
                arrow.Fill = (Brush)FindResource("EdgeBrush");
            }
            else if (visual is Shape path)
            {
                path.Stroke = (Brush)FindResource("EdgeBrush");
                path.StrokeThickness = EdgeStrokeThickness;
            }
            else if (visual is Border badge)
            {
                badge.Background = (Brush)FindResource("SurfaceBrush");
                badge.BorderBrush = (Brush)FindResource("BorderBrush");
                badge.BorderThickness = new Thickness(1);
            }
        }

        foreach (var key in _hoveredTransitions)
        {
            ApplyTransitionHover(key);
        }
    }

    private void SetTransitionHovered(TransitionVisualKey key, bool isHovered)
    {
        if (isHovered)
        {
            if (_hoveredTransitions.Add(key))
            {
                ApplyTransitionHover(key);
            }

            return;
        }

        if (_hoveredTransitions.Remove(key))
        {
            RestoreTransitionVisuals(key);
        }
    }

    private void QueueTransitionHoverUpdate(TransitionVisualKey key)
    {
        Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
        {
            if (!_transitionVisuals.TryGetValue(key, out var visuals) ||
                visuals.Any(visual => visual.IsMouseOver))
            {
                return;
            }

            SetTransitionHovered(key, false);
        }));
    }

    private void ApplyTransitionHover(TransitionVisualKey key)
    {
        if (!_transitionVisuals.TryGetValue(key, out var visuals))
        {
            return;
        }

        var brush = GetStateColorBrush(key.To);
        var color = brush is SolidColorBrush solid ? solid.Color : Colors.Teal;
        foreach (var visual in visuals)
        {
            visual.BeginAnimation(UIElement.OpacityProperty, null);
            visual.Opacity = 1;
            visual.Effect = new DropShadowEffect
            {
                Color = color,
                BlurRadius = 18,
                ShadowDepth = 0,
                Opacity = 0.95
            };

            if (visual is Polygon arrow)
            {
                arrow.Fill = brush;
            }
            else if (visual is Shape shape)
            {
                shape.Stroke = brush;
                shape.StrokeThickness = 3.5;
            }
            else if (visual is Border badge)
            {
                badge.BorderBrush = brush;
                badge.BorderThickness = new Thickness(2);
                badge.Background = new SolidColorBrush(Color.FromArgb(28, color.R, color.G, color.B));
            }
        }
    }

    private void RestoreTransitionVisuals(TransitionVisualKey key)
    {
        if (!_transitionVisuals.TryGetValue(key, out var visuals))
        {
            return;
        }

        var edgeBrush = (Brush)FindResource("EdgeBrush");
        foreach (var visual in visuals)
        {
            visual.BeginAnimation(UIElement.OpacityProperty, null);
            visual.Opacity = 1;
            visual.Effect = null;
            if (visual is Polygon arrow)
            {
                arrow.Fill = edgeBrush;
            }
            else if (visual is Shape shape)
            {
                shape.Stroke = edgeBrush;
                shape.StrokeThickness = EdgeStrokeThickness;
            }
            else if (visual is Border badge)
            {
                badge.Background = (Brush)FindResource("SurfaceBrush");
                badge.BorderBrush = (Brush)FindResource("BorderBrush");
                badge.BorderThickness = new Thickness(1);
            }
        }
    }

    private Brush GetStateColorBrush(string stateName)
    {
        var colorValue = _viewModel?.GetStateColor(stateName);
        if (!string.IsNullOrWhiteSpace(colorValue))
        {
            try
            {
                var color = (Color)ColorConverter.ConvertFromString(colorValue);
                return new SolidColorBrush(color);
            }
            catch (FormatException)
            {
                // Ignore invalid values from old or hand-edited workspace files.
            }
        }

        return (Brush)FindResource("AccentBrush");
    }

    private ContextMenu CreateStateMenu(string stateName)
    {
        var menu = new ContextMenu();
        menu.Items.Add(new MenuItem { Header = "STATE", IsEnabled = false, FontSize = 10 });
        menu.Items.Add(new Separator());

        var edit = new MenuItem { Header = "Edit state…", MinWidth = 190 };
        edit.Click += (_, _) =>
        {
            if (_viewModel is not null)
            {
                StateDialogs.Edit(Window.GetWindow(this), _viewModel, stateName);
            }
        };
        menu.Items.Add(edit);

        var setCurrent = new MenuItem { Header = "Set as current state", MinWidth = 190 };
        setCurrent.Click += (_, _) => _viewModel?.SetSimulatorCurrentState(stateName);
        menu.Items.Add(setCurrent);

        var makeInitial = new MenuItem
        {
            Header = "Make initial state",
            MinWidth = 190,
            IsEnabled = !string.Equals(_viewModel?.Definition?.InitialState, stateName, StringComparison.Ordinal)
        };
        makeInitial.Click += (_, _) => ReportError(_viewModel?.SetStateAsInitial(stateName));
        menu.Items.Add(makeInitial);

        menu.Items.Add(new Separator());
        menu.Items.Add(new MenuItem { Header = "STATE COLOR", IsEnabled = false, FontSize = 10 });
        menu.Items.Add(new Separator());
        foreach (var option in StateColorPalette.Options.Skip(1))
        {
            var hex = option.Hex!;
            var itemContent = new StackPanel { Orientation = Orientation.Horizontal };
            itemContent.Children.Add(new Border
            {
                Width = 16,
                Height = 16,
                Margin = new Thickness(0, 0, 10, 0),
                Background = (Brush)(new BrushConverter().ConvertFromString(hex) ?? Brushes.Transparent),
                CornerRadius = new CornerRadius(5)
            });
            itemContent.Children.Add(new TextBlock
            {
                Text = option.Name,
                VerticalAlignment = VerticalAlignment.Center,
                MinWidth = 84
            });
            var isSelected = string.Equals(_viewModel?.GetStateColor(stateName), hex, StringComparison.OrdinalIgnoreCase);
            itemContent.Children.Add(new TextBlock
            {
                Text = isSelected ? "Selected" : string.Empty,
                FontSize = 10,
                Foreground = (Brush)FindResource("MutedTextBrush"),
                VerticalAlignment = VerticalAlignment.Center
            });
            var item = new MenuItem { Header = itemContent, MinWidth = 168 };
            item.Click += (_, _) => _viewModel?.SetStateColor(stateName, hex);
            menu.Items.Add(item);
        }

        var reset = new MenuItem { Header = "Use default color", MinWidth = 168 };
        reset.Click += (_, _) => _viewModel?.SetStateColor(stateName, null);
        menu.Items.Add(new Separator());
        menu.Items.Add(reset);
        menu.Items.Add(new Separator());

        var delete = new MenuItem
        {
            Header = "Delete state…",
            MinWidth = 190,
            Foreground = (Brush)FindResource("ErrorBrush")
        };
        delete.Click += (_, _) =>
        {
            if (_viewModel is not null)
            {
                StateDialogs.Delete(Window.GetWindow(this), _viewModel, stateName);
            }
        };
        menu.Items.Add(delete);
        return menu;
    }

    private void ReportError(string? error)
    {
        if (string.IsNullOrWhiteSpace(error))
        {
            return;
        }

        var owner = Window.GetWindow(this);
        if (owner is null)
        {
            MessageBox.Show(error, "PlayState", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        else
        {
            MessageBox.Show(owner, error, "PlayState", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private static PointCollection ArrowPoints(Point tip, Point from)
    {
        var angle = Math.Atan2(tip.Y - from.Y, tip.X - from.X);
        const double length = 10;
        const double spread = 0.46;

        return new PointCollection
        {
            tip,
            new Point(tip.X - length * Math.Cos(angle - spread), tip.Y - length * Math.Sin(angle - spread)),
            new Point(tip.X - length * Math.Cos(angle + spread), tip.Y - length * Math.Sin(angle + spread))
        };
    }

    private static string BuildActionSummary(StateDefinition state)
    {
        var parts = new List<string>();
        if (state.EntryActions.Count > 0)
        {
            parts.Add($"entry / {string.Join(", ", state.EntryActions)}");
        }

        if (state.ExitActions.Count > 0)
        {
            parts.Add($"exit / {string.Join(", ", state.ExitActions)}");
        }

        return string.Join(" · ", parts);
    }

    private void AddLabel(TransitionDefinition transition, double x, double y)
    {
        var label = transition.Event ?? string.Empty;
        if (transition.Guard is not null)
        {
            label = string.IsNullOrWhiteSpace(label)
                ? $"[{transition.Guard}]"
                : $"{label} [{transition.Guard}]";
        }

        if (string.IsNullOrWhiteSpace(label))
        {
            label = "ε";
        }

        if (!string.IsNullOrWhiteSpace(transition.Action))
        {
            label = $"{label} / {transition.Action}";
        }

        var text = new TextBlock
        {
            Text = label,
            Foreground = (Brush)FindResource("TextBrush"),
            FontSize = 11,
            TextWrapping = TextWrapping.Wrap,
            MaxWidth = 170
        };
        var badge = new Border
        {
            Background = (Brush)FindResource("SurfaceBrush"),
            BorderBrush = (Brush)FindResource("BorderBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(6, 3, 6, 3),
            Child = text
        };
        AutomationProperties.SetName(badge, $"Transition {transition.From} to {transition.To}: {label}");

        var width = EstimateLabelWidth(label);
        var height = 24;
        var placed = PlaceLabel(x - width / 2.0, y, width, height);
        Canvas.SetLeft(badge, placed.X);
        Canvas.SetTop(badge, placed.Y);
        Panel.SetZIndex(badge, 5);
        AddTransitionVisual(transition, badge);
    }

    private static double EstimateLabelWidth(string label)
    {
        const double averageGlyphWidth = 6.2;
        var contentWidth = Math.Min(170, Math.Max(14, label.Length * averageGlyphWidth));
        return contentWidth + 12;
    }

    private Point PlaceLabel(double x, double y, double width, double height)
    {
        var candidates = new[]
        {
            new Point(x, y - 12),
            new Point(x, y + 18),
            new Point(x - 10, y - 34),
            new Point(x + 10, y + 6)
        };

        foreach (var candidate in candidates)
        {
            var placed = new Point(Math.Max(8, candidate.X), Math.Max(8, candidate.Y));
            var rect = new Rect(placed.X, placed.Y, width, height);
            if (!Collides(rect))
            {
                _labelBounds.Add(rect);
                return placed;
            }
        }

        var fallback = new Point(Math.Max(8, x), Math.Max(8, y - 12));
        _labelBounds.Add(new Rect(fallback.X, fallback.Y, width, height));
        return fallback;
    }

    private bool Collides(Rect rect)
    {
        foreach (var node in _nodeBounds)
        {
            if (rect.IntersectsWith(node))
            {
                return true;
            }
        }

        foreach (var label in _labelBounds)
        {
            if (rect.IntersectsWith(label))
            {
                return true;
            }
        }

        return false;
    }

    private void Viewport_OnGotFocus(object sender, RoutedEventArgs e) =>
        ViewportFocusBorder.Visibility = Visibility.Visible;

    private void Viewport_OnLostFocus(object sender, RoutedEventArgs e) =>
        ViewportFocusBorder.Visibility = Visibility.Collapsed;

    private void Viewport_OnMouseWheel(object sender, MouseWheelEventArgs e)
    {
        ChangeZoom(e.Delta > 0 ? 0.1 : -0.1);
        e.Handled = true;
    }

    private void StateBorder_OnGotFocus(object sender, RoutedEventArgs e)
    {
        if (sender is not Border border || border.Tag is not string stateName)
        {
            return;
        }

        _focusedStateName = stateName;
        border.BorderBrush = (Brush)FindResource("AccentBrush");
        border.BorderThickness = new Thickness(2);
    }

    private void StateBorder_OnLostFocus(object sender, RoutedEventArgs e)
    {
        if (sender is not Border border || border.Tag is not string stateName)
        {
            return;
        }

        if (!_rendering && string.Equals(_focusedStateName, stateName, StringComparison.Ordinal))
        {
            _focusedStateName = null;
        }

        if (string.Equals(_activeState, stateName, StringComparison.Ordinal))
        {
            border.BorderBrush = GetStateColorBrush(stateName);
            border.BorderThickness = new Thickness(2);
            return;
        }

        border.BorderBrush = (Brush)FindResource("BorderBrush");
        border.BorderThickness = new Thickness(1);
    }

    private void StateBorder_OnKeyDown(object sender, KeyEventArgs e)
    {
        if (sender is not Border border || border.Tag is not string stateName)
        {
            return;
        }

        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
        {
            var (deltaX, deltaY) = e.Key switch
            {
                Key.Left => (-24.0, 0.0),
                Key.Right => (24.0, 0.0),
                Key.Up => (0.0, -24.0),
                Key.Down => (0.0, 24.0),
                _ => (0.0, 0.0)
            };

            if (deltaX != 0 || deltaY != 0)
            {
                var left = Canvas.GetLeft(border);
                var top = Canvas.GetTop(border);
                if (!double.IsNaN(left) && !double.IsNaN(top))
                {
                    _focusedStateName = stateName;
                    _viewModel?.MoveState(stateName, left + deltaX, top + deltaY);
                }

                e.Handled = true;
                return;
            }
        }

        switch (e.Key)
        {
            case Key.Enter:
            case Key.Apps:
                if (border.ContextMenu is { } menu)
                {
                    menu.PlacementTarget = border;
                    menu.IsOpen = true;
                }

                e.Handled = true;
                break;
            case Key.Space:
                _viewModel?.SetSimulatorCurrentState(stateName);
                e.Handled = true;
                break;
        }
    }

    private void CanvasAddState_OnClick(object sender, RoutedEventArgs e)
    {
        if (_viewModel is not null)
        {
            StateDialogs.Add(Window.GetWindow(this), _viewModel);
        }
    }

    private void CanvasAutoLayout_OnClick(object sender, RoutedEventArgs e) =>
        _viewModel?.AutoLayout();

    private void StateBorder_OnMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not Border border || border.Tag is not string stateName)
        {
            return;
        }

        CancelPendingClick();

        if (e.ClickCount >= 2)
        {
            FinishStateDrag(commit: false);
            if (_viewModel is not null)
            {
                StateDialogs.Edit(Window.GetWindow(this), _viewModel, stateName);
            }

            e.Handled = true;
            return;
        }

        var left = Canvas.GetLeft(border);
        var top = Canvas.GetTop(border);
        _draggingState = stateName;
        _dragStartPointer = e.GetPosition(World);
        _dragStartPosition = new Point(
            double.IsNaN(left) ? 0 : left,
            double.IsNaN(top) ? 0 : top);
        _dragPosition = _dragStartPosition;
        _stateDragMoved = false;
        _isPanning = false;
        Viewport.CaptureMouse();
        e.Handled = true;
    }

    /// <summary>Ends a state drag; `commit` persists the new canvas position via `WorkspaceViewModel.MoveState`.</summary>
    private void FinishStateDrag(bool commit)
    {
        if (_draggingState is null)
        {
            return;
        }

        var name = _draggingState;
        var moved = _stateDragMoved;
        var visualMoved = _dragVisualMoved;
        var position = _dragPosition;
        _draggingState = null;
        _stateDragMoved = false;
        _dragVisualMoved = false;
        _dragPosition = null;

        if (Viewport.IsMouseCaptured)
        {
            Viewport.ReleaseMouseCapture();
        }

        if (commit && position is { } point)
        {
            if (moved)
            {
                _viewModel?.MoveState(name, point.X, point.Y);
            }
            else
            {
                ScheduleStateClick(name);
            }
        }

        if (visualMoved)
        {
            _forceRender = true;
        }

        Render();
    }

    [DllImport("user32.dll")]
    private static extern uint GetDoubleClickTime();

    private static TimeSpan DoubleClickInterval()
    {
        try
        {
            var milliseconds = GetDoubleClickTime();
            return TimeSpan.FromMilliseconds(milliseconds >= 200 ? milliseconds : 500);
        }
        catch (DllNotFoundException)
        {
            return TimeSpan.FromMilliseconds(500);
        }
        catch (EntryPointNotFoundException)
        {
            return TimeSpan.FromMilliseconds(500);
        }
    }

    /// <summary>Defers single-click jump until the double-click interval passes, so double-click-to-edit isn't hijacked.</summary>
    private void ScheduleStateClick(string stateName)
    {
        _pendingClickState = stateName;
        _stateClickTimer.Stop();
        _stateClickTimer.Start();
    }

    private void CommitPendingClick()
    {
        _stateClickTimer.Stop();
        var stateName = _pendingClickState;
        _pendingClickState = null;
        if (stateName is not null)
        {
            _viewModel?.SetSimulatorCurrentState(stateName);
        }
    }

    private void CancelPendingClick()
    {
        _stateClickTimer.Stop();
        _pendingClickState = null;
    }

    private void Viewport_OnMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left || _draggingState is not null)
        {
            return;
        }

        Focus();
        _isPanning = true;
        _lastPointer = e.GetPosition(Viewport);
        // Capture on the element that owns the move/up handlers. Capturing on
        // the UserControl would retarget events to an ancestor of Viewport, so
        // the Canvas handlers below would never run during a drag.
        Viewport.CaptureMouse();
    }

    private void Viewport_OnMouseMove(object sender, MouseEventArgs e)
    {
        if (_draggingState is not null)
        {
            if (e.LeftButton != MouseButtonState.Pressed)
            {
                FinishStateDrag(commit: true);
                return;
            }

            var pointer = e.GetPosition(World);
            var deltaX = pointer.X - _dragStartPointer.X;
            var deltaY = pointer.Y - _dragStartPointer.Y;
            if (Math.Abs(deltaX) >= 2 || Math.Abs(deltaY) >= 2)
            {
                _stateDragMoved = true;
            }

            _dragPosition = new Point(_dragStartPosition.X + deltaX, _dragStartPosition.Y + deltaY);
            RenderDraggingState();
            return;
        }

        if (!_isPanning || e.LeftButton != MouseButtonState.Pressed)
        {
            StopPanning();
            return;
        }

        var panPointer = e.GetPosition(Viewport);
        PanTransform.X += panPointer.X - _lastPointer.X;
        PanTransform.Y += panPointer.Y - _lastPointer.Y;
        _lastPointer = panPointer;
    }

    private void Viewport_OnMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (_draggingState is not null)
        {
            FinishStateDrag(commit: true);
            return;
        }

        StopPanning();
    }

    private void Viewport_OnLostMouseCapture(object sender, MouseEventArgs e)
    {
        if (_draggingState is not null)
        {
            FinishStateDrag(commit: true);
            return;
        }

        StopPanning();
    }

    private void StopPanning()
    {
        if (!_isPanning && !Viewport.IsMouseCaptured)
        {
            return;
        }

        _isPanning = false;
        if (Viewport.IsMouseCaptured)
        {
            Viewport.ReleaseMouseCapture();
        }
    }

    private void Viewport_OnKeyDown(object sender, KeyEventArgs e)
    {
        const double step = 24;

        switch (e.Key)
        {
            case Key.Left:
                PanTransform.X += step;
                break;
            case Key.Right:
                PanTransform.X -= step;
                break;
            case Key.Up:
                PanTransform.Y += step;
                break;
            case Key.Down:
                PanTransform.Y -= step;
                break;
            case Key.Add:
            case Key.OemPlus:
                ChangeZoom(0.1);
                break;
            case Key.Subtract:
            case Key.OemMinus:
                ChangeZoom(-0.1);
                break;
            case Key.D0:
            case Key.NumPad0:
                _zoom = 1.0;
                ZoomTransform.ScaleX = 1.0;
                ZoomTransform.ScaleY = 1.0;
                PanTransform.X = 0;
                PanTransform.Y = 0;
                _viewModel?.Zoom = _zoom;
                break;
            default:
                return;
        }

        e.Handled = true;
    }

    /// <summary>Zoom in/out by `delta`, anchored to the viewport centre, clamped 0.5–2.5, persisted.</summary>
    private void ChangeZoom(double delta)
    {
        var next = Math.Clamp(_zoom + delta, 0.5, 2.5);
        if (Math.Abs(next - _zoom) < double.Epsilon)
        {
            return;
        }

        // Pan is applied after scale, so ScaleTransform.CenterX/Y cannot keep
        // the viewport centre fixed once the canvas has been panned. Track the
        // world point under the centre and re-anchor it by adjusting pan.
        var centerX = ActualWidth / 2;
        var centerY = ActualHeight / 2;
        var worldX = (centerX - PanTransform.X) / _zoom;
        var worldY = (centerY - PanTransform.Y) / _zoom;

        _zoom = next;
        ZoomTransform.ScaleX = _zoom;
        ZoomTransform.ScaleY = _zoom;
        ZoomTransform.CenterX = 0;
        ZoomTransform.CenterY = 0;
        PanTransform.X = centerX - worldX * _zoom;
        PanTransform.Y = centerY - worldY * _zoom;
        _viewModel?.Zoom = _zoom;
    }
}

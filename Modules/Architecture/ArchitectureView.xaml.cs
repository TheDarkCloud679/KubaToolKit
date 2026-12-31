using KubaToolKit.Shared.Services;
using KubaToolKit.Shared.Windows;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace KubaToolKit.Modules.Architecture;

// Diagram of the Kuba/Nexum/AWS data flow. Two modes: free exploration
// (click any node; UD Manager and NexumIntegration drill into a more
// detailed AWS sub-diagram) and a guided journey (pick a starting point,
// then Next/Previous walk a curated sequence of steps, possibly crossing
// from the general view into a detail view and back, with the current step
// centered and everything else dimmed). The data itself (nodes, edges,
// descriptions) is read-only, hardcoded in ArchitectureData -- the layout
// is the only editable part, free-exploration mode only: drag a whole card
// anywhere on the canvas (persisted via ArchitectureNodePositionsService,
// which also translates every edge touching it so the lines follow), or
// hover an edge endpoint to reveal a small handle and drag just that one
// anchor to a different side of its node (useful for untangling two arrows
// that cross without moving either card), persisted via
// ArchitectureEdgeOverridesService.
public partial class ArchitectureView
    : UserControl
{
    private sealed class EdgeVisual
    {
        public required string From { get; init; }
        public required string To { get; init; }
        public required Path Path { get; init; }
        public required Polygon Arrow { get; init; }
        public Border? Label { get; init; }

        // The edge's own resting stroke (muted gray, or a business-meaning
        // color from the data) -- what SetEdgeActive(false) restores,
        // rather than always hardcoding back to muted gray.
        public required Brush NormalStroke { get; init; }
    }

    // State for an in-progress drag of one edge endpoint (right-click isn't
    // actually used -- a direct left-button drag on the small handle that
    // appears at an endpoint on hover reads more naturally as "grab and
    // move this point" than a context menu would). FixedAnchor is the
    // OTHER end of the same edge, held constant for the duration of this
    // one drag so the route always has two well-defined anchors to route
    // between.
    private sealed class EdgeDragState
    {
        public required ArchEdge Edge { get; init; }
        public required bool IsFromEnd { get; init; }
        public required Rect NodeRect { get; init; }
        public required (ArchEdgeSide Side, Point Point) FixedAnchor { get; init; }
        public required Path Path { get; init; }
        public required Polygon Arrow { get; init; }
        public required Ellipse Handle { get; init; }
    }

    // One edge touching the card currently being dragged: which end is the
    // dragged node's (so the live reroute knows which anchor to translate
    // and which to leave alone), and both anchors as they stood the
    // instant the drag started (translating from there every tick keeps
    // the math a single fixed add, instead of compounding rounding error
    // tick over tick).
    private sealed class NodeDragAffectedEdge
    {
        public required ArchEdge Edge { get; init; }
        public required EdgeVisual Visual { get; init; }
        public required bool NodeIsFrom { get; init; }
        public required (ArchEdgeSide Side, Point Point) MovedAnchor { get; init; }
        public required (ArchEdgeSide Side, Point Point) OtherAnchor { get; init; }

        // Only set for a PinLabel edge: its label position before the
        // drag (its own override, if a previous drag already translated
        // it, otherwise its hardcoded LabelX/Y), translated by the same
        // delta as the card so the annotation stays where it sat relative
        // to it instead of snapping back to an increasingly stale spot.
        public Point? StartLabel { get; init; }
    }

    // State for an in-progress drag of a whole card. A plain click (no
    // movement past the threshold) still selects the node on release,
    // same as before this feature existed -- Moved only flips once the
    // cursor has actually travelled far enough to count as a drag rather
    // than a shaky click.
    private sealed class NodeDragState
    {
        public required ArchNode Node { get; init; }
        public required Border Border { get; init; }
        public required Point StartMouse { get; init; }
        public required Point StartPosition { get; init; }
        public required IReadOnlyList<NodeDragAffectedEdge> AffectedEdges { get; init; }
        public bool Moved { get; set; }
    }

    private readonly Dictionary<string, Border> _nodeElements = new();
    private readonly List<EdgeVisual> _edgeElements = new();
    private readonly ArchitectureCardLabelsService _cardLabelsService = new();
    private readonly ArchitectureEdgeOverridesService _edgeOverridesService = new();
    private readonly ArchitectureNodePositionsService _nodePositionsService = new();
    private Dictionary<string, ArchEdgeOverride> _edgeOverrides = new();
    private Dictionary<string, ArchNodePosition> _nodePositions = new();
    private EdgeDragState? _edgeDrag;
    private NodeDragState? _nodeDrag;

    // Ctrl+scroll zoom (StageScroll_PreviewMouseWheel). A LayoutTransform
    // (not RenderTransform) on Stage, so the ScrollViewer measures the
    // already-scaled size and its own HorizontalOffset/ViewportWidth/
    // ExtentWidth all land in that same scaled space -- GetPosition(Stage)
    // calls still return the diagram's own unscaled coordinates regardless,
    // since WPF's hit-testing already accounts for ancestor transforms, so
    // none of the existing drag/anchor math above needs to know zoom
    // exists at all.
    private const double MinZoom = 0.3;
    private const double MaxZoom = 3.0;
    private double _zoom = 1.0;

    private string _currentView = ArchitectureData.GeneralViewKey;
    private string? _currentSelection;

    // Free-mode navigation history (browser-style back/forward): each
    // entry is a (view, selection) pair actually navigated to -- plain
    // re-selection within the same view doesn't push a new entry, only
    // moving to a different view does. Navigating from the middle (after
    // a Back) truncates whatever was ahead, same as a browser.
    private readonly List<(string View, string? Selection)> _navHistory = new();
    private int _navIndex = -1;

    private bool _guided;
    private string? _journeyKey;
    private int _journeyStepIndex;
    private bool _initialized;

    private Brush _textPrimaryBrush = Brushes.Black;
    private Brush _textSecondaryBrush = Brushes.Gray;
    private Brush _textMutedBrush = Brushes.Gray;
    private Brush _borderBrush = Brushes.Gray;
    private Brush _accentBrush = Brushes.Teal;
    private Brush _surfaceBrush = Brushes.White;

    public ArchitectureView()
    {
        InitializeComponent();

        CacheBrushes();

        _edgeOverrides = _edgeOverridesService.Load();
        _nodePositions = _nodePositionsService.Load();

        var journeyOptionsView = CollectionViewSource.GetDefaultView(ArchitectureData.JourneyOptions);
        journeyOptionsView.GroupDescriptions.Add(new PropertyGroupDescription(nameof(ArchJourneyOption.Group)));
        JourneyStartCombo.ItemsSource = journeyOptionsView;

        RenderLegend();

        _navHistory.Add((ArchitectureData.GeneralViewKey, ArchitectureData.DefaultSelection[ArchitectureData.GeneralViewKey]));
        _navIndex = 0;

        RenderView(ArchitectureData.GeneralViewKey);
        Select(ArchitectureData.DefaultSelection[ArchitectureData.GeneralViewKey]);

        _initialized = true;
    }

    private void
    CacheBrushes()
    {
        _textPrimaryBrush = (Brush)FindResource("TextPrimaryBrush");
        _textSecondaryBrush = (Brush)FindResource("TextSecondaryBrush");
        _textMutedBrush = (Brush)FindResource("TextMutedBrush");
        _borderBrush = (Brush)FindResource("BorderBrush");
        _accentBrush = (Brush)FindResource("AccentBrush");
        _surfaceBrush = (Brush)FindResource("SurfaceBrush");
    }

    // ---------- category colors (reuses the app's own palette where a
    // category maps naturally onto an existing semantic color) ----------

    private static Color
    CategoryColor(
        ArchCategory cat) =>
        cat switch
        {
            ArchCategory.Source => Color.FromRgb(0x25, 0x63, 0xEB),
            ArchCategory.Nexum => Color.FromRgb(0x7C, 0x3A, 0xED),
            ArchCategory.Integration => Color.FromRgb(0xFF, 0x6B, 0x4A), // AccentSecondaryColor
            ArchCategory.Hub => Color.FromRgb(0x0C, 0x85, 0x99),         // AccentColor
            ArchCategory.Pipeline => Color.FromRgb(0x5C, 0x60, 0x68),    // TextSecondaryColor
            ArchCategory.Report => Color.FromRgb(0x1E, 0x9E, 0x6B),      // SuccessColor
            ArchCategory.Fraud => Color.FromRgb(0xE5, 0x48, 0x4D),       // DangerColor
            ArchCategory.KubaPay => Color.FromRgb(0xF2, 0xA9, 0x3B),     // WarningColor
            ArchCategory.Partner => Color.FromRgb(0x92, 0x40, 0x0E),     // brun, distinct des autres
            _ => Colors.Gray
        };

    private static Brush
    Tint(
        Color cat,
        double t)
    {
        byte Blend(byte c) => (byte)(0xFF * (1 - t) + c * t);

        var brush = new SolidColorBrush(Color.FromRgb(Blend(cat.R), Blend(cat.G), Blend(cat.B)));
        brush.Freeze();

        return brush;
    }

    // ---------- rendering a diagram ----------

    private void
    RenderView(
        string key)
    {
        _currentView = key;

        var view = ArchitectureData.Views[key];

        Stage.Width = view.W;
        Stage.Height = view.H;
        Stage.Children.Clear();
        _nodeElements.Clear();
        _edgeElements.Clear();

        CrumbTitleText.Text = view.Title;

        StageTitleText.Text = view.Title;
        StageTitleText.Visibility = _guided && key != ArchitectureData.GeneralViewKey ? Visibility.Visible : Visibility.Collapsed;

        UpdateNavButtons();

        var labels = _cardLabelsService.Load();

        foreach (var edge in view.Edges)
        {
            AddEdge(edge, labels, view.Nodes);
        }

        foreach (var node in view.Nodes)
        {
            Stage.Children.Add(BuildNode(node, labels));
        }
    }

    // ---------- free-mode navigation history (back/forward) ----------

    // Every "drill into a detail view" action (context menu, side panel
    // button) goes through here instead of calling RenderView/Select
    // directly, so it lands in the history the Back/Forward buttons walk.
    // Navigating away from a point earlier than the end of the history
    // (i.e. after at least one Back) drops everything ahead of it first,
    // same as a browser's own back/forward stack.
    private void
    NavigateTo(
        string viewKey,
        string? selectionId)
    {
        if (_navIndex < _navHistory.Count - 1)
        {
            _navHistory.RemoveRange(_navIndex + 1, _navHistory.Count - _navIndex - 1);
        }

        _navHistory.Add((viewKey, selectionId));
        _navIndex = _navHistory.Count - 1;

        RenderView(viewKey);
        Select(selectionId ?? ArchitectureData.DefaultSelection[viewKey]);
    }

    private void
    GoBack()
    {
        if (_navIndex <= 0)
        {
            return;
        }

        _navIndex--;

        var (view, selection) = _navHistory[_navIndex];

        RenderView(view);
        Select(selection ?? ArchitectureData.DefaultSelection[view]);
    }

    private void
    GoForward()
    {
        if (_navIndex >= _navHistory.Count - 1)
        {
            return;
        }

        _navIndex++;

        var (view, selection) = _navHistory[_navIndex];

        RenderView(view);
        Select(selection ?? ArchitectureData.DefaultSelection[view]);
    }

    private void
    UpdateNavButtons()
    {
        var canBack = _navIndex > 0;
        var canForward = _navIndex < _navHistory.Count - 1;

        BackButton.IsEnabled = canBack;
        ForwardButton.IsEnabled = canForward;

        // Nothing useful to show here with no history to walk -- collapse
        // the whole row rather than waste a line on two disabled arrows,
        // so the stage keeps that space (same reasoning as the old
        // "nothing at the general view" rule, generalized to history).
        FreeBar.Visibility = !_guided && (canBack || canForward) ? Visibility.Visible : Visibility.Collapsed;
    }

    // "from->to" -- stable and readable as a JSON key, and unambiguous
    // since no two edges here share the same endpoints.
    private static string
    EdgeLabelKey(
        ArchEdge edge) =>
        $"{edge.From}->{edge.To}";

    private Border
    BuildNode(
        ArchNode node,
        IReadOnlyDictionary<string, string> labels)
    {
        var displayLabel =
            labels.TryGetValue(node.Id, out var custom) && !string.IsNullOrWhiteSpace(custom)
                ? custom
                : node.Label;

        Panel content;

        if (node.Fields != null)
        {
            content = BuildEntityTableContent(node, displayLabel);
        }
        else
        {
            var stripe =
                new Border
                {
                    Width = 4,
                    Background = new SolidColorBrush(CategoryColor(node.Cat)),
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    VerticalAlignment = VerticalAlignment.Stretch
                };

            var tag =
                new TextBlock
                {
                    Text = ArchitectureData.CategoryLabels[node.Cat],
                    FontSize = 9,
                    FontWeight = FontWeights.Bold,
                    Foreground = _textMutedBrush,
                    Opacity = 0.8,
                    TextAlignment = TextAlignment.Center,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 0, 0, 2)
                };

            var label =
                new TextBlock
                {
                    Text = displayLabel,
                    FontSize = 12,
                    TextWrapping = TextWrapping.Wrap,
                    TextAlignment = TextAlignment.Center,
                    Foreground = _textPrimaryBrush
                };

            var labelStack =
                new StackPanel
                {
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(8, 6, 8, 6)
                };

            labelStack.Children.Add(tag);
            labelStack.Children.Add(label);

            var grid = new Grid();

            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Grid.SetColumn(stripe, 0);
            Grid.SetColumn(labelStack, 1);
            grid.Children.Add(stripe);
            grid.Children.Add(labelStack);

            content = grid;
        }

        var hasDetail = node.DetailOptions != null || node.Detail != null;

        var border =
            new Border
            {
                Width = node.W,
                Height = node.H,
                CornerRadius = new CornerRadius(node.Fields != null ? 4 : 10),
                BorderBrush = _borderBrush,
                BorderThickness = new Thickness(1),
                Background = node.Fields != null ? _surfaceBrush : Tint(CategoryColor(node.Cat), 0.10),
                Cursor = Cursors.Hand,
                ClipToBounds = true,
                Child = content
            };

        var (startX, startY) = EffectiveNodePosition(node);

        Canvas.SetLeft(border, startX);
        Canvas.SetTop(border, startY);

        // Left click just selects (shows the side panel); the detail
        // drill-down lives on right click instead of a double click, which
        // would otherwise be ambiguous with two quick single clicks. A
        // left-button drag past a small threshold instead picks up the
        // whole card (free mode only) -- release without ever crossing
        // that threshold still falls through to a plain selection, so a
        // shaky click doesn't accidentally nudge a card by a pixel or two.
        border.MouseLeftButtonDown +=
            (_, e) =>
            {
                if (_guided)
                {
                    return;
                }

                _nodeDrag = BeginNodeDrag(node, border, e.GetPosition(Stage));

                border.CaptureMouse();
            };

        border.MouseMove +=
            (_, e) =>
            {
                if (_nodeDrag == null || _nodeDrag.Node.Id != node.Id || e.LeftButton != MouseButtonState.Pressed)
                {
                    return;
                }

                UpdateNodeDrag(_nodeDrag, e.GetPosition(Stage));
            };

        border.MouseLeftButtonUp +=
            (_, e) =>
            {
                if (_nodeDrag == null || _nodeDrag.Node.Id != node.Id)
                {
                    return;
                }

                border.ReleaseMouseCapture();

                var drag = _nodeDrag;
                _nodeDrag = null;

                if (!drag.Moved)
                {
                    Select(node.Id);
                    return;
                }

                CommitNodeDrag(drag, e.GetPosition(Stage));
            };

        if (!_guided && hasDetail)
        {
            border.ContextMenu = BuildDetailContextMenu(node.DetailOptions, node.Detail, node.DetailSelect);
        }

        _nodeElements[node.Id] = border;

        return border;
    }

    // ---------- card dragging (free mode only) ----------

    // Snapshots every edge touching this card (both anchors, as they stand
    // right now) before the first pixel of movement, so each drag tick is
    // a single fixed translation from a known-good starting point rather
    // than a running recomputation that could drift.
    private NodeDragState
    BeginNodeDrag(
        ArchNode node,
        Border border,
        Point mousePosition)
    {
        var view = ArchitectureData.Views[_currentView];
        var (startX, startY) = EffectiveNodePosition(node);

        var affected = new List<NodeDragAffectedEdge>();

        foreach (var edge in view.Edges)
        {
            if (edge.From != node.Id && edge.To != node.Id)
            {
                continue;
            }

            var visual = _edgeElements.FirstOrDefault(v => v.From == edge.From && v.To == edge.To);

            if (visual == null)
            {
                continue;
            }

            _ = EffectiveEdgePoints(edge, view.Nodes, out var fromAnchor, out var toAnchor);

            var nodeIsFrom = edge.From == node.Id;

            affected.Add(
                new NodeDragAffectedEdge
                {
                    Edge = edge,
                    Visual = visual,
                    NodeIsFrom = nodeIsFrom,
                    MovedAnchor = nodeIsFrom ? fromAnchor : toAnchor,
                    OtherAnchor = nodeIsFrom ? toAnchor : fromAnchor,
                    StartLabel = edge.PinLabel ? EffectivePinnedLabelPosition(edge) : null
                });
        }

        return new NodeDragState
        {
            Node = node,
            Border = border,
            StartMouse = mousePosition,
            StartPosition = new Point(startX, startY),
            AffectedEdges = affected
        };
    }

    // Live feedback while the mouse is still down: moves the card,
    // reroutes whatever touches it, and drags along any pinned label
    // (the only kind that doesn't already derive from the path), but
    // doesn't persist anything yet -- drag handles and auto-placed labels
    // are left wherever they were until the drop, which repaints
    // everything correctly in one pass (CommitNodeDrag).
    private void
    UpdateNodeDrag(
        NodeDragState drag,
        Point mousePosition)
    {
        var delta = mousePosition - drag.StartMouse;

        if (!drag.Moved && delta.Length < 4)
        {
            return;
        }

        drag.Moved = true;

        Canvas.SetLeft(drag.Border, drag.StartPosition.X + delta.X);
        Canvas.SetTop(drag.Border, drag.StartPosition.Y + delta.Y);

        foreach (var affected in drag.AffectedEdges)
        {
            var movedPoint = new Point(affected.MovedAnchor.Point.X + delta.X, affected.MovedAnchor.Point.Y + delta.Y);

            var fromPoint = affected.NodeIsFrom ? movedPoint : affected.OtherAnchor.Point;
            var fromSide = affected.NodeIsFrom ? affected.MovedAnchor.Side : affected.OtherAnchor.Side;
            var toPoint = affected.NodeIsFrom ? affected.OtherAnchor.Point : movedPoint;
            var toSide = affected.NodeIsFrom ? affected.OtherAnchor.Side : affected.MovedAnchor.Side;

            var route = BuildOrthogonalRoute(fromPoint, fromSide, toPoint, toSide);

            affected.Visual.Path.Data = BuildPathGeometry(route);

            var last = route[^1];
            var prev = route[^2];

            affected.Visual.Arrow.Points = BuildArrowheadPoints(new Point(last.X, last.Y), new Point(prev.X, prev.Y));

            // A pinned label doesn't derive from the path at all (unlike
            // the auto-placed kind, which CommitNodeDrag's final
            // RenderView recomputes correctly from the new route anyway),
            // so it has to be moved explicitly here or it would otherwise
            // sit frozen in place while its line slides out from under it.
            if (affected.StartLabel is { } startLabel && affected.Visual.Label is { } labelBorder)
            {
                var labelCenter = new Point(startLabel.X + delta.X, startLabel.Y + delta.Y);

                Canvas.SetLeft(labelBorder, labelCenter.X - labelBorder.Width / 2);
                Canvas.SetTop(labelBorder, labelCenter.Y - labelBorder.Height / 2);
            }
        }
    }

    // Drop: persists the card's new position and, for every edge that
    // touches it, a translated anchor override for its moved end (the
    // other end stays exactly where it already was) -- then a full
    // RenderView picks all of it back up through the exact same
    // override-aware paths a plain reload uses, so there's no separate
    // "just-dragged" rendering branch to keep in sync.
    private void
    CommitNodeDrag(
        NodeDragState drag,
        Point mousePosition)
    {
        var delta = mousePosition - drag.StartMouse;

        var newX = drag.StartPosition.X + delta.X;
        var newY = drag.StartPosition.Y + delta.Y;

        var positionKey = NodePositionKey(drag.Node.Id);
        var position = new ArchNodePosition { X = newX, Y = newY };

        _nodePositionsService.SetPosition(positionKey, position);
        _nodePositions[positionKey] = position;

        foreach (var affected in drag.AffectedEdges)
        {
            var movedPoint = new Point(affected.MovedAnchor.Point.X + delta.X, affected.MovedAnchor.Point.Y + delta.Y);

            var fromAnchor = affected.NodeIsFrom ? (Side: affected.MovedAnchor.Side, Point: movedPoint) : affected.OtherAnchor;
            var toAnchor = affected.NodeIsFrom ? affected.OtherAnchor : (Side: affected.MovedAnchor.Side, Point: movedPoint);

            var labelPoint = affected.StartLabel is { } startLabel
                ? new Point(startLabel.X + delta.X, startLabel.Y + delta.Y)
                : (Point?)null;

            var overrideValue =
                new ArchEdgeOverride
                {
                    From = new ArchEdgeAnchor { Side = fromAnchor.Side, X = fromAnchor.Point.X, Y = fromAnchor.Point.Y },
                    To = new ArchEdgeAnchor { Side = toAnchor.Side, X = toAnchor.Point.X, Y = toAnchor.Point.Y },
                    LabelX = labelPoint?.X,
                    LabelY = labelPoint?.Y
                };

            var key = EdgeOverrideKey(affected.Edge);

            _edgeOverridesService.SetOverride(key, overrideValue);
            _edgeOverrides[key] = overrideValue;
        }

        RenderView(_currentView);
        Select(drag.Node.Id);
    }

    // ERD-style entity box: a header bar (entity/table name) over one row
    // per field, key fields bolded -- used instead of the plain
    // category-tag/label layout when the node carries Fields.
    private Grid
    BuildEntityTableContent(
        ArchNode node,
        string displayLabel)
    {
        var grid = new Grid();

        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        foreach (var _ in node.Fields!)
        {
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        }

        var header =
            new Border
            {
                Background = Tint(CategoryColor(node.Cat), 0.35),
                BorderBrush = _borderBrush,
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(8, 5, 8, 5),
                Child =
                    new TextBlock
                    {
                        Text = displayLabel,
                        FontSize = 12,
                        FontWeight = FontWeights.Bold,
                        TextAlignment = TextAlignment.Center,
                        TextWrapping = TextWrapping.Wrap,
                        Foreground = _textPrimaryBrush
                    }
            };

        Grid.SetRow(header, 0);
        grid.Children.Add(header);

        for (var i = 0; i < node.Fields!.Count; i++)
        {
            var field = node.Fields[i];

            var row =
                new Border
                {
                    BorderBrush = _borderBrush,
                    BorderThickness = new Thickness(0, 0, 0, i == node.Fields.Count - 1 ? 0 : 1),
                    Padding = new Thickness(8, 4, 8, 4),
                    Child =
                        new TextBlock
                        {
                            Text = field.Name,
                            FontSize = 11,
                            FontWeight = field.IsKey ? FontWeights.Bold : FontWeights.Normal,
                            Foreground = _textPrimaryBrush,
                            TextWrapping = TextWrapping.Wrap
                        }
                };

            Grid.SetRow(row, i + 1);
            grid.Children.Add(row);
        }

        return grid;
    }

    // One "Voir le détail ... ->" entry per DetailOptions choice, or a
    // single one when the node only has the plain Detail/DetailSelect pair.
    private ContextMenu
    BuildDetailContextMenu(IReadOnlyList<ArchDetailOption>? options, string? detail, string? detailSelect)
    {
        var menu = new ContextMenu();

        if (options != null)
        {
            foreach (var option in options)
            {
                var item = new MenuItem { Header = option.Label };
                var optionDetail = option.Detail;
                var optionSelect = option.DetailSelect;

                item.Click +=
                    (_, _) =>
                    {
                        NavigateTo(optionDetail, optionSelect);
                    };

                menu.Items.Add(item);
            }

            return menu;
        }

        var single = new MenuItem { Header = "Voir le détail AWS \u2192" };

        single.Click +=
            (_, _) =>
            {
                NavigateTo(detail!, detailSelect);
            };

        menu.Items.Add(single);

        return menu;
    }

    private void
    AddEdge(
        ArchEdge edge,
        IReadOnlyDictionary<string, string> labels,
        IReadOnlyList<ArchNode> nodes)
    {
        var points = EffectiveEdgePoints(edge, nodes, out var fromAnchor, out var toAnchor);

        var geometry = BuildPathGeometry(points);

        var normalStroke =
            edge.Color != null
                ? new SolidColorBrush((Color)ColorConverter.ConvertFromString(edge.Color))
                : _textMutedBrush;

        var path =
            new Path
            {
                Data = geometry,
                Stroke = normalStroke,
                StrokeThickness = edge.Color != null ? 2 : 1.5
            };

        if (edge.Dashed)
        {
            path.StrokeDashArray = new DoubleCollection { 6, 4 };
        }

        var last = points[^1];
        var prev = points[^2];

        var arrow = BuildArrowhead(new Point(last.X, last.Y), new Point(prev.X, prev.Y));
        arrow.Fill = normalStroke;

        Stage.Children.Add(path);
        Stage.Children.Add(arrow);

        if (!string.IsNullOrWhiteSpace(edge.FromCardinality))
        {
            AddCardinalityLabel(edge.FromCardinality!, points[0], points[1]);
        }

        if (!string.IsNullOrWhiteSpace(edge.ToCardinality))
        {
            AddCardinalityLabel(edge.ToCardinality!, points[^1], points[^2]);
        }

        var displayLabel =
            labels.TryGetValue(EdgeLabelKey(edge), out var custom) && !string.IsNullOrWhiteSpace(custom)
                ? custom
                : edge.Label;

        Border? label = null;

        if (!string.IsNullOrWhiteSpace(displayLabel))
        {
            label = BuildLabel(displayLabel!, out var width, out var height);

            var position = PlaceLabel(edge, points, width, height, nodes);

            Canvas.SetLeft(label, position.X - width / 2);
            Canvas.SetTop(label, position.Y - height / 2);

            Stage.Children.Add(label);
        }

        _edgeElements.Add(new EdgeVisual { From = edge.From, To = edge.To, Path = path, Arrow = arrow, Label = label, NormalStroke = normalStroke });

        if (_guided)
        {
            return;
        }

        var fromNode = nodes.FirstOrDefault(n => n.Id == edge.From);
        var toNode = nodes.FirstOrDefault(n => n.Id == edge.To);

        if (fromNode != null)
        {
            Stage.Children.Add(BuildEndpointHandle(edge, isFromEnd: true, fromAnchor, toAnchor, NodeRect(fromNode), path, arrow));
        }

        if (toNode != null)
        {
            Stage.Children.Add(BuildEndpointHandle(edge, isFromEnd: false, toAnchor, fromAnchor, NodeRect(toNode), path, arrow));
        }
    }

    // ERD cardinality marker: small text planted just inside one endpoint
    // of an edge, nudged off the line itself -- the textual stand-in for a
    // crow's-foot tick/circle/fork, used by ArchEdge.From/ToCardinality.
    private void
    AddCardinalityLabel(
        string text,
        (double X, double Y) nearPoint,
        (double X, double Y) towardPoint)
    {
        var dir = new Vector(towardPoint.X - nearPoint.X, towardPoint.Y - nearPoint.Y);

        if (dir.Length < 0.001)
        {
            return;
        }

        dir.Normalize();

        var perp = new Vector(-dir.Y, dir.X);
        var anchor =
            new Point(
                nearPoint.X + dir.X * 16 + perp.X * 9,
                nearPoint.Y + dir.Y * 16 + perp.Y * 9);

        var label =
            new TextBlock
            {
                Text = text,
                FontSize = 10,
                FontWeight = FontWeights.SemiBold,
                Foreground = _textSecondaryBrush
            };

        label.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));

        Canvas.SetLeft(label, anchor.X - label.DesiredSize.Width / 2);
        Canvas.SetTop(label, anchor.Y - label.DesiredSize.Height / 2);

        Stage.Children.Add(label);
    }

    // Which of an edge's Points to actually draw: the diagram's own
    // hardcoded route, unless the user has dragged one of this edge's
    // endpoints in this view before, in which case both anchors come from
    // that override and the route between them is rebuilt fresh (never a
    // stale points list saved at drag time -- the router is the single
    // source of truth for turning two anchors into a polyline, at both
    // drag time and load time).
    private IReadOnlyList<(double X, double Y)>
    EffectiveEdgePoints(
        ArchEdge edge,
        IReadOnlyList<ArchNode> nodes,
        out (ArchEdgeSide Side, Point Point) fromAnchor,
        out (ArchEdgeSide Side, Point Point) toAnchor)
    {
        if (_edgeOverrides.TryGetValue(EdgeOverrideKey(edge), out var ov))
        {
            fromAnchor = (ov.From.Side, new Point(ov.From.X, ov.From.Y));
            toAnchor = (ov.To.Side, new Point(ov.To.X, ov.To.Y));

            return BuildOrthogonalRoute(fromAnchor.Point, fromAnchor.Side, toAnchor.Point, toAnchor.Side);
        }

        var first = edge.Points[0];
        var last = edge.Points[^1];
        var fromNode = nodes.FirstOrDefault(n => n.Id == edge.From);
        var toNode = nodes.FirstOrDefault(n => n.Id == edge.To);

        fromAnchor = (
            fromNode != null ? InferSide(NodeRect(fromNode), new Point(first.X, first.Y)) : ArchEdgeSide.Right,
            new Point(first.X, first.Y));

        toAnchor = (
            toNode != null ? InferSide(NodeRect(toNode), new Point(last.X, last.Y)) : ArchEdgeSide.Left,
            new Point(last.X, last.Y));

        return edge.Points;
    }

    private string
    EdgeOverrideKey(
        ArchEdge edge) =>
        $"{_currentView}|{EdgeLabelKey(edge)}";

    // A PinLabel edge's label normally sits at its own hardcoded LabelX/Y,
    // independent of the edge's path -- but once a card drag has
    // translated it (see CommitNodeDrag), that override takes precedence
    // so the label stays where it sat relative to the card that moved
    // instead of snapping back to its original, now-stale spot.
    private Point
    EffectivePinnedLabelPosition(
        ArchEdge edge) =>
        _edgeOverrides.TryGetValue(EdgeOverrideKey(edge), out var ov) && ov.LabelX.HasValue && ov.LabelY.HasValue
            ? new Point(ov.LabelX.Value, ov.LabelY.Value)
            : new Point(edge.LabelX, edge.LabelY);

    private Rect
    NodeRect(
        ArchNode node)
    {
        var (x, y) = EffectiveNodePosition(node);

        return new Rect(x, y, node.W, node.H);
    }

    // A dragged card's position, read back from the per-view override file
    // the moment it's persisted -- falls back to the diagram's own
    // hardcoded X/Y when the card has never been moved.
    private (double X, double Y)
    EffectiveNodePosition(
        ArchNode node) =>
        _nodePositions.TryGetValue(NodePositionKey(node.Id), out var position)
            ? (position.X, position.Y)
            : (node.X, node.Y);

    private string
    NodePositionKey(
        string nodeId) =>
        $"{_currentView}|{nodeId}";

    // A hand-tuned Points array always lands exactly on its node's border,
    // so an exact (within rounding) match is the common case; the fallback
    // is only there to stay robust if that ever isn't quite true.
    private static ArchEdgeSide
    InferSide(
        Rect rect,
        Point point)
    {
        const double eps = 3.0;

        if (Math.Abs(point.X - rect.X) < eps)
        {
            return ArchEdgeSide.Left;
        }

        if (Math.Abs(point.X - (rect.X + rect.Width)) < eps)
        {
            return ArchEdgeSide.Right;
        }

        if (Math.Abs(point.Y - rect.Y) < eps)
        {
            return ArchEdgeSide.Top;
        }

        if (Math.Abs(point.Y - (rect.Y + rect.Height)) < eps)
        {
            return ArchEdgeSide.Bottom;
        }

        return new[]
            {
                (Side: ArchEdgeSide.Left, Dist: Math.Abs(point.X - rect.X)),
                (Side: ArchEdgeSide.Right, Dist: Math.Abs(point.X - (rect.X + rect.Width))),
                (Side: ArchEdgeSide.Top, Dist: Math.Abs(point.Y - rect.Y)),
                (Side: ArchEdgeSide.Bottom, Dist: Math.Abs(point.Y - (rect.Y + rect.Height)))
            }
            .OrderBy(d => d.Dist)
            .First()
            .Side;
    }

    // Projects a cursor position onto whichever of the node's 4 sides it's
    // angularly closest to (comparing against the box's own diagonals, not
    // its center point alone, so a wide box doesn't unfairly favor
    // left/right) -- this is what makes dragging feel like sliding the
    // anchor freely around the whole perimeter rather than snapping between
    // a few fixed slots.
    private static (ArchEdgeSide Side, Point Point)
    ClosestPerimeterPoint(
        Rect rect,
        Point cursor)
    {
        var cx = rect.X + rect.Width / 2;
        var cy = rect.Y + rect.Height / 2;
        var halfW = Math.Max(rect.Width / 2, 1);
        var halfH = Math.Max(rect.Height / 2, 1);
        var nx = (cursor.X - cx) / halfW;
        var ny = (cursor.Y - cy) / halfH;

        if (Math.Abs(nx) >= Math.Abs(ny))
        {
            var side = nx >= 0 ? ArchEdgeSide.Right : ArchEdgeSide.Left;
            var y = Math.Clamp(cursor.Y, rect.Y, rect.Y + rect.Height);
            var x = side == ArchEdgeSide.Right ? rect.X + rect.Width : rect.X;

            return (side, new Point(x, y));
        }

        var vSide = ny >= 0 ? ArchEdgeSide.Bottom : ArchEdgeSide.Top;
        var vx = Math.Clamp(cursor.X, rect.X, rect.X + rect.Width);
        var vy = vSide == ArchEdgeSide.Bottom ? rect.Y + rect.Height : rect.Y;

        return (vSide, new Point(vx, vy));
    }

    // Turns two anchors (each a point plus the side of its own node it sits
    // on) into an orthogonal polyline, the same H/V elbow style as every
    // hand-routed edge in ArchitectureData: a straight 2-point line when
    // both anchors already align, an L-shaped bend when one side is
    // horizontal and the other vertical, and a Z-shaped bend through a
    // shared midline when both are the same orientation.
    private static IReadOnlyList<(double X, double Y)>
    BuildOrthogonalRoute(
        Point from,
        ArchEdgeSide fromSide,
        Point to,
        ArchEdgeSide toSide)
    {
        bool FromHorizontal() => fromSide is ArchEdgeSide.Left or ArchEdgeSide.Right;
        bool ToHorizontal() => toSide is ArchEdgeSide.Left or ArchEdgeSide.Right;

        var points = new List<Point> { from };

        if (FromHorizontal() && ToHorizontal())
        {
            var midX = (from.X + to.X) / 2;

            points.Add(new Point(midX, from.Y));
            points.Add(new Point(midX, to.Y));
        }
        else if (!FromHorizontal() && !ToHorizontal())
        {
            var midY = (from.Y + to.Y) / 2;

            points.Add(new Point(from.X, midY));
            points.Add(new Point(to.X, midY));
        }
        else if (FromHorizontal())
        {
            points.Add(new Point(to.X, from.Y));
        }
        else
        {
            points.Add(new Point(from.X, to.Y));
        }

        points.Add(to);

        return points.Select(p => (p.X, p.Y)).ToList();
    }

    // The small grab handle at one endpoint of one edge -- invisible
    // (hit-testable but undrawn) until hovered, so free exploration still
    // looks exactly as before; dragging it re-anchors that end on whichever
    // side of its own node the cursor is currently closest to, live-updating
    // this edge's Path/Arrow as it moves, and committing an override (both
    // anchors, so the untouched end is pinned too) on release.
    private Ellipse
    BuildEndpointHandle(
        ArchEdge edge,
        bool isFromEnd,
        (ArchEdgeSide Side, Point Point) anchor,
        (ArchEdgeSide Side, Point Point) otherAnchor,
        Rect nodeRect,
        Path path,
        Polygon arrow)
    {
        var handle =
            new Ellipse
            {
                Width = 10,
                Height = 10,
                Fill = Brushes.Transparent,
                Stroke = _accentBrush,
                Opacity = 0,
                Cursor = Cursors.SizeAll,
                ToolTip = "Glisser pour déplacer ce point d'ancrage sur un autre côté"
            };

        Canvas.SetLeft(handle, anchor.Point.X - handle.Width / 2);
        Canvas.SetTop(handle, anchor.Point.Y - handle.Height / 2);
        Canvas.SetZIndex(handle, 100);

        handle.MouseEnter +=
            (_, _) =>
            {
                if (_edgeDrag == null)
                {
                    handle.Fill = _accentBrush;
                    handle.Opacity = 1;
                }
            };

        handle.MouseLeave +=
            (_, _) =>
            {
                if (_edgeDrag == null)
                {
                    handle.Opacity = 0;
                }
            };

        handle.MouseLeftButtonDown +=
            (_, e) =>
            {
                _edgeDrag =
                    new EdgeDragState
                    {
                        Edge = edge,
                        IsFromEnd = isFromEnd,
                        NodeRect = nodeRect,
                        FixedAnchor = otherAnchor,
                        Path = path,
                        Arrow = arrow,
                        Handle = handle
                    };

                handle.CaptureMouse();
                e.Handled = true;
            };

        handle.MouseMove +=
            (_, e) =>
            {
                if (_edgeDrag is not { } drag || drag.Handle != handle)
                {
                    return;
                }

                var (side, snapped) = ClosestPerimeterPoint(drag.NodeRect, e.GetPosition(Stage));

                var route =
                    drag.IsFromEnd
                        ? BuildOrthogonalRoute(snapped, side, drag.FixedAnchor.Point, drag.FixedAnchor.Side)
                        : BuildOrthogonalRoute(drag.FixedAnchor.Point, drag.FixedAnchor.Side, snapped, side);

                drag.Path.Data = BuildPathGeometry(route);

                var last = route[^1];
                var prev = route[^2];

                drag.Arrow.Points = BuildArrowheadPoints(new Point(last.X, last.Y), new Point(prev.X, prev.Y));

                Canvas.SetLeft(handle, snapped.X - handle.Width / 2);
                Canvas.SetTop(handle, snapped.Y - handle.Height / 2);

                e.Handled = true;
            };

        handle.MouseLeftButtonUp +=
            (_, e) =>
            {
                if (_edgeDrag is not { } drag || drag.Handle != handle)
                {
                    return;
                }

                var (side, snapped) = ClosestPerimeterPoint(drag.NodeRect, e.GetPosition(Stage));

                var finalFrom = drag.IsFromEnd ? (Side: side, Point: snapped) : drag.FixedAnchor;
                var finalTo = drag.IsFromEnd ? drag.FixedAnchor : (Side: side, Point: snapped);

                var key = EdgeOverrideKey(drag.Edge);

                // Carries forward a label position a card drag may already
                // have translated for this edge (see CommitNodeDrag) --
                // re-anchoring just one endpoint here shouldn't silently
                // drop that.
                _edgeOverrides.TryGetValue(key, out var existingOverride);

                var value =
                    new ArchEdgeOverride
                    {
                        From = new ArchEdgeAnchor { Side = finalFrom.Side, X = finalFrom.Point.X, Y = finalFrom.Point.Y },
                        To = new ArchEdgeAnchor { Side = finalTo.Side, X = finalTo.Point.X, Y = finalTo.Point.Y },
                        LabelX = existingOverride?.LabelX,
                        LabelY = existingOverride?.LabelY
                    };

                _edgeOverridesService.SetOverride(key, value);
                _edgeOverrides[key] = value;

                handle.ReleaseMouseCapture();
                _edgeDrag = null;

                RenderView(_currentView);

                e.Handled = true;
            };

        return handle;
    }

    private static PathGeometry
    BuildPathGeometry(
        IReadOnlyList<(double X, double Y)> points)
    {
        var figure = new PathFigure { StartPoint = new Point(points[0].X, points[0].Y), IsClosed = false };

        for (var i = 1; i < points.Count; i++)
        {
            figure.Segments.Add(new LineSegment(new Point(points[i].X, points[i].Y), true));
        }

        return new PathGeometry(new[] { figure });
    }

    private static Polygon
    BuildArrowhead(
        Point tip,
        Point from) =>
        new() { Points = BuildArrowheadPoints(tip, from) };

    private static PointCollection
    BuildArrowheadPoints(
        Point tip,
        Point from)
    {
        var dir = tip - from;
        dir.Normalize();

        var perp = new Vector(-dir.Y, dir.X);
        const double size = 9;

        var p2 = tip - dir * size + perp * size * 0.55;
        var p3 = tip - dir * size - perp * size * 0.55;

        return new PointCollection { tip, p2, p3 };
    }

    // The label's box is sized from the text's own real measured width,
    // not guessed from its character count -- a guess that comes in even
    // slightly narrow leaves the (unclipped) text rendering wider than
    // its Border, silently overflowing into whatever's centered on, which
    // a node drawn on top of it (nodes render after edges) then hides.
    // Positioning is the caller's job (PlaceLabel): the box has to exist
    // first to know how much room it actually needs.
    private Border
    BuildLabel(
        string labelText,
        out double width,
        out double height)
    {
        var text =
            new TextBlock
            {
                Text = labelText,
                FontSize = 10.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = _textSecondaryBrush,
                TextAlignment = TextAlignment.Center,
                TextWrapping = TextWrapping.NoWrap,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };

        text.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));

        width = text.DesiredSize.Width + 10;
        height = text.DesiredSize.Height + 2;

        return
            new Border
            {
                Background = _surfaceBrush,
                Width = width,
                Height = height,
                Child = text
            };
    }

    // Small, symmetric steps away from the line, tried closest-first: a
    // label should land as near its arrow as the current text allows, not
    // at whatever spot was once needed for the longest text that edge
    // ever carried (e.g. shortening a card-config override should pull
    // the label back toward the line, not leave it stranded).
    private static readonly double[] LabelNudgeOffsets = { 0, 14, -14, 28, -28, 42, -42 };

    private Point
    PlaceLabel(
        ArchEdge edge,
        IReadOnlyList<(double X, double Y)> points,
        double width,
        double height,
        IReadOnlyList<ArchNode> nodes)
    {
        if (edge.PinLabel)
        {
            return EffectivePinnedLabelPosition(edge);
        }

        var (anchor, direction) = PathMidpoint(points);
        var perpendicular = new Vector(-direction.Y, direction.X);

        foreach (var offset in LabelNudgeOffsets)
        {
            var candidate = new Point(anchor.X + perpendicular.X * offset, anchor.Y + perpendicular.Y * offset);
            var rect = new Rect(candidate.X - width / 2, candidate.Y - height / 2, width, height);

            var overlapsAnyNode =
                nodes.Any(
                    n =>
                    {
                        var nodeRect = NodeRect(n);

                        nodeRect.Inflate(3, 3);

                        return rect.IntersectsWith(nodeRect);
                    });

            if (!overlapsAnyNode)
            {
                return candidate;
            }
        }

        // Nothing near the line clears every card -- most edges never set
        // LabelX/LabelY at all (only a PinLabel edge relies on them), so
        // falling back to that pair here used to silently land an
        // unrelated, un-pinned label at the Canvas origin (0,0) -- reading
        // as "floating anywhere" to anyone who didn't know that convention.
        // The un-nudged anchor itself is always on the edge's own path, so
        // it's the only fallback that can't drift away from the arrow.
        return anchor;
    }

    // The point halfway along the polyline's total length, and the
    // direction of the segment it falls on -- generalizes to both a
    // plain two-point edge and a multi-bend elbow route.
    private static (Point Point, Vector Direction)
    PathMidpoint(
        IReadOnlyList<(double X, double Y)> points)
    {
        var segmentLengths = new double[points.Count - 1];
        var total = 0.0;

        for (var i = 0; i < points.Count - 1; i++)
        {
            var dx = points[i + 1].X - points[i].X;
            var dy = points[i + 1].Y - points[i].Y;

            segmentLengths[i] = Math.Sqrt(dx * dx + dy * dy);
            total += segmentLengths[i];
        }

        var target = total / 2;
        var covered = 0.0;

        for (var i = 0; i < segmentLengths.Length; i++)
        {
            var segmentEnd = covered + segmentLengths[i];

            if (segmentEnd >= target || i == segmentLengths.Length - 1)
            {
                var t = segmentLengths[i] > 0 ? (target - covered) / segmentLengths[i] : 0;
                var p1 = points[i];
                var p2 = points[i + 1];

                var point = new Point(p1.X + (p2.X - p1.X) * t, p1.Y + (p2.Y - p1.Y) * t);
                var direction = new Vector(p2.X - p1.X, p2.Y - p1.Y);

                if (direction.Length > 0)
                {
                    direction.Normalize();
                }

                return (point, direction);
            }

            covered = segmentEnd;
        }

        var last = points[^1];

        return (new Point(last.X, last.Y), new Vector(1, 0));
    }

    // ---------- selection / focus ----------

    private void
    SetActive(
        string id,
        bool active)
    {
        if (!_nodeElements.TryGetValue(id, out var border))
        {
            return;
        }

        border.BorderBrush = active ? _accentBrush : _borderBrush;
        border.BorderThickness = active ? new Thickness(2) : new Thickness(1);
    }

    private void
    SetDim(
        string id,
        bool dim)
    {
        if (_nodeElements.TryGetValue(id, out var border))
        {
            border.Opacity = dim ? 0.25 : 1.0;
        }
    }

    private void
    SetEdgeDim(
        EdgeVisual edge,
        bool dim)
    {
        var opacity = dim ? 0.12 : 1.0;

        edge.Path.Opacity = opacity;
        edge.Arrow.Opacity = opacity;

        if (edge.Label != null)
        {
            edge.Label.Opacity = opacity;
        }
    }

    private void
    SetEdgeActive(
        EdgeVisual edge,
        bool active)
    {
        edge.Path.Stroke = active ? _accentBrush : edge.NormalStroke;
        edge.Path.StrokeThickness = active ? 2.5 : 1.5;
        edge.Arrow.Fill = active ? _accentBrush : edge.NormalStroke;
    }

    private void
    ClearFocus()
    {
        foreach (var id in _nodeElements.Keys)
        {
            SetActive(id, false);
            SetDim(id, false);
        }

        foreach (var edge in _edgeElements)
        {
            SetEdgeActive(edge, false);
            SetEdgeDim(edge, false);
        }
    }

    private void
    Select(
        string id)
    {
        _currentSelection = id;

        foreach (var nodeId in _nodeElements.Keys)
        {
            SetActive(nodeId, nodeId == id);
        }

        if (ArchitectureData.Descriptions.TryGetValue(id, out var description))
        {
            RenderPanel(description, via: null, id);
        }
    }

    // The description's title and body can be overridden the same way a
    // card's or an arrow's text can, under the keys "{id}:title" and
    // "{id}:description" -- kept out of the seed file by default (there
    // would be dozens of entries to show for no reason), but recognized
    // here in case the team wants to correct or expand one without a
    // rebuild. The edit buttons (header and panel) add every node's own
    // keys to the file, pre-filled, the moment someone opens it from the
    // current view -- see ArchitectureCardLabelsService.EnsureViewKeys.
    private void
    RenderPanel(
        ArchDescription description,
        string? via,
        string nodeId)
    {
        var labels = _cardLabelsService.Load();

        var title =
            labels.TryGetValue(nodeId + ":title", out var customTitle) && !string.IsNullOrWhiteSpace(customTitle)
                ? customTitle
                : description.Title;

        var text =
            labels.TryGetValue(nodeId + ":description", out var customText) && !string.IsNullOrWhiteSpace(customText)
                ? customText
                : description.Text;

        PanelContent.Children.Clear();

        // The pencil button up in the header edits this same JSON file,
        // but it is far from the panel it actually affects -- add a
        // second, obvious entry point right here, next to the text it
        // edits.
        var panelHeaderRow = new Grid();
        panelHeaderRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        panelHeaderRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var panelTag =
            new TextBlock
            {
                Text = ArchitectureData.CategoryLabels[description.Cat].ToUpperInvariant(),
                FontSize = 10,
                FontWeight = FontWeights.Bold,
                Foreground = _textMutedBrush,
                VerticalAlignment = VerticalAlignment.Center
            };
        Grid.SetColumn(panelTag, 0);
        panelHeaderRow.Children.Add(panelTag);

        var panelEditButton =
            new Button
            {
                Style = (Style)FindResource("IconChevronButtonStyle"),
                ToolTip = "Modifier le titre et le texte de ce panneau (fichier JSON, pas besoin de recompiler)"
            };

        var panelEditIcon =
            new Path
            {
                Data = Geometry.Parse("M3,12 L12,3 L19,3 L19,10 L10,19 L3,12 Z M15,7 A1.4,1.4 0 1 0 15,7.01"),
                StrokeThickness = 1.4,
                StrokeLineJoin = PenLineJoin.Round,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                Width = 10,
                Height = 10,
                Stretch = Stretch.Uniform
            };
        panelEditIcon.SetBinding(
            Shape.StrokeProperty,
            new Binding(nameof(Button.Foreground)) { RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(Button), 1) });
        panelEditButton.Content = panelEditIcon;
        panelEditButton.Click +=
            (_, _) =>
            {
                _cardLabelsService.Load();
                _cardLabelsService.EnsureViewKeys(ArchitectureData.Views[_currentView]);
                OpenLabelsFile();
            };
        Grid.SetColumn(panelEditButton, 1);
        panelHeaderRow.Children.Add(panelEditButton);

        PanelContent.Children.Add(panelHeaderRow);

        PanelContent.Children.Add(
            new TextBlock
            {
                Text = title,
                FontSize = 16,
                FontWeight = FontWeights.SemiBold,
                Foreground = _textPrimaryBrush,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 4, 0, 0)
            });

        if (!string.IsNullOrEmpty(via))
        {
            PanelContent.Children.Add(
                new TextBlock
                {
                    Text = "\u21B3 " + via,
                    FontSize = 12,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = _accentBrush,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 10, 0, 0)
                });
        }

        PanelContent.Children.Add(
            new TextBlock
            {
                Text = text,
                FontSize = 13,
                Foreground = _textSecondaryBrush,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 10, 0, 0)
            });

        if (!_guided && description.DetailOptions != null)
        {
            var first = true;

            foreach (var option in description.DetailOptions)
            {
                var optionButton =
                    new Button
                    {
                        Content = option.Label,
                        Style = (Style)FindResource("AccentButtonStyle"),
                        HorizontalAlignment = HorizontalAlignment.Stretch,
                        Margin = new Thickness(0, first ? 14 : 8, 0, 0)
                    };

                first = false;

                var optionDetail = option.Detail;
                var optionSelect = option.DetailSelect;

                optionButton.Click +=
                    (_, _) =>
                    {
                        NavigateTo(optionDetail, optionSelect);
                    };

                PanelContent.Children.Add(optionButton);
            }
        }
        else if (!_guided && description.Detail != null)
        {
            var detailButton =
                new Button
                {
                    Content = "Voir le détail AWS \u2192",
                    Style = (Style)FindResource("AccentButtonStyle"),
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    Margin = new Thickness(0, 14, 0, 0)
                };

            var detailKey = description.Detail;
            var detailSelect = description.DetailSelect;

            detailButton.Click +=
                (_, _) =>
                {
                    NavigateTo(detailKey, detailSelect);
                };

            PanelContent.Children.Add(detailButton);
        }
        else if (!_guided && _currentView != ArchitectureData.GeneralViewKey)
        {
            PanelContent.Children.Add(
                new TextBlock
                {
                    Text = $"Fait partie du détail AWS de « {ArchitectureData.Views[_currentView].Title} ».",
                    FontSize = 11.5,
                    FontStyle = FontStyles.Italic,
                    Foreground = _textMutedBrush,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 14, 0, 0)
                });
        }
    }

    private void
    RenderLegend()
    {
        LegendPanel.Children.Clear();

        foreach (var cat in Enum.GetValues<ArchCategory>())
        {
            var item = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 16, 4) };

            item.Children.Add(
                new Border
                {
                    Width = 9,
                    Height = 9,
                    CornerRadius = new CornerRadius(3),
                    Background = new SolidColorBrush(CategoryColor(cat)),
                    Margin = new Thickness(0, 0, 6, 0),
                    VerticalAlignment = VerticalAlignment.Center
                });

            item.Children.Add(
                new TextBlock
                {
                    Text = ArchitectureData.CategoryLabels[cat],
                    FontSize = 11,
                    Foreground = _textSecondaryBrush,
                    VerticalAlignment = VerticalAlignment.Center
                });

            LegendPanel.Children.Add(item);
        }
    }

    // ---------- guided journey ----------

    private void
    StartJourney(
        string key)
    {
        _journeyKey = key;
        _journeyStepIndex = 0;

        GuidedStartBar.Visibility = Visibility.Collapsed;
        GuidedStepBar.Visibility = Visibility.Visible;

        RenderGuidedStep();
    }

    private void
    ExitJourney()
    {
        _journeyKey = null;

        GuidedStartBar.Visibility = Visibility.Visible;
        GuidedStepBar.Visibility = Visibility.Collapsed;

        ClearFocus();
    }

    private void
    RenderGuidedStep()
    {
        var journey = ArchitectureData.Journeys[_journeyKey!];
        var steps = journey.Steps;
        var step = steps[_journeyStepIndex];
        var previous = _journeyStepIndex > 0 ? steps[_journeyStepIndex - 1] : null;
        var next = _journeyStepIndex < steps.Count - 1 ? steps[_journeyStepIndex + 1] : null;

        if (_currentView != step.View)
        {
            RenderView(step.View);
        }

        foreach (var nodeId in _nodeElements.Keys)
        {
            var isCurrent = nodeId == step.NodeId;

            SetActive(nodeId, isCurrent);
            SetDim(nodeId, !isCurrent);
        }

        foreach (var edge in _edgeElements)
        {
            var previousLink = previous != null && previous.View == step.View && edge.From == previous.NodeId && edge.To == step.NodeId;
            var nextLink = next != null && next.View == step.View && edge.From == step.NodeId && edge.To == next.NodeId;

            if (previousLink || nextLink)
            {
                SetEdgeDim(edge, false);
                SetEdgeActive(edge, true);
            }
            else
            {
                SetEdgeActive(edge, false);
                SetEdgeDim(edge, true);
            }
        }

        ScrollNodeIntoView(ArchitectureData.Views[step.View], step.NodeId);

        RenderPanel(ArchitectureData.Descriptions[step.NodeId], step.Via, step.NodeId);

        StepCountText.Text = $"Étape {_journeyStepIndex + 1}/{steps.Count}";
        JourneyTitleText.Text = journey.Title;
        PrevStepButton.IsEnabled = _journeyStepIndex > 0;
        NextStepButton.IsEnabled = _journeyStepIndex < steps.Count - 1;
    }

    private void
    ScrollNodeIntoView(
        ArchDiagram view,
        string nodeId)
    {
        var node = view.Nodes.FirstOrDefault(n => n.Id == nodeId);

        if (node == null)
        {
            return;
        }

        Dispatcher.BeginInvoke(
            new Action(
                () =>
                {
                    var viewport = StageScroll.ViewportWidth > 0 ? StageScroll.ViewportWidth : StageScroll.ActualWidth;
                    var target = (node.X + node.W / 2) * _zoom - viewport / 2;

                    target = Math.Max(0, Math.Min(target, Math.Max(0, view.W * _zoom - viewport)));

                    StageScroll.ScrollToHorizontalOffset(target);
                }),
            DispatcherPriority.Render);
    }

    // ---------- event handlers ----------

    // Ctrl+scroll zooms in/out, keeping whatever point was under the
    // cursor fixed on screen (standard diagram/map behavior) instead of
    // zooming from a corner and making the user re-find what they were
    // looking at. A plain scroll (no Ctrl) falls through unhandled, so
    // the ScrollViewer keeps scrolling normally.
    private void
    StageScroll_PreviewMouseWheel(
        object sender,
        MouseWheelEventArgs e)
    {
        if (Keyboard.Modifiers != ModifierKeys.Control)
        {
            return;
        }

        e.Handled = true;

        var oldZoom = _zoom;
        var newZoom = Math.Clamp(_zoom * (e.Delta > 0 ? 1.1 : 1 / 1.1), MinZoom, MaxZoom);

        if (Math.Abs(newZoom - oldZoom) < 0.0001)
        {
            return;
        }

        var cursorInViewport = e.GetPosition(StageScroll);
        var cursorContentX = StageScroll.HorizontalOffset + cursorInViewport.X;
        var cursorContentY = StageScroll.VerticalOffset + cursorInViewport.Y;
        var scaleRatio = newZoom / oldZoom;

        _zoom = newZoom;
        Stage.LayoutTransform = new ScaleTransform(_zoom, _zoom);

        Dispatcher.BeginInvoke(
            new Action(
                () =>
                {
                    StageScroll.ScrollToHorizontalOffset(cursorContentX * scaleRatio - cursorInViewport.X);
                    StageScroll.ScrollToVerticalOffset(cursorContentY * scaleRatio - cursorInViewport.Y);
                }),
            DispatcherPriority.Render);
    }

    private void
    ArchitectureMode_Changed(
        object sender,
        RoutedEventArgs e)
    {
        if (!_initialized)
        {
            return;
        }

        _guided = GuidedModeRadio.IsChecked == true;

        GuidedStartBar.Visibility = _guided && _journeyKey == null ? Visibility.Visible : Visibility.Collapsed;
        GuidedStepBar.Visibility = _guided && _journeyKey != null ? Visibility.Visible : Visibility.Collapsed;

        if (!_guided)
        {
            _journeyKey = null;

            NavigateTo(ArchitectureData.GeneralViewKey, ArchitectureData.DefaultSelection[ArchitectureData.GeneralViewKey]);
        }
        else
        {
            FreeBar.Visibility = Visibility.Collapsed;
            StageTitleText.Visibility = Visibility.Collapsed;

            ClearFocus();
        }
    }

    private void
    BackButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        GoBack();
    }

    private void
    ForwardButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        GoForward();
    }

    private void
    JourneyStartCombo_SelectionChanged(
        object sender,
        SelectionChangedEventArgs e)
    {
        if (JourneyStartCombo.SelectedItem is ArchJourneyOption option)
        {
            StartJourney(option.Key);
        }
    }

    private void
    QuitJourney_Click(
        object sender,
        RoutedEventArgs e) =>
        ExitJourney();

    private void
    PrevStep_Click(
        object sender,
        RoutedEventArgs e)
    {
        if (_journeyStepIndex > 0)
        {
            _journeyStepIndex--;

            RenderGuidedStep();
        }
    }

    private void
    NextStep_Click(
        object sender,
        RoutedEventArgs e)
    {
        var steps = ArchitectureData.Journeys[_journeyKey!].Steps;

        if (_journeyStepIndex < steps.Count - 1)
        {
            _journeyStepIndex++;

            RenderGuidedStep();
        }
    }

    private void
    RefreshButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        var viewToRestore = _currentView;

        RenderView(viewToRestore);

        if (_guided && _journeyKey != null)
        {
            RenderGuidedStep();
        }
        else
        {
            Select(_currentSelection ?? ArchitectureData.DefaultSelection[viewToRestore]);
        }
    }

    private void
    OpenCardLabelsButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        _cardLabelsService.Load();
        _cardLabelsService.EnsureViewKeys(ArchitectureData.Views[_currentView]);
        OpenLabelsFile();
    }

    private static void
    OpenLabelsFile()
    {
        Process.Start(
            new ProcessStartInfo
            {
                FileName = ArchitectureCardLabelsService.LabelsFile,
                UseShellExecute = true
            });
    }

    private void
    ModuleHelpButton_Click(
        object sender,
        RoutedEventArgs e)
    {
        ModuleHelpWindow.ShowHelp(
            new ModuleHelpContent
            {
                ModuleName = "Architecture",
                Summary = "Schéma non éditable du cheminement des données entre les terminaux, Nexum, UD Manager et KubaPay, basé sur la documentation Confluence et le diagramme Lucidchart \"Cycle de vie d'une UD Vente_Validation_Contrôle\".",
                Sections = new List<ModuleHelpSection>
                {
                    new()
                    {
                        Heading = "MODES",
                        Terms = new List<ModuleHelpTerm>
                        {
                            new() { Term = "Vue libre", Description = "Cliquer sur n'importe quel bloc affiche son rôle dans le panneau de droite." },
                            new() { Term = "Détail AWS", Description = "UD Manager, NexumIntegration, Bulk/SIL/Logitran, KubaPay, Analytic, CCH, WS Vente et Tap EMV (eO) ouvrent un second niveau montrant leur architecture détaillée (AWS pour la plupart -- API Gateway, Lambda, S3, SQS, DynamoDB, Glue... ; infrastructure on-premise pour WS Vente/SDD et une partie de eO)." },
                            new() { Term = "Parcours guidé", Description = "Choisir un point de départ, puis avancer étape par étape (Suivant / Précédent) dans le cheminement réel d'une donnée." },
                            new() { Term = "Texte des cartes, des flèches et des descriptifs", Description = "Le bouton crayon ouvre un fichier JSON pour changer le texte affiché sur les cartes, les flèches, le titre (clé \"identifiant:title\") et le descriptif (clé \"identifiant:description\") du panneau de droite, sans recompiler. Le bouton refresh recharge la vue pour voir le changement." }
                        }
                    },
                    new()
                    {
                        Heading = "GLOSSAIRE AWS",
                        Terms = new List<ModuleHelpTerm>
                        {
                            new() { Term = "Données Autoportantes", Description = "Un enregistrement qui contient toutes les informations importantes liées à la donnée, sans avoir besoin d'aller les chercher ailleurs." },
                            new() { Term = "DynamoDB", Description = "Base de données clé-valeur NoSQL entièrement gérée et sans serveur, conçue pour exécuter des applications hautes performances à n'importe quelle échelle." },
                            new() { Term = "ElastiCache (Redis)", Description = "Service de cache de données en temps réel, optimisé en coûts. Prend en charge des centaines de millions d'opérations par seconde avec un temps de réponse de l'ordre de la microseconde." },
                            new() { Term = "PostgreSQL", Description = "Système de base de données relationnel open source." },
                            new() { Term = "Aurora / RDS", Description = "Relational Database Service : services gérés qui facilitent la configuration, l'utilisation et la mise à l'échelle des bases de données dans le cloud." },
                            new() { Term = "Redshift", Description = "Service d'analyse des données structurées et semi-structurées à travers les entrepôts de données, les bases de données opérationnelles et les lacs de données." },
                            new() { Term = "S3", Description = "Simple Storage Service : service de stockage d'objets qui offre une capacité de mise à l'échelle, une disponibilité des données, une sécurité et des performances de pointe." },
                            new() { Term = "EC2", Description = "Elastic Compute Cloud : serveur qui fournit une capacité informatique évolutive à la demande. Réduit les coûts matériels et de maintenance." },
                            new() { Term = "ECS", Description = "Elastic Container Service : service d'orchestration de conteneurs qui permet de déployer, gérer et mettre à l'échelle des applications conteneurisées." },
                            new() { Term = "Lambda", Description = "Service de calcul sans serveur qui permet d'exécuter du code pour presque tout type d'application." },
                            new() { Term = "Step Functions", Description = "Service qui permet d'orchestrer les services AWS pour créer des applications et automatiser des processus." },
                            new() { Term = "CloudWatch", Description = "Service qui collecte et visualise les journaux, les métriques et les données d'événements en temps réel." },
                            new() { Term = "LogInsight", Description = "Service de requêtage sur les logs CloudWatch." },
                            new() { Term = "SNS", Description = "Simple Notification Service : envoie des notifications avec un système « push » entre des applications pilotées par des événements." },
                            new() { Term = "SQS", Description = "Simple Queue Service : permet d'envoyer, de stocker et de recevoir des messages entre des composants logiciels, quel que soit le volume, sans perdre de messages." },
                            new() { Term = "EventBridge", Description = "Service d'événements sans serveur qui permet de recevoir, filtrer, planifier, diriger et diffuser des événements." },
                            new() { Term = "AppConfig", Description = "Service qui permet de configurer, valider et déployer facilement et rapidement les configurations des applications." },
                            new() { Term = "Kinesis Firehose", Description = "Service qui fournit de manière fiable des données en streaming aux lacs de données, entrepôts de données et services analytiques." },
                            new() { Term = "Glue", Description = "Service d'intégration de données sans serveur qui découvre, prépare et combine des données pour l'analyse, le machine learning et le développement d'applications." },
                            new() { Term = "QuickSight", Description = "Service de business intelligence sans serveur, natif cloud, le plus populaire." },
                            new() { Term = "Secrets Manager", Description = "Service qui permet de gérer, récupérer et faire alterner les informations d'identification de base de données, les clés d'API et d'autres secrets tout au long de leur cycle de vie." }
                        }
                    }
                }
            });
    }
}

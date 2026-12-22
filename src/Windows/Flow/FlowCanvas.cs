using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace GameProducerWorkbench;

internal sealed partial class FlowView
{
    private sealed class GraphViewport : Canvas
    {
        protected override AutomationPeer OnCreateAutomationPeer() => new FrameworkElementAutomationPeer(this);
    }
    private readonly GraphViewport viewport = new() { Background = Brushes.Transparent, ClipToBounds = true,
        Cursor = Cursors.SizeAll, Focusable = true };
    private readonly Canvas diagram = new();
    private readonly Canvas wires = new() { IsHitTestVisible = false };
    private readonly Canvas ports = new() { IsHitTestVisible = false };
    private readonly MatrixTransform view = new();
    private readonly DrawingBrush dots = new(new GeometryDrawing(Ui.Brush(Muted), null,
        new EllipseGeometry(new Point(10, 10), .9, .9)))
    {
        TileMode = TileMode.Tile, ViewportUnits = BrushMappingMode.Absolute,
        ViewboxUnits = BrushMappingMode.Absolute, Viewbox = new Rect(0, 0, 21, 21),
        Viewport = new Rect(0, 0, 21, 21), Opacity = .23
    };
    private readonly TextBlock zoomLabel = Label("100%", 12, Sub);
    private double cardWidth, cardHeight, pitch;
    private int rows, visibleRows;
    private double Zoom => view.Matrix.M11;
    private Point? drag;
    private Window? dragOwner;

    private void EndDrag(object? sender, EventArgs e)
    {
        if (drag == null) return;
        drag = null;
        if (dragOwner != null) dragOwner.Deactivated -= EndDrag;
        dragOwner = null;
        if (viewport.IsMouseCaptured) viewport.ReleaseMouseCapture();
    }

    private FrameworkElement BuildCanvas()
    {
        var surface = new Grid { Background = Ui.Brush("#F7FAFA") };
        surface.Children.Add(new Border { Background = dots, IsHitTestVisible = false });
        if (nodes.Count == 0)
        {
            var blank = Label("尚无任务流转记录", 14, Muted);
            blank.HorizontalAlignment = HorizontalAlignment.Center;
            surface.Children.Add(blank);
            return surface;
        }

        var stage = new Grid();
        RowsOf(stage, Star, GridLength.Auto);
        surface.Children.Add(stage);
        AutomationProperties.SetName(viewport, ArtGraph ? "美术工序图" : "任务流程图");
        AutomationProperties.SetAutomationId(viewport, ArtGraph ? "art-canvas" : "flow-canvas");
        AutomationProperties.SetHelpText(viewport, "空白处拖动画布，滚轮缩放，按住 Shift 滚动可上下移动");
        Place(stage, viewport);
        Place(stage, GraphTools(), 1);
        viewport.Children.Add(diagram);
        diagram.RenderTransform = view;
        diagram.Children.Add(wires);
        foreach (var node in nodes) diagram.Children.Add(ArtGraph ? ArtCard(node) : Card(node));
        diagram.Children.Add(ports);
        viewport.SizeChanged += (_, _) => LayoutGraph();
        viewport.PreviewMouseWheel += (_, e) =>
        {
            if (e.Delta == 0) return;
            if (Keyboard.Modifiers == ModifierKeys.Shift)
                Pan(0, Math.Sign(e.Delta) * pitch * Zoom);
            else ZoomBy(Math.Sign(e.Delta), e.GetPosition(viewport));
            e.Handled = true;
        };
        viewport.MouseLeftButtonDown += (_, e) =>
        {
            if (e.OriginalSource != viewport) return;
            EndDrag(null, e);
            viewport.Focus();
            // The press starts a drag. Capture only extends it beyond the viewport
            // and can be unavailable when the desktop is inactive.
            viewport.CaptureMouse();
            dragOwner = Window.GetWindow(viewport);
            if (dragOwner != null) dragOwner.Deactivated += EndDrag;
            drag = e.GetPosition(viewport);
            e.Handled = true;
        };
        viewport.MouseMove += (_, e) =>
        {
            if (drag is not { } previous) return;
            var here = e.GetPosition(viewport);
            Pan(here.X - previous.X, here.Y - previous.Y);
            drag = here;
            e.Handled = true;
        };
        // With no capture a child button may handle the release first.
        viewport.AddHandler(UIElement.MouseLeftButtonUpEvent, new MouseButtonEventHandler((_, e) =>
        {
            if (drag == null) return;
            EndDrag(null, e);
            e.Handled = true;
        }), true);
        viewport.MouseLeave += (_, e) => { if (!viewport.IsMouseCaptured) EndDrag(null, e); };
        viewport.LostMouseCapture += (_, e) => { if (e.OriginalSource == viewport) EndDrag(null, e); };
        viewport.LostKeyboardFocus += EndDrag;
        viewport.IsEnabledChanged += (_, _) => { if (!viewport.IsEnabled) EndDrag(null, EventArgs.Empty); };
        viewport.Unloaded += EndDrag;
        return surface;
    }

    private FrameworkElement GraphTools()
    {
        Button Tool(string id, Button button)
        {
            AutomationProperties.SetAutomationId(button, "flow-" + id);
            return button;
        }
        zoomLabel.HorizontalAlignment = HorizontalAlignment.Center;
        var reset = Tool("zoom-reset", Link(zoomLabel, "恢复 100%", () => ZoomTo(1)));
        reset.Width = 56;
        var separator = new Border { Width = 1, Height = 17, Background = Ui.Brush(Line),
            Margin = new Thickness(5, 0, 5, 0) };
        var tools = Row(Tool("zoom-out", IconButton("minus", "缩小  Ctrl+−", () => ZoomBy(-1))),
            reset, Tool("zoom-in", IconButton("plus", "放大  Ctrl++", () => ZoomBy(1))), separator,
            Tool("fit", IconButton("fit", "适应窗口  Ctrl+0", FitGraph)));
        var tray = Box(tools, "#FFFFFF", 9, new Thickness(3));
        tray.BorderBrush = Ui.Brush("#D6E1E3");
        tray.BorderThickness = new Thickness(1);
        var bar = new DockPanel { Margin = new Thickness(14, 0, 18, 10) };
        Dock(bar, tray, System.Windows.Controls.Dock.Left);
        FrameworkElement legend = ArtGraph ? ArtBudget() : Row(Glyph("flowLine", 18, Muted), Label(" 任务流转    ", 12, Muted),
            Glyph("linkLine", 18, Muted), Label(" 资料关联", 12, Muted));
        if (!ArtGraph) legend.ToolTip = "实线按时间连接步骤，虚线指向相关资料。整项任务的资料不属于某一步。";
        Dock(bar, legend, System.Windows.Controls.Dock.Right);
        var help = Label("拖动画布   ·   滚轮缩放", 12, Muted);
        help.HorizontalAlignment = HorizontalAlignment.Center;
        bar.Children.Add(help);
        bar.SizeChanged += (_, e) =>
        {
            legend.Visibility = e.NewSize.Width >= 434 ? Visibility.Visible : Visibility.Collapsed;
            help.Visibility = e.NewSize.Width >= (ArtGraph ? 884 : 768) ? Visibility.Visible : Visibility.Collapsed;
        };
        return bar;
    }

    private void LayoutGraph()
    {
        double width = viewport.ActualWidth, height = viewport.ActualHeight;
        if (width <= 0 || height <= 0) return;
        if (ArtGraph)
        {
            LayoutArt(width, height);
            return;
        }
        var refs = nodes.Where(n => n.Section != Section.Detail).ToLookup(n => n.Anchor);
        rows = Math.Max(1, steps.Length) + refs.Sum(group => group.Count() - 1);
        string setting = Get("zoom");
        // Short windows show complete rows at reading size. An explicit Fit always shows every row.
        visibleRows = rows > 4 && setting == "" ? Math.Clamp((int)((height - 4) / 58), 1, rows) : rows;
        bool paired = steps.Length > 0 && refs.Count > 0;
        double gap = Math.Clamp(Math.Round(width * .065), 56, 92);
        double spacing = Math.Clamp(Math.Floor(height / (visibleRows * 4.2)), 20, 52);
        cardWidth = Math.Clamp(Math.Round(width * .235), 248, 296);
        cardHeight = Math.Clamp(Math.Floor((height - 24 - (visibleRows - 1) * spacing) / visibleRows),
            38, height > 744 ? 116 : 102);
        pitch = cardHeight + spacing;
        diagram.Width = paired ? cardWidth * 2 + gap : cardWidth;
        diagram.Height = pitch * rows - spacing;
        foreach (var arrange in arrangeCards) arrange();

        wires.Children.Clear();
        ports.Children.Clear();
        double y = 0;
        double previous = 0;
        double axis = cardWidth / 2;
        for (int i = 0; i < Math.Max(1, steps.Length); i++)
        {
            var links = refs[i].ToArray();
            // Several references may share an anchor, even a single-step task.
            int count = Math.Max(1, links.Length);
            double top = y + (count - 1) * pitch / 2;
            double middle = top + cardHeight / 2;
            if (i < steps.Length)
            {
                var node = nodes[i];
                At(targets[node], 0, top);
                if (i > 0)
                {
                    Wire(new Point(axis, previous), new Point(axis, top - 8), false);
                    var arrow = new Polygon { Points = [new(0, 0), new(11, 0), new(5.5, 7)],
                        Fill = Ui.Brush(Muted) };
                    At(arrow, axis - 5.5, top - 12);
                    wires.Children.Add(arrow);
                    Port(axis, top, node);
                }
                if (i < steps.Length - 1) Port(axis, top + cardHeight, node);
                if (links.Length > 0) Port(cardWidth, middle, node);
                previous = top + cardHeight;
            }
            for (int j = 0; j < links.Length; j++)
            {
                double left = diagram.Width - cardWidth;
                double linkTop = y + j * pitch;
                At(targets[links[j]], left, linkTop);
                if (!paired) continue;
                double end = linkTop + cardHeight / 2;
                Wire(new Point(cardWidth, middle), new Point(left, end), true);
                Port(left, end, links[j]);
            }
            y += count * pitch;
        }
        if (!double.TryParse(setting, CultureInfo.InvariantCulture, out double value))
        {
            double shownHeight = diagram.Height - (rows - visibleRows) * pitch;
            value = Math.Clamp(Math.Min((width - 24) / diagram.Width, (height - 24) / shownHeight), .01, 1);
        }
        var selected = targets[nodes.First(IsPicked)];
        double offset = visibleRows < rows ? RowOffset(selected, value) : (height - diagram.Height * value) / 2;
        Transform(value, (width - diagram.Width * value) / 2, offset);
        Reveal(selected);
    }

    private double RowOffset(Button selected, double value)
    {
        double focus = Math.Round(Canvas.GetTop(selected) / pitch);
        double first = Math.Clamp(focus - visibleRows / 2, 0, rows - visibleRows);
        double height = (visibleRows - 1) * pitch + cardHeight;
        return (viewport.ActualHeight - height * value) / 2 - first * pitch * value;
    }

    private static void At(UIElement element, double x, double y)
    {
        Canvas.SetLeft(element, x);
        Canvas.SetTop(element, y);
    }

    private void Port(double x, double y, Node node)
    {
        var dot = new Ellipse { Width = 8, Height = 8, StrokeThickness = 1.5, Fill = Ui.Brush("#FFFFFF"),
            Stroke = Ui.Brush(IsPicked(node) ? Accent : Muted), Tag = node };
        At(dot, x - 4, y - 4);
        ports.Children.Add(dot);
    }

    private void Wire(Point start, Point end, bool reference)
    {
        var path = new Path { Stroke = Ui.Brush(Muted), StrokeThickness = 1.8, Opacity = reference ? .72 : .86 };
        if (reference)
        {
            double span = (end.X - start.X) * .64;
            var curve = new PathFigure { StartPoint = start };
            curve.Segments.Add(new BezierSegment(new(start.X + span, start.Y),
                new(end.X - span, end.Y), end, true));
            path.StrokeDashArray = [3, 3];
            path.Data = new PathGeometry([curve]);
        }
        else path.Data = new LineGeometry(start, end);
        wires.Children.Add(path);
    }

    private void Transform(double value, double x, double y)
    {
        // Keep part of the drawing reachable, including when the whole graph fits.
        x = Math.Clamp(x, Math.Min(56 - diagram.Width * value, 0), Math.Max(0, viewport.ActualWidth - 56));
        y = Math.Clamp(y, Math.Min(32 - diagram.Height * value, 0), Math.Max(0, viewport.ActualHeight - 32));
        view.Matrix = new Matrix(value, 0, 0, value, Math.Round(x), Math.Round(y));
        double tile = Math.Clamp(21 * value, 14, 30);
        dots.Viewport = new Rect(Math.Round(x) % tile, Math.Round(y) % tile, tile, tile);
        zoomLabel.Text = $"{Math.Round(value * 100)}%";
        if (jumpToFirst != null)
        {
            int hidden = nodes.Take(steps.Length).Count(n => (Canvas.GetTop(targets[n]) + cardHeight) * value + y <= 0);
            above.Text = $"上方 {hidden} 步";
            jumpToFirst.Visibility = hidden > 0 ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    private void Pan(double x, double y) =>
        Transform(Zoom, view.Matrix.OffsetX + x, view.Matrix.OffsetY + y);

    private void Reveal(Button button)
    {
        if (viewport.ActualWidth <= 0 || viewport.ActualHeight <= 0 || cardWidth == 0) return;
        static double Shift(double start, double size, double extent)
        {
            if (size + 20 > extent) return (extent - size) / 2 - start;
            return Math.Clamp(start, 10, extent - 10 - size) - start;
        }
        var corner = view.Transform(new Point(Canvas.GetLeft(button), Canvas.GetTop(button)));
        double dy = Shift(corner.Y, cardHeight * Zoom, viewport.ActualHeight);
        if (dy != 0 && visibleRows < rows && Get(ZoomKey) == "")
            dy = RowOffset(button, Zoom) - view.Matrix.OffsetY;
        Pan(Shift(corner.X, cardWidth * Zoom, viewport.ActualWidth), dy);
    }

    private void ZoomBy(int delta, Point? pointer = null) =>
        ZoomTo(Math.Clamp(Math.Round(Zoom * 10 + delta) / 10, .1, 2.5), pointer);

    private void ZoomTo(double value, Point? pointer = null)
    {
        var pivot = pointer ?? new Point(viewport.ActualWidth / 2, viewport.ActualHeight / 2);
        double ratio = value / Zoom;
        Set(ZoomKey, value.ToString(CultureInfo.InvariantCulture));
        Transform(value, pivot.X - (pivot.X - view.Matrix.OffsetX) * ratio,
            pivot.Y - (pivot.Y - view.Matrix.OffsetY) * ratio);
    }

    private void FitGraph()
    {
        Set(ZoomKey, "fit");
        LayoutGraph();
    }
}

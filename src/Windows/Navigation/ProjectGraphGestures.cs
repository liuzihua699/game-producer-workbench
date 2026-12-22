using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using static GameProducerWorkbench.ShellView;
using static GameProducerWorkbench.Ui;

namespace GameProducerWorkbench;

internal sealed partial class OverviewMap
{
    private readonly MatrixTransform _transform = new();
    private readonly TextBlock _zoom = Label("100%", 12.5, Secondary);
    private double _fit = 1, _scale = 1;
    private Vector _offset;
    private Point? _drag;
    private Window? _dragOwner;
    private Point _pressed;
    private bool _moved;
    private Point Center => new(_window.ActualWidth / 2, _window.ActualHeight / 2);

    private Grid Controls()
    {
        static Button Control(string key, string path, string label, Action command)
        {
            var icon = new Path { Data = Geometry.Parse(path), Width = 18, Height = 18,
                Stroke = Brush(Secondary), StrokeThickness = 1.5, StrokeLineJoin = PenLineJoin.Round,
                StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };
            var button = Click(icon, label, command, label);
            button.HorizontalContentAlignment = HorizontalAlignment.Center;
            button.Width = button.Height = 32;
            AutomationProperties.SetAutomationId(button, "overview." + key);
            return button;
        }

        var less = Control("zoomOut", "M3 9H15", "缩小", () => Zoom(.85, Center));
        var more = Control("zoomIn", "M3 9H15 M9 3V15", "放大", () => Zoom(1 / .85, Center));
        var fit = Control("fit", "M2 6V2H6 M12 2H16V6 M16 12V16H12 M6 16H2V12", "适配画布", Fit);
        var reset = Click(_zoom, "恢复原始大小", () => Zoom(1 / _scale, Center), "恢复原始大小");
        AutomationProperties.SetAutomationId(reset, "overview.zoom");
        reset.Padding = new Thickness(5, 0, 5, 0);
        var tools = Ui.Panel(LineOf(less, reset, more, Spaced(Rule(true), 4, 6, 4, 6), fit), 2);
        var rail = new ProjectGraphWires { Width = 38, Height = 20 };
        rail.Arrow(5, 33, 10);
        var link = new Path { Width = 31, Height = 16, Data = Geometry.Parse("M0 8H31"),
            Stroke = Brush("Focus"), StrokeThickness = 2, StrokeDashCap = PenLineCap.Round,
            StrokeDashArray = new DoubleCollection([2.45, 2.6]) };
        var legend = LineOf(rail, Spaced(Label("时间顺序", 12.5, Muted), 6, 0, 21),
            link, Spaced(Label("关联", 12.5, Muted), 7));
        var row = Columns(0, -1, 0);
        Put(row, tools);
        _pager.HorizontalAlignment = HorizontalAlignment.Center;
        Put(row, _pager, 1);
        Put(row, legend, 2);
        row.SizeChanged += (_, e) =>
        {
            double min = _pager.Visibility == Visibility.Visible ? 680 : 495;
            legend.Visibility = _data.Rounds.Length < 2 || e.NewSize.Width < min ? Visibility.Collapsed : Visibility.Visible;
        };
        return Spaced(row, 15, 4, 20, 13);
    }

    private void EndDrag(object? sender, EventArgs e)
    {
        if (_drag == null) return;
        _drag = null;
        if (_dragOwner != null) _dragOwner.Deactivated -= EndDrag;
        _dragOwner = null;
        _window.Cursor = null;
        if (_window.IsMouseCaptured) _window.ReleaseMouseCapture();
    }

    private void AttachGestures()
    {
        _scene.RenderTransform = _transform;
        _window.MouseWheel += (_, e) =>
        {
            Zoom(Math.Pow(1 / .85, e.Delta / 120d), e.GetPosition(_window));
            e.Handled = true;
        };
        _window.MouseLeftButtonDown += (_, e) =>
        {
            if (e.OriginalSource != _window) return;
            EndDrag(null, e);
            if (e.ClickCount == 2) Fit();
            else
            {
                // A routed press starts the gesture. Capture only extends it outside
                // the viewport and may be unavailable on an inactive desktop.
                _window.CaptureMouse();
                _dragOwner = Window.GetWindow(_window);
                if (_dragOwner != null) _dragOwner.Deactivated += EndDrag;
                _drag = _pressed = e.GetPosition(_window);
                _moved = false;
                _window.Cursor = Cursors.SizeAll;
            }
            e.Handled = true;
        };
        _window.MouseMove += (_, e) =>
        {
            if (_drag is not { } last) return;
            var next = e.GetPosition(_window);
            _moved |= (next - _pressed).Length > 4;
            if (!_moved) return;
            _offset += next - last;
            _drag = next;
            ApplyTransform();
            e.Handled = true;
        };
        // With no capture, the release may be routed through a node that handles it.
        _window.AddHandler(MouseLeftButtonUpEvent, new MouseButtonEventHandler((_, e) =>
        {
            if (_drag == null) return;
            bool click = !_moved && e.OriginalSource == _window && (e.GetPosition(_window) - _pressed).Length <= 4;
            EndDrag(null, e);
            e.Handled = true;
            if (click) BlankClicked?.Invoke();
        }), true);
        _window.MouseLeave += (_, e) => { if (!_window.IsMouseCaptured) EndDrag(null, e); };
        _window.LostMouseCapture += (_, e) => { if (e.OriginalSource == _window) EndDrag(null, e); };
        _window.LostKeyboardFocus += EndDrag;
        _window.Unloaded += EndDrag;
        PreviewKeyDown += (_, e) =>
        {
            if (Keyboard.Modifiers == ModifierKeys.Control)
            {
                switch (e.Key)
                {
                    case Key.OemPlus or Key.Add: Zoom(1 / .85, Center); break;
                    case Key.OemMinus or Key.Subtract: Zoom(.85, Center); break;
                    case Key.D0 or Key.NumPad0: Fit(); break;
                    default: return;
                }
                e.Handled = true;
                return;
            }
            if (Keyboard.Modifiers != ModifierKeys.None) return;
            int branch = Array.FindIndex(_branches, node => node.IsKeyboardFocused);
            if (e.Key == Key.Up && _hub.IsKeyboardFocused && _capacity > 0)
                _visible[Math.Clamp(Target, _start, _start + _capacity - 1)].Focus();
            else if (e.Key == Key.Up && branch >= 0 || e.Key == Key.Down && _rounds.IsKeyboardFocusWithin)
                _hub.Focus();
            else if (e.Key == Key.Down && _hub.IsKeyboardFocused) _branches[0].Focus();
            else if (branch >= 0 && e.Key is Key.Left or Key.Right)
                _branches[Math.Clamp(branch + (e.Key == Key.Left ? -1 : 1), 0, _branches.Length - 1)].Focus();
            else if (e.Key is Key.PageDown or Key.PageUp) Move(e.Key == Key.PageUp ? -1 : 1);
            else return;
            e.Handled = true;
        };
    }

    private void Fit()
    {
        _scale = _fit;
        _offset = default;
        ApplyTransform();
    }

    private void Zoom(double factor, Point anchor)
    {
        double next = Math.Clamp(_scale * factor, Math.Min(.55, _fit), 2.25);
        var relative = anchor - Center;
        _offset = relative - (relative - _offset) * (next / _scale);
        _scale = next;
        ApplyTransform();
    }

    private void ApplyTransform()
    {
        if (double.IsNaN(_scene.Width)) return;
        double w = _scene.Width * _scale / 2, h = _scene.Height * _scale / 2;
        _offset.X = Math.Clamp(_offset.X, -w * .84, w * .84);
        _offset.Y = Math.Clamp(_offset.Y, -h * .84, h * .84);
        _transform.Matrix = new Matrix(_scale, 0, 0, _scale,
            Center.X - w + _offset.X, Center.Y - h + _offset.Y);
        _zoom.Text = Math.Round(_scale * 100) + "%";
        AutomationProperties.SetItemStatus(_zoom, _zoom.Text);
    }

    private void Reveal(Button button)
    {
        if (_drag != null || Mouse.LeftButton == MouseButtonState.Pressed || double.IsNaN(button.Width)) return;
        var point = _transform.Transform(new Point(Canvas.GetLeft(button), Canvas.GetTop(button)));
        static double Shift(double start, double length, double available)
        {
            if (length + 28 > available) return (available - length) / 2 - start;
            if (start < 14) return 14 - start;
            return Math.Min(0, available - 14 - start - length);
        }
        _offset.X += Shift(point.X, _scale * button.Width, _window.ActualWidth);
        _offset.Y += Shift(point.Y, _scale * button.Height, _window.ActualHeight);
        ApplyTransform();
    }
}

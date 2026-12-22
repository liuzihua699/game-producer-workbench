using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using static GameProducerWorkbench.Ui;

namespace GameProducerWorkbench;

// A directed rail records chronology. Dashed, undirected connections relate
// the selected record and its summaries. All points use the cards' coordinates.
internal sealed class ProjectGraphWires : Canvas
{
    private const string Accent = "Focus";
    private const double Socket = 4;

    internal ProjectGraphWires()
    {
        IsHitTestVisible = false;
        UseLayoutRounding = false;
        SnapsToDevicePixels = false;
    }

    private void Port(Point center, string color, bool junction = false)
    {
        double r = junction ? 3.4 : Socket;
        Children.Add(new Path
        {
            Data = new EllipseGeometry(center, r, r),
            Fill = Brush(junction ? color : "#FFFFFF"),
            Stroke = Brush(color), StrokeThickness = junction ? 1 : 1.9
        });
    }

    private void Draw(Geometry geometry, string color, bool dashed)
    {
        var line = new Path
        {
            Data = geometry, Stroke = Brush(color), StrokeThickness = dashed ? 2.15 : 2,
            StrokeLineJoin = PenLineJoin.Round, StrokeDashCap = PenLineCap.Round
        };
        if (dashed) line.StrokeDashArray = new DoubleCollection([2.45, 2.6]);
        Children.Add(line);
    }

    internal void Arrow(double from, double to, double y)
    {
        Draw(new LineGeometry(new Point(from, y), new Point(to - 9, y)), Muted, false);
        Children.Add(new Polygon { Fill = Brush(Muted),
            Points = new PointCollection([new(to - 7, y), new(to - 16, y - 5.5), new(to - 16, y + 5.5)]) });
        Port(new Point(from, y), Muted);
        Port(new Point(to, y), Muted);
    }

    internal void Link(Point top, Point bottom)
    {
        double dx = bottom.X - top.X;
        var path = new PathFigure { StartPoint = top };
        if (Math.Abs(dx) > 2)
        {
            double r = Math.Min(18, Math.Min((bottom.Y - top.Y) / 3, Math.Abs(dx) / 2));
            double shift = r * Math.Sign(dx), mid = (top.Y + bottom.Y) / 2;
            path.Segments.Add(new LineSegment(new Point(top.X, mid - r), true));
            path.Segments.Add(new QuadraticBezierSegment(new Point(top.X, mid), new Point(top.X + shift, mid), true));
            path.Segments.Add(new LineSegment(new Point(bottom.X - shift, mid), true));
            path.Segments.Add(new QuadraticBezierSegment(new Point(bottom.X, mid), new Point(bottom.X, mid + r), true));
        }
        path.Segments.Add(new LineSegment(bottom, true));
        Draw(new PathGeometry([path]), Accent, true);
        Port(top, Accent);
        Port(bottom, Accent);
    }

    // A single rounded rail with T junctions avoids overprinting four lines
    // at the hub. The same construction collects all rounds in the full view.
    internal void Fork(Point hub, IReadOnlyList<double> targets, double end)
    {
        if (targets.Count == 0) return;
        if (targets.Count == 1)
        {
            var point = new Point(targets[0], end);
            if (end > hub.Y) Link(hub, point); else Link(point, hub);
            return;
        }
        double y = (hub.Y + end) / 2;
        double r = Math.Min(18, Math.Abs(end - y) * .55);
        double b = y + r * Math.Sign(end - y);
        double left = targets[0], right = targets[^1];
        var bus = new PathFigure { StartPoint = new Point(left, end) };
        bus.Segments.Add(new LineSegment(new Point(left, b), true));
        bus.Segments.Add(new QuadraticBezierSegment(new Point(left, y), new Point(left + r, y), true));
        bus.Segments.Add(new LineSegment(new Point(right - r, y), true));
        bus.Segments.Add(new QuadraticBezierSegment(new Point(right, y), new Point(right, b), true));
        bus.Segments.Add(new LineSegment(new Point(right, end), true));
        Draw(new PathGeometry([bus]), Accent, true);
        var middle = new Point(hub.X, y);
        Draw(new LineGeometry(hub, middle), Accent, true);
        Port(hub, Accent);
        Port(middle, Accent, true);
        for (int i = 0; i < targets.Count; i++)
        {
            var foot = new Point(targets[i], end);
            if (i > 0 && i < targets.Count - 1)
            {
                var joint = new Point(targets[i], y);
                Draw(new LineGeometry(joint, foot), Accent, true);
                Port(joint, Accent, true);
            }
            Port(foot, Accent);
        }
    }
}

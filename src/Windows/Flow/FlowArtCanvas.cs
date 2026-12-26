using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace GameProducerWorkbench;

internal sealed partial class FlowView
{
    private int artColumns, firstColumn;

    private Button ArtCard(Node node)
    {
        var item = stages[node.Index];
        bool current = node.Index == currentStage;
        var (shade, tint) = Colors(node.Tone);
        var icon = Tile(node.Icon, node.Tone);
        var title = Label(node.Title, 14, node.Tone == "red" ? shade : Ink, true);
        title.MaxWidth = Ui.Size(14) * 11;
        var fit = new Viewbox { Child = title, StretchDirection = StretchDirection.DownOnly,
            HorizontalAlignment = HorizontalAlignment.Left };
        var number = Label($"{node.Index + 1:00}", 12, current ? shade : Muted, true);
        var status = Label(node.Tag, 12, shade, true);
        var role = Label(node.Footer, 12, Muted);
        var body = new Grid();
        RowsOf(body, Star, GridLength.Auto, GridLength.Auto);
        ColumnsOf(body, GridLength.Auto, Star, GridLength.Auto);
        Place(body, icon);
        Place(body, fit, column: 1);
        Place(body, number, column: 2);
        var rule = new Border { Background = Ui.Brush(Line), Height = 1 };
        Grid.SetColumnSpan(rule, 3);
        Place(body, rule, 1);
        Grid.SetColumnSpan(role, 2);
        Place(body, role, 2);
        Place(body, status, 2, 2);

        string hint = Join($"第 {node.Index + 1} 道工序", node.Title, node.Tag, node.Footer,
            Flag(item, "optional") ? "可跳过" : "");
        bool accent = node.Tone is "red" or "blue" or "orange";
        var button = CardFrame(node, body, hint, "art-node-" + S(item, "id"),
            accent ? tint : "#FFFFFF", accent ? shade : "#CBD8DE");
        arrangeCards.Add(() =>
        {
            button.Width = cardWidth;
            button.Height = cardHeight;
            bool compact = cardHeight < Ui.Size(66);
            bool tight = cardWidth < Ui.Size(13) * 15;
            int inset = compact ? 10 : 14;
            body.Margin = new Thickness(inset, 0, inset, 0);
            icon.Visibility = rule.Visibility = role.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
            icon.Width = icon.Height = cardHeight < 92 ? 26 : 33;
            icon.Margin = new Thickness(0, 0, tight ? 6 : 10, 0);
            Grid.SetColumn(number, compact ? 0 : 2);
            number.Margin = compact ? new Thickness(0, 0, 8, 0) : new Thickness(6, 0, 0, 0);
            // 卡片分两行显示时，只有编号和状态共用一列。
            // 卡片较窄时，标题可延伸到这一列的空白区域。
            Grid.SetColumnSpan(fit, compact ? 1 : 2);
            fit.Margin = new Thickness(0, 0, compact ? 5 : Ui.Size(12) * 2, 0);
            Grid.SetRow(status, compact ? 0 : 2);
            status.HorizontalAlignment = number.HorizontalAlignment = HorizontalAlignment.Right;
            body.RowDefinitions[2].Height = new GridLength(compact ? 0 :
                Math.Clamp(Math.Floor(cardHeight * .38), 26, 40));
            role.Margin = new Thickness(0, 0, 6, 0);
        });
        return button;
    }

    // 卡片按顺序排列，每一行到末尾就折返。
    // 上一行的末张卡片与下一行的首张卡片上下对齐，避免连线交叉。
    private (int Row, int Column) ArtCell(int index)
    {
        int row = (index + firstColumn) / artColumns;
        int offset = (index + firstColumn) % artColumns;
        return (row, row % 2 == 0 ? offset : artColumns - 1 - offset);
    }

    private void LayoutArt(double width, double height)
    {
        double gap = Math.Clamp(Math.Floor(width * .04), 26, 56);
        artColumns = Math.Clamp((int)((width - 28 + gap) / (212 + gap)), 1, Math.Min(nodes.Count, 5));
        // 若排满几行后只剩一张卡片，可尝试少排一列，
        // 在不缩小字号的前提下让各行分布更均匀。
        if (artColumns == 4 && nodes.Count > 8 && nodes.Count % 4 == 1 && height >= 454)
            artColumns = 3;
        rows = (nodes.Count + artColumns - 1) / artColumns;
        firstColumn = (rows * artColumns - nodes.Count) / 2;
        string setting = Get(ZoomKey);
        visibleRows = setting == "" ? Math.Clamp((int)((height - 8) / Ui.Space(56, 102)), 1, rows) : rows;
        double spacing = Math.Clamp(Math.Floor(height / (visibleRows * 5.5)), Ui.Space(18, 30), 48);
        cardWidth = Math.Clamp(Math.Floor((width - 28 - gap * (artColumns - 1)) / artColumns), 210, 304);
        cardHeight = Math.Clamp(Math.Floor((height - 28 - spacing * (visibleRows - 1)) / visibleRows), 36, 112);
        pitch = cardHeight + spacing;
        diagram.Width = cardWidth * artColumns + gap * (artColumns - 1);
        diagram.Height = pitch * rows - spacing;
        foreach (var arrange in arrangeCards) arrange();
        wires.Children.Clear();
        Point previous = default;
        foreach (var node in nodes)
        {
            var (row, column) = ArtCell(node.Index);
            var corner = new Point(column * (cardWidth + gap), row * pitch);
            At(targets[node], corner.X, corner.Y);
            if (node.Index > 0)
                ArtArrow(previous, corner, nodes[node.Index - 1].Tone == "green" ? Accent : Muted);
            previous = corner;
        }
        if (!double.TryParse(setting, CultureInfo.InvariantCulture, out double value))
        {
            double shown = visibleRows * pitch - spacing;
            value = Math.Clamp(Math.Min((width - 24) / diagram.Width, (height - 24) / shown), .01, 1);
        }
        var selected = targets[nodes[artIndex]];
        double y = visibleRows < rows ? RowOffset(selected, value) : (height - diagram.Height * value) / 2;
        Transform(value, (width - diagram.Width * value) / 2, y);
        Reveal(selected);
    }

    private void ArtArrow(Point from, Point to, string color)
    {
        var direction = to - from;
        direction.Normalize();
        var center = new Vector(cardWidth / 2, cardHeight / 2);
        double half = direction.X == 0 ? center.Y : center.X;
        var start = from + center + direction * (half + 1);
        var tip = to + center - direction * (half + 3);
        var tail = tip - direction * 7;
        var side = new Vector(-direction.Y, direction.X) * 4.5;
        var ink = Ui.Brush(color);
        wires.Children.Add(new Path { Data = new LineGeometry(start, tail + direction),
            Stroke = ink, StrokeThickness = 1.7 });
        wires.Children.Add(new Polygon { Points = [tail - side, tip, tail + side], Fill = ink });
    }

    private void MoveStage(Node node, KeyEventArgs e)
    {
        if (artColumns == 0) return;
        var (row, col) = ArtCell(node.Index);
        Node? next = e.Key switch
        {
            Key.Home => nodes[0], Key.End => nodes[^1],
            Key.Left => nodes.FirstOrDefault(n => ArtCell(n.Index) == (row, col - 1)),
            Key.Right => nodes.FirstOrDefault(n => ArtCell(n.Index) == (row, col + 1)),
            Key.Up or Key.Down => nodes.Where(n => ArtCell(n.Index).Row == row + (e.Key == Key.Up ? -1 : 1))
                .MinBy(n => Math.Abs(ArtCell(n.Index).Column - col)),
            _ => null
        };
        if (next == null) return;
        targets[next].Focus();
        e.Handled = true;
    }
}

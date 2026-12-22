using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;
using static GameProducerWorkbench.Ui;
using static GameProducerWorkbench.ShellView;

namespace GameProducerWorkbench;

public sealed partial class DeskShell
{
    private readonly Border _readerLayer = new() { Visibility = Visibility.Collapsed };
    private readonly Border _reader = new() { Focusable = true };
    private string? _readerRoute;
    private ShellPosition? _underReader;
    private bool _listChanged, _toolReader;

    private void OpenReader(string route)
    {
        if ((_views == null && route != "guide") || route == _readerRoute) return;
        if (_readerRoute == null)
        {
            _underReader = ShellPosition.Read(_page);
            _page.Visibility = Visibility.Hidden;
            _toolReader = DeskRoutes.InMaintenance(_route);
        }
        else LeaveReader(_readerRoute);

        // A role reached from a maintenance task should show the assignment the reader followed.
        _toolReader = DeskRoutes.Split(route).Page == "role" ? _toolReader : _views?.IsToolDetail(route) == true;
        _readerRoute = route;
        _readerLayer.Visibility = Visibility.Visible;
        UpdateBack();
        RenderReader(_positions.GetValueOrDefault(route), true);
    }

    private void RenderReader(ShellPosition? position, bool entering = false)
    {
        if (_readerRoute == null || (_views == null && _readerRoute != "guide")) return;
        var page = DeskRoutes.Split(_readerRoute).Page;
        if (page is "task" or "record") _toolReader = _views?.IsToolDetail(_readerRoute) == true;
        // References on a task or a record may legitimately cross section boundaries.
        var scope = page is "task" or "record" ? _views?.All :
            _toolReader ? _views?.Maintenance : _views?.Project;
        var context = Context(_readerRoute, scope);

        string back = _views == null ? "返回项目选择" : "回到" + DeskRoutes.ListTitle(_route);
        var close = Click(LineOf(Ui.Icon("back", 16, Emerald),
            Spaced(Label(back, 13, Emerald, true), 8),
            Spaced(Label("Esc", 12, Muted), 12)), back, CloseReader,
            "关闭阅读面板，回到原位置（Esc）");
        AutomationProperties.SetAutomationId(close, "desk.close-reader");
        close.Padding = new Thickness(11, 6, 11, 6);
        var bar = Columns(0, -1, 0);
        Put(bar, close);
        Put(bar, new CaptionArea(), 1);
        if (_toolReader)
        {
            Put(bar, Spaced(Label("工作台维护", 12, Muted), 12), 1).HorizontalAlignment = HorizontalAlignment.Left;
            if (_route != "archive")
                Put(bar, ToolLink("archive", "回到归档", "archive"), 2);
        }

        // Replace the contents, leaving only one reader in the visual tree. The covered
        // list is kept attached, so selections, expanded groups and scroll offsets survive.
        if (_reader.Parent is Grid previous) previous.Children.Remove(_reader);
        var surface = RowsOf(0, 1, -1);
        Put(surface, Spaced(bar, 8, 4, 12, 4));
        Put(surface, Rule(), row: 1);
        Put(surface, _reader, row: 2);
        _readerLayer.Child = surface;
        _readerLayer.Background = Brush(Ground);
        _readerLayer.BorderBrush = Brush(Line);
        _readerLayer.BorderThickness = new Thickness(1);
        _readerLayer.CornerRadius = new CornerRadius(8);
        AutomationProperties.SetAutomationId(_readerLayer, "desk.reader");
        _reader.Child = page switch
        {
            "task" => FlowPage.Build(context),
            "role" => PeoplePage.Build(context),
            _ => LibraryPage.Build(context)
        };
        if (entering)
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
            {
                if (_readerLayer.Child == surface && _finder == null && IsActive) close.Focus();
            }));
        RestoreLater(_reader, position);
    }

    private void CloseReader()
    {
        if (_readerRoute == null) return;
        var original = _underReader;
        bool changed = _listChanged;
        HideReader();
        UpdateBack();
        if (changed) RenderPage(original);
        else RestoreLater(_page, original);
    }

    // Called only on departure. A rebuild of the same reader must retain its
    // open preview, and an external preview has no task scroll position to save.
    private void LeaveReader(string route)
    {
        var (page, id) = DeskRoutes.Split(route);
        if (page != "task" || _memory.GetValueOrDefault($"flow.{id}.proofDirect") != "1")
            _positions[route] = ShellPosition.Read(_reader);
        if (page == "task") FlowPage.ClearPreview(_memory, id);
    }

    private void HideReader()
    {
        if (_readerRoute == null) return;
        LeaveReader(_readerRoute);
        _readerRoute = null;
        _readerLayer.Visibility = Visibility.Collapsed;
        _reader.Child = null;
        if (_reader.Parent is Grid previous) previous.Children.Remove(_reader);
        _readerLayer.Child = null;
        _page.Visibility = Visibility.Visible;
        _underReader = null;
        _listChanged = false;
        _toolReader = false;
    }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using static GameProducerWorkbench.ShellView;
using static GameProducerWorkbench.ShellIndex;
using static GameProducerWorkbench.Ui;

namespace GameProducerWorkbench;

internal sealed class ShellFinder : Grid
{
    internal sealed record SearchState(string Text, string Group, string? Selection, int Start, int Length, double Offset);
    private readonly TextBox _query;
    private readonly StackPanel _tabs = LineOf();
    private readonly TextBlock _count = Label("", 12, Muted);
    private readonly StackPanel _rows = new();
    private readonly ScrollViewer _scroll;
    private readonly List<Button> _buttons = new();
    private readonly Action<string> _go;
    private ShellEntry[] _entries = [], _hits = [];
    private string _group = "全部";
    private string[] _terms = [];
    private int _selected = -1;

    internal ShellFinder(ShellIndex index, Action<string> go, Action close, SearchState? state = null)
    {
        _go = go;
        _group = state?.Group ?? "全部";
        Background = Brush("#271A5246");
        KeyboardNavigation.SetTabNavigation(this, KeyboardNavigationMode.Cycle);
        MouseDown += (_, e) =>
        {
            if (e.OriginalSource == this) { e.Handled = true; close(); }
        };
        var surface = RowsOf(58, 1, 48, 1, -1, 1, 40);
        var head = Columns(-1, 0);
        var search = Input("全局搜索", "搜索本项目的任务、岗位、记录或记忆", state?.Text ?? "", out _query, true);
        Put(head, search).VerticalAlignment = VerticalAlignment.Center;
        var escape = Click(Label("Esc", 12, Muted), "关闭搜索", close, "关闭搜索（Esc）");
        escape.Padding = new Thickness(8, 3, 8, 3);
        escape.BorderBrush = Brush(Line);
        escape.BorderThickness = new Thickness(1);
        escape.VerticalAlignment = VerticalAlignment.Center;
        Put(head, Spaced(escape, 0, 0, 17), 1);
        Put(surface, Spaced(head, 3, 0, 0));
        Put(surface, Rule(), row: 1);
        var filters = Columns(-1, 0);
        Put(filters, _tabs);
        Put(filters, _count, 1);
        Put(surface, Spaced(filters, 13, 0, 21), row: 2);
        Put(surface, Rule(), row: 3);
        _scroll = Scroll(_rows, "search-results");
        _rows.Margin = new Thickness(9);
        Put(surface, _scroll, row: 4);
        Put(surface, Rule(), row: 5);
        Put(surface, Spaced(Label("↑ ↓  选择结果       Enter  打开       Esc  关闭", 12, Muted), 21), row: 6);
        var panel = Ui.Panel(surface, 0);
        panel.MaxWidth = 690;
        panel.MaxHeight = 562;
        panel.VerticalAlignment = VerticalAlignment.Top;
        panel.Margin = new Thickness(32, 37, 32, 32);
        panel.BorderBrush = Brush("#C7DDD5");
        Children.Add(panel);
        _query.TextChanged += (_, _) => Filter(null);
        _query.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter && _selected >= 0)
            {
                e.Handled = true;
                _go(_hits[_selected].Route);
            }
            else if (e.Key is Key.Up or Key.Down && _hits.Length > 0)
            {
                e.Handled = true;
                Select((_selected + (e.Key == Key.Down ? 1 : -1) + _hits.Length) % _hits.Length, true);
            }
        };
        DrawTabs();
        _entries = index.Entries;
        Filter(state?.Selection);
        if (state != null)
        {
            _query.Select(state.Start, state.Length);
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => _scroll.ScrollToVerticalOffset(state.Offset)));
        }
    }

    internal SearchState Snapshot() => new(_query.Text, _group, _selected < 0 ? null : _hits[_selected].Route,
        _query.SelectionStart, _query.SelectionLength, _scroll.VerticalOffset);

    internal void ActivateQuery()
    {
        _query.Focus();
        Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() => { if (IsVisible) _query.Focus(); }));
    }

    internal void Refresh(ShellIndex index)
    {
        string? selected = _selected >= 0 ? _hits[_selected].Route : null;
        _entries = index.Entries;
        Filter(selected);
    }

    private void DrawTabs()
    {
        _tabs.Children.Clear();
        foreach (string group in new[] { "全部", "任务", "岗位", "记录", "记忆" })
        {
            bool on = group == _group;
            var button = Click(Label(group, 13, on ? Emerald : Secondary, on), "搜索" + group, () =>
            {
                _group = group;
                DrawTabs();
                Filter(null);
                ActivateQuery();
            });
            button.Padding = new Thickness(13, 6, 13, 6);
            if (on) button.Background = Brush(Selected);
            _tabs.Children.Add(Spaced(button, 0, 0, 6));
        }
    }

    private void Filter(string? preserve)
    {
        _terms = Terms(_query.Text).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        _hits = Find(_entries, _group, _terms);
        _rows.Children.Clear();
        _buttons.Clear();
        _selected = -1;
        _count.Text = _hits.Length + " 条结果";
        if (_hits.Length == 0)
        {
            _rows.Children.Add(Empty("没有找到匹配内容", "试试任务编号、岗位名或更短的关键词。"));
            return;
        }
        int active = Math.Max(0, Array.FindIndex(_hits, hit => hit.Route == preserve));
        AppendRows(Math.Max(24, active + 1));
        if (preserve == null) _scroll.ScrollToTop();
        Select(active, preserve != null);
    }

    // A match can begin inside a combined character or an emoji sequence.
    private static int ElementIndex(int[] boundaries, int position, bool roundUp = false)
    {
        int index = Array.BinarySearch(boundaries, position);
        return index >= 0 ? index : ~index - (roundUp ? 0 : 1);
    }

    private TextBlock Highlight(string value, bool heading)
    {
        var result = Label("", heading ? 14 : 12, heading ? Ink : Muted, heading);
        if (_terms.Length == 0) { result.Text = value; return result; }
        int[] boundaries = [.. StringInfo.ParseCombiningCharacters(value), value.Length];
        int offset = 0;
        while (offset < value.Length)
        {
            int start = value.Length;
            int length = 0;
            foreach (string term in _terms)
            {
                int pos = value.IndexOf(term, offset, StringComparison.OrdinalIgnoreCase);
                if (pos < 0 || pos >= start) continue;
                start = pos;
                length = term.Length;
            }
            if (length > 0)
            {
                int end = boundaries[ElementIndex(boundaries, start + length, true)];
                start = boundaries[ElementIndex(boundaries, start)];
                length = end - start;
            }
            if (start > offset) result.Inlines.Add(new Run(value[offset..start]));
            if (length > 0)
                result.Inlines.Add(new Run(value.Substring(start, length)) { Background = Brush("#C8EFE0"), Foreground = Brush("#075D4C") });
            offset = start + length;
        }
        return result;
    }

    private string Preview(ShellEntry hit)
    {
        string header = string.Join(" ", hit.Id, hit.Title, hit.Label, hit.Memory?.Label);
        var terms = _terms.Where(term => !header.Contains(term, StringComparison.OrdinalIgnoreCase)).ToArray();
        string source = "", preview = hit.Preview;
        int Score(string text) => terms.Count(term => text.Contains(term, StringComparison.OrdinalIgnoreCase));
        int best = Score(preview);
        if (best < terms.Length)
        {
            foreach (var candidate in hit.Excerpts)
            {
                int score = Score(candidate.Value);
                if (score <= best) continue;
                (source, preview) = candidate;
                best = score;
                if (best == terms.Length) break;
            }
            if (best == 0) source = hit.Group + "资料";
        }

        // Some older notes include literal commit IDs in prose. Keep the source label and
        // the normal summary in that case, without modifying the source or its search index.
        if (Regex.IsMatch(preview, @"\b[0-9a-fA-F]{7,64}\b"))
        {
            if (source == "") source = hit.Group + "资料";
            preview = preview == hit.Preview ? hit.Label : hit.Preview;
        }
        int position = terms.Select(t => preview.IndexOf(t, StringComparison.OrdinalIgnoreCase))
            .Where(i => i >= 0).DefaultIfEmpty(0).Min();
        preview = preview.Replace('\n', ' ').Replace('\r', ' ');
        int[] edges = [.. StringInfo.ParseCombiningCharacters(preview), preview.Length];
        int anchor = ElementIndex(edges, position);
        int from = anchor > 18 ? anchor - 10 : 0;
        bool omitStart = from > 0;
        for (int i = anchor - 1; omitStart && i >= Math.Max(0, anchor - 20); i--)
        {
            if (preview[edges[i]] is '。' or '！' or '？' or '；')
            {
                from = i + 1;
                omitStart = false;
            }
        }
        int to = Math.Min(edges.Length - 1, from + 140);
        string excerpt = (omitStart ? "…" : "") + preview[edges[from]..edges[to]] + (to < edges.Length - 1 ? "…" : "");
        return hit.Id + " · " + (source == "" ? "" : source + " · ") + excerpt;
    }

    private void AppendRows(int limit)
    {
        if (_rows.Children.Count > _buttons.Count) _rows.Children.RemoveAt(_rows.Children.Count - 1);
        while (_buttons.Count < limit && _buttons.Count < _hits.Length)
        {
            var item = _hits[_buttons.Count];
            var row = Columns(47, -1, 0, 26);
            Put(row, Tile(item.Icon, item.Group switch { "任务" => "blue", "岗位" => "green", "记忆" => "violet", _ => "gray" }, 34))
                .HorizontalAlignment = HorizontalAlignment.Left;
            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            text.Children.Add(Highlight(item.Title, true));
            text.Children.Add(Spaced(Highlight(Preview(item), false), 0, 5));
            Put(row, Spaced(text, 0, 0, 15), 1);
            var tone = item.Memory is { RowLabel.Length: > 0 } memory ? memory.Tone : "gray";
            Put(row, Badge((item.Maintenance ? "维护 · " : "") + item.Label, tone), 2);
            Put(row, Icon("next", 13, Muted), 3);
            var button = Click(row, item.Id + " " + item.Title, () => _go(item.Route));
            button.MinHeight = 68;
            button.Padding = new Thickness(12, 9, 6, 9);
            button.IsTabStop = false;
            AutomationProperties.SetAutomationId(button, "result-" + item.Route);
            if (item.Memory is { } status) AutomationProperties.SetItemStatus(button, status.Label);
            _buttons.Add(button);
            _rows.Children.Add(button);
        }
        if (_buttons.Count == _hits.Length) return;
        var more = Ui.Button("继续加载搜索结果", () => AppendRows(_buttons.Count + 24), "down");
        more.HorizontalAlignment = HorizontalAlignment.Center;
        _rows.Children.Add(Spaced(more, 0, 10, 0, 6));
    }

    private void Select(int index, bool scroll)
    {
        if (_selected >= 0) _buttons[_selected].Background = Brushes.Transparent;
        if (index >= _buttons.Count) AppendRows(index + 24);
        _selected = index;
        _buttons[index].Background = Brush("#EAF7F1");
        if (scroll) _buttons[index].BringIntoView();
    }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;
using static GameProducerWorkbench.ShellView;
using static GameProducerWorkbench.OverviewData;
using static GameProducerWorkbench.OverviewRows;
using static GameProducerWorkbench.ShellIndex;
using static GameProducerWorkbench.Ui;

namespace GameProducerWorkbench;

// 用一个占满整行的详情面板显示长评审意见和列表，避免挤占图集空间。
internal sealed class StudioResults : Grid
{
    private readonly DeskContext _ctx;
    private readonly StackPanel _list = new();
    private readonly Grid _gallery = Columns(-1, -1);
    private readonly List<ResultCard> _cards = new();
    private readonly ResultThumbnails _thumbnails;
    private readonly Border _details = new();
    private ResultCard? _open;
    private int _columns = 1;
    private readonly ScrollViewer _scroll;
    private readonly TextBlock _summary = Label("", 12.5, Muted);
    private readonly TextBox _query;
    private readonly OverviewData _project;
    private OverviewScope _scope;
    private OverviewResult[] _results;
    private const int PageSize = 8;
    private const string ScopeKey = "results.scope", QueryKey = "results.query", LimitKey = "results.limit";
    private const string ExpandedKey = "results.expanded";
    private int _limit;

    internal static void Show(DeskContext ctx, string scope)
    {
        ctx.Memory[ScopeKey] = scope;
        ctx.Memory.Remove(QueryKey);
        ctx.Memory.Remove(LimitKey);
        ctx.Memory.Remove(ExpandedKey);
        ctx.Go("results");
    }

    internal StudioResults(ShellIndex data, DeskContext ctx)
    {
        _ctx = ctx;
        _project = new(data);
        _scope = _project.Find(ctx.Memory.GetValueOrDefault(ScopeKey, ""));
        _results = Results(_scope);
        _limit = int.TryParse(ctx.Memory.GetValueOrDefault(LimitKey), out int limit) ? limit : PageSize;
        var main = RowsOf(0, 0, -1);
        main.MaxWidth = 1250;
        main.Margin = new Thickness(Ui.Space(20, 32), Ui.Space(16, 28), Ui.Space(20, 32), 0);
        Children.Add(main);
        var tools = Columns(-1, -1.4, 0);
        var scopes = _project.Rounds.Reverse().Prepend(_project.All).ToArray();
        var choice = new ComboBox { MinHeight = 37, VerticalAlignment = VerticalAlignment.Center };
        Ui.BindSize(choice, 12.5);
        AutomationProperties.SetName(choice, "成果范围");
        AutomationProperties.SetAutomationId(choice, "results.scope");
        foreach (var scope in scopes)
        {
            var stem = new StringInfo(scope.Headline);
            string name = scope.Id == "" ? "本项目全部" : scope.Milestone ? scope.Name : scope.Id + "  " +
                (stem.LengthInTextElements > 5 ? stem.SubstringByTextElements(0, 4) + "…" : scope.Headline);
            choice.Items.Add(new ComboBoxItem { Content = name, ToolTip = scope.Name });
        }
        choice.SelectedIndex = Array.IndexOf(scopes, _scope);
        choice.ToolTip = _scope.Name;
        choice.SelectionChanged += (_, _) =>
        {
            if (choice.SelectedIndex < 0) return;
            _scope = scopes[choice.SelectedIndex];
            _results = Results(_scope);
            choice.ToolTip = _scope.Name;
            ctx.Memory[ScopeKey] = _scope.Id;
            Refresh(true);
        };
        choice.MaxWidth = 400;
        choice.HorizontalAlignment = HorizontalAlignment.Stretch;
        Put(tools, Spaced(choice, 0, 0, 10));
        var search = Input("搜索成果", "查找任务、改动或原件", ctx.Memory.GetValueOrDefault(QueryKey, ""), out _query);
        Put(tools, search, 1);
        Put(tools, Spaced(More("改动记录", "results.changes", () => OpenList(ctx, "changes", _scope.Id)), 10), 2);
        Put(main, tools);
        var summary = Columns(-1, 0);
        Put(summary, _summary);
        Put(summary, More("美术图集", "results.art", () => ArtGallery.Show(ctx, _scope.Id)), 1);
        Put(main, Spaced(summary, 2, Ui.Space(7, 11), 2, Ui.Space(8, 12)), row: 1);
        _scroll = Scroll(_list, "results.list");
        _thumbnails = new(ctx.Session, _scroll);
        _gallery.SizeChanged += (_, e) =>
        {
            int columns = e.NewSize.Width >= 2 * (Ui.Space(250, 276) + Ui.Size(14) * 15) ? 2 : 1;
            if (columns == _columns) return;
            _columns = columns;
            LayoutCards();
        };
        Put(main, _scroll, row: 2);
        _query.TextChanged += (_, _) =>
        {
            ctx.Memory[QueryKey] = _query.Text;
            Refresh(true);
        };
        Refresh(false);
    }

    private void Refresh(bool reset)
    {
        if (reset)
        {
            _scroll.ScrollToTop();
            _limit = PageSize;
            _ctx.Memory.Remove(LimitKey);
            _ctx.Memory.Remove(ExpandedKey);
        }
        var terms = Terms(_query.Text);
        var items = _results.Where(e => e.Match(terms)).ToArray();
        var proofs = items.SelectMany(e => e.Files).ToArray();
        int ready = proofs.Count(f => f.Ready);
        int models = proofs.Count(f => f.Model && f.Status is "ok" or "info");
        int missing = proofs.Length - ready - models;
        _summary.Text = Join($"{items.Length} 组成果", $"{ready} 份原件可预览",
            models > 0 ? $"{models} 份模型" : "", missing > 0 ? $"{missing} 份未能预览" : "");
        _summary.ToolTip = _summary.Text;
        _thumbnails.Reset();
        _open = null;
        _details.Child = null;
        _cards.Clear();
        _gallery.Children.Clear();
        _list.Children.Clear();
        if (items.Length == 0)
        {
            _list.Children.Add(terms.Length > 0 ? Empty("没有匹配的成果", "可以清空搜索或切换版本。") :
                Empty("暂无成果记录", "登记实际改动、送审原件或复核结论后，会显示在这里。", "file"));
            return;
        }

        _list.Children.Add(Spaced(_gallery, 0, 0, 9));
        void Append()
        {
            while (_cards.Count < Math.Min(_limit, items.Length))
            {
                var card = new ResultCard(_ctx, items[_cards.Count], c => Toggle(c), _thumbnails);
                _cards.Add(card);
                _gallery.Children.Add(card);
            }
            LayoutCards();
            if (_cards.Count == items.Length) return;
            var more = Ui.Button($"继续查看  ·  还有 {items.Length - _cards.Count} 组", () =>
            {
                _list.Children.RemoveAt(_list.Children.Count - 1);
                _limit += PageSize;
                _ctx.Memory[LimitKey] = _limit.ToString();
                Append();
            }, "down");
            AutomationProperties.SetAutomationId(more, "results.more");
            more.HorizontalAlignment = HorizontalAlignment.Center;
            _list.Children.Add(Spaced(more, 0, 0, 0, 18));
        }
        Append();
        if (_ctx.Memory.TryGetValue(ExpandedKey, out string? id)
            && _cards.FirstOrDefault(c => c.Key == id) is { } saved) Toggle(saved, false);
    }

    private void LayoutCards()
    {
        _gallery.RowDefinitions.Clear();
        double gap = Ui.Space(6, 11);
        int row = 0;
        for (int i = 0; i < _cards.Count; i++)
        {
            int col = i % _columns;
            if (col == 0) _gallery.RowDefinitions.Add(new() { Height = GridLength.Auto });
            var card = _cards[i];
            SetRow(card, row);
            SetColumn(card, col);
            SetColumnSpan(card, _columns == 1 ? 2 : 1);
            card.Margin = new Thickness(col == 1 ? gap : 0, 0, col == 0 && _columns > 1 ? gap : 0, gap * 2);
            if (col != _columns - 1 && i < _cards.Count - 1) continue;
            row++;
            if (_open == null || _open != card && (col == 0 || _open != _cards[i - 1])) continue;
            _gallery.RowDefinitions.Add(new() { Height = GridLength.Auto });
            SetRow(_details, row++);
            SetColumnSpan(_details, 2);
        }
        _thumbnails.Schedule();
    }

    private void Toggle(ResultCard card, bool reveal = true)
    {
        _open?.SetExpanded(false);
        _gallery.Children.Remove(_details);
        _details.Child = null;
        if (_open == card)
        {
            _open = null;
            _ctx.Memory.Remove(ExpandedKey);
        }
        else
        {
            _open = card;
            _ctx.Memory[ExpandedKey] = card.Key;
            card.SetExpanded(true);
            _details.Child = Details(card.Item);
            _details.Margin = new Thickness(0, -5, 0, Ui.Space(12, 22));
            _gallery.Children.Insert(_gallery.Children.IndexOf(card) + 1, _details);
        }
        LayoutCards();
        if (!reveal || _open == null) return;
        // 上一个详情面板可能位于新卡片上方。
        Dispatcher.InvokeAsync(() =>
        {
            if (_open == card && IsVisible)
                _scroll.ScrollToVerticalOffset(card.TranslatePoint(new Point(), _list).Y);
        }, DispatcherPriority.Loaded);
    }

    private Border Details(OverviewResult item)
    {
        var body = new StackPanel();
        double gap = Ui.Space(4, 12);
        if (item.Job is { } job)
        {
            body.Children.Add(Spaced(Prose(job.Title, 14, Ink), 8, 0, 8, 2));
            body.Children.Add(Spaced(Prose(Join(job.Id, job.ListLabel, job.Owner, Full(item.At)), 12, Muted), 8, 0, 8, gap));
            var actual = Field(job.Row, "changes");
            var verdict = Field(job.Row, "verdict");
            if (actual.Length > 0) body.Children.Add(Spaced(Prose(actual, 13, Ink), 8, 1, 8, gap));
            if (verdict.Length > 0 && verdict != actual)
                body.Children.Add(Spaced(Prose("复核  ·  " + verdict), 8, 1, 8, 5));
            foreach (var related in item.AlsoUsedBy)
                body.Children.Add(More(Join("沿用", related.Id, related.Title), "results.reuse." + related.Id,
                    () => _ctx.Go("task/" + related.Id)));
        }
        else
        {
            // 没有关联到任务的变更可通过自己的标题链接直接打开。
            // 此处显示全文，不重复使用变更按钮的 ID。
            var change = item.Changes[0];
            body.Children.Add(Spaced(Prose(Join(Id(change), State(change), Full(item.At)), 12, Muted), 8, 0, 8, 6));
            var before = Field(change, "before");
            var after = First(change, "after", "body");
            var outcome = Field(change, "outcome");
            if (before != "") body.Children.Add(Spaced(Prose("改前  ·  " + before), 8, 0, 8, gap));
            if (after != "") body.Children.Add(Spaced(Prose(after, 13, Ink), 8, 0, 8, gap));
            if (outcome != "" && outcome != after) body.Children.Add(Spaced(Prose(outcome), 8, 0, 8, gap));
        }
        if (item.Job != null && item.Changes.Length > 0)
        {
            body.Children.Add(Spaced(Rule(), 8, 5, 8));
            foreach (var change in item.Changes) body.Children.Add(Change(_ctx, change));
        }
        if (item.Files.Length > 0)
        {
            body.Children.Add(Spaced(Rule(), 8, 5, 8, 7));
            foreach (var file in item.Files.OrderByDescending(f => f.Selected).ThenByDescending(f => f.Model))
            {
                var proof = Proof(_ctx, file);
                // 首个文件的快捷入口始终存在，固定的自动化 ID 留给该入口。
                if (file == _open?.FirstFile)
                    AutomationProperties.SetAutomationId(proof, $"results.file.{file.Job.Id}.{file.Index}");
                body.Children.Add(Spaced(proof, 6, gap / 2, 6, gap / 2));
            }
        }
        return Ui.Panel(body, Ui.Space(12, 20));
    }
}

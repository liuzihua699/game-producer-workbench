using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using static GameProducerWorkbench.Ui;

namespace GameProducerWorkbench;

internal sealed partial class LibraryView
{
    private FrameworkElement Browse()
    {
        bool archive = ctx.Page == "archive", discussions = ctx.Page == "discussions", iterations = ctx.Page == "iterations";
        var source = records.Values.Where(r => ctx.Page switch
        {
            "discussions" => Kind(r) is "discussion" or "decision",
            "iterations" => Kind(r) == "iteration",
            "changes" => Kind(r) == "change",
            _ => true
        }).OrderByDescending(r => ShellIndex.Time(r, "updatedAt"))
          .ThenByDescending(Id, StringComparer.Ordinal).ToArray();

        // 有些决定早于引用它的迭代。按总览的规则匹配引用，
        // 并区分引用该记录的迭代和记录本身所属的迭代。
        var overview = archive ? null : new OverviewData(new ShellIndex(ctx.Data));
        var rounds = overview?.Rounds.Reverse().ToArray() ?? [];
        var byRound = rounds.SelectMany(round => round.Records.Select(r => (Id: Id(r), Round: round.Id)))
            .ToLookup(pair => pair.Id, pair => pair.Round);
        var captions = rounds.ToDictionary(r => r.Id,
            r => r.Milestone ? r.Title : Join(r.Id, r.Version == "" ? r.Title : r.Version));
        string[] Scopes(JsonObject record)
        {
            var direct = Kind(record) == "iteration" && iterations ? Id(record) : Field(record, "iteration");
            return byRound[Id(record)].Prepend(direct).Where(id => id != "").Distinct().ToArray();
        }
        var memberships = source.ToDictionary(Id, Scopes);
        string ScopeName(string key) => captions.TryGetValue(key, out var caption) ? caption :
            records.TryGetValue(key, out var item) ? Join(key, Field(item, "version")) : key;
        string ScopeNote(JsonObject record)
        {
            if (Kind(record) == "iteration")
            {
                var round = rounds.FirstOrDefault(r => r.Id == Id(record));
                if (round == null) return Field(record, "version");
                return Join(round.Version, round == overview?.Current ? "当前" : "",
                    $"{round.Jobs.Length} 项任务", round.State is "进行中" or "执行中" ?
                        $"在办 {round.Jobs.Count(j => j.IsLive)} 项" : "");
            }
            var ids = memberships[Id(record)];
            string selected = Read("iteration");
            var id = ids.Contains(selected) ? selected : ids.FirstOrDefault();
            if (id == null) return Field(record, "version");
            return (Field(record, "iteration") == id ? "" : "关联 ") + ScopeName(id);
        }

        var list = new StackPanel();
        var rows = Scroll(list, "list");
        var count = Paragraph("", 12, Quiet);
        var search = SearchBox("查找标题、正文或编号", out var input);
        var options = new WrapPanel();
        var filters = new Dictionary<string, ComboBox>();
        Action? reset = null;
        var clear = ActionButton(Label("清除筛选", 13, Green), "清除筛选", () => reset?.Invoke());
        clear.MinWidth = 92;
        clear.Padding = new Thickness(8, 6, 8, 6);
        AutomationProperties.SetAutomationId(clear, prefix + "clear");
        var toggle = Ui.Button("筛选", () =>
        {
            Save("filter", Read("filter") == "open" ? "" : "open");
        }, "filter");
        AutomationProperties.SetAutomationId(toggle, prefix + "filters");
        var tools = new Grid { HorizontalAlignment = HorizontalAlignment.Left };
        tools.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        tools.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        tools.ColumnDefinitions.Add(new ColumnDefinition());
        tools.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(search, 2);
        Grid.SetColumn(toggle, 3);
        bool resetting = false;

        void AddFilter(string key, string label, IEnumerable<(string Key, string Name)> values, double width,
            bool primary = false, string initial = "")
        {
            var entries = values.Prepend(("", label)).ToList();
            int selected = Math.Max(0, entries.FindIndex(p => p.Item1 == Read(key, initial)));
            Save(key, entries[selected].Item1);
            var field = new ComboBox
            {
                ItemsSource = entries.Select(p => p.Item2).ToArray(), SelectedIndex = selected,
                MinHeight = 37, Width = width, MaxDropDownHeight = 310, ToolTip = entries[selected].Item2,
                VerticalAlignment = VerticalAlignment.Center
            };
            Ui.BindSize(field, 12.5);
            AutomationProperties.SetName(field, label);
            AutomationProperties.SetAutomationId(field, prefix + key);
            field.SelectionChanged += (_, _) =>
            {
                if (field.SelectedIndex < 0) return;
                var entry = entries[field.SelectedIndex];
                field.ToolTip = entry.Item2;
                Save(key, entry.Item1);
                if (!resetting) Update(true);
            };
            filters.Add(key, field);
            if (primary || key == "iteration" && !archive)
            {
                Grid.SetColumn(field, primary ? 0 : 1);
                tools.Children.Add(Margin(field, r: 10));
            }
            else options.Children.Add(Margin(field, t: 10, r: 10));
        }

        IEnumerable<string> Values(string key) => source.Select(r => Field(r, key)).Where(v => v.Length > 0).Distinct().Order();
        var states = source.Select(State).Where(v => v.Length > 0).Distinct().Order().Select(v => (v, v));
        var primaryKey = archive ? "group" : discussions ? "group" + ctx.Id : "state";
        if (archive)
        {
            AddFilter("group", "已归档", [("maintenance", "仅维护记录"), ("all", "全部记录")], 156, true);
            AddFilter("kind", "全部类型", Values("kind").Select(k => (k, NameOf(k))), 123);
        }
        else if (discussions)
        {
            AddFilter("group" + ctx.Id, "讨论与决定", [("discussion", "仅讨论"), ("decision", "仅决定")],
                156, true, ctx.Id);
        }
        else AddFilter("state", "全部状态", states, 156, true);

        var keys = rounds.Select(r => r.Id).Concat(memberships.Values.SelectMany(ids => ids).OrderDescending()).Distinct();
        var cycles = keys.Select(id => (id, ScopeName(id)));
        if (!iterations) cycles = cycles.Append(("none", "未关联版本"));
        AddFilter("iteration", "全部版本", cycles, 205);
        tools.Children.Add(search);
        tools.Children.Add(Margin(toggle, 10));
        AddFilter("area", "全部专业", Values("area").Select(a => (a, a)), 147);
        AddFilter("role", "全部归属", Values("role").Select(v => (v, Owner(v))), 162);
        if (archive || discussions) AddFilter("state", "全部状态", states, 143);
        if (!archive) AddFilter("archive", "未归档", [("archived", "已归档"), ("all", "全部含归档")], 147);

        reset = Reset;
        toggle.Click += (_, _) => ShowControls();
        input.TextChanged += (_, _) =>
        {
            Save("query", input.Text);
            if (!resetting) Update(true);
        };

        void Reset()
        {
            resetting = true;
            input.Clear();
            foreach (var field in filters.Values) field.SelectedIndex = 0;
            resetting = false;
            Update(true);
            input.Focus();
        }

        void ShowControls()
        {
            var open = Read("filter") == "open";
            var active = options.Children.OfType<ComboBox>().Where(c => c.SelectedIndex > 0).ToArray();
            clear.Visibility = filters.Values.Any(c => c.SelectedIndex > 0) || input.Text.Length > 0 ?
                Visibility.Visible : Visibility.Hidden;
            options.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            toggle.Background = Brush(open || active.Length > 0 ? Mint : "#FFFFFF");
            toggle.ToolTip = open ? "收起筛选条件" : active.Length > 0 ?
                "已选 · " + Join(active.Select(c => c.SelectedItem.ToString() ?? "").ToArray()) : "展开更多筛选条件";
        }

        bool Matches(JsonObject row, string[] terms)
        {
            if (discussions && filters[primaryKey].SelectedIndex > 0 && Kind(row) != Read("group" + ctx.Id)) return false;
            if (archive && Read("group") switch
            {
                "all" => false, "maintenance" => !Yes(row, "maintenance"),
                _ => !Archived(row)
            }) return false;
            foreach (var key in filters.Keys)
            {
                if (key.StartsWith("group", StringComparison.Ordinal)) continue;
                var value = Read(key);
                if (key == "archive")
                {
                    if (value != "all" && (value == "archived") != Yes(row, "archived")) return false;
                }
                else if (key == "state")
                {
                    if (value != "" && value != State(row)) return false;
                }
                else if (key == "iteration")
                {
                    var related = memberships[Id(row)];
                    if (value != "" && (value == "none" ? related.Length > 0 : !related.Contains(value))) return false;
                }
                else if (value != "" && value != Field(row, key)) return false;
            }
            if (terms.Length == 0) return true;
            string corpus = string.Join(" ", row.Where(p => p.Key is not ("history" or "state" or "pinned")).Select(p => p.Value?.ToString()))
                + " " + State(row) + " " + string.Join(" ", memberships[Id(row)].Select(ScopeName))
                + " " + Owner(Field(row, "role")) + " " + NameOf(Kind(row)) + (Yes(row, "maintenance") ? " 维护" : "");
            return terms.All(t => corpus.Contains(t, StringComparison.OrdinalIgnoreCase));
        }

        void Update(bool changed)
        {
            ShowControls();
            var terms = input.Text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            var matching = source.Where(r => Matches(r, terms));
            if (terms.Length == 1) matching = matching.OrderByDescending(r => Id(r).Equals(terms[0], StringComparison.OrdinalIgnoreCase));
            var items = matching.ToArray();
            var hint = ctx.Page switch
            {
                "discussions" when filters[primaryKey].SelectedIndex > 0 => Join($"{items.Length} 条", "最近更新在前"),
                "discussions" => Join($"讨论 {items.Count(r => Kind(r) == "discussion")}",
                    $"决定 {items.Count(r => Kind(r) == "decision")}", "最近更新在前"),
                "iterations" => "同一版本可有多轮记录",
                "changes" => "最近更新在前",
                "archive" => "维护记录不进入项目记忆",
                _ => ""
            };
            var extra = options.Children.OfType<ComboBox>().Count(c => c.SelectedIndex > 0);
            count.Text = Join(discussions ? "" : $"{items.Length} 条", hint, extra > 0 ? $"另选 {extra} 项筛选" : "");
            list.Children.Clear();
            if (changed) rows.ScrollToTop();

            if (items.Length == 0)
            {
                if (clear.Visibility == Visibility.Visible)
                    list.Children.Add(Empty("没有匹配的记录", "请调整关键词或筛选条件。", "清除筛选", Reset));
                else if (archive) list.Children.Add(Empty("暂无已归档记录", "可在上方切换到全部记录。"));
                else list.Children.Add(Empty("暂无记录", "制作人登记后可在这里查看。"));
                return;
            }

            var slots = new List<Button>();
            foreach (var item in items)
            {
                int index = slots.Count;
                var button = BrowseRow(item, ScopeNote(item));
                button.PreviewKeyDown += (_, e) =>
                {
                    if (e.Key is not Key.Up and not Key.Down || Keyboard.Modifiers != ModifierKeys.None) return;
                    int next = Math.Clamp(index + (e.Key == Key.Up ? -1 : 1), 0, slots.Count - 1);
                    slots[next].Focus();
                    e.Handled = true;
                };
                slots.Add(button);
                list.Children.Add(button);
                list.Children.Add(Separator());
            }
        }

        Update(false);
        var header = Stack(tools, options, Margin(Between(count, right: clear), 4, Ui.Space(4, 10), 0, Ui.Space(4, 10)), Separator());
        header.SizeChanged += (_, e) => tools.Width = Math.Min(archive ? 700 : 904, e.NewSize.Width);
        return Frame(Below(header, rows));
    }

    private Button BrowseRow(JsonObject row, string scope)
    {
        var memory = MemoryStatus.For(row);
        var status = memory?.RowLabel ?? State(row);
        bool phase = Kind(row) == "iteration" && status is "进行中" or "执行中";
        var tone = memory?.Tone ?? (phase ? "gray" : status.Contains("已交付") || status.Contains("本机交付") ? "green" : ToneOf(status));
        if (phase) status = "登记 " + status;
        string kind = Kind(row);
        bool thread = kind is "discussion" or "decision";
        bool tool = Yes(row, "maintenance");
        bool pinned = !Archived(row) && Yes(row, "pinned");
        var marker = Horizontal();
        if (tool) marker.Children.Add(Margin(Badge("维护", "gray"), r: 9));
        else if (Archived(row) && memory == null && (ctx.Page != "archive" || Read("group") == "all"))
            marker.Children.Add(Margin(Badge("已归档", "gray"), r: 9));
        if (ctx.Page == "iterations") marker.Children.Add(ShellView.ListField(Id(row), 5.5, Green));
        else if (ctx.Page == "changes") marker.Children.Add(ShellView.ListField(Field(row, "area"), 4.5, Body));
        else
        {
            string color = kind == "decision" ? Green : kind == "discussion" ? "#7051C8" : Quiet;
            string glyph = kind switch { "change" => "changes", "iteration" => "iterations", _ => kind };
            marker.Children.Add(Margin(Icon(glyph, 16, color), r: 7));
            marker.Children.Add(Label(NameOf(kind), 12, color, true));
        }
        if (pinned) marker.Children.Add(Margin(Icon("pin", 14, Green), 8));
        var facts = Horizontal();
        if (ctx.Page is "iterations" or "discussions")
        {
            var tag = ctx.Page == "iterations" ? Label(scope, 12, Quiet) : ShellView.ListField(Field(row, "area"), 5.4);
            tag.MaxWidth = Ui.Size(12) * 10;
            facts.Children.Add(Margin(tag, r: Ui.Space(6, 14)));
        }
        if (status != "") facts.Children.Add(Margin(ShellView.ListField(status, 5.4, Tone(tone).Fore), r: 10));
        if (ctx.Page != "iterations") facts.Children.Add(ShellView.ListField(Id(row), 5.8));
        var time = ShellView.ListTime(ShellIndex.Time(row, "updatedAt"));
        facts.Children.Add(time);
        var body = ShellView.ListRow(Title(row), marker, facts, pinned || status.StartsWith('待'));
        if (ctx.Page == "iterations")
            body.SizeChanged += (_, e) => time.Visibility = e.NewSize.Width >= Ui.Size(13) * 54
                ? Visibility.Visible : Visibility.Collapsed;
        string summary = kind switch
        {
            "iteration" => ShellIndex.First(row, "outcome", "body"),
            "change" => ShellIndex.First(row, "after", "body", "outcome"),
            _ when thread && (status.Contains("撤回") || status.Contains("取消")) => ShellIndex.First(row, "outcome", "body"),
            _ when thread => ShellIndex.First(row, "body", "outcome", "reason"),
            _ => ""
        };
        var note = Join(Yes(row, "maintenance") ? "维护" : "",
            !thread && ctx.Page == "archive" ? NameOf(kind) : "", Id(row),
            scope, Field(row, "area"),
            memory != null ? Owner(Field(row, "role")) :
            Archived(row) && (ctx.Page != "archive" || Read("group") == "all") ? "已归档" : "");
        var button = ActionButton(body, Join(NameOf(kind), Id(row), Title(row), status), () => OverviewData.ReadRecord(ctx, row),
            Title(row) + "\n" + Join(note, status, Owner(Field(row, "role")), Stamp(row)));
        AutomationProperties.SetAutomationId(button, "library.row." + Id(row));
        AutomationProperties.SetHelpText(button, Join(note, summary, Stamp(row)));
        AutomationProperties.SetItemStatus(button, memory?.Label ?? status);
        button.Padding = new Thickness(10, Ui.Space(9, 17), 12, Ui.Space(9, 17));
        return button;
    }

    private Grid SearchBox(string hint, out TextBox input)
    {
        var grid = new Grid { Height = 38, MaxWidth = 440 };
        var box = new TextBox { Text = Read("query"), FontSize = Ui.Size(13), Padding = new Thickness(31, 0, 28, 0), MaxLength = 300 };
        input = box;
        AutomationProperties.SetAutomationId(box, prefix + "search");
        AutomationProperties.SetName(box, hint);
        grid.Children.Add(box);
        var lens = Margin(Icon("search", 15, Quiet), 10);
        lens.HorizontalAlignment = HorizontalAlignment.Left;
        grid.Children.Add(lens);
        var placeholder = Margin(Label(hint, 12.5, Quiet), 32, 0, 8);
        placeholder.IsHitTestVisible = false;
        grid.Children.Add(placeholder);
        var x = Margin(ActionButton(Icon("x", 14), "清空搜索", () => { box.Clear(); box.Focus(); }), r: 4);
        x.Width = x.Height = 25;
        x.HorizontalAlignment = HorizontalAlignment.Right;
        grid.Children.Add(x);
        void Refresh()
        {
            placeholder.Visibility = box.Text == "" ? Visibility.Visible : Visibility.Collapsed;
            x.Visibility = box.Text == "" ? Visibility.Collapsed : Visibility.Visible;
        }
        box.TextChanged += (_, _) => Refresh();
        Refresh();
        return grid;
    }
}

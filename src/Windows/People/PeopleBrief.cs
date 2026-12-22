using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace GameProducerWorkbench;

internal sealed partial class PeopleView
{
    private FrameworkElement WithBrief(string? scope, Func<Button, FrameworkElement> makeMain)
    {
        Action<bool>? toggle = null;
        var show = Named(Ui.Button("查看交接摘要", () => toggle?.Invoke(true), "book"), "open-brief", "查看交接摘要");
        show.VerticalAlignment = VerticalAlignment.Center;
        var main = makeMain(show);
        // A member opened from a maintenance task has no game handoff in that view.
        if (scope == null) { show.Visibility = Visibility.Collapsed; return main; }
        var hide = Named(Ui.Button("收起交接摘要", () => toggle?.Invoke(false), "back"), "close-brief", "收起交接摘要");
        var slot = new Border();
        var title = Gap(Columns(-1, 0), b: 12);
        Put(title, Label("交接摘要", 18, Ink, true));
        Put(title, hide, 1);
        var overlay = Below(title, slot);
        var body = new Grid();
        body.Children.Add(main);
        body.Children.Add(overlay);
        toggle = open => Toggle(open);
        Toggle(Get("brief") == "yes", false);
        return body;

        void Toggle(bool open, bool focus = true)
        {
            Save("brief", open ? "yes" : "no");
            main.Visibility = open ? Visibility.Collapsed : Visibility.Visible;
            overlay.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            slot.Child = open ? Brief(scope) : null;
            if (focus) (open ? hide : show).Focus();
        }
    }

    private FrameworkElement Brief(string initial)
    {
        var options = _roles.Select(r => (Field(r, "id"), Field(r, "name"))).Prepend(("project", "项目公共"));
        string target = Get("target", initial);
        if (!_names.ContainsKey(target)) target = initial;
        bool full = Get("full") == "yes";
        int request = 0;
        Action? reload = null;
        string raw = "";
        var scope = Choice("brief-scope", "交接对象", 186, options, target, id =>
        {
            target = id;
            Save("target", id);
            reload?.Invoke();
        });
        var extent = Choice("brief-mode", "交接范围", 136, [("short", "常用摘要"), ("full", "完整交接")],
            full ? "full" : "short", value =>
            {
                full = value == "full";
                Save("full", full ? "yes" : "no");
                reload?.Invoke();
            });
        var copy = Named(Ui.Button("复制原文", () => _ctx.Copy(raw), "copy", true), "copy", "复制交接原文");
        copy.IsEnabled = false;
        var tools = new WrapPanel();
        tools.Children.Add(Gap(scope, r: 9));
        tools.Children.Add(Gap(extent, r: 9));
        var actions = Gap(Columns(-1, 0), 21, 17, 21, 10);
        Put(actions, tools);
        Put(actions, copy, 1);
        var note = Gap(Prose("", 12.5, Muted), 21, b: 14, r: 21);
        var head = new StackPanel();
        head.Children.Add(actions);
        head.Children.Add(note);
        head.Children.Add(Rule());
        var text = Named(new TextBox
        {
            IsReadOnly = true, TextWrapping = TextWrapping.Wrap, AcceptsReturn = true, FontSize = Ui.Size(14), Background = Ui.Brush("#FFFFFF"),
            Foreground = Ui.Brush(Ink), VerticalContentAlignment = VerticalAlignment.Top,
            BorderThickness = new Thickness(0), Padding = new Thickness(18, 14, 18, 19),
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
        }, "brief-content", "交接原文");
        TextBlock.SetLineHeight(text, Math.Ceiling(text.FontSize * 1.65));
        var result = Gap(new Grid(), 3, 2, 3, 4);
        var retry = Ui.Button("重新读取", () => reload?.Invoke(), "refresh");
        retry.HorizontalAlignment = HorizontalAlignment.Center;
        var error = Gap(Prose("正在读取交接内容…", 13, Body), 16, b: 12, r: 16);
        error.TextAlignment = TextAlignment.Center;
        var message = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        message.Children.Add(error);
        message.Children.Add(retry);
        result.Children.Add(text);
        result.Children.Add(message);
        var panel = Ui.Panel(Below(head, result), 0);
        reload = Load;
        panel.Loaded += (_, _) => Load();
        panel.Unloaded += (_, _) => request++;
        string ScrollKey() => "offset." + target + (full ? ".full" : ".short");
        text.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler((_, e) =>
        {
            if (raw.Length > 0 && text.IsLoaded && e.VerticalChange != 0)
                Save(ScrollKey(), e.VerticalOffset.ToString(CultureInfo.InvariantCulture));
        }));
        return panel;

        async void Load()
        {
            // BriefAsync has no cancellation token. Late responses must never replace a new scope's text or copy target.
            int ticket = ++request;
            copy.IsEnabled = false;
            raw = "";
            text.Visibility = retry.Visibility = Visibility.Collapsed;
            error.Text = "正在读取交接内容…";
            message.Visibility = Visibility.Visible;
            note.Text = target == "project" ? "项目公共交接仅包含公共记忆。选择岗位可查看专属记忆和任务交接。"
                : full ? "完整交接包含项目公共记忆、岗位专属记忆和全部任务交接。"
                : "常用摘要保留置顶和近期记忆、未结任务及最近三项已结任务。";
            try
            {
                var value = await _ctx.Session.BriefAsync(target, full);
                if (request != ticket || !panel.IsLoaded) return;
                if (string.IsNullOrWhiteSpace(value)) { error.Text = "这个范围暂无交接内容。"; return; }
                // WPF may normalize line endings for display. Always copy the untouched service result.
                text.Text = value;
                message.Visibility = Visibility.Collapsed;
                text.Visibility = Visibility.Visible;
                double.TryParse(Get(ScrollKey()), NumberStyles.Float, CultureInfo.InvariantCulture, out double offset);
                text.ScrollToVerticalOffset(offset);
                raw = value;
                copy.IsEnabled = true;
            }
            catch (Exception ex)
            {
                if (request != ticket || !panel.IsLoaded) return;
                error.Text = "暂时无法读取交接内容。\n" + ex.Message;
                retry.Visibility = Visibility.Visible;
            }
        }
    }
}

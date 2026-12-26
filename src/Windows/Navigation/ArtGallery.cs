using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using static GameProducerWorkbench.OverviewData;
using static GameProducerWorkbench.ShellIndex;
using static GameProducerWorkbench.ShellView;
using static GameProducerWorkbench.Ui;

namespace GameProducerWorkbench;

// 看板中的图片按文件展示，沿用任务阅读器与校验通道。滚动时仅加载可见缩略图。
internal sealed class ArtGallery : Grid
{
    private readonly DeskContext _ctx;
    private readonly StudioProof[] _files;
    private readonly TextBox _query;
    private readonly StackPanel _filters = LineOf();
    private readonly WrapPanel _tiles = new();
    private readonly StackPanel _list = new();
    private readonly ScrollViewer _scroll;
    private readonly ResultThumbnails _thumbs;
    private readonly string _key;
    private string _filter;
    private int _limit;
    private const int PageSize = 24;

    internal static void Show(DeskContext ctx, string scope)
    {
        ctx.Memory["overview.scope"] = scope;
        ctx.Memory["overview.branch"] = "art";
        ctx.Go("map");
    }

    internal ArtGallery(DeskContext ctx, OverviewScope scope, Action close)
    {
        _ctx = ctx;
        _files = StudioProof.Gallery(scope).ToArray();
        _key = "gallery." + scope.Id + ".";
        _filter = ctx.Memory.GetValueOrDefault(_key + "filter", "all");
        _limit = int.TryParse(ctx.Memory.GetValueOrDefault(_key + "limit"), out int limit) ? limit : PageSize;
        var page = RowsOf(0, 0, -1);
        page.MaxWidth = 1540;
        page.Margin = new Thickness(Space(14, 26), Space(13, 22), Space(14, 26), 0);
        Children.Add(page);
        var header = Put(page, Columns(0, 0, -1, -1.45));
        var back = Ui.Button("看板", close, "back");
        AutomationProperties.SetAutomationId(back, "art.back");
        back.ToolTip = "返回项目看板  Esc";
        Put(header, back);
        Put(header, Spaced(Label("美术", 18, Ink, true), 16, 0, 12), 1);
        var range = scope.Id == "" ? "全部轮次" : scope.Name;
        Put(header, Spaced(Label(range, 12.5, Muted), 0, 0, 12), 2).ToolTip = range;
        var search = Input("搜索美术", "角色、任务或文件名", ctx.Memory.GetValueOrDefault(_key + "query", ""), out _query);
        AutomationProperties.SetAutomationId(_query, "art.query");
        Put(header, search, 3);
        Put(page, Spaced(_filters, 0, Space(10, 17), 0, Space(6, 12)), row: 1);
        _scroll = Put(page, Scroll(_list, "art.files"), row: 2);
        _thumbs = new ResultThumbnails(ctx.Session, _scroll);
        _list.SizeChanged += (_, e) =>
        {
            if (!e.WidthChanged || e.NewSize.Width <= 0) return;
            double width = e.NewSize.Width;
            int columns = Math.Clamp((int)(width / Math.Max(220, Size(13) * 16)), 1, 6);
            _tiles.ItemWidth = Math.Floor(width / columns);
            _thumbs.Schedule();
        };
        _query.TextChanged += (_, _) =>
        {
            ctx.Memory[_key + "query"] = _query.Text;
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
            _ctx.Memory.Remove(_key + "limit");
        }
        var words = Terms(_query.Text);
        var matches = StudioProof.Unique(_files.Where(f => Matches(Join(f.Job.Id, f.Job.Title, f.Path,
            StudioProof.Caption(f.Path), f.Source, f.Model ? "模型" : "图片"), words)));
        _filters.Children.Clear();
        void Tab(string key, string name, int count)
        {
            bool current = key == _filter;
            var text = Label($"{name}  {count}", 13, current ? Emerald : Secondary, current);
            var btn = Click(text, text.Text, () =>
            {
                if (_filter == key) return;
                _filter = _ctx.Memory[_key + "filter"] = key;
                Refresh(true);
            });
            btn.Padding = new Thickness(Space(8, 13), 7, Space(8, 13), 7);
            if (current) btn.Background = Brush(Selected);
            AutomationProperties.SetAutomationId(btn, "art.filter." + key);
            AutomationProperties.SetItemStatus(btn, current ? "已选中" : "");
            _filters.Children.Add(Spaced(btn, 0, 0, 5));
        }
        Tab("all", "全部", matches.Length);
        Tab("selected", "已选与定稿", matches.Count(f => f.Selected));
        // 送审材料经常包含整轮对照稿，提交后仍应能按过程稿找到未选中的版本。
        Tab("draft", "过程与送审", matches.Count(f => f.Image && !f.Selected));
        Tab("model", "模型", matches.Count(f => f.Model));
        var files = matches.Where(f => _filter switch
        {
            "selected" => f.Selected, "draft" => f.Image && !f.Selected,
            "model" => f.Model, _ => true
        }).ToArray();
        _thumbs.Reset();
        _tiles.Children.Clear();
        _list.Children.Clear();
        if (files.Length == 0)
        {
            _list.Children.Add(_files.Length == 0
                ? Empty("这个范围还没有美术文件", "任务范围内的美术图片、模型和已登记的原件会自动显示在这里。", "image")
                : Empty("没有匹配的美术文件", "切换到「全部」或清空搜索即可重新查看。"));
            return;
        }
        _list.Children.Add(_tiles);
        void Append()
        {
            while (_tiles.Children.Count < Math.Min(_limit, files.Length))
                _tiles.Children.Add(Card(files[_tiles.Children.Count]));
            _thumbs.Schedule();
            if (_tiles.Children.Count >= files.Length) return;
            var more = Ui.Button($"继续查看  ·  还有 {files.Length - _tiles.Children.Count} 份", () =>
            {
                _list.Children.RemoveAt(_list.Children.Count - 1);
                _limit += PageSize;
                _ctx.Memory[_key + "limit"] = _limit.ToString();
                Append();
            }, "down");
            more.HorizontalAlignment = HorizontalAlignment.Center;
            AutomationProperties.SetAutomationId(more, "art.more");
            _list.Children.Add(Spaced(more, 0, 4, 0, 24));
        }
        Append();
    }

    private Border Card(StudioProof file)
    {
        var job = file.Job;
        var caption = StudioProof.Caption(file.Path);
        var source = file.Source;
        var body = RowsOf(0, 0, 0);
        var photo = file.Model ? file.Render : file;
        var surface = new Border { Height = Space(178, 212), Background = Brush("#F5F7F9"),
            CornerRadius = new CornerRadius(7), Child = Ui.Icon("image", 32, Muted) };
        var tip = Join(job.Id, job.Title, source, Full(file.At == default ? job.At : file.At)) + "\n" + file.Path;
        if (photo is { Image: true, Ready: true })
        {
            _thumbs.Add(surface, photo);
            var open = Click(surface, Join("预览", caption, source), () => photo.Open(_ctx),
                file.Model ? tip + "\n渲染图  " + photo.Path : tip);
            AutomationProperties.SetAutomationId(open, $"art.preview.{job.Id}.{photo.Index}" + (file.Model ? ".render" : ""));
            Put(body, open);
        }
        else
        {
            bool model = file.Model && file.Status is "info" or "ok";
            var empty = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            empty.Children.Add(Ui.Icon(model ? "cube" : "alert", 36, Muted));
            var hint = Label(model ? "暂无预览图" : file.Label, 12.5, Muted);
            hint.HorizontalAlignment = HorizontalAlignment.Center;
            empty.Children.Add(Spaced(hint, 0, 10));
            surface.Child = empty;
            surface.ToolTip = tip;
            Put(body, surface);
        }
        var info = Columns(-1, 0);
        var name = Label(file.Model ? file.Name : caption, 13.5, Ink, true);
        name.ToolTip = tip;
        Put(info, Spaced(name, 0, 0, 5));
        var kind = file.Model && source == "工作稿" ? "模型" : source;
        var state = Label(kind, 12, file.Selected ? Emerald : Muted, file.Selected);
        state.ToolTip = file.Selected ? "已有选定或交付记录" : tip;
        Put(info, state, 1);
        Put(body, Spaced(info, 4, 11, 4, 2), row: 1);
        var bottom = Columns(-1, 0);
        var task = Click(Label(job.Title, 12, Secondary), "打开任务 " + job.Title,
            () => _ctx.Go("task/" + job.Id), Join(job.Id, job.Title, job.ListLabel));
        task.Padding = new Thickness(0, 4, 0, 4);
        Put(bottom, task);
        if (file.Model)
        {
            var copy = Glyph("copy", "复制模型相对路径", () => _ctx.Copy(file.Path), 28);
            Put(bottom, copy, 1);
        }
        else Put(bottom, Spaced(Label(Short(file.At == default ? job.At : file.At), 11.5, Muted), 7), 1);
        Put(body, Spaced(bottom, 4, 0, 4, 1), row: 2);
        var card = Ui.Panel(body, 10);
        card.Margin = new Thickness(1, 2, Space(9, 15), Space(10, 16));
        if (file.Selected) card.BorderBrush = Brush(Emerald);
        return card;
    }
}

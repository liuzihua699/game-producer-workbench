using System;
using System.Linq;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using static GameProducerWorkbench.OverviewData;
using static GameProducerWorkbench.ShellIndex;
using static GameProducerWorkbench.ShellView;
using static GameProducerWorkbench.Ui;

namespace GameProducerWorkbench;

internal static class OverviewRows
{
    internal static Button More(string label, string id, Action action)
    {
        var more = Click(LineOf(Label(label, 12.5, Emerald), Spaced(Ui.Icon("next", 12, Emerald), 5)),
            label, action);
        more.Padding = new Thickness(7, 5, 5, 5);
        AutomationProperties.SetAutomationId(more, id);
        return more;
    }

    internal static Button Summary(string id, string title, string note, string state, string tone,
        Action read, string meta = "", int lines = 2, bool compact = false)
    {
        var words = new StackPanel();
        var headline = Columns(0, -1);
        if (!string.IsNullOrEmpty(state))
        {
            var visible = state.Split(" · 任务", StringSplitOptions.None)[0];
            var tag = Spaced(Label(visible, 12.5, Tone(tone).Fore, true), 0, 0, 10);
            tag.MaxWidth = Math.Ceiling(Ui.Size(12.5) * 9.2);
            Put(headline, tag);
        }
        Put(headline, Label(title, 14, Ink, true), 1);
        words.Children.Add(headline);
        if (note.Length > 0)
        {
            if (compact) lines = 1;
            var text = Prose(note.ReplaceLineEndings(" "), 13, Secondary, lines);
            text.LineHeight = Math.Ceiling(text.FontSize * (compact ? 1.35 : 1.48));
            text.MaxHeight = text.LineHeight * lines;
            words.Children.Add(Spaced(text, 0, compact ? 1 : 5));
        }
        string full = Join(state, title, meta);
        var row = Click(words, full, read, full + "\n" + note);
        row.Padding = compact ? new Thickness(6, 2, 6, 3) : new Thickness(8, 9, 8, 9);
        AutomationProperties.SetAutomationId(row, id);
        return row;
    }

    internal static Button Change(DeskContext ctx, JsonObject change, bool compact = false)
    {
        string text = First(change, "after", "body"), outcome = Field(change, "outcome");
        if (outcome != "" && outcome != text) text = Join(outcome, text);
        return Summary("change." + Id(change), Title(change), text, State(change), StatusTone(State(change)),
            () => ReadRecord(ctx, change), Id(change), compact: compact);
    }

    internal static Button Proof(DeskContext ctx, StudioProof file)
    {
        if (file.Model && file.Status is "ok" or "info")
        {
            var row = Columns(23, -1, 0);
            Put(row, Ui.Icon("cube", 15, Emerald));
            Put(row, Spaced(Label(Join(file.Source, file.Name), 12.5, Secondary), 0, 0, 8), 1);
            var render = file.Render;
            string action = render == null ? "复制路径" : "查看渲染图";
            Put(row, Label(action, 12, Emerald, true), 2);
            var model = Click(row, Join(file.Name, action), () =>
            {
                if (render != null) render.Open(ctx);
                else ctx.Copy(file.Path);
            }, file.Path + "\n" + (render == null ? "暂无预览图，点击复制项目相对路径" : render.Path));
            model.Padding = new Thickness(9, 6, 9, 6);
            AutomationProperties.SetAutomationId(model, $"proof.model.{file.Job.Id}.{file.Name}");
            return model;
        }
        var icon = file.Ready ? file.Image ? "image" : "file" : "alert";
        string color = file.Ready ? Emerald : Tone(file.Status == "changed" ? "red" : "orange").Fore;
        var line = Columns(23, -1, 0);
        Put(line, Ui.Icon(icon, 15, color));
        Put(line, Spaced(Label(file.Visual ? Join(file.Source, file.Name) : file.Name,
            12.5, file.Ready ? Secondary : Muted), 0, 0, 8), 1);
        Put(line, Label(file.Label, 12, color, true), 2);
        var text = Join(file.Label, file.Name, file.Job.Title);
        var button = Click(line, text, () => file.Open(ctx),
            file.Path + "\n" + (file.Ready ? "已通过校验，点击预览" : file.Status == "changed" ?
                "原件内容已变，已停用预览。" : "未能预览，可能是路径或格式不支持，或无法核对原件。"));
        button.Background = Brush("#F7FAF9");
        button.Padding = new Thickness(9, 6, 9, 6);
        button.IsEnabled = file.Ready;
        ToolTipService.SetShowOnDisabled(button, true);
        AutomationProperties.SetAutomationId(button, $"proof.{file.Job.Id}.{file.Index}");
        return button;
    }
}

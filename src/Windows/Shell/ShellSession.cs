using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using static GameProducerWorkbench.ShellView;
using static GameProducerWorkbench.Ui;

namespace GameProducerWorkbench;

public sealed partial class DeskShell
{
    private const string ConnectInstruction = "$game-producer 请核对当前游戏目录和已有制作记录，确认项目名称与唯一代号后，把这个游戏接入制作人工作台。保留已有记录，只做项目接入，暂不开发。";

    private void AttachSession()
    {
        _session.Changed += Reload;
        _session.Checked += Checked;
    }

    private void DetachSession()
    {
        _session.Changed -= Reload;
        _session.Checked -= Checked;
        _session.Dispose();
    }

    private void ClearScope()
    {
        _memory = new();
        _beforeSearch = null;
        _underSearch = null;
        CloseSearch();
        CloseMore();
        HideReader();
        _history.Start("home");
        _positions.Clear();
        _views = null;
        _revision = null;
        _page.Child = null;
        _expiry.Stop();
        _toastTime.Stop();
        _toast.Child = null;
        _toast.Visibility = Visibility.Collapsed;
        _banner.Child = null;
        _banner.Visibility = Visibility.Collapsed;
    }

    private void SelectProject(string id)
    {
        FoldDrawer();
        CloseMore();
        if (id == _session.Target && _session.Studio.CanRead)
        {
            if (_finder != null) CloseSearch();
            Navigate("home");
            return;
        }
        var next = _session.ForProject(id);
        DetachSession();
        ClearScope();
        _session = next;
        AttachSession();
        _projectSearch.Clear();
        _showArchived = false;
        _page.Child = Empty("正在读取项目资料", "核对所选项目的任务、回报与记录…", "refresh");
        RefreshProjects(revealSelection: true);
        UpdateNavigation();
        Checked();
        _session.Start();
    }

    private Button ConnectButton()
    {
        var button = Ui.Button("复制接入指令", () => Copy(ConnectInstruction), "copy");
        button.ToolTip = "在目标游戏目录的 Codex 对话中粘贴并发送，可补充游戏名称和代号。";
        AutomationProperties.SetAutomationId(button, "studio.connect");
        return button;
    }

    private void ShowProjectNotice()
    {
        var studio = _session.Studio;
        var current = studio.Active;
        string problem = _session.Error != "" ? _session.Error :
            studio.Error != "" ? studio.Error : current?.Error ?? "";
        bool empty = problem == "" && studio.Projects.Length == 0;
        string heading = empty ? "还没有接入游戏项目" :
            current?.Archived == true ? "这个项目已归档" :
            current == null && studio.Projects.Length > 0 ? "请选择可用项目" : "暂时无法读取项目资料";
        if (empty)
            problem = "用法可在 Codex 里问 $producer-ask，按 F1 查看步骤。\n请在目标游戏目录发送下方的 $game-producer 接入指令。";
        else if (current?.Archived == true)
            problem = "需要恢复项目时，在游戏目录用 $producer-projects 办理。用法可问 $producer-ask。";
        else if (problem == "")
            problem = "可从项目栏切换到其他项目，或在目标游戏目录用 $producer-ask 核对项目情况。";

        var body = Empty(heading, problem, empty ? "grid" : "alert");
        body.MaxWidth = 580;
        var button = empty ? ConnectButton() : Ui.Button("重新读取", _session.Refresh, "refresh", true);
        button.HorizontalAlignment = HorizontalAlignment.Center;
        body.Children.Add(Spaced(button, 0, 18));
        _page.Child = Scroll(body, "studio.notice");
    }
}

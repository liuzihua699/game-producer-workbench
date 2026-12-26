using System.Collections.Generic;
using System.Linq;

namespace GameProducerWorkbench;

/// <summary>列表是导航目标。沿引用跳转时只替换阅读器内容。</summary>
internal static class DeskRoutes
{
    internal static readonly (string Route, string Name, string Icon)[] Primary =
    [
        ("home", "首页", "home"), ("map", "看板", "grid"),
        ("tasks", "任务", "tasks"), ("discussions", "讨论", "discussion"),
        ("results", "成果", "image"), ("team", "团队", "team"), ("memory", "项目记忆", "memory")
    ];

    internal static readonly (string Route, string Name, string Icon)[] Secondary =
    [
        ("iterations", "版本", "iterations"), ("activity", "动态", "history"),
        ("changes", "游戏改动", "changes"), ("archive", "归档", "archive"),
        ("maintenance-tasks", "维护任务", "tasks"), ("maintenance-activity", "维护动态", "history")
    ];

    internal static (string Page, string Id) Split(string route)
    {
        int slash = route.IndexOf('/');
        return slash < 0 ? (route, "") : (route[..slash], route[(slash + 1)..]);
    }

    internal static bool InReader(string route) => Split(route).Page is "task" or "role" or "record" or "guide";
    internal static bool InMaintenance(string route) => route is "maintenance-tasks" or "maintenance-activity";

    internal static string ListTitle(string route) => route switch
    {
        "tasks/waiting" => "待处理事项",
        "maintenance-tasks" => "维护任务",
        "maintenance-activity" => "维护动态",
        _ => Split(route).Page switch
        {
            "tasks" => "任务列表",
            "team" => "成员列表",
            var page => Primary.Concat(Secondary).FirstOrDefault(t => t.Route == page).Name ?? "列表"
        }
    };
}

internal sealed class DeskHistory
{
    private readonly List<string> _pages = [];
    internal string Current { get; private set; } = "home";
    internal bool CanGoBack => _pages.Count != 0 || Current != "home";

    // 在同一页签内筛选不增加历史记录。返回访问过的页签时，
    // 移除中间的访问记录，主动返回首页时也一样。
    private static string Tab(string route) => route == "tasks/waiting" ? route : DeskRoutes.Split(route).Page;

    internal void Go(string route)
    {
        if (Tab(route) != Tab(Current))
        {
            int previous = _pages.FindLastIndex(p => Tab(p) == Tab(route));
            if (route == "home") _pages.Clear();
            else if (previous >= 0) _pages.RemoveRange(previous, _pages.Count - previous);
            // 搜索、快捷入口或 --view 都能绕过归档页直接进入维护区。
            // 主动退出维护区后，按返回键不应立即回到维护区。
            else if (route == "archive" && DeskRoutes.InMaintenance(Current))
                _pages.RemoveAll(DeskRoutes.InMaintenance);
            else _pages.Add(Current);
        }
        Current = route;
    }

    internal void Start(string route)
    {
        _pages.Clear();
        Current = route;
    }

    internal void Back()
    {
        if (_pages.Count == 0)
            Current = DeskRoutes.InMaintenance(Current) ? "archive" : "home";
        else
        {
            Current = _pages[^1];
            _pages.RemoveAt(_pages.Count - 1);
        }
    }
}

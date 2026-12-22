using System.Text.Json.Nodes;

namespace GameProducerWorkbench;

// Read only current records. Revision snapshots retain their original business state.
internal readonly record struct MemoryStatus(string Label, string Tone)
{
    internal static readonly MemoryStatus Active = new("生效中", "green");
    internal static readonly MemoryStatus Pending = new("待确认", "orange");
    internal static readonly MemoryStatus Archived = new("已归档", "gray");
    internal bool Other => this != Active && this != Pending && this != Archived;
    internal string RowLabel => this == Active ? "" : Label;

    internal static MemoryStatus? For(JsonObject record) =>
        ShellIndex.Field(record, "kind") == "memory" ? Read(record) : null;

    internal static MemoryStatus Read(JsonObject record)
    {
        if (ShellIndex.IsMaintenance(record) || ShellIndex.Archived(record)) return Archived;
        if (record["effective"]?.GetValue<bool>() == true) return Active;

        // Only the service determines effectiveness. Keep distinct reasons for inactive records.
        string state = ShellIndex.Field(record, "state").Trim();
        return state switch
        {
            "待确认" => Pending,
            "已撤回" or "已取消" => new(state, "red"),
            "" or "生效中" or "有效" or "已生效" or "长期有效" or "已归档" => new("未生效", "gray"),
            _ => new(state, "gray")
        };
    }
}

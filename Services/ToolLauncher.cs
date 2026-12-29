using System.Diagnostics;

namespace JiaohaoOS.Services;

/// <summary>白名单快捷工具启动器，禁止任意命令执行。</summary>
public static class ToolLauncher
{
    public sealed class ToolItem
    {
        public string Name { get; init; } = "";
        public string Description { get; init; } = "";
        public string FileName { get; init; } = "";
        public string Category { get; init; } = "";
        public string Glyph { get; init; } = "";
    }

    public static readonly IReadOnlyList<ToolItem> Tools = new[]
    {
        new ToolItem { Name = "记事本", Description = "Notepad", FileName = "notepad.exe", Category = "系统", Glyph = "NP" },
        new ToolItem { Name = "计算器", Description = "Calculator", FileName = "calc.exe", Category = "系统", Glyph = "CA" },
        new ToolItem { Name = "资源管理器", Description = "Explorer", FileName = "explorer.exe", Category = "系统", Glyph = "EX" },
        new ToolItem { Name = "任务管理器", Description = "Task Manager", FileName = "taskmgr.exe", Category = "系统", Glyph = "TM" },
        new ToolItem { Name = "画图", Description = "MS Paint", FileName = "mspaint.exe", Category = "系统", Glyph = "MP" },
        new ToolItem { Name = "系统信息", Description = "System Info", FileName = "msinfo32.exe", Category = "系统", Glyph = "SI" },
        new ToolItem { Name = "命令提示符", Description = "Command Prompt", FileName = "cmd.exe", Category = "开发", Glyph = "CMD" },
        new ToolItem { Name = "PowerShell", Description = "PowerShell", FileName = "powershell.exe", Category = "开发", Glyph = "PS" },
        new ToolItem { Name = "注册表编辑器", Description = "Registry Editor", FileName = "regedit.exe", Category = "系统", Glyph = "RG" },
        new ToolItem { Name = "磁盘管理", Description = "Disk Management", FileName = "diskmgmt.msc", Category = "系统", Glyph = "DM" },
        new ToolItem { Name = "服务管理", Description = "Services", FileName = "services.msc", Category = "系统", Glyph = "SV" },
        new ToolItem { Name = "事件查看器", Description = "Event Viewer", FileName = "eventvwr.msc", Category = "系统", Glyph = "EV" }
    };

    public static (bool Ok, string Message) Launch(ToolItem item)
    {
        if (!Tools.Any(t => ReferenceEquals(t, item)))
            return (false, "不在白名单内的程序已被拒绝");
        try
        {
            var psi = new ProcessStartInfo(item.FileName) { UseShellExecute = true };
            var p = Process.Start(psi);
            return p is not null ? (true, $"已启动 {item.Name}") : (false, "启动失败");
        }
        catch (Exception ex)
        {
            return (false, $"无法启动 {item.Name}：{ex.Message}");
        }
    }
}

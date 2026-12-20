using System;
using System.Collections.Generic;
using System.Linq;

namespace Toolbox
{
    // 单条通知：标题、副标题、时间与未读状态。纯模板演示数据，不绑定任何业务文件。
    public sealed class NotificationItem
    {
        public int Id { get; set; }
        public string Title { get; set; }
        public string Detail { get; set; }
        public string Time { get; set; }
        public bool IsRead { get; set; }
    }

    // 通知状态中心：维护未读数、条目列表、面板开合与「收起后不再自动展开」的记忆状态。
    // 命令式刷新：界面订阅 Changed 事件后重建条目卡片，不引入 MVVM 绑定。
    public sealed class NotificationCenter
    {
        private readonly List<NotificationItem> items = new();
        private int nextId;

        public IReadOnlyList<NotificationItem> Items => items;
        public event Action Changed;

        public int UnreadCount => items.Count(i => !i.IsRead);
        public bool IsOpen { get; private set; }

        // 用户在面板上点过「收起」后，后续保存只累加未读数，不再自动展开面板；
        // 手动点击铃铛仍然可以打开面板。再次选择「恢复自动弹出」后才恢复自动展开。
        public bool AutoPanelCollapsed { get; private set; }

        public NotificationItem Add(string kind)
        {
            (string title, string detail) = Describe(kind);
            return AddNotification(title, detail);
        }

        // 业务通知：调用方直接给出标题与详情（如发现新版本）。
        public NotificationItem AddNotification(string title, string detail)
        {
            var item = new NotificationItem
            {
                Id = ++nextId,
                Title = title,
                Detail = detail,
                Time = DateTime.Now.ToString("HH:mm"),
                IsRead = false
            };
            items.Insert(0, item);
            // 未被手动收起时，新通知自动展开面板；收起后仅累加未读数。
            if (!AutoPanelCollapsed) IsOpen = true;
            Changed?.Invoke();
            return item;
        }

        private static (string title, string detail) Describe(string kind)
        {
            switch (kind)
            {
                case "暂存": return ("已暂存", "内容已临时保存到当前会话");
                case "另存": return ("已另存为", "副本已保存到所选位置");
                default: return ("保存成功", "配置已写入本地");
            }
        }

        public void MarkAllRead()
        {
            foreach (NotificationItem item in items) item.IsRead = true;
            Changed?.Invoke();
        }

        // 收起面板并记住该状态：之后保存不再自动展开。
        public void CollapsePanel()
        {
            AutoPanelCollapsed = true;
            IsOpen = false;
            Changed?.Invoke();
        }

        // 恢复新通知自动弹出面板。
        public void RestoreAutoExpand()
        {
            AutoPanelCollapsed = false;
            Changed?.Invoke();
        }

        public void ToggleOpen()
        {
            IsOpen = !IsOpen;
            Changed?.Invoke();
        }

        public void ClosePanel()
        {
            IsOpen = false;
            Changed?.Invoke();
        }
    }
}

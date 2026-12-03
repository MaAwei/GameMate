using System.Windows.Forms;

namespace GameMate
{
    /// <summary>
    /// GameMate 功能模块接口。
    ///
    /// 新增功能的完整步骤：
    ///   1. 在 src\Modules\ 下新建一个类，实现本接口
    ///   2. 在 ModuleRegistry.CreateAll() 里加一行 new YourModule(cfg)
    ///   3. 重编译（build.bat）
    ///
    /// 约定：
    ///   - 不要自己再建托盘图标，用 BuildMenu 往主菜单里塞菜单项
    ///   - 需要周期检查的写 Tick()，宿主每 2 秒调用一次
    ///   - 会让托盘图标变色的模块把 HighlightsTray 返回 true
    ///   - 状态文案放在 StatusText，菜单里由模块自己决定怎么展示
    /// </summary>
    public interface IGameMateModule
    {
        /// <summary>模块名，用于日志和菜单分组标题。</summary>
        string Name { get; }

        /// <summary>当前状态的一句话摘要，例如"状态：屏蔽中（VALORANT）"。</summary>
        string StatusText { get; }

        /// <summary>是否需要把托盘图标标记为"活跃"（变色）。</summary>
        bool HighlightsTray { get; }

        /// <summary>启动模块（宿主在窗口创建后调用）。</summary>
        void Start();

        /// <summary>停止模块（宿主退出前调用）。</summary>
        void Stop();

        /// <summary>周期回调，宿主每 2 秒调用一次。</summary>
        void Tick();

        /// <summary>把自己的菜单项追加到主托盘菜单里。</summary>
        void BuildMenu(ToolStripItemCollection items);
    }
}

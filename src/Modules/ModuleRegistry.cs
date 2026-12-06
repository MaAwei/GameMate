using System.Collections.Generic;

namespace GameMate
{
    /// <summary>
    /// 模块注册表 —— 新增功能的唯一"接线口"。
    /// 加功能只需要在这里多加一行，主程序（WidgetForm）完全不用改。
    /// </summary>
    public static class ModuleRegistry
    {
        public static List<IGameMateModule> CreateAll(Config cfg)
        {
            var modules = new List<IGameMateModule>();

            // ─────────────────────────────────────────────
            //  模块注册区：一行一个
            // ─────────────────────────────────────────────
            modules.Add(new WinGuard(cfg));
            modules.Add(new ImeGuard(cfg));
            // modules.Add(new YourNewModule(cfg));   ← 以后加在这里
            // ─────────────────────────────────────────────

            return modules;
        }
    }
}

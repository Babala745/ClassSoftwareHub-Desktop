namespace ClassSoftwareHub.Desktop.Data;

/// <summary>
/// Segoe Fluent Icons 字形码集中处（P2 第 15 项，2026-11-30）。
///
/// <para>为什么集中：原先 <c>SidebarModule.cs</c> / <c>ToolDef.cs</c> 里 53 处硬编码
/// <c>"\uEXXX"</c>，码写错就是一个空白方框，编译不报错、只能靠肉眼在 UI 上发现。
/// 集中到常量后：① 一处定义、全局复用；② 下面 <see cref="All"/> 供构建期校验遍历；
/// ③ 改字形只动一处。</para>
///
/// <para>命名按<b>码位</b>（E706、E790…）而非语义：同一个码位被多个功能复用
/// （如 E7E8 同时用于「关闭全部/关机/系统功能」），按语义命名会产生歧义；
/// 按码位命名零歧义，用途写在每个常量的注释里。</para>
///
/// <para>⚠️ E7/E8/E9/EA/ED 是 Segoe Fluent Icons 的私有区（PUA），并非所有码位
/// 在所有 Windows 版本都有字形。<see cref="All"/> 只列出"项目实际在用"的码位，
/// 不代表系统字体的完整清单——构建期校验若要做"码位是否真的有字形"，需另配权威码表。</para>
/// </summary>
public static class Glyphs
{
    public const string E706 = "\uE706"; // 音量
    public const string E70F = "\uE70F"; // 函数图像 / Markdown 工具（图表）
    public const string E713 = "\uE713"; // 系统优化（设置）
    public const string E716 = "\uE716"; // 快捷应用 / 随机抽号（骰子/列表）
    public const string E721 = "\uE721"; // 编码/哈希转换
    public const string E722 = "\uE722"; // 放大镜
    public const string E72D = "\uE72D"; // Markdown 工具（侧边栏）
    public const string E72E = "\uE72E"; // 屏幕键盘
    public const string E731 = "\uE731"; // 侧边栏工具分组（无 id，分组项）
    public const string E740 = "\uE740"; // 秒表 / 全屏时钟（时钟）
    public const string E74D = "\uE74D"; // 关闭前台应用（删除）
    public const string E756 = "\uE756"; // 文件资源管理器 / .NET 环境
    public const string E765 = "\uE765"; // 运行
    public const string E767 = "\uE767"; // 二维码分享（侧边栏）
    public const string E786 = "\uE786"; // PowerPoint 触控优化（无 id 项）
    public const string E787 = "\uE787"; // 自动关机
    public const string E790 = "\uE790"; // 全屏时钟 / 图片取色
    public const string E7C2 = "\uE7C2"; // 文件快搜
    public const string E7C4 = "\uE7C4"; // 截屏贴图 / 幽灵文件清理
    public const string E7E8 = "\uE7E8"; // 关闭全部 / 关机 / 系统功能（电源）
    public const string E7EF = "\uE7EF"; // 系统修复
    public const string E7F1 = "\uE7F1"; // 磁盘空间
    public const string E7F4 = "\uE7F4"; // 任务视图
    public const string E80A = "\uE80A"; // 化学方程式配平
    public const string E81C = "\uE81C"; // 随机抽号
    public const string E8A3 = "\uE8A3"; // 剪贴板历史
    public const string E8B7 = "\uE8B7"; // 屏幕亮度 / AppData 管理
    public const string E8BB = "\uE8BB"; // 回到桌面
    public const string E8C8 = "\uE8C8"; // 安全选项
    public const string E8EF = "\uE8EF"; // 方程求解
    public const string E8F1 = "\uE8F1"; // 图片取色
    public const string E8FE = "\uE8FE"; // 二维码生成器 / 特殊字符速查
    public const string E916 = "\uE916"; // 课堂计时器 / 间隔计时器
    public const string E943 = "\uE943"; // 查阅单词 / 编码工具
    public const string E9D2 = "\uE9D2"; // 自由视角 / 函数图像
    public const string E9D9 = "\uE9D9"; // 锁定电脑
    public const string EA18 = "\uEA18"; // 任务管理器
    public const string EA99 = "\uEA99"; // 取消关机 / 白板专杀
    public const string EDA2 = "\uEDA2"; // 虚拟内存

    /// <summary>全部在用码位（构建期校验 / 去重检查用）。</summary>
    public static readonly string[] All =
    {
        E706, E70F, E713, E716, E721, E722, E72D, E72E, E731, E740,
        E74D, E756, E765, E767, E786, E787, E790, E7C2, E7C4, E7E8,
        E7EF, E7F1, E7F4, E80A, E81C, E8A3, E8B7, E8BB, E8C8, E8EF,
        E8F1, E8FE, E916, E943, E9D2, E9D9, EA18, EA99, EDA2,
    };
}

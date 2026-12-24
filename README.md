# Ship Engine Optimization（分级与发动机构型优化）

Kerbal Space Program 1.12.5 的编辑器辅助模组：给定载荷、目标 Δv 和推重比，挑出**总质量最低**的发动机构型与分级方案。

```
游戏内名称：分级和发动机构型优化
安装目录：  GameData/StagingEngineConfig
程序集：    StagingEngineConfig.dll（2.2.2.0）
```

本仓库是 [BComFly/ShipEngineOp](https://github.com/BComFly/ShipEngineOp) 的 fork：在 2.0.2 基础上换掉了自动分级算法、修正了逐级质量模型、加入计算缓存，详见[本 fork 的改动](#本-fork-的改动)。

## 它能做什么

- **发动机极限曲线**：输入载荷质量，按目标 Δv 或目标 TWR 画出各发动机的总质量曲线，直接读拐点。
- **多发动机对比**：最多同时比较 3 款（固体燃料发动机不参与）。
- **自动选发动机**：按当前分级的 Δv / TWR 需求，选出让本级质量最小的发动机与并联数量。
- **自动优化分级**：把全船 Δv 在各分级之间重新分配，使全船总质量最小。
- **自动拆分分级**：某一级 Δv 过大时尝试拆成多级，找更省质量的分法。
- **洋葱式分级**：支持同一级挂多台发动机并共用燃料箱的排布。
- **额外质量**：可把分离器、供电、散热等不计入发动机自身质量的部件成本算进去。
- **行星与大气**：切换目标行星与大气条件，推重比按对应重力换算。
- **生涯模式过滤**：只统计已在研发中心解锁的零件。
- **发动机黑名单**：把不想参与自动选择的发动机排除。
- **读取当前飞船**：读取有效动力级的级号、真空 Δv、推重比和质量，估算载荷后自动优化。
- **逐级对比**：预览方案的发动机、Δv、推重比、质量和预计减重。应用方案只更新计算器。
- **原船优化 / 全新设计**：前者保留分级和固定结构，默认沿用原发动机；后者可重新选型，支持「允许相邻合并」。
- **燃料质量比配置**：不同燃料类型的湿重/干重比写在配置文件里，可按需修改。

## 安装

1. 从 [v2.2.2 发布页](https://github.com/QUNIXNG/ShipEngineOp/releases/tag/v2.2.2) 下载 **ShipEngineOp-2.2.2.zip**，不要选源码包。
2. 退出游戏。升级前把原来的 `GameData/StagingEngineConfig` 移到游戏目录外备份，以免旧语言文件残留。自定义过燃料配置的玩家请保留自己的改动。
3. 将压缩包里的 `GameData` 合并到游戏根目录，确认插件路径是 `GameData/StagingEngineConfig/StagingEngineConfig.dll`。
4. 启动游戏，在飞行器装配大楼或航天器机库打开分级窗口。

无强制依赖。装有 **RealFuels** / **SolverEngines** 时会额外支持对应的发动机配置，未装则对应分支不启用。

## 快速上手

1. 在编辑器中等游戏算完 Δv，点「读取当前飞船」。读取成功后会自动优化，无需再按一次优化按钮。
2. 检查载荷、已选级号和目标总 Δv。修改参数后点「自动优化分级」重算。「用当前飞船 Δv」只更新真空总 Δv，不会重新导入分级。
3. 有更轻的可行方案时，先对比各级变化和预计减重，再点「应用方案」。插件不会改动编辑器里的飞船，需要手动按方案调整零件。

- 找不到更轻的方案和无法满足约束是两种结果，请根据状态提示调整目标或放宽限制。
- 自动拆分不考虑分离器质量。想更准：先拆分，再把分离器质量填进「额外分级质量」，重做一次优化。

## 读取当前飞船与逐级对比

- **分级**：读取游戏的 `VesselDeltaV.OperatingStageInfo`，保留有正真空 Δv 的动力级。级号沿用游戏编号，可以跳号，例如 0、3、5。
- **载荷**：根据顶级发动机和油箱的连接关系估算。无法识别时保留原输入；复杂结构请手动核对。
- **对比表**：两侧都用真空 Δv，推重比按相同参考气压比较。地面发射时起飞级用地表气压，上面级按约 0.1 标准大气压估算；真空机动时各级按真空估算。仅在原船优化且载荷、目标和结构等条件可比时显示预计减重。不模拟入轨。
- **限制条件**：输入的推重比是下限。用「锁 Δv」固定分配，用「锁推重比」保留单级下限。发动机数量限制是上限。

候选发动机的过滤规则：

- 固体燃料发动机不进候选（`SolidFuel`）；
- 吸气式发动机不进候选（`IntakeAir`，真空里没有推力）；
- 只能侧挂、没有堆叠节点的发动机不进候选（`attachRules.allowStack = false`，如 Mk-55、Twitch）。

参与重新分配且保留的动力级，每级至少分配 **30 m/s**。

## 配置文件

`Config/defaultPropMR.cfg` 定义各燃料类型的默认质量比：

```
SECODEFAULTMR
{
    propellant = LiquidFuel
    ratio = 9
    priority = 0
}
```

`priority` 用于同种燃料出现多条定义时决定默认取哪条。文件内已给出 LiquidFuel、Oxidizer、MonoPropellant、XenonGas、ArgonGas、Lithium、LqdHydrogen、LqdMethane 等条目。

## 本地化

`Localization/` 下有 `en-us.cfg` 和 `zh-cn.cfg` 两种界面语言，键名保持一致。

## 本 fork 的改动

- `SEO_ShipReader.cs` 从编辑器读取已就绪的真空数据。若分级数据和总 Δv 不一致，保留原输入，等游戏计算完成后再读。
- `SEO_StageMath.cs` 统一分级和曲线的质量、推力与发动机数量计算。给定 Δv 时，湿质量为 `(P + nE) × R × (w − 1) / (w − R)`。P 是载荷，nE 是发动机总质量，w 是油箱湿干比，R 是火箭方程要求的质量比。R ≥ w 时无可行解。
- `SEO_AutoStageOptimizer.cs` 在总 Δv 和逐级下限内搜索分配方案。`SEO_OptimizationCache.cs` 缓存发动机和环境数据。
- `SEO_StageWindow.cs` 在分级副本上计算并按质量排列候选。修改参数会使旧预览失效，取消搜索不应用试算结果。

## 构建

工程是旧式 csproj（`ToolsVersion 15.0`，`TargetFrameworkVersion v4.7.2`），输出 `StagingEngineConfig.dll`。

需要引用：

- `Assembly-CSharp.dll`、`Assembly-CSharp-firstpass.dll`、`UnityEngine*.dll` —— 取自本机 KSP；
- `RealFuels.dll`、`SolverEngines.dll` —— 取自对应模组；**未安装时可提供同名桩程序集**，只保留被调用的类型与成员即可编译（本 fork 的验证构建就是这么做的）。

仓库内 csproj 的 HintPath 仍是原作者机器上的路径，克隆后请改成自己的，或直接用命令行编译。没有 .NET SDK 时可用 Roslyn 的 `csc.exe`：

```powershell
csc /nologo /target:library /platform:anycpu /optimize+ /langversion:latest `
    /out:StagingEngineConfig.dll `
    /reference:"<KSP>\KSP_x64_Data\Managed\mscorlib.dll" `
    /reference:"<KSP>\KSP_x64_Data\Managed\Assembly-CSharp.dll" `
    /reference:"<KSP>\KSP_x64_Data\Managed\UnityEngine.CoreModule.dll" `
    ... ShipEngineOp\*.cs
```

两点注意：

1. 编译产物缺失 **Win32 文件版本资源** 时，KSP 插件加载器会在 `AssemblyLoader.LoadPluginInfo` 里抛 `ArgumentNullException`，表现为卡加载。标准 csproj 构建会自动生成，手工 `csc` 需自行补版本资源。
2. `AssemblyInfo.cs` 里的 `TargetFramework` 标识建议保留，缺失时同样可能影响插件识别。

## 已知限制

- 计算假设同种燃料的燃料箱湿重/干重比一致；用变比例油箱时结果会有偏差。
- 未适配的模组燃料类型（尤其是 RealFuels 的部分燃料）湿干比会显示为 1，且不出现在图表里。
- 多模式发动机（如 RAPIER）只按第一个工作模式计算。
- 比冲随条件连续变化的发动机不受支持。
- 固体燃料发动机不参与曲线与自动选择。

## 版本

当前发布版 [v2.2.2](https://github.com/QUNIXNG/ShipEngineOp/releases/tag/v2.2.2)，程序集版本为 `2.2.2.0`。

## 许可与来源

上游：[BComFly/ShipEngineOp](https://github.com/BComFly/ShipEngineOp)（2.0.2）。CKAN 元数据把本模组标注为 MIT，但上游仓库内并未附带 LICENSE 文件；如需再分发或商用，建议先向原作者确认条款。

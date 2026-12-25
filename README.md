# Skin Adapter for Hachimi · 基米包皮肤适配器

Windows x64 第三方工具，当前版本 v0.3.1-alpha。直接安装仅支持已验证的基米包 2.8.2 preview 8 组件。首次使用前需在基米包设置中选好游戏目录。源码使用 MIT 许可，不含任何游戏文件、皮肤或授权数据。

## 快速开始

1. 安装 [.NET 8 Desktop Runtime x64](https://dotnet.microsoft.com/download/dotnet/8.0)，完整解压发布包。将工具文件夹放在与「黑夜君临」同级的位置，启动 SkinAdapter.exe。放在其他地方时可以点「更换目录」选择包含 Launcher 的文件夹。
2. 同级的「自制皮肤」会自动扫描。每个直接子目录或 ZIP 放一套。也能拖入文件或目录，临时拖入的外部路径只在本次会话保留。左栏为已安装皮肤，右栏为待安装的本地来源。点击详细信息可查看编号、类型和检查结果。
3. 完全退出游戏和基米包。选中一套本地来源，点击「安装所选」，核对文件清单后确认。重新开启基米包，进入游戏内自制衣柜。无需手动导出、导入或执行包内脚本。
4. 停用前请在游戏里换下皮肤并退出游戏和启动器。取消勾选会将模型和登记暂存至 Data/SkinAdapterDisabled。不要删除该目录。骨架和语音保留。停用期间请通过本工具安装，原启动器无法识别预留槽位。若槽位冲突则不会强制覆盖。重新勾选可恢复。「修复已装」批量检查已登记的附加配置。启动器升级后，若原生导入组件校验不匹配，直接安装会停止。仅外观包不提供额外骨架。槽位已满时，请使用修复已装检查现有配置。
5. 写入前备份到含 Launcher 的目录下的 SkinAdapterBackups。还原前先在游戏中换下皮肤并切回原声，退出后点「还原上次」。登记、版本或文件已变化会停止。还原也会产生一次备份，再点一次将撤销上一次还原。以前的 Python 工具备份不共用。

## 支持范围

| 来源 | 已验证范围 |
|---|---|
| 枫糖 R3 | 核对清单和已登记的 8 个文件，生成槽位骨架、表情和语音。隔离环境下六项输出与已验证安装的 SHA256 一致 |
| 灰姑娘 2.0 描边版 | 支持双层 ZIP。实验性骨架绑定，要求外观名包含“灰姑娘”、源编号 7154 且只有一条对应登记。仅用模拟登记测试，无法确认模型与骨架来自同一作者版本，务必核对 |
| 米浴、橘雪莉、Astra 昔念、深渊监视者 | 识别和导出模型。米浴存在玩家反馈的肢体异常，工具不重做蒙皮 |

安装时调用基米包 SkinService 在独立临时目录转换纯模型包，并将新增部件、登记表和附加配置一起备份写入。不导入额外材质、face.glb 或其他非模型内容。文件检查无法验证游戏内动作。仅使用可信基米包及皮肤，更新时不要写入。旧有登记不会被替换。

## 开发与集成

原启动器维护者可先阅读 [集成说明与测试边界](INTEGRATION.md)。

独立安装使用 NativeImport.Prepare(plan, package) 创建包含登记和模型的写入计划。下方 Adapter.Prepare 适用于宿主已经完成模型导入的场景。原生接口未经作者承诺稳定。版本变动需要重新验证。

- 推荐用 .NET 8 SDK 执行 `dotnet build src/Desktop/SkinAdapter.csproj -c Release`。需要自包含版可用 `dotnet publish src/Desktop/SkinAdapter.csproj -c Release -r win-x64 --self-contained true`。
- 本地发布包使用 Windows 自带的 .NET Framework C# 编译器和 .NET 8 桌面运行库。PowerShell 下运行 `./build.ps1` 可复现此构建，输出在 bin。用 `./test.ps1` 测试备份、冲突、回滚及路径限制，可附加多套本地样本路径，测试模型导出前后内容一致。
- 命令行只读检查示例为 `dotnet SkinAdapter.dll check "D:\基米包" "D:\示例.zip"`。
- 集成方引用 src/Core/SkinAdapter.Core.csproj。先调用 Package.Inspect(path) 解析，可用 ExportModels(path) 生成只含模型的 ZIP。启动器自行完成登记后，构造 Plan(dataRoot)，调用 Adapter.Prepare(plan, package)，展示返回信息及 plan.Changes。用户确认并退出游戏和启动器后调用 plan.Commit()。恢复用新的 Plan 调用 RestoreLast() 生成计划。检查失败后丢弃整个计划。当前 Commit 带启动器进程检查，嵌入式调用需要协调宿主退出和写入时机。
- 核心接口属于实验版本。请只提交源码、许可和脱敏报告，避免提交本地资源或备份。

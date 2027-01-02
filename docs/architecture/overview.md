# 系统架构总览

本项目是 3DS《New Love Plus+》的 Unity 移动端开源重实现：
- **引擎与渲染**：Unity `2022.3.62f3c1` + **Built-in Render Pipeline**（Gamma 色彩空间，自定义 PICA200 TEV / 光照 LUT / `CameraEvent` CommandBuffer 管线）+ 定制帧预算补丁版 `com.unity.cloud.gltfast` (`6.1.0`)。
- **目标平台**：主平台为 **Android 竖屏（ARM64 / IL2CPP）**；**iOS** 共用全部 C# 游戏与表现逻辑，通过独立平台桥接与静态音频插件适配。
- **零原版版权素材入仓**：代码仓库仅保存原创源码、着色器、配置模板与零版权解包配方。运行时所需的模型、贴图、音频与剧本数据，均由用户在本地使用自备合法 3DS 镜像，通过离线资源构建器重建为 `.lpk` 资源包后导入设备。

---

## 1. 整体架构全景

```mermaid
flowchart TB
    subgraph Builder["离线资源重建与分发（玩家 / 开发者电脑，无需 Unity）"]
        ROM["用户自备已解密 3DS 镜像\n(.cci / .3ds / .cia + 可选汉化补丁)"]
        RECIPE["零版权重建配方与引擎\ntools/resource_builder + LovePlusRomRebuild\n(tools/data/rom_direct_recipe.json.gz)"]
        ROMSTORE["rom/ 原版直读分片库\n(rom-index.json + packs/*.lpar\nimages/all + audio/voice + scenarios + models)"]
        EXTRA["extra/ 可选高清与字体覆盖包\n(extra.lpk 或散文件目录)"]
        LPK["LovePlus-resources-{version}.lpk\n(完整单包 + SHA-256 清单)"]
        ROM --> RECIPE
        RECIPE --> ROMSTORE
        ROMSTORE --> LPK
        EXTRA -. "可选合并或独立导入" .-> LPK
    end

    subgraph App["移动端 Unity 应用 (Android ARM64 / iOS)"]
        subgraph Host["应用宿主与单屏表现层 (Assets/LovePlusDemo)"]
            BOOT["LovePlusDemoBootstrap*\n主场景编排 / 19 种模式切换 / 启动序列"]
            PRES["表现控制器\n标题 / CDB 相机 / 背景与天气 / 对话 / 摄影预览"]
            UI["公共 UI 组件与高清覆盖\nLovePlusHighDefinitionUi / 设置 / 调试诊断"]
        end

        subgraph Runtime["引擎运行时与核心逻辑 (Assets/LovePlusRuntime)"]
            VM["脚本虚拟机与演出 Sink\nScenarioRuntime / NativeCommandRegistry\nPresentation · Screen · Audio · Touch · Voice"]
            STORY["StoryMode 状态机\n朋友 · 恋人(RTC) · 约会 · 旅行 · 亲密互动\n邮件 · 摄影 · 日历 · 商店 · 图库与回想"]
            MODEL["3D 装配、材质与原版物理\nglTFast 6.1.0 + LovePlusNativeBoneMatrices\nLovePlusNativeMaterialState + Verlet 物理"]
            RES["LovePlusResources 分层资源加载器\nLooseExtra → (可选 Bundle) → RomDirect → Bootstrap"]
            PERSIST["持久化与 3DS 迁移\n6 槽 JSON 存档 / 异步相册 / 只读 3DS 导入器"]
        end

        subgraph Native["原生插件与平台桥接 (runtime/ & Assets/Plugins)"]
            VORBIS["libloveplus_vorbis (C)\n有界内存流式 Ogg Vorbis 语音/音频解码"]
            ASR["libloveplus_asr (C++17)\nwhisper.cpp 离线双语语音识别"]
            ANIM["libloveplus_anim (C++17)\n平台无关 MOT / BONE / MANM 批量求值核心"]
            BRIDGE["平台桥接\nAndroid Java / iOS ObjC++\n系统文件选择器、本地通知与相册导出"]
        end

        BOOT --> PRES
        BOOT --> UI
        PRES --> VM
        PRES --> MODEL
        BOOT --> STORY
        VM --> STORY
        STORY --> PERSIST
        PRES --> RES
        VM --> RES
        MODEL --> RES
        MODEL --> ANIM
        VM --> VORBIS
        VM --> ASR
        BOOT --> BRIDGE
        PERSIST --> BRIDGE
    end

    LPK -- "导入校验并解压至应用私有目录" --> RES
    EXTRA -. "开发机增量同步或独立叠加" .-> RES
```

---

## 2. 分层资源架构与零 Bundle 直读加载

项目已从早期强依赖 Unity AssetBundles 的模式，演进为 **零 AssetBundle 原版直读（`rom/`）+ 散文件高清覆盖（`extra/`）** 架构，玩家重建资源与制作高清重绘均不再依赖 Unity 编辑器。

### 2.1 资源版权三区划分

由 [`tools/LovePlusRomDirectPack.py`](../../tools/LovePlusRomDirectPack.py) 明确划定：

| 分区 | 内容 | 分发位置 |
| --- | --- | --- |
| **`green-zone`** | 原创着色器、绿区 UI 组件、SIL OFL 1.1 开源字体、配置契约 | 随仓库与 APK/IPA 内置 |
| **`optional-hd`** | 可选高清重绘背景、事件 CG、高清 UI 贴图与目录 | 放入 `extra/` 或独立 `extra.lpk`（缺失时自动回退 ROM 原图） |
| **`rom-original`** | 原版 3DS 贴图、语音/BGM/SE、3D 模型、剧本与原生查表 | 全部在用户本地由自备 ROM 重建至 `rom/` |

### 2.2 资源契约与 `.lpk` 版本解耦

资源契约定义在 `unity-assets/bootstrap/LovePlusDemo/Runtime/resource_contract.json`（当前 `schema: "loveplus-resource-contract-v1"`，`resourceVersion: "1.1.0"`，`minimumResourceVersion: "1.0.0"`）：
- 资源构建器与客户端共享同一版本区间契约，产出全量包 `LovePlus-resources-{version}.lpk`（支持以已有 `.lpk` 为底包流式升级合成新版 `.lpk`）、标准无清单 `rom/`+`extra/` 覆盖 `.zip`（含汉化补丁转换 `.zip` 与 `rom/rom-index.patch.json` 局部 `.lpar` 分片替换清单）、增量补丁包（`group: "patch"`）与可选高清扩展包 `extra.lpk`。
- 启动门控按 `[minimumResourceVersion, resourceVersion]` 校验，允许已装 `v1.0.0` 资源直接进入标题页，再通过 **「数据管理 → 资源更新 / 覆盖导入」** 调用 `LovePlusOfflineContent.ApplyPatch` 原地事务合并新增/覆盖文件、按分片组更新 `rom/rom-index.json`、动态更新本地 `rom/catalog.json` 并清空派生脚本二进制缓存 `loveplus-sbinir-v1`（异常时自动全量回滚），或直接重导新版完整 `.lpk` 并在激活成功后自动清理未使用的旧版本资源目录。
- 仅修改 C# 代码而不改变资源提取结构时，契约版本保持不变，升级 APK/IPA 无需重新重建或导入资源包。

### 2.3 运行时统一寻址顺序（`LovePlusResources`）

所有运行时资源一律通过 [`LovePlusResources`](../../Assets/LovePlusRuntime/Runtime/LovePlusResources.cs) 按逻辑 ID 读取，严禁硬编码开发机路径或将大批量资源塞入 `Assets/Resources/`：

```mermaid
flowchart LR
    REQ["逻辑资源 ID\n如 LovePlusDemo/UI/..."] --> L1["1. LovePlusLooseExtraStore\n&lt;contentRoot&gt;/extra/ & other/\n零 Bundle 散文件高清覆盖与字体"]
    L1 -- "未命中" --> L2["2. 可选 AssetBundle 索引\nextra/unity-index.json\n非首屏包支持后台延迟挂载"]
    L2 -- "未命中" --> L3["3. LovePlusRomDirectStore\nrom/rom-index.json + rom/packs/*.lpar\n(带容量上限 LRU 缓存)"]
    L3 -- "未命中" --> L4["4. 内置 Resources / Editor\n仅绿区着色器、开源字体与引导资源"]
```

- **`LovePlusRomDirectStore`**（[`LovePlusRomDirectStore.cs`](../../Assets/LovePlusRuntime/Runtime/LovePlusRomDirectStore.cs)）：直接按偏移读取 `rom/packs/*.lpar`（支持未压缩与 `deflate`），内置纹理（`48 MiB` / `256` 项）、原始字节（`16 MiB`）、音频与文本 LRU 缓存，并在主菜单进入后通过 `MountDeferredResourcesInBackground()` 在空闲帧渐进预热模型与延迟包。
- **`LovePlusLooseExtraStore`**（[`LovePlusLooseExtraStore.cs`](../../Assets/LovePlusRuntime/Runtime/LovePlusLooseExtraStore.cs)）：扫描 `<contentRoot>/extra/` 与 `other/` 中的 `.png`/`.jpg`/`.json`/`.ttf`/`.otf`/`.ttc`，按规则映射到逻辑资源 ID（如 `extra/HighDefinition/Backgrounds/...`、`extra/HighDefinition/UI/...`），实现即放即用的高清覆盖。
- **专用大库直读**：`rom/images/patch-overlay/` 与 `rom/images/all/image-*.lpar`（外置汉化 UI 贴图覆盖层优先于全量解包图库，供物品图标、名片台纸/贴纸、配角头像窗与汉化补丁 `CESA_240X400.png` 校验按偏移直读）、`rom/audio/voice/voice-*.lpar`（9 万余条 Vorbis 语音分片库）、`rom/scenarios/`（剧本包）、`rom/models/`（GLB 角色/道具/场景模型）、`rom/performance/`（LPAP 动画与口型包）、可选 `<contentRoot>/movies/`（离线转码的 `CD/DVD` `.mp4` 收藏影片）以及 **`LovePlusRomRawTailStore`**（`rom/raw-archive/raw-tail-*.lpar`，按需惰性挂载 100% 原始兜底 `.bclyt` / `.bclan` / `.sealdat` 贴纸表 / 旧版 `.sbin2` / 词典与 `img.bin` 数据表，冷启动零额外内存占用）。

---

## 3. 应用宿主与表现层（`Assets/LovePlusDemo/`）

> 历史命名提示：`Assets/LovePlusDemo/` 沿用自早期原型名称，实际承载完整的单屏竖屏游戏宿主、全部玩法界面与表现控制器（约 479 个运行时脚本 + 462 个编辑器测试与构建脚本）。

### 3.1 主场景与核心编排
- **主场景**：`Assets/LovePlusDemo/Scenes/LovePlusDemo.unity`（已纳入版本控制）。
- **主控拆分（`LovePlusDemoBootstrap*.cs`）**：按功能拆分为多个 partial 文件，统一协调 19 种运行模式（`DemoPlayMode`：开场、主线、日程、行动后演出、朋友/恋人电话、商店、问答、约会、叫约、旅行、过夜/回想、爱相随模式 `LplusHome`、跳过日程、剧本回放与故障恢复等）。
- **启动序列（`LovePlusStartupSequenceController`）**：
  - 依次展示 `KONAMI_CI_240X400` → `ProductionLogo_240X320` → **汉化补丁致谢页（仅当 ROM 侧 `Package_00089/CESA_240X400.png` 经 SHA-256 与像素校验确认被汉化补丁替换时展示，日版原版自动跳过；同时支持 `extra/HighDefinition/UI/Startup/CESA_240X400.png` 高清覆盖并自动裁切 3DS 2 的幂留边）** → 原始 8 帧心形加载动画 → 标题页。
  - 在移动端冷启动期间并行执行资源包挂载与内容预热，遮蔽初始化等待。

### 3.2 专项表现控制器
| 模块 | 核心脚本 | 职责说明 |
| --- | --- | --- |
| **标题与主菜单** | `LovePlusTitlePresentationController*.cs`、`LovePlusTitleGirlPlayback.cs`、`LovePlusTitleBackgroundExtension.cs` | 还原原版标题 3D 角色动画、无缝循环 BGM 与语音压低（ducking）、BCLAN 菜单动效及竖屏背景延展 |
| **相机与景别适配** | `LovePlusCameraPresentationController*.cs` | 执行原版 CDB 镜头预设、多角色轴向偏移、过场插值及 3DS 到手机竖屏的 FOV / 有效物距换算 |
| **背景与天气风场** | `LovePlusBackgroundPresentationController.cs`、`LovePlusDynamicBackgroundPresentationController.cs` | 静态背景与外扩高清竖屏背景自适应取景、移动/多图层动态背景、雨雪天气粒子与风场加速度输出 |
| **对话与全屏过渡** | `LovePlusDialoguePresenter.cs`、`LovePlusDialogueWindowCollapseController.cs` | 原版对话框排版、打字机、语音同步自动推进、折叠栏与选项布局；配合 `UnityScenarioScreenSink` 实现覆盖顶栏/底栏的全屏黑/白屏过渡及黑屏独白层级切换 |
| **事件 CG 与道具** | `LovePlusEventSpritePresentationController.cs`、`LovePlusEventBackgroundSpritePresentationController.cs`、`LovePlusItemSpritePresenter.cs` | 2D 事件立绘/CG、背景叠加图、手持/桌面 3D 与 2D 道具展示 |
| **相机取景与拍照** | `LovePlusDemoBootstrap.StoryPhotography*.cs`、`LoverPhotography*.cs`、`PhotographyCapture.cs`、`LovePlusPhotographyPreview.cs` | 日常相机与景点摄影、陀螺仪微动、scene9 深度/模板/描边通道、快门闪光反馈、GPU 轻量缩略图降采样及异步后台 PNG 编码保存 |
| **外围模式与影音剧场** | `LovePlusDokodemoDateUi.cs`、`LovePlusMeishiUi.cs`、`LovePlusMediaVideoPlayerUi.cs` | `どこでもデート`（实景/剪影取景、前景遮罩画笔与 `BeforeImageEffects` 景深合成约会）、`通信 -> 名刺`（155+ 台纸/闪卡、`.sealdat` 贴纸拖拽与 200 张名片夹）、收藏 `CD/DVD` 全屏 `VideoPlayer` 与原声放映厅 |
| **公共 UI 与设置** | `LovePlusHighDefinitionUi*.cs`、`LovePlusTexturedButton.cs`、`LovePlusStandardButton.cs`、`LovePlusGameSettingsOverlay*.cs`、`LovePlusSafeArea.cs`、`LovePlusFonts.cs`、`LovePlusDiagnosticLogBuffer.cs`、`LovePlusDiagnosticLogger.cs`、`LovePlusDiagnosticArchiveExporter.cs` | 安全区适配、通用按钮/弹窗/列表组件（见 [`docs/guide/ui-components.md`](../guide/ui-components.md)）、音量/画质/语音吹气/字体/已知问题设置浮层、20 MB 双池滚动持久化诊断飞行记录仪与异步 `.zip` 日志导出、高清 UI 动态替换 |

---

## 4. 引擎运行时与核心逻辑（`Assets/LovePlusRuntime/`）

`Assets/LovePlusRuntime/Runtime/` 包含约 1,099 个运行时脚本（其中 `Runtime/StoryMode/` 约 837 个），按四大核心能力组织：

### 4.1 脚本虚拟机与演出 Sink
- **虚拟机与指令注册**：`ScenarioRuntime` + `NativeCommandRegistry` + `LovePlusNativeCommands` 负责按原版字节码语义执行从 `SBIN2` / `DBIN2` 转换得到的 Scenario IR 与 SceneData（含二进制缓存 `loveplus-sbinir-v1` 及对话前瞻预加载）。
- **异步等待模型**：完整实现原版 `AllWait` 与注册式异步票据（语音、动作、镜头、淡入淡出、触摸、计时器、点餐、摄影等），严格区分挂起态与脚本恢复点。
- **五大演出 Sink**：
  - `UnityScenarioPresentationSink`：对白、选项、动作指令与强制自动推进派发
  - `UnityScenarioScreenSink`：全屏黑/白屏淡入淡出（含资源就绪等待门控与层级动态调整 `PlaceBefore`）、子菜单栈（`SubMenuMasks`）与迷你梦境白屏
  - `UnityScenarioAudioSink` & `UnityScenarioVoicePlayback`：BGM、SE、环境音与语音独立声道增益/限幅播放
  - `UnityScenarioTouchSink`：剧情触摸热区与指示图标等待

### 4.2 StoryMode 玩法状态机（`Runtime/StoryMode/`）
严格依据 `code.bin` 逆向结果还原原版状态流转与标志位：
- **朋友模式（`LovePlusFriend*`）**：日常行程规划、四维属性与学习/社团/打工结算、事件触发、告白分支、朋友邮件与电话。
- **恋人模式（`LovePlusLover*`）**：实时时钟（RTC）同步与时段推进、房间主界面（Myroom）、普通/叫约/额外约会、热海/日光鬼怒川等旅行流程、过夜与梦境回放、新/旧版亲密触摸与亲吻（`LovePlusRenewal*` / `LovePlusLegacySkinship*`）、爱相随模式（`Lplus`）、点餐与烹饪、问答小游戏、邮件与写真邮件、年度/月度日历、商店与背包、日常与景点摄影（`LovePlusPhotographySession`）。
- **图库与回想**：事件图库、旅行回想、梦境图库、特殊图库与胶囊职员表回放。

### 4.3 3D 角色装配、材质动画与原版物理
- **模块化角色装配**：通过 `LovePlusExternalModelCommandSession` 与 `LovePlusOriginalFashionState` / `LovePlusVisibleFashion` 按原版服装、发型、发色、晒黑度与饰品规则动态组装 GLB 部件；借助 `Packages/com.unity.cloud.gltfast/` 定制补丁按帧预算分片解析动画通道，避免切装卡顿。
- **原生骨骼与材质求值**：
  - `LovePlusNativeBoneMatrices` & `LovePlusNativeAnimationBridge`：以仿射矩阵双 TRS 分解还原原版骨骼非均匀缩放/旋转语义，支持头发成长偏移（`ApplyHairGrowth`）、`LovePlusControllerSkinMesh` / `LovePlusNativeVertexSkin` PICA 四元数插值拓扑模板共享缓存，以及 `libloveplus_anim` 原生 C++17 批量采样（自动托管回退）。
  - `LovePlusNativeMaterialState`：按原版材质槽位驱动自定义 Built-in Render Pipeline `CGPROGRAM` 角色着色器（`CharacterUnlit*` / `CharacterUnlitPhotographyDepth`）、面部表情贴图切换、MANM 材质动画、口型与眨眼/视线控制。
- **原版 Verlet 发丝与衣物物理**：
  - `LovePlusNativePhysicsController` & `LovePlusNativePhysicsSolver`：读取 `NativePhysics.json` 中的骨骼链、弹簧、阻尼、球体/胶囊体碰撞体与场景风场；内置切后台/失焦/超时帧原地动量冻结与步长钳制（`OnApplicationPause` / `OnApplicationFocus` / 超时帧保持已收敛平衡姿态并清零动量，仅在锚点大跨度瞬移时回退完整重置）及慢帧回快帧的 Verlet 时间比速度缩放，防止移动端（尤其 iOS 焦点恢复阶段）切回前台时头发与裙摆拍回绑定姿态再自由落体抖动。

### 4.4 存档、异步相册与 3DS 迁移
- **6 槽位 JSON 存档**：`LovePlusJsonSaveStore` 统一管理 6 个故事档位（`save01..save06`）与设置档，保存原子化。
- **高并发安全异步相册**：`LovePlusPhotoAlbum` 采用单张照片独立目录 + `.pending-<guid>` 原子重命名发布机制；支持 `EnqueueSave` 将 Alpha 修正、PNG 编码与 `fsync` 落盘完全移至后台线程，并通过 `WaitPendingSaves()` 在 `Read()` / `CountEntries()` / `Delete()` 以及 `OnApplicationPause` / `OnApplicationQuit` 自动建立读写屏障，确保零丢图、零竞态。
- **3DS 原版存档导入与前作引继**：全程只读解析原版《New Love Plus+》3DS Save 与 ExtData（含相册、彩信、日记、自制约会路线 `LP_NET_*DATEEDIT` 与名片夹 `LP_NET_*CARD`），同时支持识别前作《NEW LovePlus》（`CTR-P-ALPJ`）存档并发放全套继承特典（`LovePlusPredecessorSaveTransfer`），仅导入至空闲槽位并按槽隔离存放（`<slot>.3ds`）。详见 [`docs/architecture/original-3ds-save-format.md`](original-3ds-save-format.md)。

---

## 5. 原生插件、第三方包与平台桥接

| 位置 | 语言 / 依赖 | 作用 |
| --- | --- | --- |
| [`runtime/audio/`](../../runtime/audio/README.md) → `Assets/Plugins/{Android,iOS,macOS}/libloveplus_vorbis.*` | C + 静态链接 `libogg` / `libvorbisfile` | 有界内存流式解码打包后的 Ogg Vorbis 语音与音频（Android ARM64 对齐 16 KiB ELF 页，iOS 静态库 `__Internal` 链接），由 `python3 -m tools.LovePlusBuildVorbis` 构建 |
| [`runtime/asr/`](../../runtime/asr/README.md) → `Assets/Plugins/{Android,iOS,macOS}/libloveplus_asr.*` | C++17 + 静态链接 `whisper.cpp` / `ggml` | 本地离线双语（中文 / 日语）语音转写插件，配合闭合词表音素模糊匹配与原版 3DS 16 ms 麦克风吹气幅值服务，由 `python3 -m tools.LovePlusBuildAsr` 构建 |
| [`runtime/native/`](../../runtime/native/README.md) → `Assets/Plugins/{Android,iOS,macOS}/libloveplus_anim.*` | 零依赖 C++17（C ABI `loveplus_anim`） | 平台无关 `BONE` / `MOT` / `MANM` 曲线批量求值、全局骨骼别名映射与分层混合核心库（由 `LovePlusNativeAnimationBridge` 绑定并带托管 C# 回退，`python3 -m tools.LovePlusBuildNativeAnim` 构建并自动运行 `ctest`） |
| `Assets/Plugins/Android/` | Java (`ContentPicker.java`, `LocalSavePicker.java`, `PhotoGallery.java`, `DiagnosticExitBridge.java`) | Android SAF 文件选择导入 `.lpk`/存档、导出存档与诊断日志 `.zip`、通过 MediaStore 导出游戏照片至系统相册，以及 Android 11+ `ApplicationExitInfo` 历史崩溃/ANR/OOM 退出原因采集 |
| `Assets/Plugins/iOS/` | Objective-C++ (`LovePlusContentPicker.mm`, `LovePlusPhotoGallery.mm`) | iOS `UIDocumentPicker` 导入资源包/存档及导出照片至系统相册 |
| `Packages/com.unity.cloud.gltfast/` | C# (`6.1.0` 本地嵌入式定制包) | 针对大批量角色动画通道增加了帧预算检查点与首帧时间锚定补丁（详见包内 [`LOVEPLUS_PATCHES.md`](../../Packages/com.unity.cloud.gltfast/LOVEPLUS_PATCHES.md)，不可当作缓存删除） |

---

## 6. 离线重建、发行与逆向工具链（`tools/`）

仓库 `tools/` 目录（约 140 个 Python 脚本及子工具）覆盖玩家离线重建、开发者构建发布与原版数据逆向分析三类工作流：

### 6.1 玩家端图形化构建器与纯 Python 重建引擎
- **跨平台桌面构建器（[`tools/resource_builder/`](../../tools/resource_builder/README.md)）**：面向普通玩家的 macOS / Windows 图形化五步向导（可打包为免环境 `.dmg` / `.zip`），内置同源 Siren14 + Vorbis FFmpeg，开启 `deterministic_cross_platform=True` 保证双平台产物一致，支持多级断点续传。
- **纯 Python ROM 直出管线（零 Unity / 零 `ctrtool` / 零 Ohana3DS / 零 Unicorn）**：
  - `LovePlusRomImage.py`：直接读取已解密 `.cci` / `.3ds` / `.cia` 与 LayeredFS 汉化补丁（同时支持日版 ROM + 补丁与预汉化 ROM，自动处理 `img.bin` 包偏移）。
  - `LovePlusRomRebuild.py` + `LovePlusRomDirectRecipe.py`（依据零版权配方 `tools/data/rom_direct_recipe.json.gz`）：分 6 组完成语音转码、BGM/随机音效合成、剧本与口型重建、3D 模型与动画重建、背景旋转摆正/CG 裁切/UI 解码以及 `rom/packs/*.lpar` 分片打包。
  - `LovePlusPlayerPack.py`：生成并校验单包 `LovePlus-resources-{version}.lpk` 与独立 `extra.lpk`。

### 6.2 开发者构建、同步与辅助工具
- **构建与真机同步**：`LovePlusOfflineRelease.py`（资源组织、APK/Bundle 编排）、`LovePlusResourceSync.py`（基于 SHA-256 的真机增量同步与原子切换）、`LovePlusDevPipeline.py`（带锁的版本递增与真机交付流水线）、`LovePlusBuildVorbis.py`（编译全平台原生音频插件）、`LovePlusBuildAsr.py`（编译全平台离线语音识别原生插件）、`LovePlusBuildNativeAnim.py`（编译全平台原生 C++17 动画求值插件 `libloveplus_anim`）、`LovePlusMoflexTranscode.py`（离线将 3DS `.moflex` 收藏影片转码为 `.mp4` 并生成 `movies/index.json`）。
- **原版格式解析与离线重建组件**：`LovePlus3dsTextures.py`、`LovePlusBcsarExtractor.py`、`LovePlusNlpModelParser.py`、`LovePlusMotParser.py`、`LovePlusManmParser.py`、`LovePlusAnimationCatalog.py`、`LovePlusAnimationPack.py`、`LovePlusGltfExporter.py`、`LovePlusModelCatalog.py`、`LovePlusCharacterAssembler.py`、`SirenVoiceBatchExtractor.py`、`VoiceDialogueMapper.py`。
- **可视化审查工具**：[`tools/bclyt-preview/`](../../tools/bclyt-preview/README.md)（只读 `.bclyt` 原版界面布局预览）、`tools/redraw-studio/`（高清重绘规格与像素质检工具）。

---

## 7. 目录边界、合规红线与验证体系

### 7.1 仓库与本地工作区边界

| 路径 | Git 边界 | 职责 |
| --- | --- | --- |
| `Assets/`、`Packages/`、`ProjectSettings/`、`runtime/`、`tools/`、`tests/`、`docs/`、`licenses/` | 纳入版本控制（原生编译产物 `.so`/`.a`/`.dylib` 除外，仅保留 `.meta`） | 全部原创源码、定制包补丁、零版权配方、测试与文档 |
| `Builds/` | 忽略（**唯一**允许的本地构建与临时输出根目录） | `compiled/<platform>/`、`audio-native/`、`asr-native/`、`anim-native/`、`Release/`、`iOS/`、`PlayerDist/`、`tmp/`；严禁新建 `build/`，全目录必须可随时 `rm -rf` 重建 |
| `resource/`、`unity-assets/`、`extracted/`、`game/` | 本地素材目录（原版版权内容严格忽略） | 开发机本地重建资源、Unity 导入源、原版解包输入与镜像；操作前须核对 Git 边界，不可随意删除 |

### 7.2 合规与工程红线
1. **零原版素材入仓**：严禁提交任何 3DS ROM、`code.bin`、原版提取图像/音频/模型/剧本、商业字体、汉化补丁或高清重绘成品。
2. **零秘密与本机路径入仓**：严禁提交签名密钥（`.jks`/`.keystore`/`.p12`）、`.env` 及开发机绝对路径。
3. **第三方许可合规**：随应用或补充包分发的字体与库须核验与 MIT / SIL OFL 1.1 / Apache-2.0 / BSD 的兼容性，并登记于 [`licenses/THIRD_PARTY_LICENSES.txt`](../../licenses/THIRD_PARTY_LICENSES.txt)。

### 7.3 分级验证体系
项目严格区分四个验证级别，不可互相替代：
1. **Python 单元测试**：`tests/test_*.py`（45+ 个测试模块），覆盖仓库边界、离线打包、ROM 重建、音频解码、影片转码、资源构建器与各类逆向契约校验。
2. **原生 C++ 单元测试**：`runtime/native/tests/animation_runtime_test.cpp` 与 `animation_c_api_test.cpp`（通过 `ctest` / `LovePlusBuildNativeAnim` 运行）。
3. **Unity Batchmode 冒烟测试**：`Assets/LovePlusDemo/Editor/*SmokeTest.cs` 与 `Assets/LovePlusRuntime/Editor/*SmokeTest.cs`，在无界面或离屏渲染模式下验证启动序列、场景过渡、相机预设、剧本 VM、物理、摄影、相册、存档导入及各玩法 UI。
4. **真机 Release 验收**：默认构建 IL2CPP Release（`OptimizeSpeed` + Release C++）正式签名包并在真机核对安装包与存档哈希完整性。

---

## 8. 延伸文档

- **玩家与离线重建**：[玩家离线资源重建与安装指南](../guide/player-guide.md) · [玩家资源重建与迁移原理](../guide/player-resource-rebuild.md) · [离线发行与资源构建指南](../guide/offline-release-guide.md)
- **开发者与 UI 规范**：[开发者指南与 Git 边界](../guide/developer-guide.md) · [公共 UI 组件库](../guide/ui-components.md)
- **核心格式与参考文档**：[3DS 原版存档格式](original-3ds-save-format.md) · [SOB2 脚本指令参考](sob2info.md) · [文档总索引](../README.md)

# `tools/` 工具与脚本说明

本仓库的 `tools/` 目录收录全部离线资源重建、原生插件编译、真机增量同步、3DS 原版格式解析、逆向契约审计与高清重绘辅助工具。所有涉及原版 3DS 数据的脚本均遵循**零原版素材入仓**原则，仅在本地读取用户自备镜像或提取目录。

> 运行方式提示：绝大多数 Python 脚本推荐在仓库根目录以模块形式调用，例如 `python3 -m tools.<模块名> --help`。

---

## 一、独立子工具与数据目录

| 目录 | 定位与用途 | 详细文档 |
| --- | --- | --- |
| `tools/resource_builder/` | 面向玩家的跨平台（macOS / Windows）五步图形化离线资源构建器，内置同源 FFmpeg/Siren14 与断点续传，可直接打包免环境 `.dmg` / `.exe` | [resource_builder/README.md](../../tools/resource_builder/README.md) |
| `tools/redraw-studio/` | 零强制第三方依赖的开源 Node.js 高清重绘、网页对比审阅与规格校验工作台（2,649 条官方规格） | [Redraw Studio 使用指南](redraw-studio-guide.md) · [redraw-studio/README.md](../../tools/redraw-studio/README.md) |
| `tools/bclyt-preview/` | 只读原版 3DS `.bclyt` / `.bclan` 布局网页预览器（配合 `python3 -m tools.LovePlusBclytPreview --open`） | [bclyt-preview/README.md](../../tools/bclyt-preview/README.md) |
| `tools/original-ui-resources/` | 原版 UI 贴图与布局材质交叉索引检索工具（`build_catalog.py` / `serve_catalog.py`） | [original-ui-resources/README.md](../../tools/original-ui-resources/README.md) |
| `tools/data/` | 零版权结构化配方与索引元数据（如 `rom_direct_recipe.json.gz`、`gallery-thumbnail-crops.json`、`title_ui_native.json` 等，不含任何原版像素或文本） | — |

---

## 二、玩家资源重建与 `.lpk` 打包管线（零 Unity）

这套纯 Python 管线支撑 `tools/resource_builder` 与命令行离线重建，不依赖 Unity、`ctrtool`、Ohana3DS 或 Unicorn：

| 脚本 | 说明 |
| --- | --- |
| `tools/LovePlusRomImage.py` | 纯 Python 只读 3DS NCSD（`.cci` / `.3ds`）、CIA（`.cia`）及 LayeredFS 汉化补丁读取器，自动解析 `img.bin` 包表偏移 |
| `tools/LovePlusRomRebuild.py` | 端到端 6 组 ROM 直出重建引擎（语音、BGM/音效、剧本与口型、3D 模型与动画、背景/CG/UI 图库、直读分片包），支持断点续传与基线核对 |
| `tools/LovePlusRomDirectRecipe.py` | 零版权配方生成器（`tools/data/rom_direct_recipe.json.gz`）与玩家端直出执行器，重建 `rom/rom-index.json` 与 `rom/packs/*.lpar` |
| `tools/LovePlusRomRawTail.py` | 全量零遗漏 ROM 原始兜底归档器（`rom/raw-archive/`）、小游戏关卡/图块导出（`rom/ui/minigames/`）与外置汉化 UI 贴图覆盖层构建器（`rom/images/patch-overlay/`） |
| `tools/LovePlusRomDirectPack.py` | 划分三区版权边界（`green-zone` / `optional-hd` / `rom-original`）并打包原版直读 `.lpar` 分片 |
| `tools/LovePlusRomDerivedBuilders.py` | 直接从原始 3DS ROM 纯 Python 构建图库、梦境、邮件、问答、地图、材质与 UI 布局等派生 JSON 及动画 GLB |
| `tools/LovePlusPlayerResources.py` | 面向玩家与开发者的统一 CLI 入口（`--inspect-rom`、`--rebuild-rom`、`--reconcile-rom`） |
| `tools/LovePlusPlayerPack.py` | 基于标准库打包与校验完整 `LovePlus-resources-{version}.lpk` 及独立 `extra.lpk` |
| `tools/LovePlusPlayerDist.py` | 构建独立零 Unity/零 Unicorn 玩家工具分发包，或导出干净的 `extra/` 补充包 |
| `tools/LovePlusFullResourcePack.py` | 为大型资源目录生成确定性随机访问 `.lpar` 分片包及 `index.json` |
| `tools/LovePlusPackCompress.py` | 对 `model-assets.pack` 与 `loveplus_animations.lpap` 执行逐条 `deflate` 压缩 |

---

## 三、开发者构建、原生插件与真机同步

| 脚本 | 说明 |
| --- | --- |
| `tools/LovePlusBuildVorbis.py` | 拉取固定 SHA-256 版本的 `libogg` / `libvorbis` 源码，编译 macOS（Universal）、Android ARM64（16 KiB ELF 对齐）与 iOS ARM64 原生音频插件 `libloveplus_vorbis` |
| `tools/LovePlusBuildAsr.py` | 拉取固定 SHA-256 版本的 `whisper.cpp` 源码，编译 macOS（Universal）、Android ARM64（16 KiB ELF 对齐）与 iOS ARM64 离线语音识别插件 `libloveplus_asr`（支持可选下载量化 `.bin` 模型） |
| `tools/LovePlusBuildNativeAnim.py` | 编译 macOS（Universal）、Android ARM64、iOS ARM64 与 Windows x64 原生 C++17 骨骼/材质动画求值插件 `libloveplus_anim` 并执行 `ctest` C ABI 自检 |
| `tools/LovePlusOfflineRelease.py` | 组织 Unity 导入符号链接（`organize`）、编排 Android/iOS 构建、打包归档及调用真机增量同步 |
| `tools/LovePlusResourceSync.py` | 基于 SHA-256 的 Android 真机资源增量同步（设备侧克隆不变文件 + 仅推差异 + 全量校验 + 原子切换），保留旧版本与玩家存档 |
| `tools/LovePlusDevPipeline.py` | 面向多 Git worktree 的串行 Android 构建、版本码分配、正式签名与带锁真机交付流水线 |
| `tools/LovePlusWorktree.py` | 基于 APFS 写时复制（CoW，跳过 `Library/Bee`）秒级创建（`create`）或就地热挂载（`prepare`）隔离 Git worktree，自动软链本地素材并复用 `Library/` 缓存 |
| `tools/LovePlusFastCheck.py` | 直接调用 Unity 内置 Roslyn `csc` 按 `.asmdef` 拓扑依赖在 1～2 秒内完成零 Unity 启动开销的 C# 编译快检（支持无 `Library/` 的裸 worktree 自动借用主工作树引用） |
| `tools/LovePlusOriginalQuery.py` | 基于 `Builds/tmp/original-index.sqlite` 毫秒级检索本地 `code.bin` 预反编译 C 函数、调用图/交叉引用、`sleep_refine`/`condition_database` 条件树、64 位剧本 Token、`.sbin2` 对象及 C# 双向地址映射 |
| `tools/LovePlusAssetPaths.py` | 规范化开发源目录 `unity-assets/` 与交付目录 `resource/` 之间的路径映射 |
| `tools/LovePlusResourcePaths.py` | 在历史证据与新目录布局之间解析搬迁后的源文件路径 |
| `tools/LovePlusResourceStage.py` | 基于指纹缓存的资源暂存复制工具（避免硬链接与漏同步） |
| `tools/LovePlusExternalContent.py` | 外部内容目录扫描、包清单解析与文件哈希计算公共模块 |

---

## 四、3DS 原版格式解析、音视频转码与模型/动画导出

### 图像、布局与剧本格式
| 脚本 | 说明 |
| --- | --- |
| `tools/LovePlus3dsTextures.py` | 纯 Python + NumPy 的 3DS PICA200 贴图解码器（`.bclim` / `.texi` / `.l2mgtex` → PNG） |
| `tools/BclanBatchExtractor.py` | 解码 3DS `BCLAN` 界面布局动画为可读 JSON |
| `tools/LovePlusBclytPreview.py` | 启动只读 `.bclyt` 原版界面布局本地预览服务（不写入或修改任何素材） |
| `tools/LovePlusDbin2.py` | 读取原版 `DBIN2` / `SDL2` 文本容器，严格保留 UTF-8 字节一致性 |
| `tools/LovePlusSceneData.py` | 将提取的 `DBIN2` XML 编译为随机访问 `SceneData v1` 分包 |
| `tools/LovePlusScriptDisassembler.py` | 反汇编原版 `SBIN2` 容器与 `SOB2` 剧情字节码 |

### 3D 模型与骨骼/材质动画
| 脚本 | 说明 |
| --- | --- |
| `tools/LovePlusNlpModelParser.py` | 纯 Python 原生模型转换器（`.mdl` / `.smes` / `.smat` / `.bone` / `.texi` → glTF 2.0 `.glb`） |
| `tools/LovePlusMotParser.py` | 解析原版 `MOT` 骨骼动画与 `BONE` 骨架文件，提供 Hermite 曲线求值与结构校验 |
| `tools/LovePlusManmParser.py` | 解析原版 `MANM` 材质参数动画目标、轨道与 Hermite 关键帧 |
| `tools/LovePlusAnimationCatalog.py` | 对提取的骨骼动画资源进行分层、角色归属、骨架拓扑与兼容性索引 |
| `tools/LovePlusAnimationPack.py` | 构建并校验紧凑型随机访问 `LPAP` 动画包及三角色分层清单 |
| `tools/LovePlusGltfExporter.py` | 将 `DAE` + `BONE` + 多 `MOT`（含骨骼别名与逐材质 Alpha）导出为 glTF 2.0 `.glb` |
| `tools/LovePlusModelCatalog.py` | 分类整理全部 2,971 组模型的角色/部件归属、骨架签名与装配元数据 |
| `tools/LovePlusCharacterAssembler.py` | 按兼容骨架合并多部件模型、隔离材质命名空间、绑定多动画并输出角色清单 |

### 语音、BGM 与音效管线
| 脚本 | 说明 |
| --- | --- |
| `tools/LovePlusBcsarExtractor.py` | 纯 Python 3DS `BCSAR` / `CBNK` / `CWAR` / `CWAV` 解包器与 SoundFont 2（`.sf2`）构建器 |
| `tools/LovePlusSoundFont.py` | 读取 SoundFont 2 预设、乐器与采样映射关系 |
| `tools/LovePlusAudioSequence.py` | 解析 `BCSAR` 序列绑定与 `BCSEQ` 指令流 |
| `tools/LovePlusAudioStream.py` | 解析 `BCSTM` 循环点元数据并渲染移动端流式音轨 |
| `tools/LovePlusAudioRender.py` | 构建与渲染可移植 `BCSEQ` 音频语料 |
| `tools/LovePlusRandomAudio.py` | 生成运行时随机音效契约与确定性 4 变体回退轨配方 |
| `tools/LovePlusVorbisRelease.py` | 将全量索引语音语料编码为 64k Vorbis，保留语音 ID 与精确 PCM 时长 |
| `tools/SirenVoiceSampleExtractor.py` | 按语音 ID 提取并调用 Siren14 解码器导出单条 PCM WAV |
| `tools/SirenVoiceBatchExtractor.py` | 全量并发解码 Siren14 语音库为分片 WAV，支持断点续跑与清单校验 |
| `tools/VoiceDialogueMapper.py` | 建立 `DBIN2` / XML 说话人、台词、语音序列与 SPP 索引的静态映射 |
| `tools/LovePlusMoflexTranscode.py` | 调用内置带 `mobiclip` / `adpcm_ima_moflex` 解码器的 `ffmpeg-loveplus` 将原版 3DS `.moflex` 影片离线转码为 `<contentRoot>/movies/*.mp4` 与 `movies/index.json` |

---

## 五、玩法子系统与 UI 资产暂存/构建脚本

用于在开发机准备或重建各玩法模块的目录清单、界面素材与辅助资源（日常仅改 C# 逻辑时通常无需重复运行）：

- **换装与嵌入式模型**：`LovePlusFashionComposition.py`、`LovePlusFashionClosureBuild.py`、`LovePlusFashionDemoBuild.py`、`LovePlusFashionVisualClosure.py`、`LovePlusUnityFashionData.py`、`LovePlusEmbeddedMaterials.py`、`LovePlusEmbeddedMotions.py`、`LovePlusModelDebugBuild.py`、`LovePlusUiAnimationBuild.py`
- **图库、梦境与问答目录**：`LovePlusEventGalleryCatalog.py`、`LovePlusDreamGalleryCatalog.py`、`LovePlusDreamPresentationBuild.py`、`LovePlusDreamTextInputCatalog.py`、`LovePlusSpecialGalleryCatalog.py`、`LovePlusCapsuleGalleryCatalog.py`、`LovePlusGalleryThumbnailBuild.py`、`LovePlusGalleryUiBuild.py`、`LovePlusLoverQuizCatalog.py`
- **标题、选档、房间与数据管理 UI**：`LovePlusTitleBarArt.py`、`LovePlusTitleCharacterBuild.py`、`LovePlusTitleGridArt.py`、`LovePlusTitleMenuArtBuild.py`、`LovePlusTitleMenuNativeArt.py`、`LovePlusTitleOrnamentArt.py`、`LovePlusFileSelectArt.py`、`LovePlusFileSelectSlotNumberArt.py`、`LovePlusDataManagementArt.py`、`LovePlusSaveImportIconArt.py`、`LovePlusProfileInputArt.py`、`LovePlusRoomSubpageAssets.py`、`LovePlusSecondaryBackgroundAssets.py`
- **邮件、商店、饮食、约会、教程与亲密反馈 UI**：`LovePlusMailUiBuild.py`、`LovePlusMailUiStyle.py`、`LovePlusMailWebUiBuild.py`、`LovePlusShopArt.py`、`LovePlusShopUiBuild.py`、`LovePlusFoodHeaderArtBuild.py`、`LovePlusFoodMenuUiBuild.py`、`LovePlusDatePreparationUiBuild.py`、`LovePlusStoryFooterArt.py`、`LovePlusRenewalUiBuild.py`、`LovePlusTutorialPopupBuild.py`

---

## 六、原版 `code.bin` 逆向契约与只读审计工具

用于核验 C# 运行时与原版 3DS `code.bin` 行为一致性（部分涉及 ARM 模拟执行，需本地 `extracted/partition0/exefs/code.bin` 与 `unicorn` 依赖，普通功能开发无需安装）：

- **脚本与指令契约**：`LovePlusToken64Contract.py`、`LovePlusFocusedScriptAudit.py`、`LovePlusAudioSelectorContract.py`、`LovePlusBackgroundContract.py`、`LovePlusEventSpriteContract.py`、`LovePlusPackageGroupContract.py`、`LovePlusSdResultContract.py`、`LovePlusStoryActionContract.py`、`LovePlusFriendConditionContract.py`、`LovePlusLoverSleepContract.py`、`LovePlusFashionContract.py`、`LovePlusCodeBinFashionMap.py`、`LovePlusSmatContract.py`、`LovePlusPicaCommands.py`
- **渲染、物理、动作与场景原生审计**：`LovePlusNativeBackgroundOwner.py`、`LovePlusNativeManm.py`、`LovePlusNativeMaterialState.py`、`LovePlusNativeModelAudit.py`、`LovePlusNativeMotionRegions.py`、`LovePlusNativeNonHeadManm.py`、`LovePlusNativePhysics.py`、`LovePlusNativePhysicsReset.py`、`LovePlusNativeRenderState.py`、`LovePlusNativeResourceIndex.py`、`LovePlusNativeSampler.py`、`LovePlusNativeSkinningAudit.py`、`LovePlusNativeSkirt.py`、`LovePlusHairGeometryAudit.py`、`LovePlusRoomAuxiliaryNative.py`、`LovePlusRoomModelNative.py`
- **模式状态与资源预检审计**：`LovePlusTitleUiNativeAudit.py`、`LovePlusLoverSleepNativeAudit.py`、`LovePlusFriendGalleryEvidence.py`、`LovePlusFriendModeBlackBoxCases.py`、`LovePlusFriendPostDreamEvidence.py`、`LovePlusFriendRivalryConditions.py`、`LovePlusDreamNaturalConditions.py`、`LovePlusCapsuleResourceAudit.py`、`LovePlusDatePreparationResourceAudit.py`、`LovePlusTutorialPopupResourceAudit.py`

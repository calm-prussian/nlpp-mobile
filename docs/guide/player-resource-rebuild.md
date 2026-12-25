# 玩家资源重建与迁移原理

> **普通玩家提示**：日常游玩无需阅读本文或配置命令行环境，直接下载免环境图形化桌面构建器 **`NLPPResourceBuilder`** 按向导五步生成 `.lpk` 即可（详见 [玩家离线资源构建与安装指南](player-guide.md)）。本文主要面向开发者，记录纯 Python 离线资源重建管线的分层设计与 CLI 用法。

目标是随开源仓库发布零版权转换配方、版本契约与跨平台重建引擎。玩家或开发者在本地电脑上使用自己合法拥有的已解密 3DS 镜像生成完整的 `rom/` 直读资源库，并与可选 `extra/` 高清覆盖包合并打包为 `.lpk` 资源包。

## 目录职责

| 目标目录 | 放入的文件 | 由谁使用 |
| --- | --- | --- |
| `resource/` | 一个应用兼容版本、一个平台的最终文件，路径与包内完全一致。允许根目录有同一份 `manifest.json`，入包一次 | 玩家打包、开发者同步或打包 |
| `unity-assets/` | Unity 的导入源及配套 `.meta`、内置绿区启动素材（着色器、开源字体与纯 JSON 引擎契约）。仅白名单绿区文件受 Git 跟踪 | 开发者编译、编辑和再生成 |
| `extracted/` 或用户指定的工作目录 | 镜像提取输入及可重建的转换中间件。工具记录重建方法，开发者可在本机缓存 | 生成器 |
| `Builds/` | **唯一**的本地构建、转码临时文件（`Builds/tmp/`）与交付产物输出根目录（可随时整目录删除重来，严禁新建 `build/`） | 本机工具 |
| `extra/`（或 `extra.lpk`） | 可选的高清重绘背景、事件 CG、高清 UI 贴图与扩展开源字体，缺失时运行时自动回退 `rom/` 原图 | 玩家和开发者共用 |

建议将命令行重建验证的临时输出统一写到 `Builds/tmp/` 下（例如 `Builds/tmp/player-rom/rom`），避免污染开发机主 `resource/` 目录。

## 已核对的 Android 基线

本机 `Builds/DevPipeline/1.0.324-code336/resources/manifest.json` 记录资源版本 1.0.324，共 8,080 个文件、7,099,127,795 字节。索引列出 41 个平台 AssetBundle（含音频分包），共 1,797,269,613 字节。对清单逐文件按 SHA-256 分组，有 501 组相同内容，额外路径 566 个，合计 132,299,838 字节。例如剧情数据包的两个路径内容一致，单份为 35,088,227 字节。移除前要统一正式读取路径、旧索引与回退路径，随后重新冻结版本身份。

`tools/LovePlusFullContentBuild.py` 的旧收集策略包括完整素材库、调试目录和为未来功能保留的数据。目录名也不能直接决定去留。正式背包界面 `LovePlusInventoryPanelUi.cs` 按图片索引及偏移读取 `images/all`，裁剪图包时必须保留实际可选物品并重建索引。剧情脚本、季节、角色服装等动态选择同样需要核对。

| 现有内容 | 迁移处理 |
| --- | --- |
| `resource/bootstrap`、`resource/unity` | 迁移其 Unity 导入源到开发目录，连同 GUID、符号链接、生成器与 Git 白名单一起切换。前者也包含随 APK 交付的游戏贴图，应另审 APK 里仍含多少原版数据 |
| `resource/audio/voice/wav` 与 Vorbis 转换缓存 | PCM 中间产物放本机工作目录。保留发行清单逐项要求的成品。1.0.324 在 `audio/voice/wav/` 下实际包含 12 个 WAV；主对白另有 92,654 项 Vorbis 索引，分成 5 个 LPAR |
| `resource/scripts`、`text`、`localization` | 分开核对日版输入、汉化增量、项目自行编写的文字和实际剧情输出。译文输入需单独记录 |
| 高清背景和事件图 | 玩家端采用一种经过验证的最终形态。在平台分包内提供的图片，无需再附同一套 JPG、Unity meta 或原 PNG。开发者按需恢复编辑源 |
| `Builds/compiled/<platform>` | 保留为 Unity 编译输出。只把目标平台索引列出的、与该版本匹配的文件组装到最终资源目录 |
| `resource/runtime-content`、测试夹具与历史缓存 | 拆分实际运行时文件、开发必需文件及可重建缓存；本地历史备份请保存在仓库目录之外 |

## 已可运行的玩家与开发者重建入口（2026-11-27 四阶段重构完成）

**1. 校验 3DS 镜像输入（无需 `ctrtool`/`3dstool`，零整盘解压）。** [LovePlusRomImage.py](../../tools/LovePlusRomImage.py) 直接读取已解密 `.cci`（NCSD）、`.cia`（CIA）及可选 LayeredFS 汉化补丁（目录 / `.zip` / 汉化 ROM）：

```sh
# 模式 A：日版原版 CCI + 汉化 LayeredFS 补丁包
python3 -m tools.LovePlusPlayerResources --inspect-rom \
  --rom /path/to/3ds_loveplus+.cci \
  --patch /path/to/NLPP_CHN_2.2.1_Release_LayeredFS.zip

# 模式 B：已汉化 CCI 或已解密汉化 CIA
python3 -m tools.LovePlusPlayerResources --inspect-rom \
  --rom /path/to/NLPP_CHN_2.2.1_Release.cci
```

**2. 一键重建全部 5 组原版 ROM 资源（零 Unity / 零 `ctrtool` / 零 Ohana3DS / 零 Unicorn）。** 2026-12-02 阶段 4.2 已落地纯 Python 5 组完整重建管线（[LovePlusRomRebuild.py](../../tools/LovePlusRomRebuild.py)、[LovePlus3dsTextures.py](../../tools/LovePlus3dsTextures.py)、[LovePlusBcsarExtractor.py](../../tools/LovePlusBcsarExtractor.py)、[LovePlusNlpModelParser.py](../../tools/LovePlusNlpModelParser.py)），支持一键重建全部 5 组或按 `--group` 单独运行：

```sh
# 模式 A：日版原版 CCI + 汉化 LayeredFS 补丁一键重建全部组到 rom/
python3 -m tools.LovePlusPlayerResources --rebuild-rom \
  --rom /path/to/3ds_loveplus+.cci \
  --patch /path/to/NLPP_CHN_2.2.1_Release_LayeredFS.zip \
  --output Builds/tmp/player-rom/rom

# 模式 B：预汉化 CCI 或已解密汉化 CIA 一键重建全部组到 rom/
python3 -m tools.LovePlusPlayerResources --rebuild-rom \
  --rom /path/to/NLPP_CHN_2.2.1_Release.cci \
  --output Builds/tmp/player-rom/rom

# 单组运行示例（可选组：voice-vorbis / audio-bgm / scenarios-data / models-anim / ui-backgrounds / rom-direct）
python3 -m tools.LovePlusPlayerResources --group voice-vorbis \
  --rom /path/to/3ds_loveplus+.cci \
  --output Builds/tmp/player-rom/voice-vorbis

# 与冻结基线 resource/rom/ 做 SHA-256 与 PNG 像素级核对
python3 -m tools.LovePlusPlayerResources --reconcile-rom \
  --source Builds/tmp/player-rom/rom \
  --baseline resource/rom

# （开发者打包给普通玩家的独立工具压缩包，不含 Unity/Unicorn/任何原版版权素材）
python3 -m tools.LovePlusPlayerDist build --zip --output Builds/PlayerDist/loveplus-player-toolkit.zip
```

**玩家独立工具包依赖与跨平台回退（2026-12-04 更新）：**
- 最小必填环境：Python 3.9+（仅 `numpy` + `Pillow`，AST 已验证 33 个纯玩家模块、0 `unicorn` 依赖）、系统 `ffmpeg` 及对应平台的 Siren14 定制解码器（macOS ARM64 已内置，Windows/Linux 附 `scripts/build_siren14_ffmpeg.sh` / `.ps1` 构建说明）。
- 可选加速工具均已内置纯 Python 跨平台回退，不安装也能跑通：
  - `vgmstream-cli` 缺失时自动切换纯 Python 3DS `CSTM` DSP-ADPCM 解码器（`STRM_BGM_NLPP_001` 实测 0 采样差）；
  - `oggenc` 缺失时自动回退至 `ffmpeg libvorbis`；
  - macOS `swiftc` 与 `fluidsynth` 均缺失时自动回退至内置纯 Python+NumPy SF2/MIDI 离线合成器。
- 零版权直读配方 [rom_direct_recipe.json.gz](../../tools/data/rom_direct_recipe.json.gz)（94.1 KB，仅存逻辑 ID 到 ROM 位置与派生构建参数映射、0 像素/0 音频）直接从 3DS ROM 重建冻结基线 `rom/rom-index.json` 中 **10,976 / 11,057（99.27%，27 类来源）** 及全部 **447 个松散运行时 `ui/` 文件**（40 个 Home SD / 结算 SD 动画 GLB、270 张 PNG、137 份 BCLAN JSON），并同步 3 个开场 GLB 至 `performance/models/`。
- 配套作者补充包可通过 `LovePlusPlayerDist export-extra` 从冻结 `resource/` 直接切分导出（不修改 `resource/`）：
  - `green-base`（**157.3 MiB**）：4 个开放字体/Yarn 原创包 + `rom-supplement.lpar`（剩余 81 项零版权资产）+ `rom-loose-supplement.zip`（4 份 100% 纯 ASCII 运行时合约 JSON：`home_sd_contract`、`sd_result_contract`、`unity_fashion_v1`、`random_audio_runtime_contract_v1`，严禁含任何非 ASCII 或原版媒体）；执行 `--assemble` 时自动合入 `rom/` 并对齐随机音效 SF2 合约文件名，实现 `rom/rom-index.json` **11,057 / 11,057（100.00%）** 与 `rom/ui/` **449 / 449（100.00%）** 完整对齐。
  - `hd-only`（**1.135 GiB**，21 包）：可选高清重绘包，供 `--hd-dir` 叠加。
- **2026-12-04 电脑端全量无 `--limit` 与 P0 运行时对齐实测**（`/tmp` 隔离目录，`workers=12`，日版 CCI + 汉化补丁 + `green-base`）：
  - 完整 6 组全量跑通总耗时 **18.4 分钟（1,101.8s）**，最终 `.lpcontent` **3.904 GiB** 并通过 `LovePlusOfflineRelease.verify()`；
  - P0 运行时目录对齐复验通过：`rom/rom-index.json` **11,057 / 11,057**、`rom/ui/` **449 / 449（0 缺失）**、移除 7,914 个冗余 `ui/decoded`、`images/all` 非 mip 贴图精确对齐 **26,143 / 26,277（99.49%）**、序列 BGM 多轨道 `_layer00..02` + `.intro.ogg`/`.loop.ogg` 精确命中全部 **1,453 / 1,453（100.00%）** 非随机序列。

（原有精确日版 CCI WAV 复现入口 `--group voice-wav` 保持向后兼容；快速冒烟可附加 `--limit N`。）

**3. 打包原版 3DS ROM 直读库（零 Unity AssetBundle 依赖）。**

```sh
python3 -m tools.LovePlusPlayerResources --group rom-direct \
  --output Builds/tmp/player-rom/rom-direct
```

**4. 合并本地 `rom/` + 可选高清包（`--assemble` 或直接通过 `tools.resource_builder` 生成 `.lpk`）。** 不附加高清扩展包时游戏自动以原版标清素材运行：

```sh
# 推荐：直接通过同源 resource_builder CLI 生成标准 LovePlus-resources-1.1.0.lpk（含 100% ROM 原始兜底归档）
python3 -m tools.resource_builder \
  --rom /path/to/3ds_loveplus+.cci \
  --patch /path/to/optional_patch.zip \
  --extra /path/to/optional_extra \
  --output-dir Builds/tmp/resource-out

# 为已装 v1.0.0 的玩家快速提取 v1.0.0 -> v1.1.0 增量升级包（免重转语音/模型，约 10 秒）
python3 -m tools.resource_builder \
  --rom /path/to/3ds_loveplus+.cci \
  --patch /path/to/optional_patch.zip \
  --build-upgrade-patch \
  --patch-output Builds/tmp/LovePlus-patch-1.0.0-to-1.1.0.lpk

# 将 3DS 汉化补丁直接编译转换为手机可覆盖导入的标准 rom/ 路径 .zip（可选 --old-patch 仅导出汉化版本间差异）
python3 -m tools.resource_builder \
  --rom /path/to/3ds_loveplus+.cci \
  --old-patch /path/to/NLPP_CHN_2.2.1.zip \
  --patch /path/to/NLPP_CHN_2.2.2.zip \
  --extract-chinese-zip \
  --patch-output Builds/tmp/LovePlus-chinese-2.2.1-to-2.2.2.zip

# 以已有完整 .lpk 为底包，流式叠加新汉化补丁和/或 rom+extra 覆盖目录（或 .zip），合成新版完整 .lpk
python3 -m tools.resource_builder \
  --upgrade-lpk Builds/tmp/LovePlus-resources-1.1.0.lpk \
  --rom /path/to/3ds_loveplus+.cci \
  --patch /path/to/NLPP_CHN_2.2.2.zip \
  --override Builds/tmp/my_override_dir_or.zip \
  --lpk-output Builds/tmp/LovePlus-resources-1.1.1.lpk

# 对比任意新旧 .lpk / 目录提取差值覆盖包，或将自定义覆盖目录打包（后缀支持 .zip 或 .lpk）
python3 -m tools.resource_builder \
  --diff-patch Builds/tmp/old.lpk Builds/tmp/new.lpk \
  --patch-output Builds/tmp/diff.zip
python3 -m tools.resource_builder \
  --pack-patch-dir Builds/tmp/my_override \
  --patch-output Builds/tmp/custom-override.zip

# 或使用底层 LovePlusPlayerPack.py 打包并校验资源归档
python3 tools/LovePlusPlayerPack.py \
  --resource Builds/tmp/resource-out/merged \
  --manifest Builds/tmp/resource-out/merged/manifest.json \
  --output Builds/tmp/resource-out/LovePlus-resources-1.1.0.lpk
```

**5. `v1.1.0` 全量兜底归档与外置汉化贴图叠加层（[LovePlusRomRawTail.py](../../tools/LovePlusRomRawTail.py)）：**
- `rom/raw-archive/raw-tail-*.lpar` + `index.json`（`loveplus-rom-raw-tail-v1`）：以 Deflate 压缩分片完整归档 3DS 镜像中全部未转码原始资产（`dictionary/all2_u.bin`、`NLP_01`/`NLP_02` 全部 1,067 个旧版 `.sbin2`、`common.sobj2`、`lp2_scriptsys_funclist.bin`、4 个小型小游戏/DLC `.bcsar`、ExeFS `icon`/`banner`、`img.bin` 11 个非 PACK 原生扇区表、全部 5,683 个 PACK 内 2.2 万余项私有二进制数据表及全部 1,716 个 DARC 容器内 2,555 个 `.bclyt` 布局与 7,914 个 `.bclan` 动画，外置补丁存在时同时保留 `*-base/` 日版原档），运行时由 `LovePlusRomRawTailStore` 按需惰性挂载读取（启动零额外内存开销）。
- `rom/ui/minigames/Package_00093..00154/`：直接导出小游戏布局（`.l2rg`）及兵蜂关卡/图块（`.twbdat`、`.twbpat` 与预解码 `Map*.png`）。
- `rom/images/patch-overlay/`：当采用「日版镜像 + 外置汉化 `img.bin`」组合时，单独提取被汉化修改的 UI `.bclim` PNG 覆盖层，不改动 512 MiB 的 `images/all/image-000.lpar` 基础分片，由启动序列与物品栏优先检索。

2026-11-27 实测对比（Android 基线）：
- 原 `1.0.324` 冻结基线：8,080 文件 / **6.612 GiB**
- 阶段一裁剪候选 `1.0.325`：7,663 文件 / **5.235 GiB**（净减 1.376 GiB）
- 阶段四优化候选 `1.0.326`（含全套高清包，叠加模型包 `-58.2%` 与动画包 `-39.8%` 压缩）：7,663 文件 / **4.940 GiB**（总计净减 **1.672 GiB / -25.3%**，`contentId = ac10cfbb9ec5e4d9150dca7a72c6b0f258397b854939be0b8c4d8e319f812a28`）；若剥离独立可选高清包，基础交付体量约 **~3.74 GiB**。

## 继续迁移的顺序

1. 为每个交付路径登记运行时消费者、来源、转换器及版本、目标平台、预期大小与 SHA-256。对 LPAR、AssetBundle 等容器继续登记其成员和输入来源，按正式入口、回退、仅开发、待核实区分。现有 manifest 用于比对，未核实项保留待查。
2. 优先打通体积最大的原版内容。主对白从 ROM 索引到 PCM、固定编码器和 Ogg 序列号，再按语音 ID 稳定分片。`LovePlusFullResourcePack.build` 当前会把开发机绝对路径写入 `source_root`，跨机器重建新版本时要改为稳定的逻辑来源；发布新索引时重新计算目录及内容身份。
3. 审计每个 Unity 分包的素材和依赖。建议让玩家端无需安装 Unity。来源清楚的补充内容可由维护者按 Android／iOS 预编译；混有原版像素、音频、模型或动画的包，需要拆包、调整运行时从本地转换文件加载，或提供经过验证且符合分发选择的本地构建路径。编译、转码和放大本身都不改变素材来源。
4. 明确中文版输入版本。现有六个汉化邮件词典的提取器依赖完整的指定汉化 CIA，增量补丁本身缺这组文件。发布配方须写清哪些输入由玩家自备、哪些译文差分可提供、缺失时哪些功能或语言受影响。
5. 组装阶段把 ROM 转换结果和有来源记录的补充项合入空目录，按目标 manifest 验证；遇到同路径冲突应指出生产者，预期替换须显式记录。只在完整验证后发布整个目录。以没有旧 `resource/`、`extracted/` 和 Unity 缓存的环境复验；用匹配的应用导入，并覆盖启动、剧情声画、动态资源选择和读档。
6. 按资源组切换开发工具的实体路径与 Unity 链接，保留 .meta 和 GUID，复验开发者从同一个玩家资源目录加开发输入可重建项目。每组再处理旧副本，并保留用户指定的相对路径备份。

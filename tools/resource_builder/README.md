# NLPP Resource Builder (`tools/resource_builder`)

面向普通玩家的跨平台（macOS / Windows）图形化离线资源构建程序，内置全部解包配方与音频转码依赖，无需安装 Unity、Python 或命令行工具即可从自备的已解密 3DS《New Love Plus+》镜像生成 `.lpk` 游戏资源包。

---

## 1. 版本绑定规则

- **构建器版本 = 产出的完整资源契约版本**（定义于 [`unity-assets/bootstrap/LovePlusDemo/Runtime/resource_contract.json`](../../unity-assets/bootstrap/LovePlusDemo/Runtime/resource_contract.json)）：
  - 当前 `resourceVersion: "1.1.0"`、`minimumResourceVersion: "1.0.0"`：
    - `v1.1.0` 构建器完整向导产出 **`LovePlus-resources-1.1.0.lpk`**（含 100% 全量 ROM 原始兜底归档 `rom/raw-archive/`、小游戏关卡与图块 `rom/ui/minigames/`、补充壁纸与外置汉化 UI 贴图覆盖层 `rom/images/patch-overlay/`）。
    - 客户端兼容已安装的 `v1.0.0` 资源直接启动进入标题页（不拦截），同时支持在 **「标题页 → 数据管理 → 资源更新 / 覆盖导入」**（以及 **「设置 → 关于 → 资源包管理」**）中：
      - 直接覆盖导入标准 `rom/` + `extra/` 目录结构的 **`.zip` 小资源包**（含汉化补丁转换 `.zip`）、增量补丁 `.lpk` 或独立 `extra.lpk`；
      - 或重新导入新版完整 **`.lpk` 资源包**（如 `1.0.1.lpk` / `1.1.0.lpk` / `1.1.1.lpk`，激活成功后自动删除旧版资源目录以节省手机空间，保留全部存档）。
  - 仅修改游戏 C# 代码而不涉及资源结构变动时，资源契约版本保持不变，玩家升级 APK/IPA 无需重新打包或重新导入资源。

---

## 2. 五步向导流程

1. **选择原版镜像**：支持 `.cci` / `.3ds` / `.cia`，即时核对解密状态、产品编号（`CTR-P-BLPJ`）及关键 RomFS 数据段。
2. **选择汉化补丁（可选）**：支持 `.zip` 压缩包或解压后的文件夹，自动识别校验 LayeredFS 覆盖路径；预汉化镜像或日文原版可直接跳过。
3. **解包、重建与校验**：带实时进度条、耗时、**暂停与多级断点续传**支持，一键完成语音（单声道 64k `libvorbis`）/BGM/随机音效（含 4 变体回退轨与 `random_audio_runtime_contract_v1.json`）转码、3D 模型与动画重建、背景自动旋转摆正与事件 CG 裁切，生成并校验 `rom/` 目录。
4. **选择高清资源包（可选）**：支持选择本地 `extra.lpk` 或 `extra/` 高清重绘图片目录（同时提供“导出 `extra.lpk`”工具）。
5. **合并生成最终 `.lpk`**：流式生成 `LovePlus-resources-{version}.lpk`（默认保留 `rom/` 目录以便查阅原图，可勾选打包后自动清理），并展示 Android / iOS 手机导入指引。

## 2.5 macOS / Windows 产出一致性保证

桌面构建器默认启用 `deterministic_cross_platform=True` 跨平台一致模式，不依赖宿主系统安装的外部工具（跳过系统 `oggenc`、`vgmstream-cli`、macOS 独占 `AVFoundation`/`swiftc` 与 `fluidsynth`）：
- **音频解码与合成**：macOS 与 Windows 统一使用内置纯 Python `decode_bcstm` + 纯 Python/NumPy `render_midi_sf2_numpy` + 静态链接 `libogg 1.3.5` / `libvorbis 1.3.7` 的同源 FFmpeg `n7.1`（`-fflags +bitexact` + 固定 `-serial_offset`）。
- **目录与归档规范**：统一使用 POSIX 路径 `/`、固定排序清单、UTF-8 LF JSON 与固定 ZIP 时间戳，确保同一份 3DS 镜像在 macOS 与 Windows 下产出一致的文件结构、声道/码率体积与 `.lpk` 内容。

## 2.6 升级已有 `.lpk`、汉化补丁转 `.zip` 与增量覆盖包工具（GUI + CLI）

除五步全量向导外，侧边栏工具箱提供 **「升级已有 .lpk (合成新包)」** 与 **「汉化转 ZIP / 增量覆盖包」** 两大免重转语音工作流：

1. **升级已有 `.lpk` 合成新版完整包（`已有 .lpk` + 可选新汉化补丁 + 可选 `rom/extra` 文件夹或 `.zip` → `1.0.1.lpk` / `1.1.1.lpk`）**：
   流式复用旧 `.lpk` 中未改动的 9.26 万条语音、BGM 与 3D 模型分片，无需把 4 GB 旧包解压到磁盘：
   ```sh
   python3 -m tools.resource_builder \
     --upgrade-lpk /path/to/LovePlus-resources-1.1.0.lpk \
     --rom /path/to/3ds_loveplus+.cci \
     --patch /path/to/optional_new_chinese_patch.zip \
     --override /path/to/optional_rom_extra_dir_or.zip \
     --target-version 1.1.1 \
     --lpk-output Builds/tmp/LovePlus-resources-1.1.1.lpk
   ```
   （若不更换汉化补丁、仅叠加新增或覆盖资源，可省略 `--rom` 与 `--patch`，仅传 `--upgrade-lpk` + `--override`。）

2. **提取汉化补丁直接转为手机可导入的覆盖 `.zip`（约 1 分钟，支持 `2.2.1 → 2.2.2` 极小差异包或完整汉化覆盖包）**：
   ```sh
   # 仅提取从旧汉化 (2.2.1) 升级到新汉化 (2.2.2) 实际改动的文件（标准 rom/ 路径 .zip）
   python3 -m tools.resource_builder \
     --rom /path/to/3ds_loveplus+.cci \
     --old-patch /path/to/NLPP_CHN_2.2.1.zip \
     --patch /path/to/NLPP_CHN_2.2.2.zip \
     --extract-chinese-zip \
     --patch-output Builds/tmp/LovePlus-chinese-2.2.1-to-2.2.2.zip

   # 不传 --old-patch 时导出完整汉化覆盖 .zip（日版底包也能直接转汉化）
   python3 -m tools.resource_builder \
     --rom /path/to/3ds_loveplus+.cci \
     --patch /path/to/NLPP_CHN_2.2.2.zip \
     --extract-chinese-zip \
     --patch-output Builds/tmp/LovePlus-chinese-2.2.2.zip
   ```

3. **ROM 快速升级包（`v1.0.0 → v1.1.0`，免重转语音/模型，约 10 秒，输出后缀支持 `.zip` 或 `.lpk`）**：
   ```sh
   python3 -m tools.resource_builder \
     --rom /path/to/3ds_loveplus+.cci \
     --patch /path/to/optional_patch.zip \
     --build-upgrade-patch \
     --patch-output Builds/tmp/LovePlus-patch-1.0.0-to-1.1.0.lpk
   ```

4. **新旧资源差值包 & 自定义 `rom/extra` 覆盖目录打包（输出后缀为 `.zip` 时生成标准无清单覆盖 ZIP，为 `.lpk` 时生成 `group: "patch"` 补丁包）**：
   ```sh
   python3 -m tools.resource_builder \
     --diff-patch /path/to/old.lpk /path/to/new.lpk \
     --patch-output Builds/tmp/diff-overlay.zip

   python3 -m tools.resource_builder \
     --pack-patch-dir /path/to/my_override_folder \
     --patch-output Builds/tmp/custom-overlay.zip
   ```

---

## 3. 本地开发运行

```sh
# 1. 编译内置的独立 Siren14 + Vorbis FFmpeg（首次打包或在新平台构建前执行一次）
bash tools/resource_builder/scripts/build_bundled_ffmpeg.sh

# 2. 安装 Python 依赖（需带 Tcl/Tk 8.6+ 的 Python 3.10+）
pip install -r tools/resource_builder/requirements.txt

# 3. 启动桌面 GUI 向导
python3 -m tools.resource_builder

# 4. 检查内置组件与版本信息（无界面 CLI）
python3 -m tools.resource_builder --doctor
python3 -m tools.resource_builder --version
```

---

## 4. 打包免环境独立桌面程序（macOS `.app`/`.dmg` & Windows `.exe`）

```sh
python3 -m tools.resource_builder.build_standalone
```

所有中间目录与交付包统一输出至 `Builds/PlayerDist/resource-builder/`：
- **macOS**：`NLPPResourceBuilder-{version}-macos-{arch}.dmg` 与 `.zip`
- **Windows**：`NLPPResourceBuilder-{version}-windows-x64.zip`

GitHub Actions 跨平台自动构建工作流见 [`.github/workflows/resource-builder.yml`](../../.github/workflows/resource-builder.yml)。

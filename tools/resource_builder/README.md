# NLPP Resource Builder (`tools/resource_builder`)

面向普通玩家的跨平台（macOS / Windows）图形化离线资源构建程序，内置全部解包配方与音频转码依赖，无需安装 Unity、Python 或命令行工具即可从自备的已解密 3DS《New Love Plus+》镜像生成 `.lpk` 游戏资源包。

---

## 1. 版本绑定规则

- **构建器版本 = 产出的资源契约版本**（定义于 [`unity-assets/bootstrap/LovePlusDemo/Runtime/resource_contract.json`](../../unity-assets/bootstrap/LovePlusDemo/Runtime/resource_contract.json)）：
  - `v1.0.0` 构建器固定生成 `LovePlus-resources-1.0.0.lpk`。
  - 当后续客户端版本新增/删改了提取资源并将契约升至 `1.1.0` 时，同步发布 `v1.1.0` 构建器生成 `LovePlus-resources-1.1.0.lpk`。
  - 仅修改游戏 C# 代码而不涉及资源结构变动时（如客户端 `1.0.0` → `1.5.0`），资源契约保持 `1.0.0` 不变，玩家升级 APK/IPA 无需重新打包或重新导入资源。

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

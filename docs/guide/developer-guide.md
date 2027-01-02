# 开发者指南（环境配置、构建、调试与 PR 规范）

> **免责、商标与合规声明**
> - **商标与非官方性质**：「LOVEPLUS（ラブプラス）」「NEW LOVEPLUS+（NEWラブプラス+）」「KONAMI」为株式会社科乐美数字娱乐（Konami Digital Entertainment Co., Ltd.）的商标或注册商标，「Nintendo 3DS」为任天堂株式会社（Nintendo Co., Ltd.）的商标或注册商标。本项目为独立非商业开源技术研究与跨平台重实现项目，与 KONAMI、Nintendo 或任何原权利人无任何关联或授权关系；原创源码以 [MIT License](../../LICENSE) 按「现状（AS IS）」开源发布，不附带任何明示或暗示担保。
> - **零版权素材入仓**：严禁向仓库提交任何 3DS ROM、`code.bin`、原版提取图像/音频/模型/剧本、官方说明书、商业字体、汉化补丁或对原版 CG/背景的高清重绘成品；开发者须使用本人合法拥有的镜像在本地准备开发素材，不得对外分发提取产物。
> - **零隐私与密钥入仓**：严禁提交签名密钥（`.jks` / `.keystore` / `.p12` / `.key`）、`.env`、本地密钥配置或本机绝对路径。

本指南面向参与《New Love Plus+》移动端重实现开发的贡献者，覆盖 **macOS 与 Windows** 开发环境搭建、本地资源准备、原生插件编译与 UI 构建、**资源重建 / Resource Builder 发版 / 重绘资源清单更新**、Release 正式包构建、游戏内调试模式使用方法，以及 Pull Request 提交规范。

- 系统整体架构请参阅 [系统架构总览](../architecture/overview.md)
- 界面开发与控件复用请参阅 [公共 UI 组件库与界面开发规范](ui-components.md)（**新建或修改游戏 UI 必读**）
- `tools/` 目录下全部工具与脚本清单请参阅 [`tools/` 工具与脚本说明](tools-reference.md)

---

## 一、开发环境与依赖工具（macOS / Windows）

### 1.1 必备工具清单

| 工具 | 推荐版本 / 来源 | 用途 |
| --- | --- | --- |
| **Unity Editor** | 以 [`ProjectSettings/ProjectVersion.txt`](../../ProjectSettings/ProjectVersion.txt) 为准（当前为 **`2022.3.62f3c1`**） | 运行主场景、执行 Editor 冒烟测试、构建 Android APK / iOS Xcode 工程。安装时务必勾选 **Android Build Support**（含 **Android SDK & NDK Tools**、**OpenJDK**）；macOS 需打包 iOS 时加选 **iOS Build Support** |
| **Git** | 最新稳定版 | 版本控制与分支管理（Windows 需开启符号链接支持，见下） |
| **Python** | **Python 3.10+**（最低 3.9+） | 运行离线资源重建、原生音频插件编译、增量同步与全部单元测试 |
| **CMake + C/C++ 编译器** | **CMake 3.13+**；macOS 为 Xcode Command Line Tools (`clang`)，Windows 为 Visual Studio Build Tools (MSVC) | 编译 `runtime/audio/`（`libloveplus_vorbis`）、`runtime/asr/`（`libloveplus_asr`）与 `runtime/native/`（`libloveplus_anim` C++17 动画核心） |
| **Android SDK 命令行工具** | `adb`、`zipalign`、`apksigner`（Unity Android SDK 或 Android Studio SDK 均自带） | 真机安装、Release APK 签名校验与增量资源同步 |

### 1.2 可选工具（按开发方向安装）

| 工具 | 用途 |
| --- | --- |
| **Node.js ≥ 18** | 运行 [`tools/redraw-studio/`](redraw-studio-guide.md) 本地高清重绘与审阅工作台，或辅助预览前端 |
| **Xcode**（仅 macOS） | 构建 iOS 原生插件（`libloveplus_vorbis.a`、`libloveplus_asr.a`、`libloveplus_anim.a`）与真机签名安装 |
| **带 Siren14 补丁的 FFmpeg** | 仅在需要从头重建语音库时使用（`tools/resource_builder/scripts/build_bundled_ffmpeg.sh` 或直接使用已构建的桌面资源构建器） |
| **`unicorn`**（Python 包） | 仅在进行 `code.bin` ARM 逆向契约审计时使用，日常改 C# 逻辑无需安装 |

### 1.3 macOS 环境初始化

```sh
# 1. 安装命令行编译工具与常用依赖（通过 Homebrew）
xcode-select --install
brew install cmake python@3.12 android-platform-tools

# 2. 创建项目虚拟环境并安装核心 Python 依赖
python3 -m venv .venv
.venv/bin/python -m pip install --upgrade pip
.venv/bin/python -m pip install numpy pillow

# （可选）如需本地运行图形化资源构建器 tools/resource_builder：
.venv/bin/python -m pip install -r tools/resource_builder/requirements.txt
```

### 1.4 Windows 环境初始化（PowerShell）

1. **开启符号链接支持**：在 Windows 设置中打开 **「系统 → 开发者选项 → 开发人员模式」**，并在 Git 中启用符号链接：
   ```powershell
   git config --global core.symlinks true
   git config --global core.autocrlf input
   ```
2. **安装基础工具**：通过 `winget` 或官方安装包安装 Git、Python 3.10+、CMake、Visual Studio Build Tools（勾选“使用 C++ 的桌面开发”）及 Unity Hub（安装 `2022.3.62f3c1` + Android Build Support）。
3. **配置 Python 虚拟环境**：
   ```powershell
   py -3 -m venv .venv
   .\.venv\Scripts\python.exe -m pip install --upgrade pip
   .\.venv\Scripts\python.exe -m pip install numpy pillow
   # （可选）图形化资源构建器依赖：
   .\.venv\Scripts\python.exe -m pip install -r tools\resource_builder\requirements.txt
   ```
4. **将 `adb` 与 `build-tools` 加入 `PATH`**（通常位于 Unity 安装目录 `PlaybackEngines\AndroidPlayer\SDK\platform-tools` 与 `build-tools\<version>`，或 Android Studio SDK 目录）。

> 提示：当前自动化构建与发布脚本以 macOS 为主力验证环境；在 Windows 上开发 C# 与运行 Unity Editor 完全可行，使用 Python 构建脚本时请确认 Unity / Android SDK 路径通过环境变量或命令行参数显式传入。

---

## 二、准备本地开发资源

由于本仓库**不包含任何受版权保护的 3DS 原版素材**，克隆代码后需要先准备本地运行时资源目录 `resource/`。

### 2.1 获取本地 `resource/rom/`（两种方式任选其一）

- **方式 A（推荐，最省心）**：使用图形化离线资源构建器（见 [玩家离线资源构建与安装指南](player-guide.md)），用自备已解密 3DS 镜像执行到第 3 步生成 `rom/` 目录，将其放入仓库的 `resource/rom/`；如有高清重绘包，将解压后的 `extra/` 放入 `resource/extra/`。
- **方式 B（纯命令行重建）**：参考 [玩家资源重建与迁移原理](player-resource-rebuild.md)，直接用 Python 从自备 `.cci`/`.3ds`/`.cia`（及可选汉化补丁）重建到 `resource/rom/`：
  ```sh
  python3 -m tools.LovePlusPlayerResources --rebuild-rom \
    --rom /path/to/your_decrypted_rom.cci \
    --patch /path/to/optional_patch.zip \
    --output resource/rom
  ```

### 2.2 重建 Unity 导入链接与检查目录边界

在恢复本地资源后，运行一次目录组织命令确保 Unity 导入链接正确：

```sh
python3 -m tools.LovePlusOfflineRelease organize
```

**关键目录分工与红线**：

| 目录 | 说明 | 是否纳入 Git |
| --- | --- | --- |
| `Assets/`、`Packages/`、`ProjectSettings/`、`runtime/`、`tools/`、`tests/`、`docs/`、`licenses/` | 全部源码、主场景、定制 `glTFast` 补丁与零版权配方 | **是**（原生编译产物 `.so`/`.a`/`.dylib` 除外，仅保留 `.meta`） |
| `Builds/` | **唯一**的本地构建与临时输出根目录（`Release/`、`iOS/`、`compiled/`、`audio-native/`、`asr-native/`、`anim-native/`、`PlayerDist/`、`tmp/`），必须随时可 `rm -rf Builds` 重来；**严禁新建或写入 `build/`** | 否（忽略） |
| `resource/`、`unity-assets/`、`extracted/`、`game/` | 本地开发资源与原版提取输入（仅少量白名单绿区配置/着色器受控）；编辑前务必确认 Git 边界，切勿误删本地素材 | 原版素材严格忽略 |

---

## 三、编译原生插件与在 Unity 中运行

### 3.1 编译原生 Vorbis 音频插件（`libloveplus_vorbis`）

项目语音与音频流依赖 `runtime/audio/loveplus_vorbis.c` 编译出的原生插件（`.meta` 已在 Git 中，二进制需本机编译）：

```sh
# 默认同时编译 macOS (Universal) + Android ARM64 插件
python3 -m tools.LovePlusBuildVorbis

# 仅编译 Android ARM64（Windows/macOS 通用，需设置或检测到 Unity Android NDK）
python3 -m tools.LovePlusBuildVorbis --platform android

# 如需构建 iOS ARM64 静态库（仅 macOS + Xcode）
python3 -m tools.LovePlusBuildVorbis --platform ios
```

产出路径：
- `Assets/Plugins/macOS/libloveplus_vorbis.dylib`
- `Assets/Plugins/Android/arm64-v8a/libloveplus_vorbis.so`
- `Assets/Plugins/iOS/libloveplus_vorbis.a`

更多细节见 [`runtime/audio/README.md`](../../runtime/audio/README.md)。

### 3.1b 编译原生离线语音识别插件（`libloveplus_asr`）

项目麦克风离线双语（中 / 日）语音识别依赖 [`runtime/asr/loveplus_asr.cpp`](../../runtime/asr/loveplus_asr.cpp) 封装的 `whisper.cpp` 原生插件（`.meta` 已在 Git 中，二进制需本机编译）：

```sh
# 默认同时编译 macOS (Universal) + Android ARM64 (16 KiB ELF 页对齐) 插件
python3 -m tools.LovePlusBuildAsr

# 如需构建 iOS ARM64 静态库（仅 macOS + Xcode）
python3 -m tools.LovePlusBuildAsr --platform ios

# 可选：下载 SHA-256 校验的多语种 Whisper GGML 量化模型用于本机联调
python3 -m tools.LovePlusBuildAsr --skip-build --download-model tiny-q5_1
```

产出路径：`Assets/Plugins/macOS/libloveplus_asr.dylib`、`Assets/Plugins/Android/arm64-v8a/libloveplus_asr.so`、`Assets/Plugins/iOS/libloveplus_asr.a`。更多细节见 [`runtime/asr/README.md`](../../runtime/asr/README.md)。

### 3.2 编译并测试 C++17 原生动画求值插件（`libloveplus_anim`）

```sh
# 默认编译 macOS (Universal) + Android ARM64 原生动画插件并自动运行 ctest
python3 -m tools.LovePlusBuildNativeAnim

# 如需构建 iOS ARM64 静态库（仅 macOS + Xcode）
python3 -m tools.LovePlusBuildNativeAnim --platform ios
```

产出路径：`Assets/Plugins/macOS/libloveplus_anim.dylib`、`Assets/Plugins/Android/arm64-v8a/libloveplus_anim.so`、`Assets/Plugins/iOS/libloveplus_anim.a`（若未编译本地原生库，运行时会自动回退至托管 C# 动画求值器）。

### 3.3 在 Unity Editor 中运行与执行自动化测试

1. 使用 Unity Hub 以 **`2022.3.62f3c1`** 打开仓库根目录。
2. 打开已纳入版本控制的主场景 `Assets/LovePlusDemo/Scenes/LovePlusDemo.unity`，直接点击 **Play** 即可运行（Editor 下 `LovePlusResources` 会自动挂载仓库根目录的 `resource/rom/` 与 `resource/extra/`）。
3. **运行 Python 回归测试**：
   ```sh
   # 核心仓库边界与离线打包测试
   python3 -m unittest tests.test_repository_handoff tests.test_offline_release -v

   # 全部 Python 单元测试
   python3 -m unittest discover -s tests -p 'test_*.py'
   ```
4. **运行 Unity Batchmode 冒烟测试示例**（将日志与临时输出统一放入 `Builds/tmp/`）：
   ```sh
   mkdir -p Builds/tmp

   # 全屏过渡、相机与异步相册冒烟测试（需图形上下文，勿加 -nographics）
   "$UNITY_BIN" -batchmode -projectPath "$PWD" \
     -executeMethod LovePlus.Demo.Editor.LovePlusScreenTransitionSmokeTest.RunFromCommandLine \
     -logFile Builds/tmp/smoke-screen-transition.log

   # 启动序列（KONAMI -> ProductionLogo -> 汉化 CESA -> Title）冒烟测试
   LOVEPLUS_EXTERNAL_CONTENT_ROOT="$PWD/resource/rom" \
   "$UNITY_BIN" -batchmode -projectPath "$PWD" \
     -executeMethod LovePlus.Demo.Editor.LovePlusStartupSequenceSmokeTest.Run \
     -logFile Builds/tmp/smoke-startup.log

   # 相机预设宿主冒烟测试（无界面快速运行）
   "$UNITY_BIN" -batchmode -nographics -quit -projectPath "$PWD" \
     -executeMethod LovePlus.Demo.Editor.CameraPresentationHostSmokeTest.RunFromCommandLine \
     -logFile Builds/tmp/smoke-camera-host.log
   ```
   > 其中 macOS 的 `UNITY_BIN` 默认为 `/Applications/Unity/Hub/Editor/2022.3.62f3c1/Unity.app/Contents/MacOS/Unity`，Windows 默认为 `C:\Program Files\Unity\Hub\Editor\2022.3.62f3c1\Editor\Unity.exe`。

### 3.4 构建与改造游戏 UI（请统一使用公共组件库）

开发任何新页面、弹窗、菜单或改造现有界面时，**请务必以 [公共 UI 组件库与界面开发规范](ui-components.md) 为依据构建 UI**：

- **优先复用公共控件**：统一使用 `LovePlusTitleBar`（标题栏）、`LovePlusStandardButton` / `LovePlusTexturedButton`（按钮与底角弧线按钮）、`LovePlusOptionMenuItem` / `LovePlusIconMenuItem`（菜单行）、`LovePlusChoiceButton`（编号选择框）、`LovePlusWindowFrame`（11 种滚动窗口底板）、`LovePlusInformationDialog`（确认/提示/加载弹窗）、`LovePlusScreenTransition`（白/黑整屏过渡）等组件，禁止在业务页面中临时拼装散装贴图或重复维护按钮皮肤。
- **边看边选**：在游戏内开启调试模式后，进入 **「设置 → 调试菜单 → UI 组件」** 可实时交互预览全部控件的常态、按压、选中、禁用与高清素材切换效果。
- **遵循公共契约**：组件默认已接入全局字体（`LovePlusFontBinding`）、高清切换（`LovePlusHighDefinitionUi*`）与固定点击热区，局部字号/尺寸调整只需修改当前实例，不要改动组件全局默认值影响其他页面。

---

## 四、生成资源、发版 Resource Builder 与更新重绘清单

当代码改动仅涉及 C# 逻辑或界面排版时，玩家与开发者均可直接复用现有资源；**但当改动影响 ROM 提取配方、资源目录结构或高清重绘映射时**，需要按需重建资源、发版离线资源构建器（`NLPPResourceBuilder`）并同步更新重绘资源文件表（`redraw-spec`）。

### 4.1 变更影响与联动判断表

| 代码改动类型 | 重建本地 `rom/` 或 `.lpk` | 升级契约并重发 `NLPPResourceBuilder` | 重生成重绘资源文件表（`redraw-spec`） |
| --- | --- | --- | --- |
| 仅改 C# 业务、Bug 修复、UI 布局（未增删/改动提取资源） | 否 | **否**（保持 `resourceVersion` 不变，玩家升级 APK/IPA 无需重导资源） | 否 |
| 修改 ROM 提取配方 / 打包逻辑（如 `LovePlusRomDirectRecipe.py`、`LovePlusRomRebuild.py`、`LovePlusRomDerivedBuilders.py`，或新增提取素材/改变编码格式） | **是** | **是**（升级 `resource_contract.json` 的 `resourceVersion` 并发布新版构建器） | 若增删/变更了可重绘的原版背景、CG 或 UI 贴图，则**是** |
| 新增或调整高清重绘映射（`unity-assets/bootstrap/LovePlusDemo/HighDefinition/UI/**/catalog.json`、`FoodHeaderArt/catalog.json`）或 `extra/` 覆盖槽位 | 按需重打 `extra.lpk` 或增量同步 `extra/` | 仅当 `rom/` 结构或 `extra` 打包契约也变更时需发版 | **是**（必须重跑 `build_spec.py` 同步更新规格清单） |

### 4.2 生成游戏资源（`rom/`、完整 `.lpk` 与 `extra.lpk`）

1. **方式 A：通过 `tools.resource_builder` 生成标准资源包（推荐）**
   与玩家端桌面构建器完全同源，默认开启跨平台一致性模式（macOS / Windows 同源产出）：
   ```sh
   # 生成 rom/ 目录及完整 LovePlus-resources-{version}.lpk
   python3 -m tools.resource_builder \
     --rom /path/to/your_decrypted_rom.cci \
     --patch /path/to/optional_patch.zip \
     --extra resource/extra \
     --output-dir Builds/tmp/resource-out

   # 仅将本地 resource/extra/ 打包为独立的 extra.lpk
   python3 -m tools.resource_builder \
     --pack-extra-only resource/extra \
     --extra-output Builds/PlayerDist/extra.lpk
   ```
   也可直接执行 `python3 -m tools.resource_builder` 启动图形向导（支持暂停与多级断点续传）。

2. **方式 B：通过 `tools.LovePlusPlayerResources` 按分组局部重建（开发调试常用）**
   改动某一类资产（如仅调整 UI/背景、3D 模型或 ROM 直读配方）时，可只重跑受影响的组，避免重复全量语音转码：
   ```sh
   # 仅重跑指定分组（可选：rom-direct、ui-backgrounds、models-anim、scenarios-data、audio-bgm、voice-vorbis）
   python3 -m tools.LovePlusPlayerResources --rebuild-rom \
     --rom /path/to/your_decrypted_rom.cci \
     --patch /path/to/optional_patch.zip \
     --groups rom-direct,ui-backgrounds \
     --output resource/rom
   ```
   本地更新 `resource/rom/` 或 `resource/extra/` 后，可按 [离线发行与资源构建指南](offline-release-guide.md) 使用 `tools/LovePlusResourceSync.py` 或 `tools/LovePlusDevPipeline.py` 将差异增量同步至测试手机。

### 4.3 升级资源契约并构建 / 发版 `NLPPResourceBuilder`

1. **升级资源契约版本号**：
   修改 [`unity-assets/bootstrap/LovePlusDemo/Runtime/resource_contract.json`](../../unity-assets/bootstrap/LovePlusDemo/Runtime/resource_contract.json) 中的 `resourceVersion`（例如从 `"1.0.0"` 升至 `"1.1.0"`）。客户端校验、构建器自身版本及产出的 `LovePlus-resources-{version}.lpk` 均以此文件为唯一真源。
2. **准备内置 FFmpeg（Siren14 + Vorbis）与打包环境**：
   ```sh
   # 编译跨平台同源的独立 Siren14 + Vorbis FFmpeg（Windows 需在 MSYS2 MINGW64 中执行）
   bash tools/resource_builder/scripts/build_bundled_ffmpeg.sh

   # 安装构建器运行与 PyInstaller 打包依赖（需带 Tcl/Tk 8.6+ 的 Python 3.10+）
   pip install -r tools/resource_builder/requirements.txt

   # 校验内置解码器环境并运行单元测试
   python3 -m tools.resource_builder --doctor
   python3 -m unittest tests.test_resource_builder -v
   ```
3. **本机打包免环境独立桌面程序**：
   ```sh
   python3 -m tools.resource_builder.build_standalone
   ```
   所有中间缓存写入 `Builds/tmp/resource-builder-pyinstaller/`，交付成品统一输出至 `Builds/PlayerDist/resource-builder/`：
   - **macOS**：`NLPPResourceBuilder-{version}-macos-{arch}.dmg` 与 `.zip`
   - **Windows**：`NLPPResourceBuilder-{version}-windows-x64.zip`
4. **GitHub Actions 跨平台自动发版**：
   推送 `builder-v<version>` 或 `v<version>` Tag（或在 GitHub Actions 手动触发 [`.github/workflows/resource-builder.yml`](../../.github/workflows/resource-builder.yml)），将自动在 `macos-14`（ARM64）与 `windows-latest`（x64）并行构建并上传安装包。更多说明见 [`tools/resource_builder/README.md`](../../tools/resource_builder/README.md)。

### 4.4 更新重绘资源文件表（Redraw Studio 规格清单）

当代码改动新增/删改了可重绘的 ROM 图片、高清 UI 映射目录（`unity-assets/bootstrap/LovePlusDemo/HighDefinition/UI/**/catalog.json` 等）或 `extra/` 覆盖路径时，必须同步重新生成 Redraw Studio 的零版权规格文件表，确保开发者与重绘工具对齐最新资产清单：

```sh
# 1. 确保本地 resource/rom/（及可选 resource/extra/）已更新至最新版本，然后重新生成规格表：
python3 tools/redraw-studio/scripts/build_spec.py

# 2. 运行 Redraw Studio 测试，验证新规格表字段与校验逻辑通过：
cd tools/redraw-studio && npm test && cd ../..
```

生成的两份零版权清单文件（不含任何原版像素与本机路径，需纳入 Git 提交）：
- [`tools/redraw-studio/spec/redraw-spec-v1.json`](../../tools/redraw-studio/spec/redraw-spec-v1.json)：Redraw Studio CLI 与 Web 工作台读取的机器真源；
- [`tools/redraw-studio/spec/redraw-spec.csv`](../../tools/redraw-studio/spec/redraw-spec.csv)：UTF-8-BOM 格式表格，供开发者与美工直接用 Excel / WPS 查阅核对。

提交前请检查 `git diff tools/redraw-studio/spec/` 确认新增/变更条目的路径、分辨率与 `requireAlpha` 约束准确无误；若总条目数或分类结构变化，顺带更新 [Redraw Studio 使用指南](redraw-studio-guide.md)。

---

## 五、生成 Release 正式版（Android / iOS）

### 5.1 Android Release APK 构建（默认交付配置）

真机验收与发布的 Android 包**默认必须使用 Release 模式**（`LOVEPLUS_RELEASE_DEVELOPMENT=0`，启用 IL2CPP Release C++ 与 `OptimizeSpeed`），禁止把 Development 调试包当作交付包。

#### 第 1 步：通过 Unity 命令行构建未签名/测试签名 Release APK

**macOS (zsh / bash)**：
```sh
OUT_DIR="Builds/tmp/apk-build"
mkdir -p "$OUT_DIR" Builds/Release

LOVEPLUS_RELEASE_OUTPUT="$OUT_DIR" \
LOVEPLUS_RELEASE_VERSION="1.0.1" \
LOVEPLUS_RELEASE_VERSION_CODE="101" \
LOVEPLUS_RELEASE_DEVELOPMENT="0" \
/Applications/Unity/Hub/Editor/2022.3.62f3c1/Unity.app/Contents/MacOS/Unity \
  -batchmode -nographics -quit \
  -projectPath "$PWD" \
  -executeMethod LovePlus.Demo.Editor.LovePlusOfflineBuilder.BuildApkFromCommandLine \
  -logFile Builds/tmp/build-apk.log

# 还原构建过程临时写入的 ProjectSettings 版本号
git checkout -- ProjectSettings/ProjectSettings.asset
```

**Windows (PowerShell)**：
```powershell
$env:LOVEPLUS_RELEASE_OUTPUT = "Builds\tmp\apk-build"
$env:LOVEPLUS_RELEASE_VERSION = "1.0.1"
$env:LOVEPLUS_RELEASE_VERSION_CODE = "101"
$env:LOVEPLUS_RELEASE_DEVELOPMENT = "0"
New-Item -ItemType Directory -Force -Path $env:LOVEPLUS_RELEASE_OUTPUT, "Builds\Release" | Out-Null

& "C:\Program Files\Unity\Hub\Editor\2022.3.62f3c1\Editor\Unity.exe" `
  -batchmode -nographics -quit `
  -projectPath (Get-Location).Path `
  -executeMethod LovePlus.Demo.Editor.LovePlusOfflineBuilder.BuildApkFromCommandLine `
  -logFile "Builds\tmp\build-apk.log"

git checkout -- ProjectSettings/ProjectSettings.asset
```

#### 第 2 步：对齐、正式签名并校验 APK

> **安全红线**：签名密钥（`.jks` / `.keystore`）与密码文件必须保存在仓库目录**之外**，严禁放入仓库或 `Builds/` 目录！

```sh
# 1. 4 字节 zipalign 对齐
zipalign -f 4 Builds/tmp/apk-build/LovePlus.apk Builds/tmp/apk-build/LovePlus-aligned.apk

# 2. 使用正式签名密钥签名并输出至 Builds/Release/
SHORT_SHA="$(git rev-parse --short HEAD)"
apksigner sign \
  --ks /path/outside/repo/loveplus-release.jks \
  --ks-key-alias <your-alias> \
  --ks-pass "file:/path/outside/repo/keystore-password.txt" \
  --key-pass "pass:$(tr -d '\r\n' < /path/outside/repo/keystore-password.txt)" \
  --out "Builds/Release/NLPP-1.0.5-${SHORT_SHA}.apk" \
  Builds/tmp/apk-build/LovePlus-aligned.apk

# 3. 核验签名证书与 APK SHA-256
apksigner verify --print-certs "Builds/Release/NLPP-1.0.5-${SHORT_SHA}.apk"
shasum -a 256 "Builds/Release/NLPP-1.0.5-${SHORT_SHA}.apk"
```

#### 第 3 步：安装到真机并做存档安全核对

```sh
# 覆盖安装（保留已有资源与 LovePlusSaves 存档）
adb install -r "Builds/Release/NLPP-1.0.5-${SHORT_SHA}.apk"

# 校验安装后的远端 base.apk 哈希与本地 APK 一致
REMOTE_APK="$(adb shell pm path dev.yseternal.loveplus | head -n 1 | sed 's/^package://;s/\r$//')"
adb shell sha256sum "$REMOTE_APK"
```

如需将本机修改后的 `extra/` 或资源差异增量同步到测试手机，请查阅 [离线发行与资源构建指南](offline-release-guide.md) 或使用 `tools/LovePlusResourceSync.py` / `tools/LovePlusDevPipeline.py`。

### 5.2 iOS Release Xcode 工程导出与未签名 IPA 打包（仅 macOS）

```sh
LOVEPLUS_RELEASE_OUTPUT="Builds/iOS/release" \
LOVEPLUS_RELEASE_VERSION="1.0.6" \
LOVEPLUS_RELEASE_VERSION_CODE="1060" \
LOVEPLUS_RELEASE_DEVELOPMENT="0" \
/Applications/Unity/Hub/Editor/2022.3.62f3c1/Unity.app/Contents/MacOS/Unity \
  -batchmode -nographics -quit \
  -projectPath "$PWD" \
  -executeMethod LovePlus.Demo.Editor.LovePlusOfflineBuilder.BuildIosFromCommandLine \
  -logFile Builds/tmp/build-ios.log
```

- **本机 Xcode 签名安装**：在 Xcode 中打开 `Builds/iOS/release/Xcode/Unity-iPhone.xcodeproj`，配置自己的签名 Team 即可直接编译安装至真机。
- **构建供玩家自行签名的 Release `.ipa`（带基础 Ad-hoc 签名段）**：
  为避免完全无 `LC_CODE_SIGNATURE` 裸二进制在部分 iOS 14+ 自签 / TrollStore 环境下触发系统服务兼容性问题，打包 `unsigned.ipa` 时请在编译后对 `Frameworks` 与主 `.app` 执行一次标准 Ad-hoc 签名（`codesign --force --sign -`，不含任何私有 Entitlements，重签工具可正常覆盖）：

```sh
SHORT_SHA="$(git rev-parse --short HEAD)"
DERIVED_DIR="Builds/iOS/release/DerivedData"
STAGE_DIR="Builds/tmp/ipa-stage"
rm -rf "$STAGE_DIR" && mkdir -p "$STAGE_DIR/Payload" Builds/Release

xcodebuild \
  -project Builds/iOS/release/Xcode/Unity-iPhone.xcodeproj \
  -scheme Unity-iPhone \
  -configuration Release \
  -sdk iphoneos \
  -derivedDataPath "$DERIVED_DIR" \
  CODE_SIGN_IDENTITY="" CODE_SIGNING_REQUIRED=NO CODE_SIGNING_ALLOWED=NO \
  build

cp -R "$DERIVED_DIR/Build/Products/Release-iphoneos/NLPP.app" "$STAGE_DIR/Payload/NLPP.app"
find "$STAGE_DIR/Payload/NLPP.app/Frameworks" -maxdepth 1 \( -name "*.framework" -o -name "*.dylib" \) \
  -exec codesign --force --sign - --timestamp=none {} \;
codesign --force --sign - --timestamp=none "$STAGE_DIR/Payload/NLPP.app"

(cd "$STAGE_DIR" && ditto -c -k --sequesterRsrc --keepParent Payload \
  "$OLDPWD/Builds/Release/NLPP-1.0.6-${SHORT_SHA}-unsigned.ipa")
rm -rf "$STAGE_DIR"
```

---

## 六、如何使用游戏中的调试模式（Debug Mode）

游戏内置了面向开发与测试验收的**调试模式**，无需重编 APK 即可在真机上快速定位脚本、画面、帧率与资源问题。

### 6.1 开启与关闭方式
- **默认状态**：Unity Editor 与 Development 包默认开启；Release 正式包默认**关闭**。
- **手动切换**：进入游戏任意界面的 **「设置 → 关于 → 调试模式」**，点击即可在 `ON / OFF` 间切换（设置会持久化保存）。

### 6.2 调试菜单入口与功能清单

开启调试模式后，可在 **标题页「设置 → 调试菜单」** 或 **恋人模式实时房间「设置 → 调试菜单」** 中进入调试菜单：

| 调试项 | 说明与典型用途 |
| --- | --- |
| **FPS 显示（开启 / 关闭）** | 在屏幕右下角显示实时 `FPS \| max ms` 帧率与单帧峰值耗时，用于排查掉帧与卡顿 |
| **解锁图集（开启 / 关闭）** | 临时解锁图集中的全部事件、回忆、迷你剧、梦境、特别画廊与幻灯片供调试预览（默认关闭，不污染玩家真实存档进度） |
| **扩展资源 `extra`（开启 / 关闭）** | 将已挂载目录下的 `extra` 与 `extra.disabled` 互换（重启生效），一键对比纯原版 SD 画面与高清重绘效果 |
| **剧本库（Script Bank）** | 按剧本编号与入口点（如 `a151`、`t061`、`t900`）直接回放任意 `.sbin2` 剧情片段，快速复现特定台词、镜头或背景问题 |
| **相机测试（Camera Test）** | 直接进入相机视图验证镜头预设、景别、陀螺仪、描边与快门保存流程 |
| **亲密互动测试（Interaction Test）** | 选择三位女主角之一直接进入亲密互动测试流程 |
| **约会 / 旅行调试** | 快速跳转约会与旅行各类测试分类，无需推进前置日程 |
| **旅行梦境调试** | 单独回放与排查旅行过夜梦境演出 |
| **语音／吹气测试** | 选择三位女主角之一，在独立临时副本中直接进入全游戏 8 类含麦克风吹气与中日离线语音识别的代表性实机场景（3D 拍照、温泉吹雾、普通梦境吹气/问答、L+ 实时语音对话、`922` 叫名字、`925` 道歉与告白），并显示实时音量与转写回显浮层 |
| **天气测试（Weather Debug）** | 切换晴/雨/雪等天气粒子与风场效果 |
| **UI 组件预览（UI Components）** | 集中预览项目公共按钮、弹窗、菜单行与窗口样式（与 [`ui-components.md`](ui-components.md) 对应） |
| **恋人实时时钟 / 玩家数据调试** | 仅在读取恋人存档后的**实时房间**中生效，用于修改当前游戏时钟、好感/状态与调试数值 |

### 6.3 剧情界面的隐藏调试快捷操作与持久化诊断日志
- **顶栏徽章点击**：开启调试模式后，在剧情/房间界面点击顶栏左侧**季节/日期徽章**或**进度徽章**，可直接查看/调整当前进度，或在实时剧情中查看正在执行的脚本对象、块标签与状态。
- **常驻持久化飞行记录仪日志（`<persistentDataPath>/logs/`）**：
  - 应用默认常驻启用零主线程磁盘 I/O 的 `LovePlusDiagnosticLogger`，在独立后台低优先级线程异步记录会话环境、模式与界面流转、`ScenarioRuntime` 指令/条件分支/选项与挂起恢复流水（仅记录逻辑 ID 与语音编号，绝不打印原版台词正文并自动脱敏本机路径与玩家自定义姓名）、主线程卡死 Watchdog（前台无响应 `> 3s` 自动刷盘）、剧情异步软锁告警、单帧 `>= 100ms` 卡顿尖峰及 60 秒内存/帧率心跳。
  - **20 MB 双池限额滚动**：日志目录总硬上限为 **20 MB**（常规会话池 **15 MB** + 异常/崩溃保护池 **5 MB**；单段文件上限 **2.5 MB**）。若会话发生未捕获异常、主线程卡死或前台异常闪退，下次启动会自动识别（在 Android 11+ 同步读取系统 `ApplicationExitInfo` 历史退出原因）并将其提升至 `abnormal-*.log` 保护池，避免后续多次重启冲掉事故现场。
  - **手机直接提取路径**：Android 位于 `/Android/data/dev.yseternal.loveplus/files/logs/`（可通过电脑 USB、`adb pull` 或文件管理器拷出）；iOS 因已开启 `UIFileSharingEnabled`，可直接在系统 **「文件」App → 我的 iPhone → NLPP → logs** 或 macOS Finder / Windows Apple Devices 中提取。
- **「关于」页问题反馈与导出日志**：在 **「设置 → 关于」** 中可查阅「已知问题」（读取 [`docs/known-issues.txt`](../known-issues.txt)）、点击「反馈」复制最近诊断摘要并跳转 GitHub Issue，或点击 **「导出日志」** 通过后台异步压缩进度弹窗将全部持久化日志与诊断摘要（默认勾选附带仅含 JSON 状态的存档数据，自动排除 `photographs/` 与 `*.3ds/` 个人媒体目录）打包为 `NLPP-Diag-*.zip` 直接保存到手机存储。

---

## 七、如何提交 PR 与 PR 规范

完整条款与项目贡献指南见仓库根目录 [`CONTRIBUTING.md`](../../CONTRIBUTING.md)，开发与 AI 协作硬约束见 [`AGENTS.md`](../../AGENTS.md)。

### 7.1 分支与提交规范
1. **双分支定位与建分支流程**：
   - `main` 为受保护的稳定发版分支，仅用于发版与打 tag；`develop` 为日常开发与社区 PR 集成分支。**禁止直接在 `main` 或 `develop` 上提交代码**。
   - 每次开发前先拉取最新 `origin/develop` 并创建单一职责分支（`git fetch origin && git checkout -b <type>/<topic> origin/develop`），按类型命名：
     - `feat/<topic>`：新功能或原版机制还原
     - `fix/<topic>`：Bug 修复或原版表现对齐
     - `perf/<topic>`：渲染、音频、加载或内存性能优化
     - `refactor/<topic>`：不改变外部行为的代码重构
     - `docs/<topic>`：文档补充与修正
     - `chore/<topic>`：构建、CI、依赖或仓库合规维护
     - `hotfix/<topic>`：已发布版本的紧急线上修复（基于 `origin/main`，合入 `main` 后须同步回 `develop`）
   - 多任务并行时可在仓库目录之外使用 `git worktree` 隔离工作区；PR 目标分支统一设为 `develop`，提交前先 `git rebase origin/develop` 同步集成分支，合入后及时清理已合并分支。
   - 当 `develop` 验证稳定准备发版时，由维护者通过 `develop → main` PR 合入并打版本 tag。
2. **Commit 规范**：使用 [Conventional Commits](https://www.conventionalcommits.org/) 风格，例如：
   - `fix(camera): offload PNG encoding and album save from shutter frame`
   - `perf(audio): prebake bgm gain on mobile and raise dsp buffer to 1024`
   - `docs(guide): update developer setup and branch workflow`

### 7.2 必须遵守的 PR 审核规则
1. **版权与安全零容忍**：
   - 严禁提交任何 3DS ROM、`code.bin`、原版提取图片/音频/模型/剧本、商业字体、汉化补丁或对原版 CG/背景的高清重绘成品；
   - 严禁提交 `.jks` / `.keystore` / `.p12` / `.env` / 密码文件，以及任何开发机绝对路径（如 `/Users/...`、`C:\Users\...`）；
   - 新增第三方库或字体须确认与 MIT / SIL OFL 1.1 兼容并同步更新 [`licenses/THIRD_PARTY_LICENSES.txt`](../../licenses/THIRD_PARTY_LICENSES.txt)。
2. **遵循原版契约与公共 UI 组件规范，拒绝硬编码修补**：
   - 角色换装、发型、表情、动作、背景与剧情流转必须以原版 `.sbin2` / `code.bin` 查表与状态契约为依据，避免按单个场景或角色名写死特判；
   - 新增或修改游戏界面时须复用 [公共 UI 组件库](ui-components.md) 中的控件与样式，若需新增通用样式或变体，应沉淀至公共组件并同步补充 `ui-components.md` 及对应冒烟测试。
3. **维护 Unity `.meta` 与资源路径边界**：
   - 新增、移动或重命名 Unity 脚本/资源时必须同步提交对应 `.meta`，禁止通过删除 `.meta` 修引用；
   - 所有临时产物与构建输出仅允许使用 `Builds/`，严禁在仓库根目录写入 `build/`。
4. **资源契约与重绘清单同步**：
   - 若改动影响了 ROM 提取配方或资源目录结构，须确认是否需要升级 `resource_contract.json` 的 `resourceVersion`、同步验证 `tests.test_resource_builder`，并在发版说明中注明需配合新版 `NLPPResourceBuilder` 重建资源；
   - 若改动增删了可重绘贴图或高清映射目录，须同步运行 `python3 tools/redraw-studio/scripts/build_spec.py` 更新 `redraw-spec-v1.json` / `redraw-spec.csv` 并随 PR 提交。
5. **严格区分验证级别，如实记录**：
   - PR 描述中须写明**问题原因、改动方案、影响范围**，以及分别说明以下四项验证结果：**代码自查 / Python 单元测试 / Unity Batchmode 冒烟测试 / 真机实测**（因缺少本地素材导致的跳过不能写为“通过”）；
   - 关联对应 GitHub Issue（如 `Closes #42`），涉及目录结构、公共契约或构建流程变动时同步更新 `docs/` 与 `AGENTS.md`。

### 7.3 提交 PR 前的本地自检命令

```sh
# 1. 检查修改范围，确认无无关文件、本机路径或 build/ 目录
git status -s
git diff | grep -E "^\+.*(/Users/|C:\\\\Users\\\\|\"build/)" || echo "CLEAN"

# 2. 运行核心仓库边界与离线打包测试
python3 -m unittest tests.test_repository_handoff tests.test_offline_release -v

# 3. 如有 C# 修改，在 Unity Editor 确认零编译错误并运行相关 Editor/*SmokeTest.cs
```

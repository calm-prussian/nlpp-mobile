# 离线发行与真机资源同步指南

本指南面向在本地配置了完整 Unity 与 Android 开发环境的贡献者，说明开发机资源导入目录组织、Unity AssetBundle / APK 离线构建，以及通过 ADB 向测试手机做增量资源同步的工作流。

- **普通玩家安装与 `.lpk` 资源包构建**：请参阅 [玩家离线资源构建与安装指南](player-guide.md)（无需 Unity 或 Python 环境）。
- **纯 Python 原版 ROM 直出重建管线**：请参阅 [玩家资源重建与迁移原理](player-resource-rebuild.md)。
- **跨平台开发环境与 Release 正式签名流程**：请参阅 [开发者指南](developer-guide.md)。

---

## 一、开发机资源目录与 Unity 导入链接

仓库遵循零原版版权素材入仓原则：大体积素材与提取输入全部保存在被 Git 忽略的本地 `resource/`、`unity-assets/` 与 `extracted/` 目录中，所有构建与临时产物统一输出到 `Builds/`（严禁新建或写入 `build/`）。

```text
resource/
  rom/                         # 从自备已解密 3DS 镜像离线重建出的原版直读资源库
  extra/                       # 可选高清背景、事件 CG、UI 覆盖与开源扩展字体
  bootstrap/                   # 启动字体、着色器与基础引导资源
  unity/LovePlusDemo/          # 可选 Unity 导入源（高清资源 / 编辑器捕获引用）
  audio/voice/vorbis64/        # 64k Vorbis 语音转码缓存与哈希凭据
Builds/
  compiled/android/            # Android AssetBundles 与 unity-index.json
  compiled/ios/                # iOS AssetBundles 与 unity-index.json
  audio-native/                # 原生 Vorbis 插件编译缓存
  asr-native/                  # 离线语音识别插件编译缓存
  anim-native/                 # 原生 C++17 动画求值插件编译缓存
  Release/                     # Android Release 交付包输出目录
  iOS/                         # iOS Xcode 导出工程目录
  PlayerDist/                  # NLPPResourceBuilder 与 extra.lpk 交付目录
  tmp/                         # 临时构建缓存与测试日志（可随时整目录删除）
```

在本地准备好开发素材后，运行以下命令建立或恢复 Unity 导入链接（保留已有 `.meta` 与 GUID，幂等可重复执行）：

```sh
python3 -m tools.LovePlusOfflineRelease organize
```

- 同一逻辑资源仅保留唯一 Unity 导入路径，避免 GUID 冲突。
- 少量随仓库版本控制的绿区着色器、开源字体许可与纯 JSON 引擎契约清单维护在 [`tools/offline_tracked_sources.json`](../../tools/offline_tracked_sources.json) 中，由 `tests.test_repository_handoff` 自动守护。

---

## 二、原生 Vorbis 解码器与语音资源迭代

运行时通过 [`runtime/audio/loveplus_vorbis.c`](../../runtime/audio/loveplus_vorbis.c) 封装官方 `libogg 1.3.6` / `libvorbis 1.3.7`，从 `.lpar` 分片按偏移流式解码 Ogg Vorbis 语音（单条独立解码并校验采样帧数，内置 LRU 上限缓存）。

```sh
# 编译 macOS Editor (Universal) 与 Android ARM64 原生音频、离线语音识别与动画求值插件
python3 -m tools.LovePlusBuildVorbis
python3 -m tools.LovePlusBuildAsr
python3 -m tools.LovePlusBuildNativeAnim

# 如需编译 iOS ARM64 静态库（仅 macOS + Xcode）
python3 -m tools.LovePlusBuildVorbis --platform ios
python3 -m tools.LovePlusBuildAsr --platform ios
python3 -m tools.LovePlusBuildNativeAnim --platform ios
```

生成的 `.dylib` / `.so` / `.a` 二进制文件均在 `.gitignore` 中忽略，仅对应的 Unity `.meta` 与许可证保留在版本控制内。

---

## 三、离线构建与归档校验命令

在仓库根目录执行（执行前请先关闭占用同一工程的 Unity Editor）：

```sh
# 1. 恢复/检查 Unity 导入链接
python3 -m tools.LovePlusOfflineRelease organize

# 2. 构建原生音频插件、平台分包与 Release APK（默认不打包完整运输归档）
python3 -m tools.LovePlusOfflineRelease build \
  --version 1.0.0 --version-code 100 \
  --content resource/runtime-content/vorbis64-v1 \
  --note "填写本次资源或代码变更说明"

# 3. 单独打包离线资源归档并做全条目大小与 SHA-256 校验
python3 -m tools.LovePlusOfflineRelease pack \
  --version 1.0.0 \
  --content resource/runtime-content/vorbis64-v1 \
  --output Builds/Release/1.0.0

python3 -m tools.LovePlusOfflineRelease verify \
  --archive Builds/Release/1.0.0/LovePlus-resources.lpcontent
```

> **提示**：面向公开发行的玩家端现已统一采用零 AssetBundle 的 **`.lpk` 资源包契约**（由 [`tools.resource_builder`](../../tools/resource_builder/README.md) 生成 `LovePlus-resources-{version}.lpk` 与 `extra.lpk`）。上述 `LovePlusOfflineRelease` 主要用于开发机内部编译验证、AssetBundle 回归与 ADB 增量同步。

常用 Unity 命令行入口：
- 仅构建 APK：`LovePlus.Demo.Editor.LovePlusOfflineBuilder.BuildApkFromCommandLine`
- 仅导出 iOS Xcode 工程：`LovePlus.Demo.Editor.LovePlusOfflineBuilder.BuildIosFromCommandLine`
- 构建外置 Android Bundles：`LovePlus.Demo.Editor.LovePlusOfflineBuilder.BuildBundles`

---

## 四、Android 真机资源增量同步（开发调试常用）

日常在开发机调整 `extra/` 高清贴图、UI 映射或局部资源时，无需每次重新打包数 GB 的完整 `.lpk`，可直接通过 USB（ADB）做基于 SHA-256 的设备端增量同步：

```sh
# 先在手机端正常保存并退出游戏；多台设备连接时附加 --serial <设备序列号>
python3 -m tools.LovePlusOfflineRelease sync \
  --content resource/runtime-content/vorbis64-v1 \
  --version 1.0.0 \
  --note "增量同步调试资源"
```

也可以直接使用独立同步工具 [`tools/LovePlusResourceSync.py`](../../tools/LovePlusResourceSync.py) 同步 `resource/` 目录差异。

**增量同步安全机制**：
1. **按 SHA-256 精确求差**：以手机 `loveplus-content-root.txt` 当前激活目录为基线，在设备内部克隆未变更文件到独立暂存目录，仅通过 USB 推送新增或修改的文件。
2. **全量校验与原子切换**：在设备端对目标目录全部文件校验 SHA-256 并修正目录读取权限后，才将目录提交至 `LovePlusContent/versions/<contentId>` 并原子更新 `loveplus-content-root.txt`。
3. **存档与回退保护**：同步全程不触碰 `LovePlusSaves` 存档与玩家相册；中途断线或校验失败不会切换激活目录，必要时可通过 `loveplus-content-root.txt.previous` 回退上一版资源。

---

## 五、ADB 推送大文件后系统选择器看不到的排障方法

通过 `adb push` 直接将 `.lpk` 资源包推入部分 Android 手机的 `/sdcard/Download/` 后，系统 MediaStore 可能尚未刷新索引，导致游戏调用系统文件选择器（`ACTION_OPEN_DOCUMENT`）时看不到刚推入的文件。此时只需触发一次媒体扫描广播（路径与实际推送位置保持一致）：

```sh
adb shell am broadcast \
  -a android.intent.action.MEDIA_SCANNER_SCAN_FILE \
  -d file:///storage/emulated/0/Download/LovePlus-resources-1.0.0.lpk
```

重新打开系统文件选择器即可正常看到并选中该资源包。

---

## 六、离线打包与导入回归测试

```sh
# 运行仓库边界与离线打包核心 Python 测试
python3 -m unittest tests.test_repository_handoff tests.test_offline_release -v

# 运行全部 Python 单元测试
python3 -m unittest discover -s tests -p 'test_*.py' -v
```

Unity Batchmode 导入冒烟测试入口：
- `LovePlus.Content.Editor.OfflineContentSmokeTest.RunFromCommandLine`
- `LovePlus.Content.Editor.OfflineBundleSmokeTest.RunFromCommandLine`

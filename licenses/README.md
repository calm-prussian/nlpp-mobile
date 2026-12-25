# 第三方版权声明与合规许可文件

本目录集中存放本项目在分发 **APK / 应用安装包** 与 **`extra` 补充资源包** 时需要随附的第三方字体及开源库许可证全文。

## 发行附带方式

- **随 APK / 发布压缩包一并附带**：可直接拷贝本目录下的 [`THIRD_PARTY_LICENSES.txt`](THIRD_PARTY_LICENSES.txt)（单文件汇总版），或连同整个 `licenses/` 目录一起放在发布包中与 APK 同级。
- **单独分发 `extra` 资源包时**：至少附带 [`fonts/extra/`](fonts/extra/) 下的对应许可文本（或整份 `THIRD_PARTY_LICENSES.txt`）。
- **上架应用商店（如 Google Play / App Store）时**：除随包保留外，建议在应用内「关于 / 第三方开源许可」页展示 `THIRD_PARTY_LICENSES.txt` 内容。

## 目录结构

| 路径 | 内容 | 对应交付载体 |
| --- | --- | --- |
| `THIRD_PARTY_LICENSES.txt` | 全部字体与第三方运行库版权声明及协议全文汇总 | APK / 完整发布包 |
| `fonts/bootstrap/` | 应用内置字体（寒蝉全圆体、霞鹜文楷、Noto Sans CJK JP，以及源自 Noto Sans/Serif CJK SC 的 `LovePlusMailSC` / `LovePlusHomeSongSC` 子集） | APK / iOS 应用内置 |
| `fonts/extra/` | `extra` 可选字体许可文本 | `extra` 资源包 |
| `libraries/` | 运行时与桌面资源构建器开源库许可（libogg/libvorbis、whisper.cpp/ggml、Unity glTFast、Yarn Spinner for Unity、Newtonsoft.Json、CustomTkinter） | APK / iOS 应用内置及桌面资源构建器 |

## 字体合规清单与注意事项

### 1. 标准 SIL OFL 1.1 字体（可放心随游戏分发）

- **内置字体**：`chill-round-f`（寒蝉全圆体）、`lxgw-wenkai`（霞鹜文楷）、`noto-original`（Noto Sans CJK JP）、`LovePlusMailSC-Regular`、`LovePlusHomeSongSC-Regular`
- **外置字体**：`chill-round-m`（寒蝉半圆体）、`lxgw-975-yuan`（霞鹜 975 圆体）、`jiangcheng-rounded`（江城圆体）、`jf-openhuninn`（jf open 粉圆）、`lxgw-marker`（霞鹜漫黑）、`glow-sans`（未来荧黑）、`line-seed-jp`（LINE Seed JP）、`genjyuu-gothic`（源柔黑体，同时附带 M+ FONTS `LICENSE_E`）、`han-sans-sc`（思源黑体静态固化衍生版，已改名为 `LovePlus Han Sans SC` 避开保留名 `Source`）、`sarasa-ui-sc`（更纱黑体 UI）

**SIL OFL 1.1 合规红线**：
1. 禁止单独出售字体文件本身（随软件/游戏免费或捆绑分发允许）。
2. 分发副本时必须随附版权声明和 OFL 1.1 协议全文。
3. 未修改的字体在重新构建资源时应保持原字节拷贝，不要在保留原字体名（Reserved Font Name）的情况下修改字体文件；若做子集化或可变字体固化，必须避开上游保留字体名（如已对 `LovePlus Han Sans SC`、`LovePlus Home Song SC`、`LovePlus Mail SC` 所做的处理）。

### 2. 已移除项记录

- **`dwpi-mincho`（IPAmjMincho / `ipamjm.ttf`）**：已移除。该字体采用 IPA Font License Agreement v1.0，对改名和修改后的再分发限制严格，不纳入本项目分发。
- **`huiwen-mincho`（汇文明朝体）**：已移除。该字体采用作者个人声明授权而非国际标准开源协议，已一并移除以确保本项目随附的全部字体 100% 遵循标准 **SIL OFL 1.1** 协议。

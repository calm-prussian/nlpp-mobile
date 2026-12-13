# 贡献指南（Contributing Guide）

感谢你关注并参与本项目！在提交 Issue 或 Pull Request 之前，请先阅读以下规范与红线。

---

## 1. 版权与合规红线（必须遵守）

本项目是面向技术研究与个人备份游玩的开源 Unity 运行时，**严格遵守以下底线**：

- **禁止提交任何受版权保护的原版素材**：包括但不限于 3DS ROM（`.3ds` / `.cci` / `.cia`）、`code.bin`、原版贴图/音频/模型/剧本、官方电子手册、商业字体、第三方汉化补丁包及 AI 对原版 CG/背景的高清重绘成品图。
- **禁止在 Issue / PR / 评论中分享盗版下载链接或解密密钥**。
- **禁止提交个人隐私与签名凭证**：包括签名密钥（`.keystore` / `.jks` / `.p12` / `.key`）、本地配置文件（`config.local.json`、`.env`）以及本机绝对路径（如 `/Users/<name>/...`、`C:\Users\...`）。
- 新增第三方代码或字体依赖时，必须核实其开源协议与本项目（MIT）及分发要求兼容，并同步更新 [`licenses/THIRD_PARTY_LICENSES.txt`](licenses/THIRD_PARTY_LICENSES.txt)。

---

## 2. 开发环境准备

- **Unity**：以 [`ProjectSettings/ProjectVersion.txt`](ProjectSettings/ProjectVersion.txt) 为准（当前为 `2022.3.62f3c1`），需安装 Android Build Support（含 SDK / NDK / OpenJDK）。
- **Python**：Python 3.9+（核心重建与测试工具使用 `numpy`、`Pillow`）。
- **原生插件**：参考 [`runtime/audio/README.md`](runtime/audio/README.md) 与 [`runtime/native/README.md`](runtime/native/README.md)。
- 详细配置与离线资源重建见 [`docs/guide/developer-guide.md`](docs/guide/developer-guide.md) 与 [`docs/guide/player-guide.md`](docs/guide/player-guide.md)。

---

## 3. 分支与提交规范

- 默认主分支为 `main`（或当前集成分支 `develop`）；请从最新基线创建特性/修复分支，例如：
  - `feat/<topic>`：新功能或系统还原
  - `fix/<topic>`：缺陷修复或原版行为对齐
  - `docs/<topic>`：文档修订
  - `chore/<topic>`：构建、依赖或合规维护
- Commit 信息建议采用 [Conventional Commits](https://www.conventionalcommits.org/) 格式（如 `fix(save-import): preserve per-slot photo isolation`）。
- 移动或新增 Unity 源码/资源时，请一并维护对应的 `.meta` 文件，切勿通过删除 `.meta` 解决引用问题。

---

## 4. 提交 PR 前的检查清单

1. **运行本地测试**：
   ```sh
   python3 -m unittest tests.test_repository_handoff tests.test_offline_release -v
   python3 -m unittest discover -s tests -p 'test_*.py'
   ```
2. **如修改了 Unity C# 逻辑**：在 Unity Editor 中确认无编译错误，并运行相关模块 `Editor/*SmokeTest.cs`。
3. **检查变更范围**：确认 `git status` 与 `git diff` 中不含无关改动、大体积二进制文件、本机路径或临时日志。
4. **同步文档**：涉及目录结构、公共契约或构建流程变更时，同步更新 `docs/` 与 [`AGENTS.md`](AGENTS.md)。

---

## 5. Bug 报告与跟踪

使用 [GitHub Issues](https://github.com/dongxuan/nlpp-mobile/issues) 管理 Bug。提交前先搜索相同现象，有现成 Issue 就在原条目补充复现信息。

通过 [Bug 报告表单](https://github.com/dongxuan/nlpp-mobile/issues/new?template=bug_report.yml) 提交新问题，并使用 `bug` 标签。写明运行平台、应用版本、复现步骤、实际表现和预期表现。将可分享的截图直接附在 Issue 正文中，可先压缩并确保界面文字可读。原因或原版行为尚未核实时，标为待确认。

后续进展、修复和验证结果都更新在对应 Issue 中。修复 PR 可用 `Closes #编号` 关联，验证完成后在 Issue 留下结果。

协作者和 AI 可以用 `gh issue list --label bug --state open` 获取待处理列表，用 `gh issue view <编号>` 读取正文。私有仓库的截图需要仓库读取权限。使用 API 时，可通过 `gh api 'repos/{owner}/{repo}/issues/<编号>' -H 'Accept: application/vnd.github.html+json' --jq .body_html` 从渲染后的正文读取图片链接。

---

## 6. 许可协议

向本项目提交代码即表示你同意所提交的原创贡献以根目录 [`LICENSE`](LICENSE)（MIT License）发布。

# LovePlus Redraw Studio 使用指南（高清重绘、对比审阅与规格校验）

**LovePlus Redraw Studio**（位于 [`tools/redraw-studio/`](../../tools/redraw-studio/)）是面向本地离线重绘的开源 Node.js 工具，用于从你自己合法转储并重建的 `rom/` 目录中提取可重绘原图，支持 **AI 批量辅助重绘** 与 **外部手绘/修图导入** 两种方式，提供浏览器端滑动/叠层审阅与官方规格强校验，最终输出可直接交由 `NLPPResourceBuilder` 打包为 `extra.lpk`。

> 不必重绘全部图片：你可以只重绘最喜欢的几张背景、事件 CG 或界面图标，未提供的资源游戏会自动无缝回退显示原版画面。

---

## 一、安全与开源透明设计

- **零强制第三方依赖**：提取、规格校验、AI 接口调用与本地网页服务全部基于 **Node.js ≥ 18 原生标准库**（`node:fs`、`node:http`、内置 `fetch`），无需安装闭源二进制即可运行。
- **全部网络请求集中且可读**：所有外发请求仅存在于 `tools/redraw-studio/providers/` 下 4 个几十行源码的文件中，可逐行审计：
  - `providers/dashscope.mjs` → 仅请求 `ALIYUN_BASE_URL`（阿里云百炼 / Qwen-Image / 万相）
  - `providers/seedream.mjs` → 仅请求 `ARK_BASE_URL`（火山方舟 / 豆包 Seedream）
  - `providers/openai.mjs` → 仅请求 `OPENAI_BASE_URL`（OpenAI 或任意 OpenAI 兼容接口）
  - `providers/gemini.mjs` → 仅请求 `GEMINI_BASE_URL`（Google Gemini 原生生图接口）
- **仅监听本机 `127.0.0.1`**：网页界面绝不读取或回传 `.env` 中的 API Key 明文（接口仅返回各平台是否已配置）。

---

## 二、官方可重绘规格表（共 2,649 条）

工作台内置零版权素材的完整规格清单：
- 机器规格真源：[`tools/redraw-studio/spec/redraw-spec-v1.json`](../../tools/redraw-studio/spec/redraw-spec-v1.json)
- 表格查阅版（Excel / Numbers 直接打开）：[`tools/redraw-studio/spec/redraw-spec.csv`](../../tools/redraw-studio/spec/redraw-spec.csv)

| 分类 (`category`) | 数量 | 说明与推荐等级 |
| --- | --- | --- |
| `backgrounds` | 1,310 张 | 全部场景背景图（**Tier 1 整图 1:1 替换**，最推荐新手入门） |
| `event_sprites` | 494 张 | 事件 CG 与剧情插图（**Tier 1 整图 1:1 替换**，已自动裁掉 3DS 无效填充边） |
| `ui` | 845 张 | 菜单、按钮、图标与启动图（包含 **Tier 1 整图替换** 与 **Tier 2 图集对齐**；Tier 2 需参考 `sourceBounds` / `targetBounds` 边界框） |

每条规格均明确规定了：目标相对路径（`targetPath`，如 `HighDefinition/Backgrounds/...`）、真实二进制格式（`jpg` / `png`，不能仅改文件后缀）、推荐尺寸、允许长边范围（`min_long_edge` ~ `max_long_edge`）、宽高比误差上限（`aspect_tolerance`）以及是否必须保留透明通道（`require_alpha`）。

---

## 三、安装与前置准备

1. **安装 Node.js ≥ 18**（macOS / Windows / Linux 均可，官网下载 LTS 版本即可）。
2. **准备本地 `rom/` 目录**：先按照 [玩家离线资源构建与安装指南](player-guide.md) 用 `NLPPResourceBuilder` 完成第 3 步，获得本机已解包的 `rom/` 目录。
3. **进入工作台目录（可选安装 `sharp`）**：
   ```sh
   cd tools/redraw-studio

   # 可选：安装 sharp 启用自动等比缩放与格式后处理（不安装也能运行全部核心功能）
   npm install
   ```
4. **（仅使用 AI 生图时需要）配置本地 `.env`**：
   ```sh
   cp .env.example .env
   ```
   编辑 `.env`（已被 `.gitignore` 忽略，绝不会提交到 Git），填入你使用的任意一个或多个平台 API Key，并可按需设置默认模型 `REDRAW_DEFAULT_MODEL`（格式 `<provider>:<modelId>`）。

---

## 四、标准五步工作流（AI 辅助重绘 + 网页审阅）

### 第 1 步：从 `rom/` 提取可重绘原图到 `workspace/input/`

```sh
# 推荐入门：仅提取全部场景背景与事件 CG（Tier 1）
npm run extract -- --rom /path/to/your/rom --category backgrounds,event_sprites

# 或仅提取指定子分类（例如商店或日程 UI）
npm run extract -- --rom /path/to/your/rom --category ui --subcategory ShopRedraw,Schedule

# 或一次性提取全部 2,649 项可重绘原图（自动从散图、packs/*.lpar 与 images/all/image-*.lpar 解出）
npm run extract -- --rom /path/to/your/rom
```

> **按需删减技巧**：提取完成后，`workspace/input/` 会按分类建好目录。你可以直接在访达 / 资源管理器中**删除不想重绘的文件或子文件夹**，后续批量生成只会处理留在 `workspace/input/` 中的原图。

### 第 2 步：批量调用 AI 生成高清图到 `workspace/output/`

```sh
# 1. 先干跑预览待生成列表（不发起任何网络请求，不消耗额度）
npm run generate -- --dry-run

# 2. 试跑前 5 张验收风格与效果
npm run generate -- --model dashscope:qwen-image-2.0-pro --limit 5 --concurrency 2

# 3. 正式批量生成（默认自动跳过已有成品，支持随时 Ctrl+C 中断后断点续跑）
npm run generate -- --model seedream:doubao-seedream-5-0-pro-260628 --concurrency 3
```

常用模型格式示例：
- 阿里云百炼：`dashscope:qwen-image-2.0-pro`
- 火山方舟：`seedream:doubao-seedream-5-0-pro-260628`
- OpenAI / 兼容接口：`openai:gpt-image-1`
- Google Gemini：`gemini:gemini-2.5-flash-image`

所有输出会自动按官方 `targetPath` 写入 `workspace/output/HighDefinition/...`；若覆盖已存在的成品，旧版本会自动归档至历史目录，随时可回退。

### 第 3 步：启动本地网页工作台审阅与局部精修

```sh
npm run studio
```

命令会自动在浏览器打开 `http://127.0.0.1:4318`（仅本机可访问）。网页端支持：
- **三种视觉对比模式**：滑动分屏对比、左右并排查看、半透明叠层对齐；对 UI 图自动叠加显示 `sourceBounds` / `targetBounds` 对齐参考框，确保不偏位、不裁边。
- **高效键盘审图快捷键**：
  - `A`：标记为 **通过（Approved）**
  - `R`：标记为 **需重绘（Rejected）**
  - `↑` / `↓`：切换上一张 / 下一张
  - `←` / `→`：微调对比滑块
- **单图专属提示词与即时重绘**：在右侧编辑单张图片的自定义提示词，点击 **「立即重绘此图」** 即刻刷新效果；若新图不如旧版，可在 **「历史版本回退」** 中一键还原。
- **只重跑不满意的图片**：全部审完后点击右上角 **「批量重绘已标红」**，或在终端执行：
  ```sh
  npm run generate -- --only-rejected
  ```

### 第 4 步：执行严格规格校验

```sh
# 校验 workspace/output/ 中的全部成品
npm run validate

# 如需同时校验是否严格等于推荐像素尺寸：
npm run validate -- --strict-exact
```

校验器会逐文件检查：路径与文件名是否在官方规格表内、文件头真实格式（JPG/PNG）是否与扩展名一致、分辨率是否处于 `[minLongEdge, maxLongEdge]`、宽高比误差是否满足 `aspectTolerance`、以及 `requireAlpha` 的 PNG 是否真正包含透明通道。

### 第 5 步：打包为 `extra.lpk` 并合并进游戏资源包

1. 打开 **`NLPPResourceBuilder`**（Mac `.app` / Windows `.exe`）。
2. 若希望单独打包归档以便本地复用：点击工具箱中的 **「`extra.lpk` 打包 / 解包」**，选择 `tools/redraw-studio/workspace/output/`，一键生成标准 `extra.lpk`。
3. 若自己导入手机游玩：在构建器 **第 4 步「选择高清资源包」** 中直接选中 `workspace/output/` 目录（或刚才生成的 `extra.lpk`），继续第 5 步合并生成 `LovePlus-resources-{version}.lpk` 并导入手机。
4. *进阶对比技巧*：在手机端开启 **「设置 → 关于 → 调试模式」** 后，可在调试菜单中一键切换 **「扩展资源 `extra`：开启 / 关闭」**（重启生效），直观对比原版与自己的重绘效果。

---

## 五、纯手绘 / Photoshop / 外部修图工作流（无需 AI API）

如果你不使用 AI API，而是用 Photoshop、Clip Studio Paint、Waifu2x 或其他本地工具重绘：

1. 运行 `npm run extract -- --rom /path/to/your/rom ...` 解出需要的原图底图到 `workspace/input/`。
2. 参考 [`spec/redraw-spec.csv`](../../tools/redraw-studio/spec/redraw-spec.csv) 中的 `target_path`、`target_resolution`、`format` 与 `require_alpha`，将重绘成品放到 `workspace/output/<target_path>`（或你自己独立的 `extra/` 目录中）。
3. 运行 `npm run studio` 在浏览器中直观对比原图与手绘成品的对齐框与边缘细节。
4. 运行严格校验：
   ```sh
   npm run validate -- --output /path/to/your/extra
   ```
5. 校验零错误后，用 `NLPPResourceBuilder` 打包为 `extra.lpk` 或直接合并进 `LovePlus-resources-{version}.lpk`。

---

## 六、CLI 命令与参数速查

```sh
# 查看完整命令行帮助
node src/cli.mjs --help

# extract 常用参数
npm run extract -- --rom <dir> [--workspace ./workspace] \
  [--category backgrounds,event_sprites,ui] [--subcategory <list>] [--tier 1|2] [--overwrite]

# generate 常用参数
npm run generate -- [--workspace ./workspace] [--model <provider:modelId>] \
  [--category <list>] [--subcategory <list>] [--only-rejected] \
  [--overwrite] [--limit N] [--concurrency N] [--dry-run]

# validate 常用参数
npm run validate -- [--workspace ./workspace | --output <extra_dir>] [--strict-exact]

# studio 常用参数
npm run studio -- [--workspace ./workspace] [--port 4318] [--no-open]

# 运行内置单元测试
npm test
```

---

## 七、版权与合规提醒

- `workspace/input/` 中保存的是从你个人合法 3DS 镜像提取的原版游戏图片，**仅限个人本地作为重绘参考，严禁上传网络或对外分发**。
- `.env` 中的个人 API Key 仅存储在本地，切勿随任何压缩包或 PR 外泄。
- 所有提取与重绘产物（包括 `rom/`、`extra.lpk` 及完整 `.lpk` 资源包）仅限个人本地备份与离线游玩自用，严禁上传网络、公开传播、对外分享或二次分发。

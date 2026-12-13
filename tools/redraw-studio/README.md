# LovePlus Redraw Studio — 高清重绘、审阅与规格校验工作台

**全源码透明、零闭源黑盒**的本地 Node.js 重绘工具，用于从你自己合法转储并解包出的 `rom/` 中提取可重绘原图、批量调用 AI 生图 API、在浏览器中可视化对比审阅与按单图调整提示词，并严格按官方规格表校验输出目录，最终交由 `NLPPResourceBuilder` 打包为 `extra.lpk` 或合并进游戏资源包。

---

## 1. 安全与源码透明承诺（API Key 审计指引）

- **零强制第三方依赖**：核心的提取、校验、生图调用与本地网页服务全部基于 **Node.js ≥ 18 原生标准库**（`node:fs`、`node:http`、内置 `fetch`），不安装任何黑盒二进制即可运行。
- **全部网络请求集中在 4 个几十行的文件里**，你可随时在 1 分钟内逐行审计：
  - `providers/dashscope.mjs` → 仅请求 `ALIYUN_BASE_URL`（默认阿里云百炼）
  - `providers/seedream.mjs` → 仅请求 `ARK_BASE_URL`（默认火山方舟）
  - `providers/openai.mjs` → 仅请求 `OPENAI_BASE_URL`（默认 OpenAI 或自定义兼容接口）
  - `providers/gemini.mjs` → 仅请求 `GEMINI_BASE_URL`（默认 Google Gemini）
- **仅监听本机 `127.0.0.1`**：网页端无法读取 `.env` 中的 API Key 明文（接口仅返回 `true / false` 就绪状态）。

---

## 2. 官方可重绘资源规格表

本工具内置完整、零版权素材的官方规格表（共 **2,649** 条可重绘资源）：
- 机器真源：[`spec/redraw-spec-v1.json`](spec/redraw-spec-v1.json)
- 表格查阅版（Excel / Numbers 直接打开不乱码）：[`spec/redraw-spec.csv`](spec/redraw-spec.csv)

| 字段 | 说明 |
| --- | --- |
| `category` / `subcategory` | 分类（`backgrounds` 1,310 张 / `event_sprites` 494 张 / `ui` 845 张）与子目录 |
| `tier` | 分级：`1` = 整图 1:1 替换（最安全）；`2` = 含 `HighDefinition/UI/catalog.json` 对齐参考框的 UI 图集 |
| `source_kind` | 原始来源：`rom_file`（`rom/` 散图）、`rom_lpar`（`rom/packs/*.lpar`）、`rom_image_pack`（`rom/images/all/image-*.lpar`）、`custom`（无原图的自绘素材） |
| `source_name` / `source_path` / `source_resolution` | 原始文件名、在 `rom/` 中的路径或逻辑 ID、原图分辨率 |
| `target_name` / `target_path` / `target_resolution` | 重绘后必须使用的目标文件名、在 `extra/` 中的相对路径、推荐目标分辨率 |
| `min_long_edge` / `max_long_edge` / `aspect_tolerance` | 允许的长边上下限与宽高比误差上限（例如 `ShopRedraw` / `FoodHeaderArt` 受 Unity C# 校验要求长边 `≥ 512px` 且宽高比误差 `≤ 1.5%`） |
| `format` / `require_alpha` | 实际二进制格式（`jpg` / `png`，不允许仅改后缀）与是否必须包含透明通道 |

---

## 3. 五步标准工作流

前提：安装 **Node.js ≥ 18**（可选运行 `npm install` 安装 `sharp` 以启用自动等比缩放与格式后处理；不安装 `sharp` 也能直接运行全部功能）。

```sh
cd tools/redraw-studio
```

### 第 1 步：配置你自己的 API Key

```sh
cp .env.example .env
# 编辑 .env，填入你使用的平台 API Key（如 ALIYUN_API_KEY / ARK_API_KEY / OPENAI_API_KEY / GEMINI_API_KEY）
```

### 第 2 步：从 `rom/` 提取可重绘原图到 `workspace/input/`

先使用 `NLPPResourceBuilder` 第 3 步生成本地 `rom/` 目录，再运行：

```sh
# 仅提取全部场景背景图与事件 CG（Tier 1，最推荐入门）
npm run extract -- --rom /path/to/your/rom --category backgrounds,event_sprites

# 或提取全部可重绘资源（自动解出散图 + .lpar + image-*.lpar）
npm run extract -- --rom /path/to/your/rom
```

提取完成后，`workspace/input/` 会完整保留原始目录结构。你可以**直接在文件管理器中删掉不想重绘的文件或子文件夹**，后续批量生成只会处理 `input/` 中保留下来的原图。

### 第 3 步：批量生成高清图到 `workspace/output/`

```sh
# 先干跑预览待生成队列（不消耗任何 API 额度）
npm run generate -- --dry-run

# 试跑前 5 张看效果（自动断点续跑，已生成的图片默认跳过）
npm run generate -- --model dashscope:qwen-image-2.0-pro --limit 5 --concurrency 2

# 全部生成（支持随时 Ctrl+C 中断后重新运行接着跑）
npm run generate -- --model seedream:doubao-seedream-5-0-pro-260628 --concurrency 3
```

所有成品会自动按照规格表中的 `targetPath`（`HighDefinition/...`）输出到 `workspace/output/`。

### 第 4 步：启动本地网页审阅、调单图 Prompt 并局部重绘

```sh
npm run studio
```

浏览器自动打开 `http://127.0.0.1:4318`：
- 支持 **滑动对比 / 并排查看 / 叠层对齐** 三种模式，以及 UI 图的 **`sourceBounds` / `targetBounds` 边界参考框**；
- 键盘快捷键快速刷图：`A` 标记通过、`R` 标记需重绘、`↑`/`↓` 切图、`←`/`→` 拖滑块；
- 右侧可直接修改**单张图片的专属提示词**，点击 **「立即重绘此图」** 马上看效果，画坏了可在下方 **「历史版本回退」** 一键还原；
- 全部刷完后点击右上角 **「批量重绘已标红」**（或命令行运行 `npm run generate -- --only-rejected`），只重跑不满意的图片。

### 第 5 步：严格规格校验 & 打包为 `extra.lpk`

```sh
# 严格校验文件名、路径、真实格式、分辨率、宽高比与透明通道
npm run validate
```

校验全部通过后，打开 **`NLPPResourceBuilder.app`** → 点击左下角 **「extra.lpk 打包 / 解包」** → 选中 `workspace/output/` 即可打包成 `extra.lpk`（仅需重绘你想要的部分，未提供的图片游戏会自动无缝回退原版）。

---

## 4. 版权合规说明

- `workspace/input/` 中是从你个人正版 3DS 镜像提取的原版图像，**仅限个人本地作为重绘参考，严禁上传网络或对外分发**；
- 所有提取与重绘产物（包括 `rom/`、`extra.lpk` 及完整 `.lpk` 资源包）仅限个人本地备份与离线游玩自用，严禁公开传播、对外分享或二次分发。

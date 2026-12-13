# 原版 ROMFS 资源浏览器

从 `extracted/partition0/romfs/` 浏览图片、模型和音频。下文保留邮件菜单、我的数据、邮件选题框、顶部标题栏和底部按钮的布局对照。

- 32,778 张图片、2,937 个 DAE 模型和 94,813 条音频，可按类型、范围或文件名筛选。[打开资源浏览器](index.html)
- [布局到材质及贴图的 CSV](layout-material-texture.csv)：2,555 个 partition0 游戏布局、22,534 条材质首贴图绑定。
- [完整布局贴图表 JSON](layout-texture-tables.json) 与 [统计 JSON](summary.json)。

原件和预览都从 `extracted/partition0/romfs/` 读取。HTML 通过相对路径访问原位置的文件。直接用浏览器打开 `index.html` 即可浏览图片，模型预览、音频试听和 Finder 需要下方的本地启动脚本。

## 类型与覆盖范围

| 类型 | 浏览范围 |
| --- | --- |
| 图片 | 界面与控件、场景背景、壁纸、画廊大图和缩略图、演出贴图、模型贴图及其他图片。没有 PNG 预览的原始贴图列在统计 JSON。 |
| 模型 | 角色与服装、角色配饰、地图与场景、道具与食物、SD 角色、模型特效及其他模型。卡片进入可视区域时从原 DAE 和 ROMFS 贴图生成缩略图，点击可拖动旋转、滚动缩放。四份缺少可绘制场景网格的 DAE 已排除。 |
| 音频 | 80 首 BGM、1,667 个音效采样、408 条流式语音与人声、92,654 条 Siren14 配音，以及 4 条其他流音频。选「音频」后可按类别、原文件名或语音 ID 搜索。 |

模型需要浏览器支持 WebGL 2，显示的是单个 DAE 的静态模型。浏览器按 DAE 自带材质绘制，效果与游戏中的材质、动画和角色装配可能不同。使用随工具附带的 [Three.js r170 ColladaLoader](https://github.com/mrdoob/three.js/blob/r170/examples/jsm/loaders/ColladaLoader.js) 和 OrbitControls，本地运行无需联网。[MIT 许可](vendor/three/LICENSE)

点「试听」时本地服务从 ROMFS 读取一条音频并转换成 WAV，关闭弹窗后停止播放。BCSTM 和 BCWAV 需要本机的 `vgmstream-cli`。Siren14 使用仓库已有的 macOS Apple Silicon 解码器。Siren14 卡片按原语音 ID 索引，并保留正式剧本中的话者标签。BCWAV 展示的是波形采样，BCSEQ／BCBNK 合成音序不在这批试听范围。

## 图片预览与 Finder

在「图片底色」中选择白、黑、蓝或透明。透明使用棋盘格显示 Alpha。点击缩略图打开网页内的预览弹窗。用「−」「+」调整缩放，「适应窗口」恢复默认大小。也可在图片上按住 Ctrl 或 Command 滚动缩放，放大后滚动查看超出弹窗的部分。预览和列表的底色同步，按 Esc 或点击「关闭预览」返回。

在 macOS 上，从仓库根目录运行以下命令打开支持 Finder 的目录，并保持终端运行。

```sh
python3 tools/original-ui-resources/serve_catalog.py
```

点击卡片文件名右侧或预览工具栏的文件夹图标即可在 Finder 中定位资源文件。Siren14 配音定位到原始 SPP 配音库，卡片详情显示该条的语音 ID。

## 扩充的资源范围

| 查找方向 | 包及类别示例 |
| --- | --- |
| 日程、状态、行动判定 | `05246/Schedule`、`05245/ScdStatus`、`05244/ScdKareshi`、`04172/CmdJudge` |
| 地图、地点与预约 | `04065/map_layout`、`05255/TownGuide`、`05199/MeetingDate`、`05200/MeetingTime` |
| 电话、网页、商店 | `05250/Telephone`、`05306/Web`、`05248/Shop` |
| 相机、相册、画廊 | `04141/CameraSetting`、`04139/Album`、`05143/Gallery_Common` |
| 设置、个人资料、互动和教程 | `05237/Option`、`05242/Profile`、`05644/Skinship`、`TutorialImg*` |
| 通用按钮、约会状态栏、输入界面 | `04080/CommonButtons`、`04128/DateHud`、`05180/InputCTexture`、`05180/InputNTexture` |
| 包根目录的独立贴图 | `05351/Quiz`、`05352/ShopPanel`、`05353/DatePlay`、`05354/MoveWindow`、`05355/TalkWindow`、`05377/TripMenu` |

布局审计涵盖提取目录中的 15,327 个 BCLIM 和已选界面包中的 586 个 TEXI。图片默认显示「界面与控件」，切换「范围」可以浏览其他分类。缺少界面分类依据的 BCLIM 预览归入「待判定贴图」。关联原始贴图的卡片以原文件名显示，详情区分同目录的材质绑定、布局贴图表和跨包同名候选。

15,847 个原始贴图有同名 PNG 可预览。点击卡片详情可打开原始 BCLIM 或 TEXI。其余 66 个没有预览，文件名记录在[统计 JSON](summary.json)。

用现有布局审计和本机提取文件刷新图片目录。

```sh
python3 tools/original-ui-resources/build_catalog.py
```

## 来源和使用边界

- 原始布局：`extracted/partition0/romfs/Image/Package_XXXXX/<目录>/blyt/*.bclyt`。
- 原始图片包括同一包的 `timg/*.bclim` 和包根目录的 `*.texi`。预览使用提取目录中已有的同名 PNG，部分文字已汉化。
- 材质绑定按原始 BCLYT 的 `mat1` 贴图索引核对。CSV 记录每个材质的首个贴图；完整布局贴图列表见 JSON。运行时换图及 BCLAN 换图关系未作完整审计，HTML 中跨包同名图片的引用仅标为候选。

## 图一 邮件主菜单

对应截图中的“收件箱／写邮件／铃声设定”。图片目录为本地 `extracted/partition0/romfs/Image/Package_05197/Mail/timg/`。

| 部位 | 图片文件 |
| --- | --- |
| 白色长条底板 | `milmnu_dodai02.bclim` |
| 左侧圆形底板 | `milmnu_dodai01.bclim` |
| 十字装饰 | `milmnu_plus.bclim` |
| 收件箱图标／文字 | `mail_icon_jyusin_RGBA4.bclim`／`mail_tex_jyusin_RGBA4.bclim` |
| 写邮件图标／文字 | `mail_icon_shinki_RGBA4.bclim`／`mail_tex_shinki_RGBA4.bclim` |
| 铃声设定图标／文字 | `mail_icon_chak_RGBA4.bclim`／`mail_tex_chak_RGBA4.bclim` |
| 青色选中轮廓 | `mail_icon_line_RGBA4.bclim` |

原始 `extracted/partition0/romfs/Image/Package_05197/Mail/blyt/` 布局目录中，三个按钮分别为 `Pts_MailBtn00.bclyt`、`Pts_MailBtn01.bclyt`、`Pts_MailBtn03.bclyt`，整体菜单为 `Lyt_MailMenu.bclyt`。圆底、长条底板、装饰、图标与文字分层叠加。`Pts_MailBtn00` 的材质名 `mail_icon_shinki` 实际绑定收件箱图片，不能根据材质名猜贴图。

## 图二 我的数据菜单

图片目录为本地 `extracted/partition0/romfs/Image/Package_05360/Myroom/timg/`。

| 部位 | 图片文件 | 按钮布局 |
| --- | --- | --- |
| 共用白色长条底板 | `common_flame_RGBA4.bclim` | 各按钮共用 |
| 青色选中轮廓 | `common_flameON_RGBA4.bclim` | 各按钮共用 |
| NEW 标记 | `common_icon_new_RGBA4.bclim` | `comn_pts_new_0.bclyt` |
| ToDo 列表文字 | `mcmn_tex_todo_RGBA4.bclim` | `mcmn_pts_btn00_0.bclyt` |
| 状态文字 | `mcmn_tex_status_RGBA4.bclim` | `mcmn_pts_btn03_0.bclyt` |
| 物品列表文字 | `mcmn_tex_item_RGBA4.bclim` | `mcmn_pts_btn02_0.bclyt` |
| 我的相机文字 | `mcmn_tex_camera_RGBA4.bclim` | `mcmn_pts_btn01_0.bclyt` |

整体布局为 `extracted/partition0/romfs/Image/Package_05360/Myroom/blyt/` 中的 `mcmn_lyt_right_0.bclyt`。物品、相机、状态按钮还保留相应的 `mcmn_icon_*` 图标引用，实际显示由布局状态控制。

## 共用顶部标题栏

图片目录为本地 `extracted/partition0/romfs/Image/Package_05549/MyroomHeader/timg/`。

| 部位 | 图片文件 |
| --- | --- |
| 白色底条 | `common_BG_top_RGBA4.bclim` |
| 十字和心形装饰层 | `common_BG_top240_00.bclim` 至 `common_BG_top240_04.bclim` |
| 邮件标题文字 | `mail_toptex_RBGA4.bclim` |
| 邮件图标 | `common_icon_mail_RGBA4.bclim` |
| 我的数据标题文字 | `mydata_toptex_RGBA4.bclim` |
| 我的数据图标 | `common_icon_MYdata_RGBA4.bclim` |

公共布局为 `extracted/partition0/romfs/Image/Package_05549/MyroomHeader/blyt/` 中的 `Com_lyt_rigt_hdr.bclyt`、`Com_pts_rigt_hdr.bclyt`。默认材质引用 Web 标题，其他页面替换标题与图标。`RBGA4`、`rigt` 均为原始文件名中的拼写，查找时保持原样。

## 图三 邮件选题框

图片目录仍为本地 `extracted/partition0/romfs/Image/Package_05197/Mail/timg/`。

| 部位 | 图片文件 | 原始布局 |
| --- | --- | --- |
| 外框及半透明网格背景 | `Tel_Win01d.bclim`，222×224 | `Pts_Tel_Win05.bclyt` |
| 分类页签底色／边框 | `ItemType_base.bclim`、`ItemType_high.bclim` | `Pts_SendType.bclyt` |
| 问候／情话／心情／特殊文字 | `Mail_SendType_T01.bclim` 至 `Mail_SendType_T04.bclim` | `Pts_SendType.bclyt` 默认引用 T01 |
| 左右翻页箭头 | `ItemArrow01_L.bclim` | `Pts_Arrow01L.bclyt`、`Pts_Arrow01R.bclyt` 共用同一图片 |
| 短语行白色底板 | `Mail_Btn02_Off.bclim`，200×32 | `Pts_Mail_Btn02.bclyt` |
| 短语行选中轮廓 | `Mail_Btn02_Line.bclim` | `Pts_Mail_Btn02.bclyt` |

页签底图主要提供形状，最终颜色还受布局的颜色与状态影响。`Tel_Win01d` 是这张选题列表的框体；系统确认弹窗另有 `Package_05249/SysPopup/C_Com_Win01` 等资源。

## 底部返回和发送按钮

图片目录为本地 `extracted/partition0/romfs/Image/Package_04174/Common02Icon/timg/`。

| 按钮 | 普通图片 | 按下高亮图片 |
| --- | --- | --- |
| 返回 | `C_Com_icon_m.bclim` | `C_Com_icon_mON.bclim` |
| 发送 | `C_Com_icon_sou.bclim` | `C_Com_icon_souON.bclim` |

这些图片包含底板、装饰和文字，尺寸为 82×32。`Package_05360/Myroom` 中还包含 `C_Com_icon_m*` 及 `common_modoru_RGBA4.bclim` 等返回素材，使用时保留调用布局所选的变体。

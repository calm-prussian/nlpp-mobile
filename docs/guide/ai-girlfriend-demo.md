# AI 女友 Demo

从 Title「通信」进入独立房间。可以和爱花、凛子、宁宁进行文字对话，显示中文回复并播放日文语音；镜头全程固定在原版 L+ 对话上半身特写，不会在执行动作时跳切到全身远景。房间融合原版 L+ 模式的 56 时段每日作息表（`LovePlusLplusTimetable`）：按现实时间、平日/周末/学校假期与天气自动切换房间昼夜光照（清晨、白天、傍晚、夜晚）、分时段作息穿搭（上学日当季校服、居家日常私服、夜间居家睡衣）及主动开场问候，并支持在「配置 → 作息与记忆」中即时预览各时段情境。角色具备持续的心情状态、跨会话持久记忆（记住玩家分享的喜好要点、最近话题与偏好发型，独立存储于正式存档之外）以及基于原版 3D 骨骼碰撞区的上半身触屏互动（轻点或轻抚头顶头发、碰脸颊、轻拍肩膀）。房间基于玩家状态的独立快照运行，停止、换人及退出会取消当前请求、语音和临时表现。

## 私有配置

按以下顺序查找 Git 忽略的 `config.local.json`。

1. `LOVEPLUS_AI_CONFIG` 环境变量指定的文件。
2. Unity 的 `Application.persistentDataPath/config.local.json`。
3. Editor 或桌面项目的根目录及 `~/.config/loveplus/config.local.json`。

缺少配置时显示离线固定回复演示。示例中的凭据字段由开发者在本地填写。

```json
{
  "mode": "live",
  "chat": {
    "protocol": "openai-chat-completions",
    "base_url": "https://your-model-service.example/v1",
    "model": "your-model-name",
    "api_key": "",
    "json_output": true,
    "extra_body": {}
  },
  "speech": {
    "enabled": false,
    "protocol": "",
    "endpoint": "",
    "model": "",
    "api_key": "",
    "resource_id": "",
    "voice_ids": ["", "", ""]
  }
}
```

Chat Completions 适配器发送最近 12 轮成功对话，单次输入最多 300 字。模型返回 JSON 字段 `text_zh`、`text_ja`、`expression`、`motion`，以及可选的 `mood`、`mood_intensity`、`secondary_motion`（长语音中段衔接动作）、`memory_note`（提炼值得跨会话记住的玩家偏好或事实，每女友最多保留 16 条）与 `wardrobe`（换装、换发型、换发色及换好后的展示台词与动作）。中文和日文各最多 400 字。服务选项通过 `extra_body` 配置。使用 HTTPS 或本机回环 HTTP，认证值和本地配置留在 Git、APK 与持久化日志之外。

## 语音合成

语音提供器支持 `volcengine-http-pcm`（配置资源 ID、音色与 Key）、`openai-speech`（完整 endpoint、模型、音色与 Key，24kHz 单声道 PCM）以及 `tencent-mps`（TC3 签名和 WAV 数据）。各适配器共用服务接口，播放根据实际采样率和声道创建 AudioClip；AI 房间独立使用 `LovePlusAiLipSyncTrack` 结合日语朗读文本 `text_ja` 的音拍元音（`あ/い/う/え/お` 对应口型 `1..5`，促音/拨音/双唇音与停顿闭合为 `0`）及实际发声能量包络驱动口型，退出时恢复原版游戏的 `LovePlusVoiceLipSync`，不影响原版剧情语音口型。

腾讯云 MPS 的配置示例（将下段作为 `speech` 的值）。

```json
{
  "enabled": true,
  "protocol": "tencent-mps",
  "endpoint": "https://mps.tencentcloudapi.com",
  "engine": "minimax",
  "model": "speech-2.8-hd",
  "secret_id": "",
  "secret_key": "",
  "session_token": "",
  "voice_ids": ["", "", ""],
  "language": "ja",
  "timeout_seconds": 90,
  "extra_body": {"ExtParam": {"synExt": {"speed": 1.0}}}
}
```

`voice_ids` 对应爱花、凛子、宁宁，空音色使用文字回复。实际 API 凭据仅写入私有配置。[腾讯云协议说明](https://cloud.tencent.com/document/product/862/129150)。

## 表现目录与审阅

客户端目录有 64 个表情预设、1370 个动作选择器，以及按原版分类表导出的零版权衣橱与发型/发色目录（`Assets/Resources/LovePlusAiWardrobeCatalog.json`，由 `tools.LovePlusAiWardrobeExport` 生成）。自然对话与指令动作全部限制在上半身特写安全的动作候选内（26 个对话动作与 6 个特色上半身应答动作），全程保持近景特写镜头而不切远景。表情采用平滑混合与情绪强度分级，说话结束后经过柔和余韵再自然回落；长语音支持中段多拍衔接动作，静默待机时按当前心情触发微动作与眼神微动。可以通过对话自然请求换衣服、换发型、换发色（经平滑转场完成换装展示），轻点/轻抚 3D 角色的头发、脸颊或肩膀触发触屏互动，或输入「点点头」「摇摇头」「捂住脸」「双手合十」、「表情 19」指定表现；配置页支持全量表情、动作、语义服装、发型与发色、L+ 时段情境切换及女友持久记忆的查看与重置。

本地审核流程见 [表情与动作审阅页](../../tools/ai-performance-review/README.md)。视频和个人审核记录使用本机资料。建议通过 `--output` 指向仓库外的专用目录，以便长期保存人工审核。运行时目录由 `tools.LovePlusAiPerformanceExport` 从审核快照导出至 `Assets/Resources/LovePlusAiPerformanceCatalog.json`。目录使用编号、语义标注与时长。

## 验证入口

使用项目指定 Unity 版本和当前开发素材。纯契约验证使用以下命令。

```sh
mkdir -p Builds/tmp
"$UNITY_EDITOR" -batchmode -nographics -projectPath "$PWD" \
  -executeMethod LovePlus.Demo.Editor.LovePlusAiDemoSmokeTest.RunContractsFromCommandLine \
  -logFile "$PWD/Builds/tmp/ai-contracts.log"
```

图形测试入口使用相同命令但省略 `-nographics`，替换执行方法为 `RunUiFromCommandLine`、`RunCloseUpMotionsFromCommandLine` 或 `RunSpeechPlaybackFromCommandLine`。测试自行退出并使用隔离存档及离线配置。真实接口验证入口 `RunLiveTextFromCommandLine` 和 `RunLiveSpeechFromCommandLine` 使用实际私有配置。

Python 工具验证运行 `python3 -m unittest tests.test_ai_performance_review -v`。

本功能从原 AI 女友开发分支迁入 nlpp-mobile。目标工程的验证以迁入之后的实际结果为准。

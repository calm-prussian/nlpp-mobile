# AI 女友 Demo

从 Title「通信」进入独立房间。可以和爱花、凛子、宁宁进行文字对话，显示中文回复并播放日文语音，配置页支持切换角色、表情、动作及服装。房间基于玩家状态的独立快照运行，换人开启新会话。停止、换人及退出会取消当前请求、语音和临时表现。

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

Chat Completions 适配器发送最近 12 轮成功对话，单次输入最多 300 字。模型返回 JSON 字段 `text_zh`、`text_ja`、`expression`、`motion`。中文和日文各最多 400 字。服务选项通过 `extra_body` 配置。使用 HTTPS 或本机回环 HTTP，认证值和本地配置留在 Git、APK 与持久化日志之外。

## 语音合成

语音提供器支持 `volcengine-http-pcm`（配置资源 ID、音色与 Key）、`openai-speech`（完整 endpoint、模型、音色与 Key，24kHz 单声道 PCM）以及 `tencent-mps`（TC3 签名和 WAV 数据）。各适配器共用服务接口，播放根据实际采样率和声道创建 AudioClip，嘴形根据播放游标和音量包络选择。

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

客户端目录有 64 个表情预设和 1370 个动作选择器。自然对话每轮提供 21 个近景动作候选，按女主当句语气选择。短动作结束混回待机，表情按本轮文字或语音播放期限回落。可以输入「点点头」「歪一下头」「抬一下手」，或用「表情 19」「播放动作 834」明确指定编号。配置页支持全量编号的搜索与手动预览。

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

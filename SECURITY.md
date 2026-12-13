# 安全政策（Security Policy）

## 适用范围

本项目是一个离线运行的移动端 Unity 应用与本地 Python 资源重建工具链。我们重点关注以下安全与隐私风险：

- 本地资源重建脚本、存档导入器（3DS Save / ExtData ZIP 解析）或 `.lpcontent` 解包流程中的路径遍历（Zip Slip）、任意文件读写或命令注入漏洞
- 意外泄露的签名密钥、令牌或个人敏感信息
- 原生 C/C++ 插件（`runtime/audio/`、`runtime/native/`）中的内存安全问题

## 报告漏洞

**请勿在公开 Issue 中披露未修复的安全漏洞或泄露凭证。**

- 请优先使用 GitHub 仓库的 **Security → Report a vulnerability（Private Vulnerability Reporting）** 私密通道提交报告。
- 提交时请尽量附带：受影响的组件/文件路径、最小复现步骤、潜在影响评估以及（如有）修复建议。

我们会在确认后尽快评估并发布修复版本。

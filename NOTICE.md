# 来源、改动与署名

## 上游

- 原项目 [NePixe1/AgentHalo](https://github.com/NePixe1/AgentHalo)，版本 v1.2.0。
- 基准提交 [bdc44ee1bd5f4e6c8c155a10a6bb90c24f5ab3be](https://github.com/NePixe1/AgentHalo/commit/bdc44ee1bd5f4e6c8c155a10a6bb90c24f5ab3be)。
- Copyright (c) 2026 Agent Halo contributors. [MIT License](LICENSE).
- 原有 Windows WPF 源码、应用图标、语言资源、程序清单及兼容性图像均来自上述基准。原始版权与许可文本保留在 LICENSE。

## Orbit v1.0.0

发布与产品定版由 [zhenecho149-ops](https://github.com/zhenecho149-ops) 负责。AI 辅助开发及发布使用 OpenAI Codex（GPT-6.3 Astra）。该署名仅描述本版的辅助工作，不推定上游或其他历史组件使用的模型。本项目独立维护，与上游和 OpenAI 无官方隶属关系。

本版默认中文显示，聚焦本机 Codex 和远程命令。新增连接状态提示、5 小时及周额度光带、待回复问题与桌面审批的紫色优先提醒。停用联网额度查询与自动安装外部代理钩子的入口。

本次以定版 Windows 应用及三个组件为核对基准。主程序沿用已有可读源码，对照定版程序集还原差异。`src/Orbit/` 中的连接、额度、问题与审批代码使用 [ILSpy](https://github.com/icsharpcode/ILSpy) 9.1 从定版中的 JarvisHaloLink、JarvisQuotaOrbit、JarvisHaloQuestions 三个本地 .NET 组件恢复。恢复后的局部变量名和控制流写法可能与原始工程不同。本仓库将四部分共同编译为一个可执行文件，不要求另装这些 DLL。公开构建与原机文件的二进制哈希不同。

本版改动同样使用 MIT 许可。发布包随附完整 LICENSE。

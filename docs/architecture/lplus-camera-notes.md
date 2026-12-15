# L+ 镜头调查

2026-12-15 静态调查，基线 `adebeec`。尚未在设备上复现。报告中的截图为 1080 × 2460，爱花，22:04，标题「坐在床边」，称呼气泡及「结束对话」可见，人物绝大部分在画面外。先检查默认状态，不能靠开放自由镜头掩盖构图异常。

## 从活动到镜头

1. [活动表](../../Assets/LovePlusRuntime/Runtime/StoryMode/LovePlusLplusPresentationRows.Generated.cs) 的 Activities 三元组中，活动 19 和 26 分别对应镜头类别 8 和 9。[Camera](../../Assets/LovePlusRuntime/Runtime/StoryMode/LovePlusLplusPresentation.cs) 在模式 0 按角色和类别查表。表中两类均返回爱花 66、凛子 149、宁宁 149。预设库还含宁宁 233，仅凭文件名不能改写生成表。
2. [L+ 宿主](../../Assets/LovePlusDemo/Scripts/LovePlusDemoBootstrap.LplusHome.cs) 的 Initialize 设置角色轴和构图所有权，PrepareAppearance 依次设置镜头和动作。爱花使用轴 0。模式 0 选择活动动作，非零模式在该路径使用 0x27a。RefreshContextAppearance 只刷新外观，不重启镜头和动作。
3. [预设库](../../unity-assets/bootstrap/LovePlusDemo/Runtime/unity_camera_presets_v1.json) 以 selector 和 character_axis 联合查询，不可直接用数组下标。下表为爱花轴 0 的原始厘米坐标和视场角。

| 场景 | 选择器 | 相机位置 | 目标点 | 原始视场角 |
|---|---:|---|---|---:|
| 模式 0，床边活动 | 66 | (0, 104, 127) | (0, 84, -23) | 20° |
| 模式 2，对话准备 | 1 | (0, 139, 120) | (0, 127.5, 0) | 19° |
| 模式 3，站立近景 | 25 | (0, 133, 95) | (0, 130, 0) | 20° |

[相机控制器](../../Assets/LovePlusDemo/Scripts/LovePlusCameraPresentationController.cs) 的普通 L+ 构图走 PortableVerticalFieldOfView。假设相机宽高比与截图一致、无其他覆盖，20° 经 240/320 参考比例及 0.8 缩放换算约为 41.27°。实际还要检查相机宽高比、脚本及桌面构图修正。预设中的两个朝向值为零，不能据此推断可操作角度范围。

## 优先排查状态切换

[对话状态机](../../Assets/LovePlusRuntime/Runtime/StoryMode/LovePlusLplusHomeSession.Conversation.cs) 在状态 12 设置模式 2 并重新准备外观。此时 [RestoreActivity](../../Assets/LovePlusRuntime/Runtime/StoryMode/LovePlusLplusStatusState.cs) 通常清空标题。截图同时出现活动标题和对话控件，不能单凭标题判断正在使用 66。要分辨脚本重新发布标题、过渡帧和镜头与动作未同步三种情况。

下一步在同一活动内按「进入 → 唤出称呼选项 → 播放回应 → 结束 → 再进入」采样。记录帧号、NativeState、Mode、Activity、TextItem、实际 selector 和轴、活动动作及当前播放动作、角色根与头部投影、最终相机姿态和视场角。先禁用额外偏移，再分别测试正常及长屏。若选择器和动作一致，再排查坐标转换、对象脚本覆盖与手机构图。

## 输入与边界

- [通用命令](../../Assets/LovePlusRuntime/Runtime/LovePlusReviewedInteractionCommands.cs) 1094 查询、1095 启用、1096 关闭陀螺仪。[TryReadDelta](../../Assets/LovePlusRuntime/Runtime/LovePlusNativeGyroInputState.cs) 需要已启用通道和有效采样，以首次姿态为基准。[应用旋转](../../Assets/LovePlusDemo/Scripts/LovePlusCameraPresentationController.NativeGyro.cs) 排除拍照所有权后叠加相对旋转。该处没有 L+ 专用限幅。
- 在普通 L+ 宿主和面板未找到专用拖动、捏合或主动开启陀螺仪的代码。脚本运行时能否触发通用命令待实测。拍照缩放与环绕为独立路径，不宜直接复用其权限和范围。
- 尚未核实原版交互限值。此前讨论的水平 ±15°、垂直 ±8°、缩放 0.9～1.15 倍仅是候选测试上限，不能视作原版参数。先修默认构图，再按动作逐一缩小范围。跟踪任务见[开发计划](../development-plan.md)。
